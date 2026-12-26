"""Bakes the player's sounds into assets/player_sounds.bin and assets/sounds/.

Every clip the sandbox plays has sound events in its TAE: on a given frame,
play sound type T, id N. The game turns that into a Wwise event named
Play_<letter><N, 9 digits> and Wwise picks what to play: one of several
recordings, all layers of a sound, the variant for the floor material. This
resolves each event in the game's own sound banks to that choice tree, and
converts every recording it can reach from Wwise Vorbis to Ogg Vorbis
(losslessly; see wem.py).

The game fills some ids in from what the character stands on and wears:
weapon swings move by 100 per step of the weapon's sound offset
(EquipParamWeapon), floor sounds take the floor's material as their last two
digits, and armour sounds add the armour's sound material. The sandbox has no
such surroundings, so it bakes one choice of each (FLOOR_MATERIAL,
ARMOUR_MATERIAL, SWITCHES below).

Reads the unpacked sd/ banks; writes only derived files, which are not part
of the repository. Usage: python tools/bake_sounds.py [--no-media]
(--no-media: the table only; every recording is still converted, to know
which ones can be, but none is written.)
"""
import struct
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import paths
import wem
import wwise
from bake_anims import clip_name, wanted_clips
from extract import WEAPONS, Source, gather

ROOT = Path(__file__).parent.parent
OUT = ROOT / "assets" / "player_sounds.bin"
MEDIA = ROOT / "assets" / "sounds"
BANKS = ("sd/enus/cs_main.bnk", "sd/cs_smain.bnk")

EVENT_SOUND = 129
# TAE sound type -> Wwise event letter. 1: character (swings, body), 5:
# effects, 8: floor-material sounds (footsteps, landings), 15: armour-material
# sounds (armour movement, the thud of a heavy landing).
LETTERS = {1: "c", 5: "s", 8: "c", 15: "c"}
SOUND_CHARACTER, SOUND_FLOOR, SOUND_ARMOUR = 1, 8, 15
# HitMtrlParam row of the ground: 1 is the game's generic "Stock", 2 Rock,
# 3 Sand, 4 Wood, 5 Dirt. The animations name 1; the game swaps in the floor's.
FLOOR_MATERIAL = 5
# Armour sound material (EquipParamProtector, byte 0xA9): 55 leather (Brave's,
# Beast Champion), 56 Raging Wolf, 57 robes, 58 chain, 59 knight plate.
ARMOUR_MATERIAL = 55
ARMOUR_MATERIALS = (55, 56, 57, 58, 59)
# EquipParamWeapon.wepSeIdOffset (Paramdex lists it one byte later, at 0x238,
# but its own neighbours sit one byte off there too).
WEAPON_SE_OFFSET = 0x237

# Wwise switches the game sets from the player's state: (group, option). The
# sandbox character is armoured, so its feet get the soft "Cloth" footsteps
# rather than the hard "Boots" the banks fall back on. The other option is
# "Barefoot".
SWITCHES = [("PlayerShoes", "Cloth")]

TREE_MEDIA, TREE_RANDOM, TREE_ALL = 0, 1, 2

# Clips the sandbox doesn't play whose sounds a port uses: being parried
# (a000_005800, its frame-0 event Play_c999999991 is the parry's ring).
EXTRA_CLIPS = [("a00", 5800)]

