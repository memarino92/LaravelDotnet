#!/usr/bin/env python3
"""Extract timezone metadata or Laravel timezone validation cases from pinned sources."""
import json
import re
import sys
from pathlib import Path

source, destination = map(Path, sys.argv[1:])
database = source / "timezonedb.h"
if destination.stem == "timezone-identifiers":
    text = database.read_text(encoding="utf-8")
    index = re.search(r"timezonedb_idx_builtin\[(\d+)\] = \{(.*?)\};", text, re.S)
    data = re.search(r"timelib_timezone_db_data_builtin\[(\d+)\] = \{(.*?)\};", text, re.S)
    if not index or not data:
        raise ValueError("Timezone index/data declarations not found")
    raw = bytes(int(value, 16) for value in re.findall(r"0x([0-9A-Fa-f]{2})\b", re.sub(r"/\*.*?\*/", "", data[2], flags=re.S)))
    entries = re.findall(r'\{\s*\(char\*\)\s*"([^"]+)"\s*,\s*0x([0-9A-Fa-f]+)\s*\}', index[2])
    if len(raw) != int(data[1]) or len(entries) != int(index[1]):
        raise ValueError("Timezone counts do not match their declarations")
    zones = []
    for name, position in entries:
        offset = int(position, 16)
        if raw[offset:offset + 3] != b"PHP" or raw[offset + 4] not in (0, 1):
            raise ValueError(f"Unsupported timezone preamble for {name}")
        zones.append({"id": name, "current": bool(raw[offset + 4]), "country": raw[offset + 5:offset + 7].decode("ascii")})
    version = re.search(r'timezonedb_builtin = \{ "([^"]+)"', text)
    if not version or len(set(zone["id"] for zone in zones)) != len(zones):
        raise ValueError("Missing version or duplicate timezone identifiers")
    abbreviation_source = (source / "timezonemap.h").read_text(encoding="utf-8")
    abbreviations = sorted({name.upper() for name in re.findall(r'\{ "([^"]+)"\s*,', abbreviation_source)})
    if not abbreviations:
        raise ValueError("Timezone abbreviation metadata is missing")
    offsets = {}
    for name, offset in re.findall(r'\{ "([^"]+)"\s*,\s*[01],\s*(-?[0-9]+),', abbreviation_source):
        offsets.setdefault(name.upper(), int(offset))
    output = {"version": version[1], "zones": zones, "abbreviations": abbreviations, "abbreviationOffsets": offsets}
elif destination.stem == "timezone-validation":
    text = (source / "ValidationValidatorTest.php").read_text(encoding="utf-8")
    section = text[text.index("public function testValidateTimezone()"):text.index("public function testValidateRegex()")]
    pattern = r"new Validator\(\$trans,\s*\['foo' => ('[^']*'|\['[^']*'\])\],\s*\['foo' => '(Timezone[^']*)'\]\);\s*\$this->assert(True|False)\(\$v->passes\(\)\);"
    output = []
    for literal, rule, valid in re.findall(pattern, section):
        value = [literal[2:-2]] if literal.startswith("[") else literal[1:-1]
        output.append({"value": value, "rule": rule, "valid": valid == "True"})
    if len(output) != section.count("new Validator("):
        raise ValueError("Not all upstream timezone cases were extracted")
else:
    raise ValueError(f"Unknown fixture destination: {destination.name}")
destination.write_text(json.dumps(output, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
