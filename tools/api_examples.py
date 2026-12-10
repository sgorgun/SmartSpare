"""The examples of docs/api/examples: picked from real exchanges, never typed (docs/api/examples/README.md).

    python tools/api_examples.py pick <folder>...   reads the exchanges ExchangeRecorder wrote in the tests (CI artifacts
                                                     test-results and integration-test-results-N, folder api-exchanges)
                                                     and writes docs/api/examples/<document>.json and .md
    python tools/api_examples.py fill <tutorial.json> <guide.md>...
                                                     replaces the code block after each "<!-- recorded: <step> -->"
                                                     marker of the guides with that step's response from the tutorial
                                                     test's transcript (IntegrationTutorialTests)
    python tools/api_examples.py check              fails when an example names an operation or a status that its
                                                     OpenAPI document (docs/api/schemas) does not declare, or when an
                                                     operation lacks a typical or an error example and is not listed in
                                                     docs/api/examples/gaps.json with its reason

Per operation the picker keeps one typical exchange (2xx) and up to two error exchanges (4xx, different statuses, the most
specific first: 422, 409, 404, 400, 403, 429, 401). Among candidates it prefers a JSON body that is not empty, then the
shortest, so the choice is stable for the same exchanges. Bodies are the recorded ones with two edits, both stated in the
README: a JSON array longer than three elements keeps its first three, and a text body keeps its first eight lines.
Password fields were already replaced by "<password>" when they were recorded.
"""
import argparse
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
SCHEMAS = ROOT / "docs" / "api" / "schemas"
EXAMPLES = ROOT / "docs" / "api" / "examples"
GAPS = EXAMPLES / "gaps.json"
DOCUMENTS = ["bff", "identity", "inventory", "fleet", "procurement", "forecasting", "reporting"]
METHODS = ("get", "post", "put", "delete", "patch")
ERROR_ORDER = [422, 409, 404, 400, 403, 413, 429, 401]
MAX_ITEMS = 3
MAX_LINES = 8


def operations() -> dict[str, dict[str, set[int]]]:
    """Per document: 'METHOD /path' -> the declared statuses."""
    result: dict[str, dict[str, set[int]]] = {}
    for doc in DOCUMENTS:
        spec = json.loads((SCHEMAS / f"{doc}.json").read_text(encoding="utf-8"))
        ops: dict[str, set[int]] = {}
        for path, item in spec["paths"].items():
            for method, op in item.items():
                if method in METHODS:
                    ops[f"{method.upper()} {path}"] = {int(s) for s in op.get("responses", {}) if s.isdigit()}
        result[doc] = ops
    return result


def template(route: str | None) -> str | None:
    """A route pattern as the documents write it: leading slash, no constraints, no optional marks."""
    if not route:
        return None
    route = "/" + route.strip("/")   # a group's root endpoint ("/users/") is the path without the slash
    return re.sub(r"\{\*{0,2}([A-Za-z0-9_]+)(?::[^}]*)?\??\}", r"{\1}", route)


def shorten(value):
    if isinstance(value, list):
        return [shorten(v) for v in value[:MAX_ITEMS]]
    if isinstance(value, dict):
        return {k: shorten(v) for k, v in value.items()}
    return value


def body(text: str | None, content_type: str | None):
    if text is None:
        return None
    if content_type and "json" in content_type:
        try:
            return shorten(json.loads(text))
        except json.JSONDecodeError:
            pass
    lines = text.splitlines()
    return "\n".join(lines[:MAX_LINES]) + ("\n…" if len(lines) > MAX_LINES else "")


def example(record: dict) -> dict:
    request = {"path": record["path"]}
    if record.get("ifMatch"):
        request["ifMatch"] = record["ifMatch"]
    if record.get("requestBody") is not None:
        request["contentType"] = (record.get("requestContentType") or "").split(";")[0]
        request["body"] = body(record["requestBody"], record.get("requestContentType"))
    response = {"status": record["status"]}
    headers = {name: record[key] for key, name in (("location", "Location"), ("etag", "ETag"), ("retryAfter", "Retry-After")) if record.get(key)}
    if headers:
        response["headers"] = headers
    if record.get("responseBody") is not None:
        response["contentType"] = (record.get("contentType") or "").split(";")[0]
        response["body"] = body(record["responseBody"], record.get("contentType"))
    return {"request": request, "response": response}


def rank(record: dict) -> tuple:
    text = record.get("responseBody") or ""
    meaningful = text not in ("", "[]", "{}") and '"items":[]' not in text.replace(" ", "")
    return (0 if meaningful else 1, len(text) + len(record.get("requestBody") or ""), record["path"])


def load(folders: list[str]) -> list[dict]:
    records = []
    for folder in folders:
        for file in sorted(pathlib.Path(folder).rglob("exchanges-*.jsonl")):
            for line in file.read_text(encoding="utf-8-sig").splitlines():
                if line.strip():
                    records.append(json.loads(line))
    return records


