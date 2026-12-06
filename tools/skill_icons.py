"""Writes build/skill_icons/: each weapon skill's Elden Ring icon (its Ash of War's, or for a unique skill
its weapon's) as "<skill name>.png", and Elden Ring's Ash of War inventory tab symbol as "_ashofwar.png",
for the radial wheel's Weapon Skill page (SkillWheel.cs), and each moveset's weapon icon as "moveset <class>.png"
for the moveset page.

The icons are textures in the game's menu archives: an item's icon is MENU_Knowledge_<iconId> in
menu/hi/00_solo.tpfbhd/.tpfbdt (EquipParamGem's iconId, the u16 at 4, beside its swordArtsParamId, the i32
at 24), the tab symbol MENU_Tab_32_MagicStone in menu/hi/01_common.tpf.dcx's SB_Tab atlas. Those are
unpacked into ER_FILES/menu once; the 1.4 GB .tpfbdt is deleted again afterwards.

    python tools/skill_icons.py
"""
import io
import struct
import sys
from pathlib import Path

from PIL import Image, ImageEnhance

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "sandbox" / "tools"))
import erfmt  # noqa: E402
import param  # noqa: E402
import paths  # noqa: E402
import unpack_game_files as unpack  # noqa: E402
from extract import SKILL_ROWS, WEAPONS  # noqa: E402

OUT = ROOT / "build" / "skill_icons"
SIZE = 128
# MENU_Tab_32_MagicStone in SB_Tab (SB_Tab.layout in 01_common.sblytbnd): x, y, width, height.
TAB = (0, 0, 148, 150)
# A unique skill without an Ash of War of its own would take its weapon's icon (EquipParamWeapon row).
UNIQUE = {"Weed Cutter": 66520000, "Dynastic Sickleplay": 19500000, "Blinkbolt: Twinaxe": 14510000, "Blinkbolt: Long-hafted Axe": 15500000}
# The icon of another skill row: the Stamp plays both Stamps (the Upward Cut's, 106); Loretta's Slash is the
# War Sickle's row 1165, and its Ash of War's row 118.
ICON_ROW = {"Stamp": 106, "Loretta's Slash": 118}
WEAPON_ICON = 190  # EquipParamWeapon iconId (u16)
# A moveset shown under another weapon's name takes that weapon's icon (Settings.cs Shown).
MOVESET_ICON = {"Inseparable Sword": 3040000, "Curved Sword": 7140000, "Curved Greatsword": 8020000, "Great Hammer": 12060000,
                "Great Spear": 17060000, "Halberd": 18090000}


def menu(rel, truncate=False):
    path = paths.er_files() / rel
    if not path.exists():
        game = paths.game_dir()
        for archive in ("Data0", "Data1", "Data2", "Data3"):
            bhd, bdt = game / f"{archive}.bhd", game / f"{archive}.bdt"
            if bhd.exists() and bdt.exists():
                unpack.extract({"/" + rel: rel}, bhd, bdt, unpack.KEYS[archive], paths.er_files(), truncate=truncate)
            if path.exists():
                break
    if not path.exists():
        sys.exit(f"{rel} not found in the game's archives")
    return path


def bhf4(data):
    """A BHF4 header: [(name, offset, size)] into its .bdt."""
    assert data[:4] == b"BHF4", data[:4]
    count, = struct.unpack_from("<i", data, 0x0C)
    entry_size, = struct.unpack_from("<q", data, 0x20)
    unicode = data[0x30]
    fmt = int(f"{data[0x31]:08b}"[::-1], 2)
    out = []
    for i in range(count):
        p = 0x40 + i * entry_size + 8
        size, = struct.unpack_from("<q", data, p); p += 8
        if fmt & 0x20:
            p += 8
        if fmt & 0x10:
            off, = struct.unpack_from("<q", data, p); p += 8
        else:
            off, = struct.unpack_from("<I", data, p); p += 4
        if fmt & 0x02:
            p += 4
        name_off, = struct.unpack_from("<I", data, p)
        name = erfmt._wstr(data, name_off) if unicode else data[name_off:data.index(b"\0", name_off)].decode("shift-jis")
        out.append((name.replace("\\", "/").rsplit("/", 1)[-1], off, size))
    return out


