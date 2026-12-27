"""Deterministically package independently loadable theme dictionaries."""
import io
import json
from pathlib import Path
import sys
import zipfile

def bundle(src, dest):
    settings = json.loads(src.read_text(encoding="utf-8-sig"))
    expected = {f"{i}{mode}" for i in range(15) for mode in "DL"}
    if set(settings) != expected or any(len(v) != 6 for v in settings.values()):
        raise ValueError("Incomplete Prism profile set")
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w") as archive:
        for name, modules in sorted(settings.items()):
            info = zipfile.ZipInfo(name)
            raw = json.dumps(modules, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
            archive.writestr(info, raw, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)
    if not dest.exists() or dest.read_bytes() != data.getvalue():
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_bytes(data.getvalue())

if __name__ == "__main__":
    bundle(Path(sys.argv[1]), Path(sys.argv[2]))
