"""Starts the mock server of every API document (tools/api-mock.sh) and checks it against the recorded examples.

    python tools/api_mock_check.py

For each document: Prism serves docs/api/schemas/<document>.json; for up to three GET operations that have a recorded
200 example (docs/api/examples), the check asks Prism for that example by name (header "Prefer: example=recorded-200")
with a session cookie, and requires 200 and exactly the recorded body. Run by tools/check.sh api-mock in CI's
"Docs and repository checks" (Node.js 24). Fails on any difference, or when Prism does not start within two minutes.
"""
import json
import pathlib
import socket
import subprocess
import sys
import time
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
DOCUMENTS = ["bff", "identity", "inventory", "fleet", "procurement", "forecasting", "reporting"]
PER_DOCUMENT = 3


def sample(parameter: dict) -> str:
    schema = parameter.get("schema", {})
    if schema.get("format") == "uuid":
        return "00000000-0000-4000-8000-000000000001"
    kinds = schema.get("type", "")
    kinds = kinds if isinstance(kinds, list) else [kinds]
    return "1" if {"integer", "number"} & set(kinds) else "EUR"


def wait_for(port: int, process: subprocess.Popen) -> None:
    deadline = time.time() + 120
    while time.time() < deadline:
        if process.poll() is not None:
            raise SystemExit(f"Prism exited with {process.returncode}")
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=1):
                return
        except OSError:
            time.sleep(1)
    raise SystemExit("Prism did not start within two minutes")


def operations(spec: dict, recorded: dict) -> list[tuple[str, dict]]:
    chosen = []
    for key in sorted(recorded):
        method, path = key.split(" ", 1)
        if method != "GET":
            continue
        operation = spec["paths"][path]["get"]
        media = operation.get("responses", {}).get("200", {}).get("content", {}).get("application/json", {})
        if "recorded-200" not in media.get("examples", {}):
            continue
        url = path
        query = []
        for parameter in operation.get("parameters", []):
            if parameter["in"] == "path":
                url = url.replace("{" + parameter["name"] + "}", sample(parameter))
            elif parameter["in"] == "query" and parameter.get("required"):
                query.append(f"{parameter['name']}={sample(parameter)}")
        chosen.append((url + ("?" + "&".join(query) if query else ""), media["examples"]["recorded-200"]["value"]))
        if len(chosen) == PER_DOCUMENT:
            break
    return chosen


def main() -> int:
    problems, checked = [], 0
    for number, document in enumerate(DOCUMENTS):
        spec = json.loads((ROOT / "docs/api/schemas" / f"{document}.json").read_text(encoding="utf-8"))
        recorded = json.loads((ROOT / "docs/api/examples" / f"{document}.json").read_text(encoding="utf-8"))["operations"]
        port = 4010 + number
        process = subprocess.Popen(["bash", str(ROOT / "tools/api-mock.sh"), document, str(port)],
                                   stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
        try:
            wait_for(port, process)
            for url, expected in operations(spec, recorded):
                request = urllib.request.Request(f"http://127.0.0.1:{port}{url}", headers={
                    "Prefer": "example=recorded-200", "Cookie": "__Host-SmartSpare=mock", "Accept": "application/json"})
                try:
                    with urllib.request.urlopen(request, timeout=30) as response:
                        status, body = response.status, json.loads(response.read() or b"null")
                except urllib.error.HTTPError as error:
                    status, body = error.code, error.read().decode("utf-8", "replace")[:300]
                checked += 1
                if status != 200 or body != expected:
                    problems.append(f"{document}: GET {url} answered {status}, not the recorded 200 example: {str(body)[:200]}")
                else:
                    print(f"{document}: GET {url} answers its recorded example")
        finally:
            process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
    for problem in problems:
        print(problem)
    print(f"api mock: {checked} example(s) checked, {len(problems)} problem(s)")
    return 1 if problems or checked == 0 else 0


if __name__ == "__main__":
    sys.exit(main())
