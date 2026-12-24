// NFR01: 95 % of the catalogue searches, stock look-ups and maintenance updates answer within 2.0 s with 50 concurrent users
// (docs/operations/LOAD_TEST.md; #308). Run through tools/response-time.sh, never directly against production.
//
//   setup       signs 50 sessions in, 6.5 s apart: the sign-in limit is 10 a minute per address and stays as it is
//   warm_up     2 minutes, 0 to 50 users, not measured
//   steady      10 minutes, 50 users, measured
//
// The number of users is fixed (a closed model), as NFR01 words it: slow answers also lower the load, so the achieved
// requests per second are part of the result. Neither the password nor a session leaves this script: nothing logs them,
// and handleSummary writes only the figures it names (the object k6 passes to it also holds setup's return value).
import http from 'k6/http';
import { sleep } from 'k6';
import exec from 'k6/execution';
import { Counter } from 'k6/metrics';

const URL = __ENV.TARGET_URL.replace(/\/$/, '');
const USERS = 50;
const STEADY = __ENV.STEADY || '10m';
const LIMIT_MS = 2000;
const TYPES = ['search', 'stock', 'reading', 'part_edit'];

// 15 engineers record readings, 5 planners edit parts, 30 others only read. Per iteration an engineer records a reading with
// probability 1/3 and a planner edits a part with 1/5: 10 % and 2 % of all requests. The rest is 50 searches to 38 look-ups.
const ENGINEERS = ['mantas.petrauskas', 'jonas.balciunas'];
const READERS = ['tomas.radzevicius', 'rasa.kazlauskiene', 'darius.petraitis', 'egle.stankeviciute', 'lukas.vaitkus', 'ruta.jankauskaite'];
const SEARCHES = ['filter', 'belt', 'bearing', 'knife', 'oil', 'chain', 'seal', 'RE9', 'CP-48', 'disc', 'hose', 'sensor'];

// Machines of the demo story are never touched.
const STORY_MACHINE = /DEMO|LX901PNV2026|OVD$/;

const drafted = new Counter('drafted_service_orders');

const thresholds = {
  // The error rate of the measured phase: above 1 % the requirement is not met, above 20 % the test stops itself.
  'http_req_failed{scenario:steady}': ['rate<0.01', { threshold: 'rate<0.20', abortOnFail: true, delayAbortEval: '30s' }],
  'http_req_duration{scenario:steady}': [{ threshold: 'p(95)<10000', abortOnFail: true, delayAbortEval: '30s' }],
  drafted_service_orders: ['count==0'],
};
for (const type of TYPES) {
  thresholds[`http_req_duration{scenario:steady,name:${type}}`] = [`p(95)<=${LIMIT_MS}`];
  thresholds[`http_req_failed{scenario:steady,name:${type}}`] = ['rate<0.01'];
  thresholds[`http_reqs{scenario:steady,name:${type}}`] = ['count>0'];
}

export const options = {
  setupTimeout: '12m',
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
  scenarios: {
    warm_up: { executor: 'ramping-vus', startVUs: 0, stages: [{ duration: '2m', target: USERS }], gracefulRampDown: '0s', gracefulStop: '0s' },
    steady: { executor: 'constant-vus', vus: USERS, duration: STEADY, startTime: '2m', gracefulStop: '30s' },
  },
  thresholds,
};

function roleOf(index) {
  if (index < 15) {
    return { role: 'engineer', user: ENGINEERS[index % ENGINEERS.length] };
  }
  return index < 20 ? { role: 'planner', user: 'ignas.zukauskas' } : { role: 'reader', user: READERS[index % READERS.length] };
}

function signIn(user) {
  const jar = new http.CookieJar();
  http.get(`${URL}/`, { jar });
  const before = http.get(`${URL}/bff/antiforgery`, { jar }).json('requestToken');
  const post = () => http.post(`${URL}/bff/login`, JSON.stringify({ userName: user, password: __ENV.DEMO_USER_PASSWORD, rememberMe: false }),
    { jar, headers: { 'Content-Type': 'application/json', 'X-XSRF-TOKEN': before } });
  let login = post();
  if (login.status === 429) {
    // Someone else signed in from the same address: the limit's window is one minute.
    sleep(61);
    login = post();
  }
  if (login.status !== 204) {
    exec.test.abort(`the sign-in of ${user} answered ${login.status}`);
  }

  // The token belongs to the signed-in user, so it is read again.
  const token = http.get(`${URL}/bff/antiforgery`, { jar }).json('requestToken');
  const cookies = jar.cookiesForURL(`${URL}/`);
  return { cookie: Object.keys(cookies).map((name) => `${name}=${cookies[name][0]}`).join('; '), token };
}

function headers(session) {
  return { Cookie: session.cookie, 'X-XSRF-TOKEN': session.token, 'Content-Type': 'application/json' };
}

export function setup() {
  const sessions = [];
  for (let i = 0; i < USERS; i++) {
    const { role, user } = roleOf(i);
    sessions.push({ role, ...signIn(user) });
    sleep(6.5);
  }

  // One machine per engineer, far from every service, so that a reading drafts no service order and no two sessions wait for
  // the same machine's lock.
  const machines = [];
  for (let page = 1; machines.length < 15 && page <= 10; page++) {
    const items = http.get(`${URL}/api/v1/fleet/machines?status=active&page=${page}&pageSize=100`, { headers: headers(sessions[0]) }).json('items') || [];
    for (const m of items) {
      const next = m.nextService;
      if (machines.length < 15 && !STORY_MACHINE.test(m.vin) && next && next.status === 'planned' && next.remainingHours > 100) {
        machines.push({ id: m.id, hours: m.engineHours });
      }
    }
    if (items.length === 0) {
      break;
    }
  }
  if (machines.length < 15) {
    exec.test.abort(`only ${machines.length} of 15 machines are far enough from their next service`);
  }

  const total = http.get(`${URL}/api/v1/inventory/parts?pageSize=1`, { headers: headers(sessions[0]) }).json('totalCount');
  if (__ENV.MIN_PARTS && total < Number(__ENV.MIN_PARTS)) {
    exec.test.abort(`the catalogue holds ${total} parts, not ${__ENV.MIN_PARTS}`);
  }
  console.log(`${sessions.length} sessions, ${machines.length} machines, ${total} parts`);
  return { sessions, machines, total };
}

