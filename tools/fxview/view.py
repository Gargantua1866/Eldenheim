"""Shows Elden Ring's effects as Eldenheim draws them, outside the game: a film and a sheet of pictures for each shot.

    python tools/fxview/view.py FX_DIR OUT_DIR [SHOTS]      SHOTS: a list as spells.txt (the default)
    python tools/fxview/view.py FX_DIR OUT_DIR ID [ID...]   each effect by itself, let go after a second
    python tools/fxview/view.py --sheets FX_DIR OUT_DIR ... many at once: no films, eight pictures a row for each shot
    python tools/fxview/view.py [--sheets] DATA_DIR OUT_DIR cast [ID...]   whole spells as the mod casts them (all without
                                                            an ID), from the data the maker made (its spells folder's parent)

    --fired: five pictures a row, from just after each spell goes off; --bloom: with Valheim's Bloom setting on
    --night: as at night in Valheim (else a clear day)
    python tools/fxview/view.py time DATA_DIR [ID...]       what whole spells cost a frame at 1920 x 1080, the dearest first
    python tools/fxview/view.py catalysts DATA_DIR OUT_DIR [ID...]  all the staffs and seals, in one picture, and the heads of these near by
    python tools/fxview/view.py bundle                      the effects' shader for the mod: build/eldenheimfx.bundle, which
                                                            its next build takes into Eldenheim.dll

FX_DIR is what tests/Eldenheim.Fx.Check copied out of the game for the effects wanted. Needs Unity (UNITY, by default
the version below) and ffmpeg. The Unity project is made anew in build/fxview from the files beside this one and the
mod's own FxDraw.cs, so what is seen here is what the mod draws.
"""
import os
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
PROJECT = REPO / "build" / "fxview"
UNITY = os.environ.get("UNITY", r"C:\Program Files\Unity\Hub\Editor\6000.0.75f1\Editor\Unity.exe")
MANIFEST = '{"dependencies": {%s}}' % ", ".join(f'"com.unity.modules.{m}": "1.0.0"' for m in ("assetbundle", "imageconversion", "physics"))


def unity(method, *args):
    log = PROJECT / f"{method}.log"
    code = subprocess.run([UNITY, "-batchmode", "-quit", "-releaseCodeOptimization", "-projectPath", str(PROJECT), "-executeMethod", f"FxView.{method}",
                           "-logFile", str(log), *map(str, args)]).returncode
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    told = [l for l in lines if l.startswith("FXVIEW") or "error" in l.lower() and ("Assets" in l or "Shader" in l) or "Exception" in l or l.startswith("Eldenheim:")]
    print("\n".join(l for l in dict.fromkeys(told) if "TIME" not in l))
    if code:
        sys.exit(f"Unity ended with {code}: see {log}")
    return told


