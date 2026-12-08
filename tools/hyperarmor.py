"""Writes build/hyperarmor.txt: the frames each weapon skill's animation holds hyperarmor (a line each: ANIMATION FROM-TO...).

Elden Ring gives it two ways: TAE event 795 (a ToughnessParam row: extra poise, "hyper armor") and action flag 24
of event 0 ("super armor": never staggered). Eldenheim treats them alike. Reads the animations the skills (and the
roars' heavies) use, from the sandbox's extracted data, and the game's own event files (ER_FILES).

    python tools/hyperarmor.py
"""
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "sandbox" / "tools"))
sys.path.insert(0, str(ROOT / "tools"))
import export_data  # noqa: E402
import extract  # noqa: E402

TOUGHNESS, FLAGS, SUPER_ARMOR = 795, 0, 24
OUT = ROOT / "build" / "hyperarmor.txt"


def windows(anim, total):
    found = sorted((round(e.start * 30), round(min(e.end * 30, total))) for e in anim.events
                   if e.type == TOUGHNESS and e.params[1] or e.type == FLAGS and e.s32(0) == SUPER_ARMOR)
    merged = []
    for a, b in found:
        if merged and a <= merged[-1][1]:
            merged[-1] = (merged[-1][0], max(b, merged[-1][1]))
        else:
            merged.append((a, b))
    return merged


def main():
    text = export_data.SRC.read_text(encoding="utf-8")
    used = {d["source"]: d["total"] for d in export_data.func_body(text, "skill").values()}
    used.update({d["source"]: d["total"] for (_w, _two, k), d in export_data.func_body(text, "attack").items()
                 if export_data.KINDS[k].startswith(("RoarHeavy", "BarbHeavy"))})
    src = extract.Source()
    rows = []
    for source, total in sorted(used.items()):
        file, anim_id = source.split("_")
        anim = src.anim("a%02d" % int(file[1:]), int(anim_id))
        held = windows(anim, total) if anim is not None else []
        if held:
            rows.append(" ".join([source] + ["%d-%d" % w for w in held]))
    OUT.parent.mkdir(exist_ok=True)
    OUT.write_text("".join(r + "\n" for r in rows), encoding="utf-8")
    print("hyperarmor: %d of %d animations" % (len(rows), len(used)))


if __name__ == "__main__":
    main()
