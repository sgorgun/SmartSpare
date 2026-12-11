// The page's side of the CSV check worker (#586, ADR 0037): one module worker for the page, a promise per request.
let worker = null;
let nextId = 0;
const pending = new Map();

function start() {
    worker = new Worker(new URL('./csv-worker.js', import.meta.url), { type: 'module' });
    worker.onmessage = (event) => {
        const { id, json, error } = event.data;
        const request = pending.get(id);
        pending.delete(id);
        if (request) {
            error ? request.reject(new Error(error)) : request.resolve(json);
        }
    };
    worker.onerror = (event) => {
        for (const request of pending.values()) {
            request.reject(new Error(event.message || 'The CSV worker failed to start.'));
        }
        pending.clear();
        worker.terminate();
        worker = null;
    };
}

export function check(text, maxRows) {
    if (!worker) {
        start();
    }

    const id = ++nextId;
    return new Promise((resolve, reject) => {
        pending.set(id, { resolve, reject });
        worker.postMessage({ id, text, maxRows });
    });
}

export function stop() {
    worker?.terminate();
    worker = null;
}