# Sounds the game plays from a skill's effects (its FFX and bullets, not its TAE), which a port plays
# by id: each is baked as a clip of its own, "s<id>", with the one event at frame 0. Found by reading
# the skills' FFX (sfx/sfxbnd_commoneffects) for the sound ids they hold: the Ashes of War's 44xxxx,
# Palm Blast's 4511xx, and the generic 4500/4512/4912 of Loretta's Slash and Royal Knight's Resolve.
EFFECT_SOUNDS = [
    440001, 440011, 440070, 440071, 440150, 440180, 440181, 440182, 440183, 440400, 440402, 440470,
    440560, 440561, 440562, 440563, 440630, 440631, 440632, 440633, 440634, 449990, 451100, 451101,
    451103, 4500, 4512, 4912, 440101, 440151,
    # The elemental skills', and the thrusts' flash.
    440670, 440671, 440672, 440690, 440693, 440695, 440696, 440661, 440662, 440663, 440651, 440652, 440653,
    440540, 440541, 6400,
    # Round 19's skills' (their TAE's and FFX's: Raptor of the Mists' wings, the throws', the Redmanes' flames, Black Flame
    # Tornado's, Ice Spear's, Hoarfrost Stomp's stomp, Thunderbolt's, Raging Beast's step, Flame Skewer's, Flame Spear's).
    440700, 440705, 451400, 451130, 451135, 440170, 440172, 440680, 440681, 440682, 440683, 440530, 440532, 440533,
    450040, 450041, 440310, 451040, 451041, 451042, 451043, 451044, 451045, 441144, 441149, 524030, 524035,
    # Round 20's: Blinkbolt's, its Twinaxe's and Long-hafted Axe's follow-ups.
    441050, 441051, 441052, 451060, 440060, 450584, 451140,
    # Round 33's skills'.
    303120, 440421, 440430, 440450, 440590, 440592, 440593, 440600, 440601, 440606, 440891, 441000, 441040, 441043, 441060, 441061, 441062, 441063, 441064, 441080, 441081, 441082, 441083, 441084, 441085, 441090, 441098, 450001, 450010, 450024, 450026, 450030, 450031, 450032, 450193, 450194, 450195, 450310, 450315, 450316, 450320, 450321, 450322, 450323, 450335, 450370, 450400, 450401, 450412, 450413, 450414, 450415, 450461, 450463, 450520, 450521, 450522, 450523, 450525, 450526, 450580, 450583, 450721, 450722, 450724, 450725, 450726, 450740, 450743, 450744, 450750, 450751, 450752, 450753, 450831, 450836, 450838, 450839, 450870, 450871, 450920, 450921, 450922, 450923, 450960, 450962, 451021, 451022, 451030, 451031, 451033, 451034, 451070, 451071, 451220, 451221, 451223, 451330, 451335, 451431, 451432, 451433, 451450, 523000, 523001, 523004, 523040, 523051, 523064, 523760, 523871, 524000, 524503, 526250, 526254, 526257,
    # Igon's Drake Hunt's arrow, flying and landing.
    5100001, 5100002,
    # Round 35: those their effects and bullets hold.
    450022, 450023, 450025, 450028, 450060, 450062, 450066, 450068, 450070, 450071, 450072, 450313, 450403, 450404, 450460, 450462, 450472, 450473, 450741, 450742, 450830, 450832, 450833, 450872, 450873, 450874, 450890, 450891, 450892, 450968, 451020, 451032, 451072, 451073, 451332, 451333, 451430, 451437, 451440, 451441, 451455, 451456, 523877, 526252, 526253,
]
# Likewise character sounds from a skill's TAE a port plays by id, baked as "c<id>": Loretta's Slash's
# own two (its clip's sound events, which a port doesn't play as a whole).
EFFECT_CHARACTER_SOUNDS = [103863100, 103861100,
                           # The thrusts' wind-ups, Flaming Strike's kindling, Lightning Slash's, the mists' and Bloody Slash's.
                           102763000, 102963100, 102962000, 102363100, 102760900, 103763100, 102960200, 102360100,
                           # Round 19's: wings, throws, the tornado's whirl, Thunderbolt's, the beast claws' swipes, the thrusts'.
                           102563100, 102061000, 102061100, 103760900, 103660101, 106261302, 106261102, 106260302, 106261100,
                           103962000, 102762000, 6800,
                           # Weed Cutter's swings, Dynastic Sickleplay's.
                           106160900, 106163100, 105060900, 105063100, 105061000,
                           # Round 33's skills'.
                           102060200, 102063100, 102360000, 102360200, 102360900, 102361000, 102361100, 102363300, 102363400, 102560000, 102560300, 102560900, 102563000, 102565000, 102660000, 102660100, 102660200, 102660900, 102665000, 102667100, 102763100, 102860900, 102861000, 102862000, 102863100, 102950000, 102950100, 102950200, 102960000, 102960900, 102963200, 102965000, 103060000, 103060900, 103061000, 103061100, 103061300, 103065000, 103160000, 103160900, 103165000, 103167100, 103260000, 103260900, 103263000, 103263100, 103265000, 103560000, 103560300, 103560900, 103560906, 103563000, 103563006, 103565000, 103763012, 103960100, 103960300, 103961100, 103965000, 104060300, 104062000, 104063200, 104063300, 104260000, 104260001, 104261500, 104265000, 106260100,
                           # The greatbow's string let go.
                           104560001, ]


def write_tree(f, tree):
    kind, value = tree[0], tree[1]
    if kind == "media":
        mix = tree[2]
        f.write(struct.pack("<BI", TREE_MEDIA, value))
        f.write(struct.pack("<6f", mix.volume, *mix.volume_range, mix.pitch, *mix.pitch_range))
    else:
        f.write(struct.pack("<BH", TREE_RANDOM if kind == "random" else TREE_ALL, len(value)))
        for child in value:
            write_tree(f, child)


def missing_banks():
    """The sound banks that have not been unpacked, if any."""
    return [name for name in BANKS if not (paths.er_files() / name).exists()]


def load_banks():
    missing = missing_banks()
    if missing:
        sys.exit("Missing from %s: %s\nUnpack them from the sd archive too (see README)." % (paths.er_files(), ", ".join(missing)))
    return [wwise.Bank((paths.er_files() / name).read_bytes()) for name in BANKS]


