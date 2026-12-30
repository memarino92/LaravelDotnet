"""Package hash-verified corresponding source with stable paths, modes and ZIP timestamps."""
import json
import pathlib
import sys
import zipfile

manifest = json.loads((pathlib.Path(__file__).parent / "upstream.json").read_text(encoding="utf-8"))
files = manifest["fixtures"]["libgnurx-source"]["files"]
with zipfile.ZipFile(sys.argv[2], "w", compression=zipfile.ZIP_STORED) as archive:
    for path in sorted(files):
        entry = zipfile.ZipInfo(path, (1980, 1, 1, 0, 0, 0))
        entry.create_system = 3
        executable = path.endswith(".sh") or path.endswith("/configure")
        entry.external_attr = (0o100755 if executable else 0o100644) << 16
        archive.writestr(entry, (pathlib.Path(sys.argv[1]) / pathlib.PurePosixPath(path).name).read_bytes())
