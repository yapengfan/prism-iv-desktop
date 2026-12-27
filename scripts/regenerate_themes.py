"""Rebuild Prism shell profiles from a pinned, local Windhawk mod checkout.

The default is a read-only comparison. No program or C++ source from the
checkout is executed. Only settings declarations are used for validation.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[1]
THEMES = ROOT / "src" / "shell-theme"
SOURCE = ROOT / "src" / "native" / "Art.cs"
DATA = THEMES / "profiles.json"
TEMPLATES = ("taskbar", "start", "explorer", "context", "settings")
MODULES = ("compile", "palettes", "notifications", "quick_rail", "quick_switch", "shell_details")
SETTINGS = re.compile(r"// ==WindhawkModSettings==\s*/\*(.*?)\*/\s*// ==/WindhawkModSettings==", re.S)


def verify(raw: bytes, expected: str, name: str) -> None:
    if hashlib.sha256(raw).hexdigest() != expected:
        raise ValueError(f"{name} does not match upstream.json. Check the exact pinned revision.")


def render(mods: Path) -> bytes:
    manifest = json.loads((THEMES / "upstream.json").read_text("utf-8"))
    if len({m["id"] for m in manifest}) != 6 or len(manifest) != 6:
        raise ValueError("Expected the six modules used by Prism.")
    with TemporaryDirectory(prefix="prism-profiles-") as stage:
        dst = Path(stage) / "shell-theme"
        dst.mkdir()
        (dst.parent / "native").mkdir()
        shutil.copyfile(SOURCE, dst.parent / "native" / "Art.cs")
        for names, ext in ((TEMPLATES, ".json"), (MODULES, ".py")):
            for name in names:
                shutil.copyfile(THEMES / (name + ext), dst / (name + ext))
        for item in manifest:
            name = item["id"]
            if not re.fullmatch("[a-z0-9-]+", name):
                raise ValueError("Invalid module identifier")
            raw = (mods / (name + ".wh.cpp")).read_bytes().replace(b"\r\n", b"\n")
            verify(raw, item["sha256_lf"], name)
            block = SETTINGS.search(raw.decode("utf-8-sig"))
            if not block:
                raise ValueError(f"No settings declaration in {name}")
            schema = block.group(1).strip().encode("utf-8")
            verify(schema, item["settings_sha256_lf"], name + " settings")
            (dst / (name + ".schema")).write_bytes(schema)
        subprocess.run([sys.executable, "-E", "-B", "palettes.py"], cwd=dst, check=True)
        return (dst / "profiles.json").read_bytes()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mods", required=True, type=Path, help="directory with the six original *.wh.cpp files")
    parser.add_argument("--write", action="store_true", help="replace profiles.json after validation")
    args = parser.parse_args()
    if not __debug__:
        parser.error("Validation requires Python assertions. Do not use -O.")
    generated = render(args.mods)
    if DATA.exists() and DATA.read_bytes() == generated:
        print("profiles.json matches byte for byte.")
    elif args.write:
        DATA.write_bytes(generated)
        print("Updated profiles.json. Review the changes before building.")
    else:
        raise SystemExit("profiles.json differs. Use --write only to regenerate intentional changes.")
    print("SHA-256", hashlib.sha256(generated).hexdigest())


if __name__ == "__main__":
    main()