def main():
    args = [a for a in sys.argv[1:] if a not in ("--sheets", "--night", "--fired", "--bloom")]
    fired = "--fired" in sys.argv
    sheets, night = fired or "--sheets" in sys.argv, sum(((f"-{o}", 1) for o in ("night", "fired", "bloom") if f"--{o}" in sys.argv), ())
    across, down, wide = (5, 6, 384) if fired else (8, 8, 240)
    timing, catalysts = args[0] == "time", args[0] == "catalysts"
    if timing:
        args = [args[1], PROJECT / "few", "cast", *args[2:]]
    elif catalysts:
        args = args[1:]
    if args != ["bundle"]:
        fx, out, rest = Path(args[0]).resolve(), Path(args[1]).resolve(), args[2:]
    subprocess.run(["dotnet", "build", str(REPO / "src/Eldenheim.Fx"), "-c", "Release", "-v", "q", "-nologo"], check=True, stdout=subprocess.DEVNULL)
    new = not (PROJECT / "ProjectSettings/ProjectSettings.asset").exists()
    for folder in ("Assets/Editor", "Assets/Plugins", "Packages"):
        (PROJECT / folder).mkdir(parents=True, exist_ok=True)
    (PROJECT / "Packages/manifest.json").write_text(MANIFEST)
    built = REPO / "src/Eldenheim.Fx/bin/Release/netstandard2.0"
    for source, to in ((HERE / "EldenheimFx.shader", "Assets"), (HERE / "EldenheimUnseen.shader", "Assets"), (HERE / "EldenheimSheen.shader", "Assets"), (HERE / "FxViewPost.shader", "Assets"), (HERE / "FxView.cs", "Assets/Editor"),
                       (REPO / "src/Eldenheim/FxDraw.cs", "Assets/Editor"), (REPO / "src/Eldenheim/Anim/Clips.cs", "Assets/Editor"), (built / "Eldenheim.Fx.dll", "Assets/Plugins"), (built / "Eldenheim.Sim.dll", "Assets/Plugins")):
        shutil.copy2(source, PROJECT / to)
    if new:
        unity("Setup")
    if args == ["bundle"]:
        unity("Bundle", "-out", PROJECT / "bundle")
        shutil.copy2(PROJECT / "bundle/eldenheimfx", REPO / "build/eldenheimfx.bundle")
        return
    if catalysts:
        out.mkdir(parents=True, exist_ok=True)
        unity("Run", "-fx", fx / "spells" / "effects", "-out", out, "-catalysts", 1, "-only", ",".join(rest) or "none", *night)
        return
    if rest and rest[0] == "cast":
        shots, fx = PROJECT / "casts.txt", fx / "spells" / "effects"
        unity("List", "-fx", fx, "-out", shots, "-only", ",".join(rest[1:]) or "all")
    elif rest and rest[0].isdigit():
        shots = PROJECT / "alone.txt"
        shots.write_text("".join(f"shot {i} 2 3.2 1.9 -3.2 0 1.1 1\n0 {i} 0 1.2 1 1\n" for i in rest))
    else:
        shots = Path(rest[0]).resolve() if rest else HERE / "spells.txt"
    if timing:
        times = [l for l in unity("Time", "-fx", fx, "-shots", shots, "-out", out, "-few", 0) if l.startswith("FXVIEW TIME")]
        print("\n".join(sorted(times, key=lambda l: -float(l.split("| all ")[1].split()[0]))))
        return
    names = [l.split()[1] for l in shots.read_text().splitlines() if l.startswith("shot ")]
    for name in names if not sheets else ():
        shutil.rmtree(out / name, ignore_errors=True)
    if sheets:
        shutil.rmtree(PROJECT / "few", ignore_errors=True)
        unity("Run", "-fx", fx, "-shots", shots, "-out", PROJECT / "few", "-few", 8, *night)
        out.mkdir(parents=True, exist_ok=True)
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", str(PROJECT / "few" / "%05d.png"), "-vf", f"scale={wide}:-1,tile={across}x{down}", str(out / "sheet%02d.png")], check=True)
        for i in range(0, len(names), down):
            print(f"sheet{i // down + 1:02d}:", *names[i:i + down])
        return
    unity("Run", "-fx", fx, "-shots", shots, "-out", out, "-few", 0, *night)
    films = []
    for name in names:
        every = max(1, len(list((out / name).iterdir())) // 16)
        films.append(subprocess.Popen([
            "ffmpeg", "-y", "-v", "error", "-framerate", "30", "-i", str(out / name / "%04d.png"),
            "-pix_fmt", "yuv420p", "-crf", "16", str(out / f"{name}.mp4"),
            "-vf", f"select='not(mod(n,{every}))',scale=480:-1,tile=4x4", "-frames:v", "1", "-update", "1", "-fps_mode", "vfr", str(out / f"{name}.png")]))
    if any([f.wait() for f in films]):
        sys.exit("a film could not be made")
    print(f"{len(names)} films and sheets in {out}")


if __name__ == "__main__":
    main()