function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}

function search(session) {
  const page = 1 + Math.floor(Math.random() * 3);
  return http.get(`${URL}/api/v1/inventory/parts?search=${encodeURIComponent(pick(SEARCHES))}&page=${page}&pageSize=25`,
    { headers: headers(session), tags: { name: 'search' } });
}

function stock(session, parts) {
  // Half the look-ups open one part with its stock at every hub, half list the stock of a hub.
  const url = Math.random() < 0.5
    ? `/api/v1/inventory/parts/${1 + Math.floor(Math.random() * parts)}`
    : `/api/v1/inventory/stock?warehouseId=${1 + Math.floor(Math.random() * 7)}&page=${1 + Math.floor(Math.random() * 20)}&pageSize=25`;
  return http.get(`${URL}${url}`, { headers: headers(session), tags: { name: 'stock' } });
}

function reading(session, machine) {
  // The machine stood still since its last reading: a valid reading that brings no service closer.
  const response = http.post(`${URL}/api/v1/fleet/machines/${machine.id}/readings`, JSON.stringify({ hours: machine.hours, readAt: null, source: 'manual' }),
    { headers: headers(session), tags: { name: 'reading' } });
  if (response.status < 300) {
    drafted.add(response.json('draftedOrders').length);
  }
}

function partEdit(session) {
  // A planner opens a list and changes one part's weight. Only the save is measured as an update; the list counts as a search.
  const items = search(session).json('items') || [];
  if (items.length === 0) {
    return;
  }
  const p = pick(items);
  http.put(`${URL}/api/v1/inventory/parts/${p.id}`, JSON.stringify({
    code: p.oemPartNumber, name: p.description, brandId: p.brandId, categoryId: p.categoryId, uomId: p.uomId,
    weightKg: Math.round(((p.weightKg || 0) + 0.001) * 1000) / 1000, unitCost: p.unitCost, isConditionBased: p.isConditionBased, manufacturerId: p.manufacturerId,
  }), {
    headers: { ...headers(session), 'If-Match': `"${p.version}"` },
    tags: { name: 'part_edit' },
    // Two planners who change the same part: the second gets 409 by design, which is an answer and no failure.
    responseCallback: http.expectedStatuses({ min: 200, max: 299 }, 409),
  });
}

export default function (data) {
  const index = (exec.vu.idInTest - 1) % USERS;
  const session = data.sessions[index];
  const chance = Math.random();
  if (session.role === 'engineer' && chance < 1 / 3) {
    reading(session, data.machines[index % data.machines.length]);
  } else if (session.role === 'planner' && chance < 1 / 5) {
    partEdit(session);
  } else if (Math.random() < 50 / 88) {
    search(session);
  } else {
    stock(session, data.total);
  }
  sleep(1 + Math.random() * 4);
}

export function handleSummary(data) {
  const values = (metric) => (data.metrics[metric] ? data.metrics[metric].values : {});
  const rows = TYPES.map((type) => {
    const time = values(`http_req_duration{scenario:steady,name:${type}}`);
    return {
      type,
      requests: values(`http_reqs{scenario:steady,name:${type}}`).count || 0,
      p50: time.med, p95: time['p(95)'], p99: time['p(99)'], max: time.max,
      errorRate: values(`http_req_failed{scenario:steady,name:${type}}`).rate,
    };
  });
  const failed = [];
  for (const name of Object.keys(data.metrics)) {
    for (const rule of Object.keys(data.metrics[name].thresholds || {})) {
      if (!data.metrics[name].thresholds[rule].ok) {
        failed.push(`${name}: ${rule}`);
      }
    }
  }
  const result = {
    users: USERS, steady: STEADY, limitMs: LIMIT_MS, rows, failedThresholds: failed,
    draftedServiceOrders: values('drafted_service_orders').count || 0,
    connectMs: values('http_req_connecting').max,
  };
  const ms = (v) => (v === undefined || v === null ? 'n/a' : Math.round(v));
  const table = [
    '| Request | Count | p50, ms | p95, ms | p99, ms | Max, ms | Errors | p95 at most 2,000 ms |',
    '|---|---:|---:|---:|---:|---:|---:|---|',
    ...rows.map((r) => `| ${r.type} | ${r.requests} | ${ms(r.p50)} | ${ms(r.p95)} | ${ms(r.p99)} | ${ms(r.max)} | ${r.errorRate === undefined ? 'n/a' : (100 * r.errorRate).toFixed(2)} % | ${r.p95 !== undefined && r.p95 <= LIMIT_MS ? 'met' : '**not met**'} |`),
    '',
    failed.length === 0 ? 'Every threshold holds.' : `Failed thresholds: ${failed.join('; ')}`,
    '',
  ].join('\n');
  return { stdout: `${table}\n`, '/results/response-time.json': JSON.stringify(result, null, 2), '/results/response-time.md': table };
}
