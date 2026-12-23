#!/usr/bin/env python3
"""Keeps the database figures in the documents equal to the schema (docs/database/DATABASE_DESIGN.md, "Statistics").

    python tools/database_statistics.py                 the documents against db/ddl/smartspare_schema.sql (tools/check_docs.py)
    python tools/database_statistics.py --print         the figures of the reference DDL
    python tools/database_statistics.py --sql           the query that counts the same figures in a built database
    python tools/database_statistics.py --database      that query's output on stdin against the reference DDL
    python tools/database_statistics.py --suite         the output of db/tests/run_tests.sh on stdin against section 10.3

tools/verify_database.sh runs the last two on the EF-built database in CI, so documents, DDL and database agree.

What is counted: a partitioned table once, without its monthly partitions (their number follows the build date) and without
the triggers and constraints PostgreSQL copies to them. "Business tables" leave out the EF migration history and the
outbox/inbox tables; their CHECK constraints are counted apart. "Functions" include the trigger functions.

Every phrase such as "123 business tables" in a current document must give the present figure. Dated records keep the figures
of their day: the changelog, the ADRs, the stage plans, the stage 2 mapping and the backup drill.
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
DDL = "db/ddl/smartspare_schema.sql"
DESIGN = "docs/database/DATABASE_DESIGN.md"
DBML = "docs/database/diagrams/smartspare_core.dbml"
DATED = re.compile(r"^(CHANGELOG\.md|docs/(adr|stage-\d+)/.*|docs/database/MODULE_MAPPING\.md|docs/operations/BACKUP_RESTORE\.md)$")
# README's "Quality at the tag" keeps the figure of the tag v0.7.0.
AT_THE_TAG = {("README.md", "319 SQL assertions")}

# Phrases checked in every current document, and those checked only in DATABASE_DESIGN.md, where the words mean the schema.
EVERYWHERE = {
    "business tables": "business_tables",
    "foreign keys": "foreign_keys",
    "CHECK constraints": "business_checks",
    "ENUM types": "enum_types",
    "SQL assertions": "assertions",
    "assertions": "assertions",
    "relationships": "dbml_relationships",
    "enums": "dbml_enums",
}
DESIGN_ONLY = {
    "relations": "relations",
    "schemas": "schemas",
    "EF history tables": "history_tables",
    "outbox/inbox tables": "message_tables",
    "views": "views",
    "materialised views": "materialised_views",
    "CHECK constraints on outbox/inbox tables": "message_checks",
    "routines": "routines",
    "functions": "functions",
    "procedures": "procedures",
    "trigger functions": "trigger_functions",
    "triggers": "triggers",
    "audited tables": "audited_tables",
}

SYSTEM = "nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public')"
SQL = f"""
WITH ns AS (SELECT oid, nspname FROM pg_namespace WHERE {SYSTEM}),
rel AS (SELECT c.oid, c.relname, c.relkind::text AS kind FROM pg_class c JOIN ns ON ns.oid = c.relnamespace WHERE NOT c.relispartition),
tab AS (SELECT oid, CASE WHEN relname = '__ef_migrations_history' THEN 'history'
                         WHEN relname IN ('outbox_message', 'inbox_message') THEN 'message' ELSE 'business' END AS kind
          FROM rel WHERE kind IN ('r', 'p')),
con AS (SELECT con.contype::text AS type, tab.kind FROM pg_constraint con JOIN tab ON tab.oid = con.conrelid WHERE con.conparentid = 0),
trg AS (SELECT t.tgrelid, t.tgfoid FROM pg_trigger t JOIN rel ON rel.oid = t.tgrelid WHERE NOT t.tgisinternal AND t.tgparentid = 0),
fn AS (SELECT p.prokind::text AS kind FROM pg_proc p JOIN ns ON ns.oid = p.pronamespace
        WHERE NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.classid = 'pg_proc'::regclass AND d.deptype = 'e'))
