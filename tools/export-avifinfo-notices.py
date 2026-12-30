"""Reproduce the notices for the pinned libavifinfo metadata-parser adaptation."""
import json
import sys
from pathlib import Path

source, output = map(Path, sys.argv[1:3])
manifest = json.loads((Path(__file__).parent / "upstream.json").read_text(encoding="utf-8"))
pin = manifest["dependencies"]["avifinfo"]
notice = (
    "# AVIF metadata parser notices\n\n"
    "The managed AVIF metadata parser adapts libavifinfo bundled with PHP 8.4.29,\n"
    f"pinned at [{pin['commit']}](https://github.com/php/php-src/tree/{pin['commit']}/ext/standard/libavifinfo).\n"
    "It reads container metadata and does not decode AV1 pixels. The adaptation retains\n"
    "the following BSD copyright/license notice and Alliance for Open Media patent license.\n\n"
    "## BSD-2-Clause\n\n"
    + (source / "avifinfo-LICENSE").read_text(encoding="utf-8").rstrip()
    + "\n\n## Alliance for Open Media Patent License 1.0\n\n"
    + (source / "avifinfo-PATENTS").read_text(encoding="utf-8").rstrip()
    + "\n"
)
output.write_text(notice, encoding="utf-8")
