"""The integration tests in three CI shards (STAGE_8_PLAN 15.43; 15.35 item 3).

    python tools/integration_shards.py <shard>      prints "<project or solution>" and "<test filter>" on two lines

Shards 1 and 2 run the host tests' collections 1-3 and 4-6 (each collection on its own copy of the template database, in
parallel on the shard's runner). Shard 3 runs every other integration test: the other projects, the demo collection and any
host class without one of those collections. It excludes exactly the classes of shards 1 and 2 by their namespace-qualified
names, so a new class is never left out: it runs in its collection's shard, or in shard 3.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
HOST = "tests/SmartSpare.Host.IntegrationTests"
SOLUTION = "SmartSpare.slnx"
SHARDS = {
    1: {"IdentityDatabaseGroup", "IdentityDatabaseGroup2", "IdentityDatabaseGroup3"},
    2: {"IdentityDatabaseGroup4", "IdentityDatabaseGroup5", "IdentityDatabaseGroup6"},
}
INTEGRATION = "Category=Integration"

CLASS = re.compile(
    r"\[Collection\((?P<collection>\w+)\.Name\)\](?:\s*\[[^\]\r\n]*\])*\s*public (?:sealed )?(?:partial )?class (?P<name>\w+)")
NAMESPACE = re.compile(r"^namespace ([\w.]+)\s*;", re.M)


def host_classes() -> dict[str, str]:
    """Namespace-qualified host test class -> its collection class (e.g. IdentityDatabaseGroup2)."""
    classes: dict[str, str] = {}
    for path in sorted((ROOT / HOST).rglob("*.cs")):
        if "/bin/" in path.as_posix() or "/obj/" in path.as_posix():
            continue
        text = path.read_text(encoding="utf-8")
        namespace = NAMESPACE.search(text)
        for match in CLASS.finditer(text):
            qualified = f"{namespace.group(1)}.{match['name']}" if namespace else match["name"]
            classes[qualified] = match["collection"]
    return classes


def shard(number: int) -> tuple[str, str]:
    classes = host_classes()
    if number in SHARDS:
        names = sorted(c for c, collection in classes.items() if collection in SHARDS[number])
        if not names:
            raise SystemExit(f"shard {number} has no test class: check SHARDS in tools/integration_shards.py")
        return HOST, f"{INTEGRATION}&(" + "|".join(f"FullyQualifiedName~{n}." for n in names) + ")"
    if number == 3:
        taken = sorted(c for c, collection in classes.items() if any(collection in s for s in SHARDS.values()))
        return SOLUTION, INTEGRATION + "".join(f"&FullyQualifiedName!~{n}." for n in taken)
    raise SystemExit("usage: integration_shards.py 1|2|3")


def main() -> int:
    if len(sys.argv) != 2 or not sys.argv[1].isdigit():
        raise SystemExit("usage: integration_shards.py 1|2|3")
    target, test_filter = shard(int(sys.argv[1]))
    print(target)
    print(test_filter)
    return 0


if __name__ == "__main__":
    sys.exit(main())