SELECT 'schemas', count(*) FROM ns
UNION ALL SELECT 'business_tables', count(*) FROM tab WHERE kind = 'business'
UNION ALL SELECT 'history_tables', count(*) FROM tab WHERE kind = 'history'
UNION ALL SELECT 'message_tables', count(*) FROM tab WHERE kind = 'message'
UNION ALL SELECT 'views', count(*) FROM rel WHERE kind = 'v'
UNION ALL SELECT 'materialised_views', count(*) FROM rel WHERE kind = 'm'
UNION ALL SELECT 'foreign_keys', count(*) FROM con WHERE type = 'f'
UNION ALL SELECT 'business_checks', count(*) FROM con WHERE type = 'c' AND kind = 'business'
UNION ALL SELECT 'message_checks', count(*) FROM con WHERE type = 'c' AND kind = 'message'
UNION ALL SELECT 'exclude_constraints', count(*) FROM con WHERE type = 'x'
UNION ALL SELECT 'enum_types', count(*) FROM pg_type t JOIN ns ON ns.oid = t.typnamespace WHERE t.typtype = 'e'
UNION ALL SELECT 'functions', count(*) FROM fn WHERE kind <> 'p'
UNION ALL SELECT 'procedures', count(*) FROM fn WHERE kind = 'p'
UNION ALL SELECT 'triggers', count(*) FROM trg
UNION ALL SELECT 'trigger_functions', count(DISTINCT tgfoid) FROM trg
UNION ALL SELECT 'audited_tables', count(DISTINCT tgrelid) FROM trg WHERE tgfoid = 'audit.trg_row_audit'::regproc;
"""


def read(path: str) -> str:
    return (ROOT / path).read_text(encoding="utf-8")


def of_ddl(text: str) -> dict[str, int]:
    """The figures of a pg_dump of the schema, under the same names as the query's."""
    partitions = set(re.findall(r"ATTACH PARTITION (\S+)", text))
    checks = {"business": 0, "message": 0, "history": 0}
    tables = dict.fromkeys(checks, 0)
    for name, body in re.findall(r"^CREATE TABLE (\S+) \((.*?)^\)", text, re.MULTILINE | re.DOTALL):
        if name in partitions:
            continue
        kind = ("history" if name.endswith(".__ef_migrations_history")
                else "message" if name.endswith((".outbox_message", ".inbox_message")) else "business")
        tables[kind] += 1
        checks[kind] += len(re.findall(r"^\s*CONSTRAINT \S+ CHECK", body, re.MULTILINE))

    def count(pattern: str) -> int:
        return len(re.findall(pattern, text, re.MULTILINE))

    triggers = re.findall(r"^CREATE (?:CONSTRAINT )?TRIGGER .*? ON (\S+) .*?EXECUTE FUNCTION ([\w.]+)\(", text, re.MULTILINE)
    return {
        "schemas": count(r"^CREATE SCHEMA "),
        "business_tables": tables["business"],
        "history_tables": tables["history"],
        "message_tables": tables["message"],
        "views": count(r"^CREATE VIEW "),
        "materialised_views": count(r"^CREATE MATERIALIZED VIEW "),
        "foreign_keys": count(r"ADD CONSTRAINT \S+ FOREIGN KEY"),
        "business_checks": checks["business"],
        "message_checks": checks["message"],
        "exclude_constraints": count(r"\bEXCLUDE USING\b"),
        "enum_types": count(r"^CREATE TYPE \S+ AS ENUM"),
        "functions": count(r"^CREATE FUNCTION "),
        "procedures": count(r"^CREATE PROCEDURE "),
        "triggers": len(triggers),
        "trigger_functions": len({function for _, function in triggers}),
        "audited_tables": len({table for table, function in triggers if function == "audit.trg_row_audit"}),
    }


def figures() -> dict[str, int]:
    """Every figure the documents may quote: the DDL's, the pinned assertion count and the DBML file's."""
    found = of_ddl(read(DDL))
    found["routines"] = found["functions"] + found["procedures"]
    found["relations"] = sum(found[k] for k in ("business_tables", "history_tables", "message_tables", "views", "materialised_views"))
    pinned = re.search(r"^EXPECTED_ASSERTIONS=(\d+)", read("tools/verify_database.sh"), re.MULTILINE)
    found["assertions"] = int(pinned.group(1)) if pinned else -1
    dbml = read(DBML)
    found["dbml_enums"] = len(re.findall(r"^Enum ", dbml, re.MULTILINE))
    found["dbml_relationships"] = len(re.findall(r"^Ref", dbml, re.MULTILINE))
    found["dbml_tables"] = len(re.findall(r"^Table ", dbml, re.MULTILINE))
    return found