def pick(folders: list[str]) -> int:
    ops = operations()
    by_op: dict[str, list[dict]] = {}
    for record in load(folders):
        route = template(record.get("route"))
        if route:
            by_op.setdefault(f"{record['method']} {route}", []).append(record)

    EXAMPLES.mkdir(parents=True, exist_ok=True)
    missing = 0
    for doc, doc_ops in ops.items():
        chosen: dict[str, list[dict]] = {}
        for op in sorted(doc_ops):
            records = by_op.get(op, [])
            picked = []
            typical = sorted((r for r in records if 200 <= r["status"] < 300), key=rank)
            if typical:
                picked.append({"case": "typical", **example(typical[0])})
            errors = [r for r in records if 400 <= r["status"] < 500]
            for status in sorted({r["status"] for r in errors}, key=lambda s: (ERROR_ORDER.index(s) if s in ERROR_ORDER else 99, s))[:2]:
                best = sorted((r for r in errors if r["status"] == status), key=rank)[0]
                picked.append({"case": "error", **example(best)})
            if picked:
                chosen[op] = picked
            if not typical or not errors:
                missing += 1
        (EXAMPLES / f"{doc}.json").write_text(json.dumps({"document": doc, "operations": chosen}, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
        (EXAMPLES / f"{doc}.md").write_text(markdown(doc, chosen), encoding="utf-8", newline="\n")
    print(f"examples written; operations without a typical or an error exchange: {missing}")
    return 0


def fence(value, content_type: str | None) -> str:
    if isinstance(value, (dict, list)):
        return "```json\n" + json.dumps(value, indent=2, ensure_ascii=False) + "\n```"
    language = "csv" if content_type and "csv" in content_type else "text"
    return f"```{language}\n{value}\n```"


def markdown(doc: str, chosen: dict[str, list[dict]]) -> str:
    out = [
        f"# Examples: {doc}",
        "",
        f"Real exchanges of the `{doc}` document, recorded while the tests ran and picked by `tools/api_examples.py`",
        "([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show",
        f"their first three. The operations and their permissions are in the [reference](../reference/{doc}.md).",
        "",
    ]
    for op, examples in chosen.items():
        out += [f"## `{op}`", ""]
        for item in examples:
            request, response = item["request"], item["response"]
            label = "Typical" if item["case"] == "typical" else "Error"
            out += [f"**{label}: {response['status']}**", ""]
            method = op.split(" ", 1)[0]
            out.append(f"Request: `{method} {request['path']}`" + (f" with `If-Match: {request['ifMatch']}`" if "ifMatch" in request else ""))
            out.append("")
            if "body" in request:
                out += [fence(request["body"], request.get("contentType")), ""]
            headers = ", ".join(f"`{k}: {v}`" for k, v in response.get("headers", {}).items())
            out.append(f"Response: `{response['status']}`" + (f" with {headers}" if headers else "") + ("" if "body" in response else ", no body"))
            out.append("")
            if "body" in response:
                out += [fence(response["body"], response.get("contentType")), ""]
    return "\n".join(out).rstrip() + "\n"


MARKER = re.compile(r"(<!-- recorded: (?P<step>[\w-]+) -->\n)```[a-z]*\n.*?\n```", re.S)


def fill(transcript: str, guides: list[str]) -> int:
    steps = {item["step"]: item for item in json.loads(pathlib.Path(transcript).read_text(encoding="utf-8-sig"))}
    for guide in guides:
        path = pathlib.Path(guide)
        text = path.read_text(encoding="utf-8")

        def block(match: re.Match) -> str:
            step = steps[match["step"]]
            head = f"HTTP {step['status']}" + (f"\nLocation: {step['location']}" if step.get("location") else "")
            if step.get("body") is None:
                return f"{match.group(1)}```http\n{head}\n```"
            return f"{match.group(1)}```http\n{head}\n\n" + json.dumps(shorten(step["body"]), indent=2, ensure_ascii=False) + "\n```"

        path.write_text(MARKER.sub(block, text), encoding="utf-8", newline="\n")
        print(f"filled {guide}")
    return 0


def check() -> int:
    ops = operations()
    gaps = json.loads(GAPS.read_text(encoding="utf-8")) if GAPS.exists() else {}
    problems = []
    for doc, doc_ops in ops.items():
        file = EXAMPLES / f"{doc}.json"
        chosen = json.loads(file.read_text(encoding="utf-8"))["operations"] if file.exists() else {}
        for op, examples in chosen.items():
            if op not in doc_ops:
                problems.append(f"{doc}: {op} has examples but is not in docs/api/schemas/{doc}.json")
                continue
            for item in examples:
                if item["response"]["status"] not in doc_ops[op]:
                    problems.append(f"{doc}: {op} example answers {item['response']['status']}, which the document does not declare")
        for op in doc_ops:
            cases = {item["case"] for item in chosen.get(op, [])}
            for case in ("typical", "error"):
                if case not in cases and case not in gaps.get(f"{doc} {op}", {}):
                    problems.append(f"{doc}: {op} has no {case} example and no reason in docs/api/examples/gaps.json")
    for problem in problems:
        print(problem)
    print(f"api examples: {len(problems)} problem(s)")
    return 1 if problems else 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    p = sub.add_parser("pick")
    p.add_argument("folders", nargs="+")
    f = sub.add_parser("fill")
    f.add_argument("transcript")
    f.add_argument("guides", nargs="+")
    sub.add_parser("check")
    args = parser.parse_args()
    if args.command == "pick":
        return pick(args.folders)
    if args.command == "fill":
        return fill(args.transcript, args.guides)
    return check()


if __name__ == "__main__":
    sys.exit(main())
