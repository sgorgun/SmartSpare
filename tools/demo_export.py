#!/usr/bin/env python3
"""Read-only export of what people did in the demo, before a load or a rebuild removes it (docs/operations/LOAD_TEST.md):

    DEMO_USER_PASSWORD=... python tools/demo_export.py <gateway-url> <from, for example 2026-12-28T00:00:00+02:00> [directory]

Reads through the API, signed in as demo users, and writes JSON files (default TestResults/demo-export, never committed): the
KPI dashboard, the forecast runs, the recommendations of every status, transfers, purchase orders, service orders, and the
audit ledger from the given time on (every decision and change with its time). It prints how many records each file holds and
exits 1 if any part could not be read in full, so an incomplete export is never taken for a complete one. It sends no write
except the sign-ins. --insecure accepts the self-signed certificate of a rehearsal.
"""
import argparse
import datetime
import json
import os
import pathlib
import ssl
import sys
import urllib.error
import urllib.parse
import urllib.request

STATUSES = ("open", "accepted", "overridden", "rejected", "expired")
DECIDED = ("accepted", "overridden", "rejected")   # what KPI-04 counts
HUBS = range(1, 8)
TAKE = 500


class Session:
    """One signed-in demo user. The cookies stay in memory."""

    def __init__(self, url, user, password, context):
        self.url, self.context, self.cookies = url, context, {}
        token = json.loads(self.send("/bff/antiforgery")[1])["requestToken"]
        body = json.dumps({"userName": user, "password": password, "rememberMe": False}).encode()
        status, _ = self.send("/bff/login", body, {"X-XSRF-TOKEN": token})
        if status != 204:
            sys.exit(f"the sign-in of {user} answered {status}")

    def send(self, path, body=None, headers=None):
        request = urllib.request.Request(self.url + path, data=body, headers={
            "Content-Type": "application/json", "Cookie": "; ".join(f"{k}={v}" for k, v in self.cookies.items()), **(headers or {})})
        try:
            response = urllib.request.urlopen(request, timeout=120, context=self.context)
        except urllib.error.HTTPError as error:
            response = error
        for cookie in response.headers.get_all("Set-Cookie") or []:
            name, _, value = cookie.split(";", 1)[0].partition("=")
            self.cookies[name] = value
        return response.status, response.read()

    def get(self, path, **query):
        full = path + ("?" + urllib.parse.urlencode(query) if query else "")
        status, body = self.send(full)
        if status != 200:
            sys.exit(f"GET {full} answered {status}")
        return json.loads(body)

    def pages(self, path):
        """Every page of a paged list; fails if fewer records came than the list counts."""
        items, page = [], 1
        while True:
            answer = self.get(path, page=page, pageSize=100)
            items += answer["items"]
            if not answer["items"] or len(items) >= answer["totalCount"]:
                break
            page += 1
        if len(items) < answer["totalCount"]:
            sys.exit(f"{path}: read {len(items)} of {answer['totalCount']}")
        return items


def recommendations(get, status, brands):
    """The recommendations of one status, and why they are incomplete, if they are.

    The list has no pages and answers at most TAKE records. It is read per hub and kind; a full answer is read again per
    brand, and only a full answer of one brand counts as incomplete.
    """
    path, records, limits = "/api/v1/forecasting/recommendations", [], []
    for hub in HUBS:
        for kind in ("transfer", "purchase"):
            where = f"recommendations {status}, hub {hub}, {kind}"
            part = get(path, status=status, warehouseId=hub, kind=kind, take=TAKE)
            if len(part) >= TAKE:
                newest, part = {r["id"] for r in part}, []
                for brand in brands:
                    answer = get(path, status=status, warehouseId=hub, kind=kind, brandId=brand, take=TAKE)
                    if len(answer) >= TAKE:
                        limits.append(f"{where}, brand {brand}: {TAKE} or more")
                    part += answer
                if not newest <= {r["id"] for r in part}:
                    limits.append(f"{where}: a brand is missing")
            records += part
    if len({r["id"] for r in records}) != len(records):
        limits.append(f"recommendations {status}: a record was read twice")
    return records, limits


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("url")
    parser.add_argument("start", metavar="from", type=datetime.datetime.fromisoformat, help="ISO time with its offset")
    parser.add_argument("directory", nargs="?", default="TestResults/demo-export", type=pathlib.Path)
    parser.add_argument("--insecure", action="store_true")
    args = parser.parse_args()
    if args.start.tzinfo is None:
        parser.error("the time needs its offset, for example +02:00")
    password = os.environ.get("DEMO_USER_PASSWORD")
    if not password:
        parser.error("DEMO_USER_PASSWORD is not set")
    context = ssl.create_default_context()
    if args.insecure:
        context.check_hostname, context.verify_mode = False, ssl.CERT_NONE
    args.directory.mkdir(parents=True, exist_ok=True)
    limits = []

    def save(name, records, count=None):
        (args.directory / f"{name}.json").write_text(json.dumps(records, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"| {name} | {len(records) if count is None else count} |", flush=True)

    print("| File | Records |\n|---|---:|")
    planner = Session(args.url.rstrip("/"), "ignas.zukauskas", password, context)
    save("forecast-runs", planner.get("/api/v1/forecasting/runs", take=50))
    brands = [brand["id"] for brand in planner.pages("/api/v1/inventory/brands")]
    decided = 0
    for status in STATUSES:
        records, incomplete = recommendations(planner.get, status, brands)
        limits += incomplete
        decided += len(records) if status in DECIDED else 0
        save(f"recommendations-{status}", records)
    save("transfers", planner.pages("/api/v1/inventory/transfers"))
    save("purchase-orders", planner.pages("/api/v1/procurement/purchase-orders"))
    save("service-orders", planner.pages("/api/v1/fleet/service-orders"))

    manager = Session(args.url.rstrip("/"), "vida.mockute", password, context)
    kpis = manager.get("/api/v1/reporting/kpis")
    save("kpis", kpis, 1)
    # The server counts the decided recommendations for KPI-04, so a gap in the lists above cannot stay unseen.
    counted = next(card for card in kpis["kpis"] if card["code"] == "KPI-04")["sampleSize"] or 0
    print(f"| decided recommendations, of {counted} counted by KPI-04 | {decided} |")
    if decided < counted:
        limits.append(f"decided recommendations: read {decided} of {counted}")
    entries, cursor = [], None
    while True:
        answer = manager.get("/api/v1/reporting/audit", **{"from": args.start.isoformat(), "limit": 100, **({"cursor": cursor} if cursor else {})})
        entries += answer["entries"]
        cursor = answer.get("nextCursor")
        if not cursor:
            break
    save("audit", entries)

    if limits:
        print("NOT complete:\n" + "\n".join(limits), file=sys.stderr)
        return 1
    print(f"\nComplete: {args.directory}. Read at {datetime.datetime.now(datetime.timezone.utc):%Y-%m-%d %H:%M} UTC.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