def quoted(text: str, phrases: dict[str, str]) -> list[tuple[str, str, int]]:
    """(phrase as written, figure's name, value) for every "<number> <phrase>"; the longest phrase wins."""
    words = "|".join(re.escape(p) for p in sorted(phrases, key=len, reverse=True))
    return [(m.group(0), phrases[m.group(2)], int(m.group(1).replace(",", "")))
            for m in re.finditer(rf"(?<![\w.,/#-])(\d[\d,]*) ({words})(?![\w/-])", text)]


def suite_table(text: str) -> dict[str, int]:
    """The assertions per file of DATABASE_DESIGN.md section 10.3."""
    return {name: int(count) for name, count in re.findall(r"^\| (T\d+_\w+) \| (\d+) \|", text, re.MULTILINE)}


def drift() -> list[str]:
    """The quoted figures that are not the present ones."""
    present = figures()
    problems = []
    documents = subprocess.run(["git", "ls-files", "*.md"], cwd=ROOT, check=True, capture_output=True, text=True).stdout.split()
    for path in documents:
        if DATED.match(path) or not (ROOT / path).exists():
            continue
        phrases = EVERYWHERE | DESIGN_ONLY if path == DESIGN else EVERYWHERE
        text = read(path)
        found = quoted(text, phrases)
        problems += [f"{path}: \"{phrase}\", but there are {present[key]}" for phrase, key, value in found
                     if value != present[key] and (path, phrase) not in AT_THE_TAG]
        if path == DESIGN:
            dbml = {key for key in EVERYWHERE.values() if key.startswith("dbml_")}
            missing = set(phrases.values()) - dbml - {key for _, key, _ in found}
            problems += [f"{path} no longer states the figure {key}" for key in sorted(missing)]
            if present["exclude_constraints"] == 0 and "no EXCLUDE constraint" not in text:
                problems.append(f"{path} does not say that the schema has no EXCLUDE constraint")
            total = sum(suite_table(text).values())
            if total != present["assertions"]:
                problems.append(f"{path} section 10.3 adds up to {total} assertions, but there are {present['assertions']}")
        if path == "README.md" and f"{present['dbml_tables']} tables, {present['dbml_enums']} enums" not in text:
            problems.append(f"{path} does not describe {DBML} as \"{present['dbml_tables']} tables, {present['dbml_enums']} enums\"")
    return problems


def database_drift(output: str) -> list[str]:
    """The built database (output of the query, "name|count" lines) against the reference DDL."""
    counted = {name: int(value) for name, value in re.findall(r"^(\w+)\|(\d+)\s*$", output, re.MULTILINE)}
    reference = of_ddl(read(DDL))
    return [f"{name}: {counted.get(name, 'not counted')} in the built database, {value} in {DDL}"
            for name, value in reference.items() if counted.get(name) != value]


def suite_drift(output: str) -> list[str]:
    """The assertions that passed per file (output of db/tests/run_tests.sh) against section 10.3."""
    passed: dict[str, int] = {}
    current = None
    for line in output.splitlines():
        if header := re.match(r"== (T\d+_\w+)\.sql", line):
            current = header.group(1)
            passed[current] = 0
        elif current and re.match(r"\s+PASS ", line):
            passed[current] += 1
        elif line.startswith("All tests passed"):
            break
    documented = suite_table(read(DESIGN))
    return [f"{name}: {passed.get(name, 0)} assertions passed, {DESIGN} section 10.3 says {documented.get(name, 'nothing')}"
            for name in sorted(passed.keys() | documented.keys()) if passed.get(name) != documented.get(name)]


def main() -> int:
    mode = sys.argv[1] if len(sys.argv) > 1 else ""
    if mode == "--sql":
        print(SQL)
        return 0
    if mode == "--print":
        for name, value in figures().items():
            print(f"{name}|{value}")
        return 0
    if mode == "--database":
        problems = database_drift(sys.stdin.read())
        hint = "regenerate the DDL with tools/export_ddl.sh, then correct the documents"
    elif mode == "--suite":
        problems = suite_drift(sys.stdin.read())
        hint = f"correct the table in {DESIGN} section 10.3"
    elif mode:
        print(__doc__)
        return 2
    else:
        problems = drift()
        hint = "python tools/database_statistics.py --print gives the present figures"
    for problem in problems:
        print("database figures: " + problem)
    if problems:
        print(hint)
        return 1
    print("The database figures agree.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