def tpf(data):
    """A TPF texture pack: {name: DDS bytes}."""
    data = erfmt.dcx(data)
    assert data[:4] == b"TPF\0", data[:4]
    count, = struct.unpack_from("<i", data, 8)
    encoding = data[0xE]
    out = {}
    for i in range(count):
        off, size, _fmt, _type, _mips, flags, name_off, _f2 = struct.unpack_from("<iiBBBBIi", data, 0x10 + i * 0x14)
        name = erfmt._wstr(data, name_off) if encoding == 1 else data[name_off:data.index(b"\0", name_off)].decode("shift-jis")
        blob = data[off:off + size]
        out[name] = erfmt.dcx(blob) if flags in (2, 3) else blob
    return out


def save(image, path, bright=False):
    image = image.convert("RGBA")
    if bright:
        # Weapon icons are dark steel on the wheel's dark background: lift them.
        alpha = image.getchannel("A")
        image = ImageEnhance.Contrast(ImageEnhance.Brightness(image.convert("RGB")).enhance(1.6)).enhance(1.3).convert("RGBA")
        image.putalpha(alpha)
    image.thumbnail((SIZE, SIZE), Image.LANCZOS)
    image.save(path)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    gems = param.rows("EquipParamGem")
    weapons = param.rows("EquipParamWeapon")
    icons = {}
    # Elden Ring's "No Skill" (SwordArtsParam 10, Ash of War: No Skill) for the wheel's None.
    for name, row, _layout in SKILL_ROWS + [("No Skill", 10, None)]:
        if name in UNIQUE:
            icons[name] = struct.unpack_from("<H", weapons[UNIQUE[name]], WEAPON_ICON)[0]
            continue
        row = ICON_ROW.get(name, row)
        # (Gem rows under 10000 are unlisted copies.)
        found = [struct.unpack_from("<H", g, 4)[0] for gid, g in sorted(gems.items()) if gid >= 10000 and struct.unpack_from("<i", g, 24)[0] == row]
        if found:
            icons[name] = found[0]
        elif row >= 1000 or name != "No Skill":
            # A unique skill with no Ash of War of its own: the first weapon that has it (its swordArtsParamId, the i32 at 408).
            own = [wid for wid, w in sorted(weapons.items()) if wid % 10000 == 0 and struct.unpack_from("<i", w, 408)[0] == row]
            if own:
                icons[name] = struct.unpack_from("<H", weapons[own[0]], WEAPON_ICON)[0]
                UNIQUE[name] = own[0]
    missing = [n for n, _r, _l in SKILL_ROWS if n not in icons]
    bright = set(UNIQUE)
    for name, row in WEAPONS:
        icons["moveset " + name] = struct.unpack_from("<H", weapons[MOVESET_ICON.get(name, row)], WEAPON_ICON)[0]
        bright.add("moveset " + name)

    common = tpf(menu("menu/hi/01_common.tpf.dcx").read_bytes())
    x, y, w, h = TAB
    tab = Image.open(io.BytesIO(common["SB_Tab"])).convert("RGBA").crop((x, y, x + w, y + h))
    # Centred on what's drawn (the atlas cell has more room on one side), in a square.
    tab = tab.crop(tab.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox())
    side = max(tab.size) + 8
    square = Image.new("RGBA", (side, side))
    square.paste(tab, ((side - tab.width) // 2, (side - tab.height) // 2))
    save(square, OUT / "_ashofwar.png")

    bhd = menu("menu/hi/00_solo.tpfbhd")
    bdt = menu("menu/hi/00_solo.tpfbdt", truncate=True)
    wanted = {f"MENU_Knowledge_{icon:05d}.tpf.dcx": n for n, icon in icons.items()}
    done = 0
    with open(bdt, "rb") as f:
        for entry, off, size in bhf4(bhd.read_bytes()):
            names = [n for n, icon in icons.items() if f"MENU_Knowledge_{icon:05d}.tpf.dcx" == entry]
            if not names:
                continue
            f.seek(off)
            dds = next(iter(tpf(f.read(size)).values()))
            for n in names:
                # (No colon in a file name on Windows: "Blinkbolt: Twinaxe" went into an NTFS stream of a file "Blinkbolt".)
                save(Image.open(io.BytesIO(dds)), OUT / f"{n.replace(':', '')}.png", n in bright)
                done += 1
    bdt.unlink()  # 1.4 GB; the icons are all it was needed for
    print(f"wrote {OUT}: {done} skill icons and the tab symbol" + (f", none for {missing}" if missing else ""))
    if done < len(icons):
        print("  not in the archive:", sorted(set(wanted.values()) - {p.stem for p in OUT.glob('*.png')}))


if __name__ == "__main__":
    main()
