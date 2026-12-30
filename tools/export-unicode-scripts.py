"""Export pinned Unicode script and Script_Extensions ranges for email spoof checks."""
import json
import sys
from pathlib import Path

source = Path(sys.argv[1])
aliases = {}
for line in (source / "PropertyValueAliases.txt").read_text(encoding="utf-8").splitlines():
    fields = [field.strip() for field in line.split("#", 1)[0].split(";")]
    if fields[0] == "sc":
        for alias in fields[1:]:
            aliases[alias] = fields[1]

def ranges(filename, extensions):
    rows = []
    for line in (source / filename).read_text(encoding="utf-8").splitlines():
        content = line.split("#", 1)[0].strip()
        if not content:
            continue
        code, scripts = [field.strip() for field in content.split(";")]
        bounds = code.split("..")
        start, end = int(bounds[0], 16), int(bounds[-1], 16)
        names = scripts.split() if extensions else [aliases[scripts]]
        if any(name not in aliases for name in names):
            raise ValueError("Unknown Unicode script")
        rows.append([start, end, " ".join(names)])
    rows.sort()
    result = []
    for row in rows:
        if result and row[0] <= result[-1][1]:
            raise ValueError("Overlapping Unicode script ranges")
        if result and row[0] == result[-1][1] + 1 and row[2] == result[-1][2]:
            result[-1][1] = row[1]
        else:
            result.append(row)
    if not result:
        raise ValueError("No Unicode script ranges")
    return result

result = {"version": "16.0.0", "scripts": ranges("Scripts.txt", False), "extensions": ranges("ScriptExtensions.txt", True)}
Path(sys.argv[2]).write_bytes((json.dumps(result, indent=4) + "\n").encode("utf-8"))
