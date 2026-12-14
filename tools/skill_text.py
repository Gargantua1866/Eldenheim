"""Writes build/skill_text.txt: each weapon skill's Elden Ring description, for the radial wheel's
Weapon Skill page (SkillWheel.cs).

Reads the game's English item texts (msg/engus/item_dlc02.msgbnd.dcx, the newest, which holds the base
game's and both DLCs' texts): ArtsCaption*.fmg, keyed by the SwordArtsParam row (the skill rows of
sandbox/tools/extract.py's SKILL_ROWS). Unpacks that one binder from the game's archives into ER_FILES/msg
if it isn't there. One line a skill: "name<TAB>description", newlines written as \\n.

    python tools/skill_text.py
"""
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "sandbox" / "tools"))
import erfmt  # noqa: E402
import param  # noqa: E402
import paths  # noqa: E402
import unpack_game_files as unpack  # noqa: E402
from extract import SKILL_ROWS  # noqa: E402

OUT = ROOT / "build" / "skill_text.txt"
BINDER = "msg/engus/item_dlc02.msgbnd.dcx"
# Where Eldenheim's skill does more than Elden Ring's text says (the Stamp plays both Stamps).
# The row whose Ash of War gives a skill its place (the War Sickle's Loretta's Slash is row 1165, its Ash of War's 118).
ORDER_ROW = {"Loretta's Slash": 118}
# Eldenheim's own notes, after the game's text.
NOTES = {"Raging Beast": "The step has 6 frames of invulnerability as it begins.",
         "Scattershot Throw": "Weapons other than knives deal 50% damage with this skill.",
         # (Combat.cs: BleedShare, BleedFor.)
         "Bloody Slash": "Enemies bleed 5% of their maximum health per second for 5 seconds. Bosses bleed less.",
         "Black Flame Tornado": "The tornadoes are as wide as the weapon is long, plus 1.5 m: a longer weapon makes a larger tornado."}
# Movesets with their weapon's own text on the wheel (WeaponCaption, by EquipParamWeapon row).
WEAPON_TEXT = {"Arbalest": 43080000, "Pulley Crossbow": 43050000, "Spread Crossbow": 43510000}
REWORD = {"Stamp": [("that prevents recoil from most enemy attacks.", "that briefly reduces damage taken by 40%."),
                    ("Follow up with a strong attack for a sweeping strike.",
                     "Follow up with a normal attack for a sweeping strike, or a strong attack for an upward cut.")]}


def fmg(data):
    """An FMG v2 text table: {id: text}."""
    (groups,) = struct.unpack_from("<i", data, 0x0C)
    (table,) = struct.unpack_from("<q", data, 0x18)
    out = {}
    for g in range(groups):
        index, first, last = struct.unpack_from("<iii", data, 0x28 + g * 16)
        for k in range(last - first + 1):
            (at,) = struct.unpack_from("<q", data, table + (index + k) * 8)
            if at <= 0:
                continue
            end = at
            while data[end:end + 2] != b"\0\0":
                end += 2
            out[first + k] = data[at:end].decode("utf-16le")
    return out


def binder():
    path = paths.er_files() / "msg" / Path(BINDER).name
    if not path.exists():
        game = paths.game_dir()
        for archive in ("Data0", "Data1", "Data2", "Data3"):
            bhd, bdt = game / f"{archive}.bhd", game / f"{archive}.bdt"
            if bhd.exists() and bdt.exists():
                unpack.extract({"/" + BINDER: "msg/" + path.name}, bhd, bdt, unpack.KEYS[archive], paths.er_files(), truncate=False)
            if path.exists():
                break
    if not path.exists():
        sys.exit(f"{BINDER} not found in the game's archives")
    return erfmt.dcx(path.read_bytes())


def main():
    captions, names, weapons = {}, {}, {}
    for _i, name, content in erfmt.bnd4(binder()):
        base = Path(name.replace("\\", "/")).name
        if base.startswith("ArtsCaption"):
            captions.update({k: v for k, v in fmg(content).items() if v and v.strip()})
        elif base.startswith("ArtsName"):
            names.update({v: k for k, v in fmg(content).items() if v})
        elif base.startswith("WeaponCaption"):
            weapons.update({k: v for k, v in fmg(content).items() if v and v.strip()})
    # In Elden Ring's own order: its Ashes of War's (EquipParamGem's sortId, the i32 at 40, beside the skill's row
    # at 24; the wheel lists them so). Loretta's Slash is its Ash of War's row 118; one without any goes last.
    gems = param.rows("EquipParamGem")
    sort = {}
    for gid, g in sorted(gems.items()):
        arts = struct.unpack_from("<i", g, 24)[0]
        if gid >= 10000 and arts not in sort:
            sort[arts] = struct.unpack_from("<i", g, 40)[0]
    ordered = sorted(SKILL_ROWS, key=lambda r: sort.get(ORDER_ROW.get(r[0], r[1]), 1 << 30))
    lines, missing = [], []
    for name, row, _layout in ordered:
        # A unique weapon's skill has its text under another id (Loretta's Slash: row 1165, text 118): by its name.
        text = captions.get(row) or captions.get(names.get(name, -1))
        if text is None:
            missing.append(name)
            continue
        # The caption opens with its own heading ("Skill: Lion's Claw"), which the wheel shows as the title.
        body = text.split("\n\n", 1)[1] if text.startswith("Skill:") and "\n\n" in text else text
        for old, new in REWORD.get(name, []):
            body = body.replace(old, new)
        if name in NOTES:
            body = body.rstrip() + "\n\n" + NOTES[name]
        lines.append(name + "\t" + body.strip().replace("\r", "").replace("\n", "\\n"))
    OUT.parent.mkdir(exist_ok=True)
    # The wheel's None: Elden Ring's "No Skill" (ArtsCaption 10 in the base game's table: the DLC's has a dummy there),
    # as Eldenheim plays it too: the other hand's skill, if it has one.
    for _i, name, content in erfmt.bnd4(binder()):
        if Path(name.replace("\\", "/")).name == "ArtsCaption.fmg" and fmg(content).get(10):
            body = fmg(content)[10].split("\n\n", 1)[-1]
            lines.append("No Skill\t" + body.strip().replace("\r", "").replace("\n", "\\n"))
    for name, row in WEAPON_TEXT.items():
        if row in weapons:
            lines.append("moveset " + name + "\t" + weapons[row].strip().replace("\r", "").replace("\n", "\\n"))
    OUT.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"wrote {OUT}: {len(lines)} skills" + (f", none for {missing}" if missing else ""))


if __name__ == "__main__":
    main()
