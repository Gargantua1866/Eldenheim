"""Gale package: builds the plugin into a clean folder and zips that folder's
contents, so manifest.json (name, author, version, description), icon.png and
README.md sit at the zip's root, as Gale's "Import local mod" reads them.

No config is included: settings start at their defaults. The zip holds nothing of
Elden Ring's (the plugin makes its data from the player's own copy), so it is
also what Thunderstore and Hexium take.

    python tools/package.py [VALHEIM_DIR]

VALHEIM_DIR (default: the ValheimDir environment variable, else the build's
own default) is only where the build finds Valheim's and BepInEx's DLLs.
Writes build/package/Gargantua1866-Eldenheim-<version>.zip and never
overwrites an existing one.
"""
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

version = re.search(r'BepInPlugin\(Guid, "Eldenheim", "([\d.]+)"\)',
                    (ROOT / "src" / "Eldenheim" / "Plugin.cs").read_text(encoding="utf-8")).group(1)
out = ROOT / "build" / "package" / f"Gargantua1866-Eldenheim-{version}.zip"
if out.exists():
    sys.exit(f"{out} exists: bump the version in Plugin.cs first (old packages are kept)")

stage = ROOT / "build" / f"stage-{version}"
shutil.rmtree(stage, ignore_errors=True)
cmd = ["dotnet", "build", str(ROOT / "src" / "Eldenheim"), "-c", "Release", f"-p:PluginDir={stage}", "--no-incremental", "-p:DebugType=none"]  # (debug info names the build folder)
valheim = sys.argv[1] if len(sys.argv) > 1 else os.environ.get("ValheimDir")
if valheim:
    cmd.append(f"-p:ValheimDir={valheim}")
if subprocess.run(cmd).returncode != 0:
    sys.exit("build failed")

need = ["manifest.json", "icon.png", "README.md", "Eldenheim.dll", "Eldenheim.Sim.dll", "Eldenheim.Maker.dll", "Eldenheim.Fx.dll",
        "eldenheim_wheel.png", "LICENSE", "LICENSE-ww2ogg.txt"]
missing = [n for n in need if not (stage / n).exists()]
if missing:
    sys.exit(f"missing from the build: {missing} ")

out.parent.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for p in sorted(stage.rglob("*")):
        if p.is_file():
            z.write(p, p.relative_to(stage).as_posix())

# Lint: only our files, nothing of the games' or BepInEx's, no config, logs or test output.
with zipfile.ZipFile(out) as z:
    names = z.namelist()
    bad = sorted(set(names) - set(need))
    if bad or z.testzip() is not None:
        out.unlink()
        sys.exit(f"lint failed: {bad}")
    manifest = json.loads(z.read("manifest.json"))
print(f"{out} ({out.stat().st_size / 1e6:.1f} MB, {len(names)} files; "
      f"{manifest['author']}-{manifest['name']} {manifest['version_number']})")
