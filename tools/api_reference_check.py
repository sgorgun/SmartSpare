"""The reference pages of docs/api/reference agree with the specification files and the code (docs/api/README.md).

    python tools/api_reference_check.py

Two checks, run by tools/check.sh docs (CI's "Docs and repository checks"):

1. Statuses: on every row of docs/api/reference/<document>.md, the HTTP statuses of the Responses column are exactly the
   statuses that the row's operations declare in docs/api/schemas/<document>.json (together). A status the code never
   answers, or a declared one the row leaves out, fails.
2. Codes: a module error code (`<Module>.<Error>`) written after a status in the Responses column has that status in the
   code: the status of its Error.Validation (400), NotFound (404), Conflict (409), Forbidden (403) or BusinessRule (422)
   in src/.

Which operations each page lists is checked by ApiDocumentationTests (the drift guard of the pages).
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
REFERENCE = ROOT / "docs" / "api" / "reference"
SCHEMAS = ROOT / "docs" / "api" / "schemas"
OPERATION = re.compile(r"`(?P<methods>(?:GET|POST|PUT|DELETE|PATCH)(?:/(?:GET|POST|PUT|DELETE|PATCH))*) (?P<path>/[^`\s?]*)(?:\?[^`]*)?`")
STATUS = re.compile(r"(?<![\w.`-])([1-5]\d\d)(?![\w%])")
ERROR = re.compile(r'Error\.(Validation|NotFound|Conflict|Forbidden|BusinessRule)\(\s*"([A-Za-z]+\.[A-Za-z]+)"', re.S)
TYPE_STATUS = {"Validation": 400, "NotFound": 404, "Conflict": 409, "Forbidden": 403, "BusinessRule": 422}


def code_statuses() -> dict[str, set[int]]:
    codes: dict[str, set[int]] = {}
    for path in (ROOT / "src").rglob("*.cs"):
        if "/bin/" in path.as_posix() or "/obj/" in path.as_posix():
            continue
        for kind, code in ERROR.findall(path.read_text(encoding="utf-8")):
            codes.setdefault(code, set()).add(TYPE_STATUS[kind])
    return codes


def main() -> int:
    codes = code_statuses()
    problems = []
    for page in sorted(REFERENCE.glob("*.md")):
        spec = json.loads((SCHEMAS / f"{page.stem}.json").read_text(encoding="utf-8"))
        for line in page.read_text(encoding="utf-8").splitlines():
            if not line.startswith("| `"):
                continue
            cells = line.split("|")
            declared: set[int] = set()
            for match in OPERATION.finditer(cells[1]):
                for method in match["methods"].split("/"):
                    declared |= {int(s) for s in spec["paths"][match["path"]][method.lower()]["responses"]}
            listed = {int(s) for s in STATUS.findall(cells[3])}
            name = cells[1].strip()[:80]
            if listed != declared:
                problems.append(f"{page.name}: {name}: lists {sorted(listed - declared)} not declared, leaves out declared {sorted(declared - listed)}")
            for segment in cells[3].split(";"):
                status = re.match(r"\s*(?:[A-Z]+: )?(\d{3})", segment)
                if not status:
                    continue
                for code in re.findall(r"`([A-Za-z]+\.[A-Za-z]+)`", segment):
                    if code in codes and int(status.group(1)) not in codes[code]:
                        problems.append(f"{page.name}: {name}: {code} is listed under {status.group(1)}, the code answers {sorted(codes[code])}")
    for problem in problems:
        print(problem)
    print(f"api reference: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
