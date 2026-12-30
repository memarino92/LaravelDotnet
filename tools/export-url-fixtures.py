"""Export literal Laravel URL providers and the Str protocol allowlist without a PHP runtime."""
import json
import re
import sys
from pathlib import Path

source = Path(sys.argv[1])
destination = Path(sys.argv[2])
if destination.stem == "url-protocols":
    text = (source / "Str.php").read_text(encoding="utf-8")
    method = text.split("public static function isUrl(", 1)[1]
    match = re.search(r"\? '([^']+)'", method)
    if match is None:
        raise ValueError("Laravel URL protocol list was not found")
    result = [re.sub(r"\\(.)", r"\1", value) for value in match[1].split("|")]
elif destination.stem == "url-validation":
    text = (source / "ValidationValidatorTest.php").read_text(encoding="utf-8")
    result = []
    for method, expected in [("validUrls", True), ("invalidUrls", False)]:
        match = re.search(r"public static function " + method + r"\(\)\s*\{\s*return \[(.*?)\];\s*\}", text, re.S)
        if match is None:
            raise ValueError(f"Laravel provider {method} was not found")
        rows = re.findall(r"\[\s*'((?:\\.|[^'\\])*)'\s*\]", match[1])
        if len(rows) != len(re.findall(r"^\s*\[", match[1], re.M)):
            raise ValueError(f"Provider {method} contains a non-literal row")
        result.extend([[re.sub(r"\\([\\'])", r"\1", value), expected] for value in rows])
else:
    raise ValueError(f"Unsupported URL suite: {destination.stem}")
if not result:
    raise ValueError("No URL reference data found")
destination.write_bytes((json.dumps(result, ensure_ascii=False, indent=4) + "\n").encode("utf-8"))