def recording(banks, mid):
    """A recording as Ogg Vorbis, or the reason it can't be."""
    data = next((bank.media[mid] for bank in banks if mid in bank.media), None)
    if data is None:
        loose = paths.er_files() / "sd" / "wem" / str(mid)[:2] / f"{mid}.wem"
        data = loose.read_bytes() if loose.exists() else None
    if data is None:
        return None, "not found"
    try:
        return wem.to_ogg(data), None
    except ValueError as error:
        return None, str(error)


def main(write_media=True):
    banks = load_banks()

    src = Source()
    gathered = gather(src)
    weapons = gathered[0]
    se_offset = {}
    for weapon, (_name, row_id) in zip(weapons, WEAPONS):
        se_offset.setdefault(weapon["file"], struct.unpack_from("<b", src.weapons[row_id], WEAPON_SE_OFFSET)[0])

    switches = {wwise.fnv1(group): wwise.fnv1(option) for group, option in SWITCHES}
    trees = []  # unique choice trees
    tree_index = {}  # event name -> index into trees, or None if it plays nothing
    clips = []
    unresolved = set()

    def resolve(name):
        if name not in tree_index:
            tree = next((t for t in (bank.event_tree(name, switches) for bank in banks) if t), None)
            tree_index[name] = None
            if tree is not None:
                tree_index[name] = len(trees)
                trees.append(tree)
        return tree_index[name]

    for file, anim_id in wanted_clips(src, gathered) + EXTRA_CLIPS:
        anim = src.anim(file, anim_id)
        if anim is None:
            continue
        offset = se_offset.get(file, 0)
        events = []
        for e in anim.events:
            if e.type != EVENT_SOUND or len(e.params) < 8:
                continue
            kind, sound = e.s32(0), e.s32(1)
            letter = LETTERS.get(kind)
            if letter is None or sound < 0:
                continue
            if kind == SOUND_CHARACTER:
                # (The bows' own draws and shots exist by their surfaces only, from 1 on.)
                candidates = ([sound + offset * 100, sound] if offset else [sound]) + [sound + 1]
            elif kind == SOUND_FLOOR:
                base = sound - sound % 100
                candidates = [base + FLOOR_MATERIAL, sound]
            elif kind == SOUND_ARMOUR:
                candidates = [sound + m for m in (ARMOUR_MATERIAL, *ARMOUR_MATERIALS)] + [sound + FLOOR_MATERIAL, sound + 1]
            else:
                candidates = [sound]
            index = None
            for sid in candidates:
                index = resolve("Play_%s%09d" % (letter, sid))
                if index is not None:
                    break
            if index is None:
                unresolved.add((kind, sound))
                continue
            events.append((e.start * 30.0, index))
        if events:
            clips.append((clip_name(file, anim_id), sorted(events)))
    for sid in EFFECT_SOUNDS:
        index = resolve("Play_s%09d" % sid)
        if index is None:
            unresolved.add((5, sid))
        else:
            clips.append(("s%d" % sid, [(0.0, index)]))
    for sid in EFFECT_CHARACTER_SOUNDS:
        index = resolve("Play_c%09d" % sid)
        if index is None:
            unresolved.add((1, sid))
        else:
            clips.append(("c%d" % sid, [(0.0, index)]))

    # The recordings, as Ogg Vorbis.
    media = sorted({m for t in trees for m in wwise.media_ids(t)})
    if write_media:
        MEDIA.mkdir(parents=True, exist_ok=True)
    have, failed = set(), []
    for mid in media:
        ogg, why = recording(banks, mid)
        if ogg is None:
            failed.append((mid, why))
            continue
        if write_media:
            (MEDIA / f"{mid}.ogg").write_bytes(ogg)
        have.add(mid)
    converted = len(have)
    # Drop trees whose recordings couldn't all be converted.

    def prune(tree):
        if tree[0] == "media":
            return tree if tree[1] in have else None
        kept = [t for t in (prune(c) for c in tree[1]) if t]
        if not kept:
            return None
        return kept[0] if len(kept) == 1 else (tree[0], kept)

    trees = [prune(t) for t in trees]

    OUT.parent.mkdir(exist_ok=True)
    with open(OUT, "wb") as f:
        f.write(b"ERSD")
        f.write(struct.pack("<II", 2, len(trees)))
        for tree in trees:
            write_tree(f, tree or ("all", []))
        f.write(struct.pack("<I", len(clips)))
        for name, events in clips:
            raw = name.encode()
            f.write(struct.pack("<B", len(raw)) + raw)
            f.write(struct.pack("<H", len(events)))
            for frame, index in events:
                f.write(struct.pack("<fI", frame, index))
    print(f"wrote {OUT}: {len(clips)} clips with sound, {len(trees)} sounds, {converted} recordings")
    if unresolved:
        print(f"  {len(unresolved)} sound ids play nothing in these banks (left out)")
    for mid, why in failed[:10]:
        print(f"  recording {mid} skipped: {why}")


if __name__ == "__main__":
    main(write_media="--no-media" not in sys.argv[1:])
