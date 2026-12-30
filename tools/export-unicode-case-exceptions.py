"""Export case-unchanged predicates from pinned Unicode unconditional special casing."""
import json
import sys
from pathlib import Path

rows = {}
for line in (Path(sys.argv[1]) / "SpecialCasing.txt").read_text(encoding="utf-8").splitlines():
    content = line.split("#", 1)[0].strip()
    if not content:
        continue
    fields = [part.strip() for part in content.split(";")]
    if len(fields) < 5:
        raise ValueError("Malformed Unicode special-casing row")
    if fields[4]:
        continue
    code = int(fields[0], 16)
    if fields[0] in rows:
        raise ValueError("Duplicate unconditional casing entry")
    rows[fields[0]] = [[int(value, 16) for value in fields[index].split()] != [code] for index in (1, 3)]
if not rows:
    raise ValueError("No Unicode special-casing exceptions found")
result = dict(sorted(rows.items(), key=lambda item: int(item[0], 16)))
Path(sys.argv[2]).write_bytes((json.dumps(result, indent=4) + "\n").encode("utf-8"))
