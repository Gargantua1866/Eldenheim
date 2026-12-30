// Casts every spell in the simulation, with each hand, tapped and held, from the made data.
//
//     dotnet run --project tests/Eldenheim.Spells.Check -c Release -- DATA_DIR [SPELL_ID...]
//     (with BODIES set: how low and high each cast has the body, and when)
//     (with DAMAGE set in the environment: what each does to one enemy at 2.5, 5, 8 and 12 m, held for five seconds)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Eldenheim.Fx;
using Eldenheim.Sim;

ErData.Load(Path.Combine(args[0], "eldenheim_data.bin"));
Spells.Load(File.ReadAllBytes(Path.Combine(args[0], "spells", "spells.bin")));
int[] shown = args.Skip(1).Select(int.Parse).ToArray();
int wrong = 0;
static string Here([CallerFilePath] string path = "") => path;
void Check(bool ok, string what)
{
    if (!ok)
    {
        wrong++;
        Console.WriteLine("WRONG " + what);
    }
}

// The button hints of every way to hold things: (light, heavy, guard), "-" for Valheim's own words.
{
    int sword = Array.FindIndex(ErData.Weapons, w => w.Name == "Longsword"), axe = Array.FindIndex(ErData.Weapons, w => w.Name == "Battle Axe");
    int bow = Array.FindIndex(ErData.Weapons, w => Player.IsBow(Array.IndexOf(ErData.Weapons, w))), crossbow = Array.FindIndex(ErData.Weapons, w => Player.IsCrossbow(Array.IndexOf(ErData.Weapons, w)));
    int none = ErData.FIST, shield = ErData.SHIELD, torch = ErData.TORCH;
    Check(sword >= 0 && axe >= 0 && bow >= 0 && crossbow >= 0, "hints: weapons not found");
    void Hint(string what, int right, int left, Grip grip, string expected, bool castsRight = false, bool castsLeft = false, bool blocks = false, bool guards = false, bool pair = false, int spell = 4000)
    {
        var p = new Player(new Vec3(0f, 0f, 0f)) { Weapon = right, Left = left, Grip = grip, CastsRight = castsRight, CastsLeft = castsLeft, RangedGuards = blocks, EmptyHandGuards = guards, PairedOnLight = pair };
        p.Spell = p.FirstSpell = castsRight || castsLeft ? spell : 0;
        var (light, heavy, guard) = p.Hints();
        string got = $"{light ?? "-"}, {heavy ?? "-"}, {guard ?? "-"}";
        Check(got == expected, $"hints, {what}: {got}, not {expected}");
    }
    const Grip one = Grip.OneHand, twoR = Grip.TwoHandRight, twoL = Grip.TwoHandLeft;
    Hint("bow", none, bow, twoL, "-, Second ammo, Aim");
    Hint("bow, BowBlock", none, bow, twoL, "-, Second ammo, -", blocks: true);
    Hint("crossbow two-handed", crossbow, none, twoR, "-, Second ammo, Aim");
    Hint("crossbow two-handed, BowBlock", crossbow, none, twoR, "-, Second ammo, -", blocks: true);
    Hint("crossbow alone in the right hand", crossbow, none, one, "-, Second ammo, Aim");
    Hint("crossbow alone in the right hand, BowBlock", crossbow, none, one, "-, Second ammo, -", blocks: true);
    Hint("crossbow and shield", crossbow, shield, one, "-, Second ammo, -");
    Hint("crossbow and sword", crossbow, sword, one, "-, Second ammo, Attack");
    Hint("crossbow and catalyst", crossbow, sword, one, "-, Second ammo, Cast", castsLeft: true);
    Hint("two crossbows", crossbow, crossbow, one, "-, Second ammo, Attack");
    Hint("two crossbows, BowBlock", crossbow, crossbow, one, "-, Second ammo, Attack", blocks: true);
    Hint("sword and crossbow", sword, crossbow, one, "-, -, Attack");
    Hint("left crossbow two-handed", sword, crossbow, twoL, "-, Second ammo, Aim");
    Hint("sword and catalyst", sword, axe, one, "-, -, Cast", castsLeft: true);
    Hint("left catalyst two-handed", sword, axe, twoL, "Cast, First spell, -", castsLeft: true);
    Hint("sword two-handed over a left catalyst", sword, axe, twoR, "-, -, -", castsLeft: true);
    Hint("catalyst and nothing", axe, none, one, "Cast, First spell, Attack", castsRight: true);
    Hint("catalyst and nothing, EmptyHandGuard", axe, none, one, "Cast, First spell, -", castsRight: true, guards: true);
    Hint("catalyst and shield", axe, shield, one, "Cast, First spell, -", castsRight: true);
    Hint("catalyst and sword", axe, sword, one, "Cast, First spell, Attack", castsRight: true);
    Hint("catalyst two-handed", axe, none, twoR, "Cast, First spell, -", castsRight: true);
    Hint("two catalysts", axe, axe, one, "Cast, First spell, Cast", castsRight: true, castsLeft: true);
    Hint("two catalysts, no spells", axe, axe, one, "-, -, Attack", castsRight: true, castsLeft: true, spell: 0);
    Hint("two swords", sword, sword, one, "-, -, Attack");
    Hint("a pair in one item", sword, sword, one, "-, -, -", pair: true);
    Hint("sword two-handed", sword, none, twoR, "-, -, -");
    Hint("sword and shield", sword, shield, one, "-, -, -");
    Hint("sword and torch", sword, torch, one, "-, -, Attack");
    Hint("sword and nothing", sword, none, one, "-, -, Attack");
    Hint("sword and nothing, EmptyHandGuard", sword, none, one, "-, -, -", guards: true);
    Hint("bare hands", none, none, one, "-, -, Attack");
}

// Plays the light button (the guard's for the left hand) held for so many ticks each time, and tells the parts and when they began.
List<(int Part, float At)> Cast(int id, int hand, int hold, int presses = 1, Func<int, bool, bool, bool> can = null)
{
    var level = BlockLevel.Arena();
    var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = id, FirstSpell = id, CastsRight = hand != 1, CastsLeft = hand == 1, Grip = hand == 2 ? Grip.TwoHandRight : Grip.OneHand, CanCast = can };
    var parts = new List<(int, float)>();
    ActionId last = default;
    float was = 0f;
    for (int t = 0; t < 60 * 40; t++)
    {
        int since = t % 40;
        bool pressed = t < presses * 40 && since == 0, held = t < hold || t < presses * 40 && since < 3, released = !held && (t == hold || t < presses * 40 && since == 3);
        var b = new Button { Pressed = pressed, Held = held, Released = released };
        p.Stamina = 100f;
        p.Step(hand == 1 ? new Input { Guard = b } : new Input { Light = b }, level, null, false);
        if (p.State == StateKind.Act && (p.Act.Id != last || p.Act.F < was))
        {
            parts.Add((p.Act.Id.A == Spells.CantCast ? -1 : p.Act.Id.C, t / 2f));
            last = p.Act.Id;
        }
        was = p.Act.F;
        if (t > presses * 40 && t > hold && p.State == StateKind.Ground)
        {
            return parts;
        }
    }
    Check(false, $"{Spells.Get(id).Name}: never ends (hand {hand}, held {hold}): {string.Join(" ", parts.Take(12))}");
    return parts;
}

foreach (Spell s in Spells.Ordered)
{
    // The weapon's enchantments are the left hand's only (they are for the right one's weapon), the shield's the right one's.
    bool enchants = ErData.Action(Spells.CastId(s.Motion, 0, Player.Launch)) == null, shields = ErData.Action(Spells.CastId(s.Motion, 1, Player.Launch)) == null;
    Check(!enchants || !shields, s.Name + ": no hand casts it");
    foreach (int hand in new[] { 0, 1, 2 })
    {
        foreach (int hold in new[] { 0, 60, 400 })
        {
            var parts = Cast(s.Id, hand, hold);
            Check(parts.Count > 0 && ((hand == 1 ? shields : enchants) ? parts[0].Part == -1 : parts.Any(p => p.Part == Player.Fire)), $"{s.Name}: hand {hand}, held {hold}: {string.Join(" ", parts)}");
        }
    }
    CastEvent[] fired = Enumerable.Range(0, 256).Select(part => Spells.Cast(Spells.CastId(s.Motion, enchants ? 1 : 0, part))).Where(c => c != null).SelectMany(c => c.Events).Where(e => e.Type == 64).ToArray();
    Check(fired.Length > 0, s.Name + ": casts nothing");
    foreach (CastEvent e in fired)
    {
        (int kind, int row, int _) = s.Part(e.Params[8]);
        // (The game's own table lacks these: Radagon's Rings of Light's and Burn, O Flame!'s second bullets.)
        Check(row <= 0 || row == 10671005 || row == 10671055 || row == 10612006 || row == 10612056 || (kind == Spell.Strike ? Spells.Attacks : kind == Spell.Shot ? Spells.Bullets : Spells.Lasting).ContainsKey(row), $"{s.Name}: no row {row} (kind {kind})");
    }
    if (shown.Contains(s.Id))
    {
        Console.WriteLine($"{s.Id} {s.Name} ({(s.Sorcery ? "sorcery" : "incantation")}, FP {s.Fp}/{s.FpMore}, stamina {s.Stamina}/{s.StaminaMore}): tapped {string.Join(" ", Cast(s.Id, enchants ? 1 : 0, 0))}; held {string.Join(" ", Cast(s.Id, enchants ? 1 : 0, 400).Take(8))}; pressed on {string.Join(" ", Cast(s.Id, enchants ? 1 : 0, 0, 5))}");
    }
}
Check(Spells.Ordered.Length == 205, $"{Spells.Ordered.Length} spells");
Check(Spells.Ordered.Select(s => s.Name).Distinct().Count() == 205 && !Spells.Ordered.Any(s => s.Name.Contains('|')), "each has a name of its own (the wheel's favourites are kept by name)");
// Inescapable Frenzy is gone: a character that carried it has the others, in their order, and its memory slot free.
Check(!Spells.Ordered.Any(s => s.Name == "Inescapable Frenzy") && Spells.Get(7300)?.Name == "Inescapable Frenzy", "Inescapable Frenzy is still there");
Check(Spells.Carried("4000,7300,6421", 2).Select(s => s.Id).SequenceEqual(new[] { 4000, 6421 }) && Spells.Carried("7300", 12).Length == 0, "a list with a spell that is gone");
Check(Cast(4080, 0, 0, 1, (_, _, _) => false)[0].Part == -1, "one that can't be cast is cast");
int[] Parts(int id, int hold, int presses) => Cast(id, 0, hold, presses).Select(p => p.Part).ToArray();
Check(Parts(4080, 0, 1).SequenceEqual(new[] { 0, 10, 11 }), "Cannon of Haima, tapped, isn't cut short");
Check(Parts(6421, 0, 1).SequenceEqual(new[] { 0, 10, 11 }), "Heal, tapped, isn't cast");
Check(Parts(4080, 400, 1).SequenceEqual(new[] { 0, 10 }), "Cannon of Haima, held, isn't charged");
Check(Parts(6810, 0, 5).Take(4).SequenceEqual(new[] { 0, 10, 20, 30 }), "Stone of Gurranq doesn't go on: " + string.Join(" ", Parts(6810, 0, 5)));
Check(Parts(4200, 400, 1).Take(3).SequenceEqual(new[] { 0, 10, 12 }), "Comet Azur isn't held on");
Check(Spells.Get(4080).Fp == 38 && Spells.Get(6001).Fp == 16 && Spells.Get(4460).Fp == 25 && Spells.Get(6810).Fp == 15, "the four spells' prices");
Check(Spells.Catalysts.Length == 27 && Spells.Catalysts[4].Name == "Astrologer's Staff" && Spells.Catalysts[16].Name == "Finger Seal" && Spells.Catalysts.Count(c => c.Staff) == 16, "the catalysts");
// The stones that name no picture of their staff's are three glass balls, and the clouds in them are there.
string held = Path.Combine(args[0], "spells", "catalysts");
string[] balls = Spells.Catalysts.Where(c => new Flver(File.ReadAllBytes(Path.Combine(held, c.Model + ".flver"))).Parts
    .Select(p => new Matbin(File.ReadAllBytes(Path.Combine(args[0], "spells", "effects", p.Material + ".matbin")))).Any(m => m.Crystal != null && !m.Colours.Contains(c.Model + "_a"))).Select(c => c.Name).ToArray();
Check(balls.SequenceEqual(new[] { "Astrologer's Staff", "Staff of the Great Beyond", "Maternal Staff" }) && new FileInfo(Path.Combine(held, "aat100_crystal_g.dds")) is { Exists: true, Length: > 128 }, "the glass balls: " + string.Join(", ", balls));
// Spells are cast that much quicker with Azur's staff, but for the turns of one held on.
foreach (int id in new[] { 4000, 6000 })
{
    var own = new Player(new Vec3(0f, 0f, 0f)) { Casting = id, CastPace = 1.2f };
    float Rate(byte part) => Player.RangedRate(own, new Act { Id = Spells.CastId(Spells.Get(id).Motion, 0, part) });
    Check(Rate(Player.Fire) == 1.2f && Rate(Player.Held) == 1f, $"{Spells.Get(id).Name}'s pace is {Rate(Player.Fire)}, held on {Rate(Player.Held)}");
    var other = new Player(new Vec3(0f, 0f, 0f));
    Check(PoseState.Read(PoseState.Write(own), other) && other.CastPace == 1.2f && other.Casting == id, "a pose doesn't tell the others how fast");
}
// Magic Glintblade's first bullets are only to be seen.
Check(Spells.Blow(Spells.Get(4390)).Attack?.U16(0x52) == 182, "Magic Glintblade has no blow");
// What strikes by itself has the game's own shot: Carian Retaliation's blades, Law of Causality's blast; Fire's Deadly Sin's, that ours doesn't go by; Electrocharge's.
foreach ((int judge, int shot, int at, int does, float reach) in new[] { (3010, 10464003, 0x52, 248, 0.1f), (3020, 10676001, 0x188, 487, 4f), (3000, 10790000, 0x54, 45, 2f), (3005, 10790050, 0x54, 59, 2f), (3100, 210692001, 0x56, 45, 2.5f), (3105, 210692051, 0x56, 59, 2.5f) })
{
    (Row Bullet, Row Attack)? own = Spells.Judged(judge);
    Check(own != null && own.Value.Bullet == Spells.Bullets[shot] && own.Value.Attack.U16(at) == does && own.Value.Bullet.F32(0x44) == reach, $"what strikes by itself as {judge} isn't the shot {shot}");
}
// Law of Causality's blast staggers though it is all holy: Valheim counts only physical damage and lightning, Magic.Staggers all of a spell's.
Check(Spells.Judged(3020) is var (_, causality) && causality.F32(0x84) == 7f && causality.U8(0x72) == 7, "Law of Causality's blast hasn't the game's poise damage");
string Plugin(string file) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here()), "..", "..", "src", "Eldenheim", file));
Check(Plugin("Magic.cs").Contains(@"After(typeof(Character), ""AddStaggerDamage"", null, nameof(Staggers));") && Plugin("MagicHits.cs").Contains("damage = hit.m_damage.GetTotalDamage() * hit.m_staggerMultiplier;"), "magic and holy damage don't stagger");
// What the coats add are whole numbers.
foreach ((int coat, int kind, float much) in new[] { (1446000, 1, 75f), (1626000, 2, 65f), (1632000, 2, 40f), (1696000, 3, 75f), (1677000, 4, 75f) })
{
    Check(Math.Abs(Spells.Adds(Spells.Lasting[coat])[kind] - much) < 0.01f, $"coat {coat} adds {string.Join(" ", Spells.Adds(Spells.Lasting[coat]))}");
}
// What a spell brings, and whom of (1 enemies, 2 allies, 4 the caster): on the caster alone, by shots, of a coat, and by one of no time (Darkness).
// Of two heals in one shot each is for its own (Heal from Afar), and a buff's shot doesn't bring it to enemies (Dragonbolt of Florissax).
foreach ((int id, int effect, int on) in new[] { (6421, 1642100, 4), (6421, 1642101, 2), (2006400, 21640000, 4), (2006400, 21640001, 2), (2006910, 21691000, 6), (6600, 1660000, 6), (4460, 1446000, 4), (6530, 1653001, 1) })
{
    Check(Spells.Brings(Spells.Get(id)).TryGetValue(effect, out int whom) && whom == on, $"{Spells.Get(id).Name} brings {string.Join(" ", Spells.Brings(Spells.Get(id)))}, not {effect} on {on}");
}
// What a sword's point leaves goes round with it: half of a quarter turn, seen from the hand, is as far out as its ends.
{
    Vec3 hand = new Vec3(3f, 1f, -2f), blade = new Vec3(0f, 0f, 1.4f);
    Quat turn = Quat.Axis(new Vec3(0f, 0.6f, 0.8f), 90f), before = Quat.Euler(20f, 30f, 40f);
    (Vec3 half, Quat turned) = EffectPlayer.Swung(hand + before * blade, before, hand + turn * before * blade, turn, 90f, 0.5f);
    Check((half - (hand + turned * blade)).Length() < 0.001f && (half - hand - before * blade).Length() > 0.3f, $"half a swing is at {half}");
}
// The Crucible's tail strikes along all of itself.
Check(Spells.Cast(Spells.CastId(Spells.Get(7500).Motion, 0, Player.Fire)).Bones.Count(b => b.StartsWith("Xtra_Multipurpose_Bone02_")) == 5, "the tail's bones aren't all there");

// Cast off a jump: the great dragons' breaths, and no others, hold their caster where they are until it is over.
var hang = new HashSet<string>();
foreach (Spell s in Spells.Ordered)
{
    foreach (int hand in new[] { 0, 1, 2 })
    {
        var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = s.Id, FirstSpell = s.Id, CastsRight = hand != 1, CastsLeft = hand == 1, Grip = hand == 2 ? Grip.TwoHandRight : Grip.OneHand, AttacksOffLedges = true };
        int still = 0, t = 0;
        for (; t < 60 * 20 && (t < 10 || p.State != StateKind.Ground); t++)
        {
            float y = p.Pos.Y;
            var b = new Button { Pressed = t == 24, Held = t >= 24 && t < 400 };
            p.Stamina = 100f;
            p.Step(hand == 1 ? new Input { Jump = new Button { Pressed = t == 0, Held = t < 5 }, Guard = b } : new Input { Jump = new Button { Pressed = t == 0, Held = t < 5 }, Light = b }, BlockLevel.Arena(), null, false);
            still += p.State == StateKind.Act && p.Pos.Y > 0.3f && p.Pos.Y == y ? 1 : 0;
        }
        Check(p.State == StateKind.Ground && p.Pos.Y == 0f, $"{s.Name}, cast in the air (hand {hand}): never lands");
        if (still > 60)
        {
            hang.Add($"{s.Name} {hand}");
        }
    }
}
Check(hang.SetEquals(new[] { "Agheel's Flame", "Smarag's Glintstone Breath", "Ekzykes's Decay", "Borealis's Mist", "Ghostflame Breath", "Placidusax's Ruin" }.SelectMany(n => new[] { n + " 0", n + " 1", n + " 2" })),
    "hang in the air: " + string.Join(", ", hang));
bool One(Vec3 v) => Math.Abs(v.Length() - 1f) < 0.01f;
foreach (FxPoint p in Spells.Body.Values.SelectMany(p => p).Concat(Spells.Catalysts.SelectMany(c => c.Points.Values)))
{
    Check(One(p.Forward) && One(p.Up), $"a point on {p.Bone} faces {p.Forward}, up {p.Up}");
}
Check(Spells.Ordered.SelectMany(s => Enumerable.Range(0, 256).Select(part => Spells.Cast(Spells.CastId(s.Motion, 0, part)))).Where(c => c != null)
    .All(c => c.Tracks.All(f => Enumerable.Range(0, c.Bones.Length).All(b => Math.Abs(f.Skip(7 * b + 3).Take(4).Sum(v => v * v) - 1f) < 0.02f))), "a bone's turn isn't one");

// Every whole cast, on a bare field at someone this far ahead: what flies ends, few at a time, and those that strike do.
Fxr Load(int id)
{
    string file = Path.Combine(args[0], "spells", "effects", $"f{id:D9}.fxr");
    return File.Exists(file) ? new Fxr(File.ReadAllBytes(file)) : null;
}
// The Starlight Shards: crushed on the walk, with their two lights, used up once, then the ground again; not begun in the middle of something. 2 Eitr a second for a minute.
{
    var p = new Player(new Vec3(0f, 0f, 0f)) { CastPace = 1.2f };
    var field = new Field { By = p, Target = new Vec3(0f, 1f, 8f) };
    var lights = new HashSet<int>();
    var caster = new Caster(field, id => { lights.Add(id); return Load(id); }, 1);
    Check(p.UseShards() && !p.UseShards(), "the Starlight Shards aren't used, or twice at once");
    float used = Array.Find(Spells.Cast(p.Act.Id).Events, e => e.Type == Spells.UsedUp).From;
    int ticks = 0;
    for (; ticks < 60 * 10 && p.State == StateKind.Act; ticks++)
    {
        p.Step(new Input { Mv = new Vec2(0f, 1f) }, BlockLevel.Arena(), null, false);
        Check(p.Regenerating, "stamina waits while the Starlight Shards are used");
        caster.Update(1f / 60f, p.State == StateKind.Act, p.Act.Id, p.Act.F, p.Casting);
    }
    Check(used == 70f && ticks > 2 * used && ticks < 60 * 5 && p.State == StateKind.Ground && p.Pos.Length() > 1f, $"the Starlight Shards: used at frame {used}, over after {ticks} ticks, {p.Pos.Length():0.0} m on");
    Check(lights.IsSupersetOf(new[] { 302220, 302221 }) && Load(302220) != null && Load(302221) != null && Load(302222) != null && field.Paid == 0 && field.Brought.Count == 0, $"the Starlight Shards' lights: {string.Join(" ", lights)}; paid {field.Paid}, brought {string.Join(" ", field.Brought)}");
    Row brings = Spells.Lasting[Spells.ShardsStatus];
    Check(brings.F32(8) == 60f && brings.F32(0xC) == 1f && brings.I32(0xA8) == -2 && Spells.Looks[brings.I32(0x170)].I32(0) == 302222, "what the Starlight Shards bring");
    Check(!Spells.Ordered.Any(s => s.Id == Spells.Shards) && File.Exists(Path.Combine(args[0], "spells", "icons", Spells.Shards + ".png")), "the Starlight Shards are a spell, or have no picture");
    Check(Spells.Lasting.Where(e => e.Value.I32(0xA8) < 0).Select(e => e.Key).SequenceEqual(new[] { Spells.ShardsStatus }), "a spell gives Eitr back too");
    Check(string.Join(", ", Spells.OfClasses.Select(id => Spells.Get(id).Name)) == "Glintstone Pebble, Glintstone Arc, Heal, Catch Flame, Urgent Heal, Assassin's Approach, Magic Glintblade", "the classes' spells");
}
// A coat comes over the weapon in the other hand, a shield's over the left one's.
foreach ((int id, int coat, bool shield) in new[] { (4460, 1446000, false), (4490, 1449000, false), (6770, 1677000, false), (4470, 1447000, true), (6740, 1674000, true) })
{
    var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = id, CastsRight = shield, CastsLeft = !shield };
    var field = new Field { By = p, Target = new Vec3(0f, 1f, 8f) };
    var caster = new Caster(field, _ => null, 1);
    for (int t = 0; t < 60 * 5; t++)
    {
        var b = new Button { Pressed = t == 0, Held = t < 10 };
        p.Stamina = 100f;
        p.Step(shield ? new Input { Light = b } : new Input { Guard = b }, BlockLevel.Arena(), null, false);
        caster.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
    }
    Check(field.Paid == 1 && field.Brought.Contains(coat), $"{Spells.Get(id).Name}: paid {field.Paid}, brought {string.Join(" ", field.Brought)}");
}
// Aspects of the Crucible: Thorns on someone as big as a troll: each volley strikes, its spikes once together.
foreach (int hold in new[] { 1, 300 })
{
    var dealt = new List<int>();
    foreach (float far in new[] { 2.5f, 4f, 5f, 6f })
    {
        var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = 2006650, CastsRight = true };
        var field = new Field { By = p, Target = new Vec3(0f, 1f, far), Wide = 1.5f, Tall = 3f };
        var caster = new Caster(field, _ => null, 1);
        for (int t = 0; t < 60 * 15; t++)
        {
            p.Stamina = 100f;
            p.Step(new Input { Light = new Button { Pressed = t == 0, Held = t < hold, Released = t == hold } }, BlockLevel.Arena(), null, false);
            caster.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
        }
        dealt.Add(field.Dealt);
        Check(field.Volleys.Count > 1 && field.Volleys.Values.All(n => n == 1), $"Thorns at {far} m, held {hold}: volleys struck {string.Join(" ", field.Volleys.Select(v => $"{v.Key}x{v.Value}"))}");
    }
    Console.WriteLine($"Thorns on a troll's size, {(hold == 1 ? "tapped" : "held")}: {string.Join(" ", dealt)}");
}
// Loretta's bows, tapped and held, follow the look (or whom they are locked on) once drawn, as far as Elden Ring's go: to either side of where the body stood, and up and down.
// (Greatbow's one arrow goes straight, Mastery's four spread round it.) Never further, no swinging across while the look goes on round behind, and a new middle with each cast.
foreach (int bow in new[] { 4380, 4381 })
{
    foreach (int hold in new[] { 3, 420 })
    {
        const float Degrees = 57.29578f;
        // look: the camera's yaw, or the target's bearing, at a tick (in degrees); the body's furthest to each side, its biggest step in a tick, and where it and the arrow went.
        (float Least, float Most, float Step, float Body, float Yaw, float Up) Shoots(Func<int, float> look, float pitch, bool locked, int casts = 1)
        {
            var archer = new Player(Vec3.Zero) { Spell = bow, CastsRight = true, AttacksFaceCamera = true };
            var range = new Field { By = archer, Sees = locked, Pitch = pitch };
            var draws = new Caster(range, _ => null, 1);
            float least = 0f, most = 0f, step = 0f, from = 0f, was = 0f;
            for (int t = 0, begun = 0; t < 2000; t++)
            {
                float to = look(t) / Degrees;
                var target = new Vec3((float)Math.Sin(to) * 20f, 0f, (float)Math.Cos(to) * 20f);
                range.Look = to;
                range.Target = new Vec3(-target.X, 1.3f + 20f * (float)Math.Tan(pitch / Degrees), target.Z);
                archer.Stamina = 100f;
                archer.Step(new Input { Light = new Button { Pressed = t == begun, Held = t - begun < hold, Released = t - begun == hold }, CamYaw = to }, BlockLevel.Arena(), locked ? target : (Vec3?)null, false);
                draws.Update(1f / 60f, archer.State == StateKind.Act && Player.IsCast(archer.Act.Id), archer.Act.Id, archer.Act.F, archer.Casting);
                bool free = archer.State != StateKind.Act || archer.Act.Id.C == Player.Launch && archer.Act.F < 50f;
                if (free)
                {
                    (from, least, most, step) = (archer.Yaw, 0f, 0f, 0f);
                }
                else
                {
                    float off = SimMath.AngleDiff(from, archer.Yaw) * Degrees;
                    (least, most, step) = (Math.Min(least, off), Math.Max(most, off), Math.Max(step, Math.Abs(off - was)));
                    was = off;
                }
                was = free ? 0f : was;
                if (draws.Shots.Find(s => s.Goes.Length() > 1f) is Flying arrow)
                {
                    Vec3 way = arrow.Goes.NormalizeOrZero();
                    if (--casts > 0)
                    {
                        draws.Shots.Clear();
                        for (; archer.State == StateKind.Act && t < 2000; t++)
                        {
                            archer.Step(new Input { CamYaw = to }, BlockLevel.Arena(), null, false);
                            draws.Update(1f / 60f, archer.State == StateKind.Act && Player.IsCast(archer.Act.Id), archer.Act.Id, archer.Act.F, archer.Casting);
                        }
                        draws.Shots.Clear();
                        begun = t + 1;
                        continue;
                    }
                    Check(!archer.DrawsSpellBow, $"{bow}: still aimed with its arrows off");
                    float body = SimMath.AngleDiff(from, archer.Yaw) * Degrees, goes = SimMath.AngleDiff(from, (float)Math.Atan2(-way.X, way.Z)) * Degrees;
                    return (least, most, step, body, goes, (float)Math.Asin(way.Y) * Degrees);
                }
            }
            return (float.NaN, float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);
        }
        bool Near(float x, float y, float by = 1f) => Math.Abs(x - y) < by;
        // (From tick 140, with the bow drawn; a tap's arrow is off before a slow turn is done.)
        int drawnAt = 0;
        {
            var archer = new Player(Vec3.Zero) { Spell = bow, CastsRight = true };
            for (; archer.Act.F < 50f || archer.State != StateKind.Act; drawnAt++)
            {
                archer.Stamina = 100f;
                archer.Step(new Input { Light = new Button { Pressed = drawnAt == 0, Held = drawnAt < hold } }, BlockLevel.Arena(), null, false);
            }
        }
        Func<int, float> Then(float to) => t => t > drawnAt ? to : 0f;
        var ahead = Shoots(_ => 0f, 0f, false);
        Check(Near(ahead.Body, 0f), $"{bow} held {hold}: ahead {ahead}");
        foreach (bool locked in new[] { false, true })
        {
            string how = $"{bow} held {hold}{(locked ? " locked on" : "")}";
            foreach (float to in new[] { 30f, -30f, 44f, 100f, -100f, 179f, -179f })
            {
                float limit = Math.Max(-Player.BowAside, Math.Min(Player.BowAside, to));
                var s = Shoots(Then(to), 0f, locked);
                Check(Near(s.Body, limit) && s.Least > -Player.BowAside - 0.1f && s.Most < Player.BowAside + 0.1f && s.Step < 130f / 60f + 0.1f, $"{how}, looking {to}: {s}");
                // (Locked on, Greatbow's arrow leaves for its target up to its table's 30 degrees off the bow, Mastery's up to 5.)
                float table = bow == 4380 ? 30f : 5f, extra = locked ? Math.Max(-table, Math.Min(table, to - limit)) : 0f;
                Check(Near(s.Yaw - ahead.Yaw, limit + extra, bow == 4381 ? 4f : 1.5f), $"{how}, looking {to}: the arrow {s.Yaw - ahead.Yaw:0.0}");
            }
            // Slowly on round behind, to 200: it stays at the side it went out on. Right round once: ahead again.
            if (hold > 100)
            {
                var past = Shoots(t => Math.Max(0, Math.Min(200, t - drawnAt)), 0f, locked);
                Check(Near(past.Body, Player.BowAside) && past.Least > -0.1f, $"{how}, looking on round to 200: {past}");
                var round = Shoots(t => Math.Max(0, Math.Min(360, (t - drawnAt) * 2)), 0f, locked);
                Check(Near(round.Body, 0f) && round.Step < 130f / 60f + 0.1f, $"{how}, right round: {round}");
            }
            foreach (float up in new[] { 20f, -20f, 50f })
            {
                Check(Near(Shoots(_ => 0f, up, locked).Up - ahead.Up, up, bow == 4381 ? 14f : 1.5f), $"{how}, {up} up: {Shoots(_ => 0f, up, locked).Up - ahead.Up:0.0}");
            }
            float steep = Shoots(_ => 0f, 85f, locked).Up;
            Check(bow == 4381 ? steep < 85f : Near(steep, locked ? 85f : Player.BowUp, 2f), $"{how}, 85 up: {steep:0.0}");
        }
        var second = Shoots(Then(100f), 0f, false, 2);
        Check(Near(second.Body, 0f) && Near(second.Yaw, ahead.Yaw, 4f), $"{bow} held {hold}, a second cast, already turned there: {second}");
    }
}
// Crystal Torrent, in one hand and in both, tapped and held on: its beam's caster turns 55 degrees to either side at most, from one middle however long it is held; a new cast has a new one.
foreach (Grip grip in new[] { Grip.OneHand, Grip.TwoHandRight })
{
    foreach (bool locked in new[] { false, true })
    {
        foreach (int hold in new[] { 3, 900 })
        {
            foreach (var (to, slow) in new[] { (30f, false), (-30f, false), (100f, false), (-100f, false), (179f, false), (200f, true), (-200f, true), (360f, true) })
            {
                var mage = new Player(Vec3.Zero) { Spell = 4520, CastsRight = true, AttacksFaceCamera = true, Grip = grip };
                float from = 0f, leftmost = 0f, rightmost = 0f, step = 0f, last = 0f, end = 0f, second = float.NaN;
                int since = -1, begun = 0, casts = 0;
                for (int t = 0; t < 2400; t++)
                {
                    float look = (since < 0 ? 0f : !slow ? to : Math.Sign(to) * Math.Min(Math.Abs(to), t - since)) / 57.29578f;
                    if (casts == 0 && mage.State == StateKind.Act && mage.Act.Id.C == Player.Launch && mage.Act.F >= 43f && since < 0)
                    {
                        (since, from, last) = (t, mage.Yaw, 0f);
                    }
                    mage.Stamina = 100f;
                    var way = new Vec3((float)Math.Sin(look) * 20f, 0f, (float)Math.Cos(look) * 20f);
                    mage.Step(new Input { Light = new Button { Pressed = t == begun, Held = t - begun < hold, Released = t - begun == hold }, CamYaw = look }, BlockLevel.Arena(), locked ? way : (Vec3?)null, false);
                    bool casting = mage.State == StateKind.Act && Player.IsCast(mage.Act.Id);
                    if (since >= 0 && casts == 0 && casting && (mage.Act.Id.C != Player.Tap || mage.Act.F < 26f))
                    {
                        float off = SimMath.AngleDiff(from, mage.Yaw) * 57.29578f;
                        (leftmost, rightmost, step, last, end) = (Math.Min(leftmost, off), Math.Max(rightmost, off), Math.Max(step, Math.Abs(off - last)), off, off);
                    }
                    if (since >= 0 && casts == 0 && !casting)
                    {
                        (casts, begun) = (1, t + 60);  // (turned there by now, or by the next one's wind-up)
                    }
                    if (casts == 1 && casting && mage.Act.Id.C == Player.Fire && float.IsNaN(second))
                    {
                        second = SimMath.AngleDiff(mage.Yaw, look) * 57.29578f;
                    }
                }
                float at = to == 360f && hold > 3 ? 0f : Math.Max(-Player.TorrentAside, Math.Min(Player.TorrentAside, to));
                Check(leftmost > -Player.TorrentAside - 0.1f && rightmost < Player.TorrentAside + 0.1f && step < 130f / 60f + 0.1f && Math.Abs(second) < 1f && (slow && hold == 3 || Math.Abs(end - at) < 1f),
                    $"Crystal Torrent {grip}{(locked ? " locked on" : "")}, held {hold}, looking {to}: {leftmost:0.0} to {rightmost:0.0}, a step {step:0.0}, at its end {end:0.0}, the next off by {second:0.0}");
            }
        }
    }
}
// A seal's light, cut short, is gone at once.
foreach (int light in Spells.Catalysts.Where(c => !c.Staff && c.Effect > 0).Select(c => c.Effect).Distinct())
{
    Fxr Read(int id) => File.Exists($"{args[0]}/spells/effects/f{id:D9}.fxr") ? new Fxr(File.ReadAllBytes($"{args[0]}/spells/effects/f{id:D9}.fxr")) : null;
    var seal = new EffectPlayer(Read(light), Read, 7);
    for (int i = 0; i < 120; i++)
    {
        seal.Update(1f / 60f);
    }
    bool shone = !seal.Over;
    seal.Cut();
    Check(shone && seal.Over, $"the seal's light {light}: shone {shone}, gone {seal.Over}");
}
// The wheel's list: carried c and f (a favorite too), favorites e, f and a; the carried first, then the favorites, then the rest, each in its order or by cost.
{
    var costs = new Dictionary<char, int> { ['a'] = 9, ['b'] = 5, ['c'] = 7, ['d'] = 5, ['e'] = 3, ['f'] = 9, ['g'] = 1 };
    string Listed(int way) => string.Concat(Wheel.Order("eafcbdg", s => s == 'c' ? 0 : s == 'f' ? 1 : int.MaxValue, "eaf".Contains, s => costs[s], way));
    Check(Listed(0) == "cfeabdg" && Listed(1) == "cfeagbd" && Listed(-1) == "fcaebdg", $"the wheel lists {Listed(0)}, by cost {Listed(1)} and {Listed(-1)}");
}
// Round and round a long page, a place at a time (the rounds counted as Valheim does): every entry in turn, the first after the last and the last before the first.
foreach (int per in new[] { 8, 12 })
{
    for (int count = per + 1; count <= 4 * per + 1; count++)
    {
        foreach (int way in new[] { 1, -1 })
        {
            int offset = 0, slot = 0, layer = 0, point = 0;
            for (int i = 1; i <= 3 * count; i++)
            {
                int was = point;
                slot = (slot + way + per) % per;
                point = ((slot - offset) % per + per) % per;
                if (Wheel.Round(way, per, count - 1, layer, was, point, ref offset, out int index))
                {
                    (layer, point) = (index / per, index % per);
                }
                else
                {
                    layer += way > 0 && point < was ? 1 : way < 0 && point > was ? -1 : 0;
                }
                int now = point + per * layer, due = ((i * way) % count + count) % count;
                Check(now == due && (now + offset) % per == slot, $"a page of {count}, {per} a round: entry {now} after {i} steps {way}, not {due}");
            }
        }
    }
}
// The Rune Arc of a boss beaten (Eldenheim.BossEitr), with its sounds.
var fxrs = new Dictionary<int, Fxr>();
string soundNames = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(args[0], "spells", "player_sounds.bin")));
Check(new[] { 304570, 304571, 304573 }.All(id => Load(id) != null) && new[] { "s304570", "s806975", "s806976" }.All(soundNames.Contains), "the Rune Arc's effects or sounds are missing");
// Carian Retaliation's blades' sounds: they come, they fly, they strike.
Check(new[] { "s523042", "s523043", "s522003" }.All(soundNames.Contains), "Carian Retaliation's blades' sounds are missing");

// One cast, tapped or held so many ticks, with someone there, locked on or not; each step, what flies.
(Field Field, float Seconds) Whole(int id, int hold, Vec3 target, bool locked, Action<Player, Caster> each = null, Func<int, Fxr> load = null, float pitch = 0f)
{
    bool left = ErData.Action(Spells.CastId(Spells.Get(id).Motion, 0, Player.Launch)) == null;
    var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = id, CastsRight = !left, CastsLeft = left };
    var field = new Field { By = p, Target = target, Sees = locked, Pitch = pitch };
    var caster = field.On = new Caster(field, load ?? (_ => null), 1);
    int busy = 0;
    for (int t = 0; t < 60 * 30 && (t < 10 || p.State == StateKind.Act || !caster.Idle); t++)
    {
        var b = new Button { Pressed = t == 0, Held = t < hold, Released = t == hold };
        p.Stamina = 100f;
        p.Step(left ? new Input { Guard = b } : new Input { Light = b }, BlockLevel.Arena(), null, false);
        busy += p.State == StateKind.Act ? 1 : 0;
        caster.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
        each?.Invoke(p, caster);
    }
    return (field, busy / 60f);
}

// The moons.
foreach (int id in new[] { 4360, 4361, 2004320 })
{
    CastInfo[] parts = Spells.CastsOf(Spells.Get(id).Motion).ToArray();
    Check(parts.Any(p => p.Seen(0f) == 1f && p.Seen(75f) == 0f) && parts.Any(p => p.Seen(0f) == 0f && p.Seen(76f) == 1f), $"{Spells.Get(id).Name}: its caster doesn't go into the moon and come out of it");
}

// What casts earn goes by the time they take and what they cost (at most 3.8 adrenaline a second, as Valheim's Staff of Embers).
var earned = new Dictionary<int, float>();
foreach (Spell s in Spells.Ordered)
{
    foreach (int hold in new[] { 3, 300 })
    {
        (Field f, float seconds) = Whole(s.Id, hold, new Vec3(0f, 1f, 8f), true);
        earned[hold == 3 ? s.Id : -s.Id] = f.Seconds;
        Check(f.Seconds > 0f && f.Seconds <= seconds * 1.15f, $"{s.Name}, held {hold}: {f.Seconds:0.00} s earned of {seconds:0.00}");
    }
}
foreach ((int id, float least, float greatest) in new[] { (4000, 1f, 1.15f), (6000, 0.7f, 0.85f), (4021, 1.3f, 1.5f), (-4021, 2.1f, 2.4f), (2007740, 0.4f, 0.8f), (7240, 7f, 8f) })
{
    Check(earned[id] >= least && earned[id] <= greatest, $"{Spells.Get(Math.Abs(id)).Name}{(id < 0 ? ", held," : "")} earns for {earned[id]:0.00} s");
}
Console.WriteLine("adrenaline, tapped: " + string.Join(", ", new[] { 2007740, 6000, 4000, 5000, 4021, 4220, 6100, 6421, 4360, 7240 }.Select(id => $"{Spells.Get(id).Name} {earned[id] * Caster.Earns(Spells.Get(id)) * 3f / 0.79f:0.0}")));
// Every spell at one enemy, near and far, tapped and held: what teaches by reaching them, as Magic.Land has it (what it paid for strikes, or only poisons or chills them).
string[] harmless = Spells.Ordered.Where(s => !new[] { 1.5f, 2.5f, 5f, 8f, 12f }.Any(far => new[] { 3, 300 }.Any(hold => Whole(s.Id, hold, new Vec3(0f, 1f, far), true).Field.Taught > 0))
                                              && !Spells.Brings(s).Any(b => (b.Value & 4) != 0 && (Spells.Lasting[b.Key].I32(0xA0) < 0 || Spells.Lasting[b.Key].F32(8) >= 5f))).Select(s => s.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
Check(harmless.SequenceEqual(new[] { "Carian Retaliation", "Cure Poison", "Darkness", "Eternal Darkness", "Flame, Cleanse Me", "Law of Regression", "Lord's Aid", "Miriam's Vanishing", "Shadow Bait", "Terra Magica", "Thops's Barrier" }),
      $"teach nothing: {string.Join(", ", harmless)}");
Check(Regex.IsMatch(Plugin("MagicHits.cs"), @"void Fill\([^{]*\{[^}]*if \(foe\)\s*\{\s*Earn\(by, cast\);"), "what only poisons doesn't teach");
// Skill: 1 a payment, 0.2 for the same part's again; Divine Bird Feathers alone half of both.
foreach (Spell s in Spells.Ordered)
{
    float share = s.Id == 2007740 ? 0.5f : 1f;
    Check(Caster.Teaches(s, false) == share && Caster.Teaches(s, true) == 0.2f * share, $"{s.Name} teaches {Caster.Teaches(s, false)}, then {Caster.Teaches(s, true)}");
}
Check(Plugin("ControllerMagic.cs").Contains("cast.Earns = Caster.Teaches(cast.Spell, Sim.Act.Id.C == SimPlayer.Held || _paidIn == (Sim.Act.Id, _castStart));"), "a cast doesn't teach by Caster.Teaches");
// Cast again and again, as fast as it goes: no spell faster than that staff.
foreach (Spell s in Spells.Ordered)
{
    bool left = ErData.Action(Spells.CastId(s.Motion, 0, Player.Launch)) == null;
    var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = s.Id, CastsRight = !left, CastsLeft = left };
    var f = new Field { By = p, Target = new Vec3(0f, 1f, 8f) };
    var c = new Caster(f, _ => null, 1);
    (float first, float last, float had, float got) = (-1f, 0f, 0f, 0f);
    for (int t = 0; t < 60 * 20; t++)
    {
        var b = new Button { Pressed = t % 6 == 0, Held = t % 6 < 3, Released = t % 6 == 3 };
        p.Stamina = 100f;
        p.Step(left ? new Input { Guard = b } : new Input { Light = b }, BlockLevel.Arena(), null, false);
        int paid = f.Paid;
        c.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
        if (f.Paid > paid)
        {
            (first, had) = first < 0f ? (t / 60f, f.Seconds) : (first, had);
            (last, got) = (t / 60f, f.Seconds);
        }
    }
    float rate = last > first ? (got - had) * Caster.Earns(s) / (last - first) : 0f;
    Check(rate <= 1.001f, $"{s.Name}, tapped on and on, earns {rate:0.00} times what the Staff of Embers does");
    Check(s.Id != 2007740 || rate > 0.2f, $"Divine Bird Feathers, tapped on and on, earns {rate:0.00} times what the Staff of Embers does");
    if (new[] { 4000, 5000, 4021, 4220, 4360, 7240, 2007740 }.Contains(s.Id))
    {
        Console.WriteLine($"adrenaline a second, {s.Name}: {rate * 3f / 0.79f:0.00}");
    }
}
// Eternal Darkness: a shot past it, or at its caster below, is drawn round it and into the black, and never as low as a head.
foreach ((Vec3 from, Vec3 flies) in new[] { (new Vec3(-4.5f, -1.7f, 1f), new Vec3(15f, 0f, 0f)), (new Vec3(0f, -1.5f, 4.5f), new Vec3(0f, -1f, -20f)), (new Vec3(3.5f, 0f, 3.5f), new Vec3(8f, 0f, -8f)), (new Vec3(4.8f, 1f, 0f), new Vec3(-10f, 0f, 0f)) })
{
    (Vec3 at, Vec3 way) = (from, flies);
    (float round, float under, int t) = (0f, 0f, 0);
    for (; t < 60 * 6 && at.Length() > Caster.Black; t++)
    {
        way = Caster.Orbit(at, way, 1f / 60f);
        Vec3 was = at;
        at += way * (1f / 60f);
        round += (float)Math.Abs(Math.IEEERemainder(Math.Atan2(at.Z, at.X) - Math.Atan2(was.Z, was.X), 2.0 * Math.PI));
        under = at.Length() < 3f ? Math.Min(under, at.Y) : under;
    }
    Console.WriteLine($"orbit from {from}: {round * 180f / Math.PI:0} degrees round in {t / 60f:0.0} s, {under:0.0} m under the middle at the lowest");
    Check(at.Length() <= Caster.Black && round > Math.PI * 0.75f && t < 60 * 4 && under > -1.2f, $"a shot from {from} isn't drawn round and in: {at}");
}
// ...but a fast one that passes at its edge flies off.
{
    (Vec3 at, Vec3 way) = (new Vec3(-3f, 0f, 4f), new Vec3(45f, 0f, 0f));
    for (int t = 0; t < 60 && at.Length() <= Caster.Pulls + 0.1f; t++)
    {
        way = Caster.Orbit(at, way, 1f / 60f);
        at += way * (1f / 60f);
    }
    Check(at.Length() > Caster.Pulls, $"a fast shot at the edge of Eternal Darkness doesn't get away: {at}");
}
// Meteorite of Astel's come from the air, those at the sides too; and Night Maiden's Mist is one cloud, 15 s long.
{
    var f = new Field { By = new Player(new Vec3(0f, 0f, 0f)) { Spell = 4701, CastsRight = true }, Target = new Vec3(0f, 1f, 8f) };
    var c = new Caster(f, _ => null, 1);
    var lowest = new Dictionary<int, float>();
    for (int t = 0; t < 60 * 6; t++)
    {
        f.By.Stamina = 100f;
        f.By.Step(new Input { Light = new Button { Pressed = t == 0, Held = t < 240, Released = t == 240 } }, BlockLevel.Arena(), null, false);
        c.Update(1f / 60f, f.By.State == StateKind.Act && Player.IsCast(f.By.Act.Id), f.By.Act.Id, f.By.Act.F, f.By.Casting);
        foreach (Flying s in c.Shots.Where(s => s.Age < 0.02f && new[] { 10470105, 10470115, 10470125 }.Contains(s.Id)))
        {
            lowest[s.Id] = Math.Min(lowest.TryGetValue(s.Id, out float y) ? y : 99f, s.At.Y);
        }
    }
    Check(lowest.Count == 3 && lowest.Values.Min() > 1f, "Meteorite of Astel's come from " + string.Join(" ", lowest));
    Check(Spells.Bullets[10650001].F32(0x10) + Spells.Bullets[10650002].F32(0x10) == 15f && Spells.Bullets[10650001].I32(0x68) == 10650002, "Night Maiden's Mist lasts another time");
}
// Stars of Ruin is twelve stars.
{
    (Field f, float _) = Whole(4220, 3, new Vec3(0f, 1f, 8f), true);
    Check(f.Struck.Values.Sum() == 12, $"Stars of Ruin strikes {f.Struck.Values.Sum()} times");
}

// Those that bring frostbite (Valheim's frost: MagicHits); Frozen Armament's comes of the weapon's blows.
Check(Spells.Ordered.Where(s => Spells.Brings(s).Any(b => (b.Value & 1) != 0 && (Spells.Lasting[b.Key].I32(0x1A8) > 0 || Spells.Lasting.TryGetValue(Spells.Lasting[b.Key].I32(0x128), out Row child) && child.I32(0x1A8) > 0))).Select(s => s.Id)
    .ToHashSet().SetEquals(new[] { 4361, 4431, 4400, 4410, 4420, 2005000, 5010, 2006210, 2006200, 6921, 7020, 7021, 2007020 }), "other spells bring frostbite");
// The dearer the longer: Icecrag, Rings, Zamor, Freezing Mist, Adula's, Explosive Ghostflame, Dragonice, Mass of Putrescence, Borealis's, Ranni's.
float[] frosts = new[] { 4400, 2005000, 4410, 4420, 4431, 5010, 7020, 2006210, 7021, 4361 }.Select(id => Spells.Get(id).Frost).ToArray();
Check(frosts.Zip(frosts.Skip(1)).All(f => f.First < f.Second) && frosts[0] >= 2f && frosts[^1] == 10f, "frost lasts " + string.Join(" ", frosts));

// Where blows find a caster (CastBody), by the body Valheim draws. A draugr's axe or sword is a line 1.2 m up, without a width (its prefabs').
const float Draugr = 1.2f, Stands = 1.85f, Crouched = 0.98f;
var bodies = new Bodies(Path.Combine(args[0], "spells", "anims.bin"), Spells.TwoHandLift);
bool Found(Player p, out float from, out float to)
{
    (from, to) = (0f, Stands);
    if (p.State != StateKind.Act || !Player.IsCast(p.Act.Id))
    {
        return false;
    }
    ActionDef def = p.Act.Id.Def();
    (float down, float up, _) = bodies.At(def.Source, p.Act.F);
    float lift = def.Lifted(p.Act.F);
    return CastBody.Fit(p, down + lift, up + lift, Stands, Crouched, out from, out to);
}
// How long (s) it is under the draugr's swing, and up in the air.
(float Under, float Up) Moves(int id, int hold)
{
    int under = 0, up = 0, last = 0, at = 0;
    float lowest = Stands, highest = 0f;
    var times = new List<string>();
    char was = ' ';
    Whole(id, hold, new Vec3(0f, 1f, 8f), true, (p, c) =>
    {
        bool fits = Found(p, out float from, out float to);
        Check(from >= 0f && to >= Crouched && to > from && (fits || from == 0f && to == Stands), $"{Spells.Get(id).Name}: blows find it from {from:0.00} to {to:0.00} m");
        under += from == 0f && to < Draugr ? 1 : 0;
        up += from > Consts.JUMP_CLEARANCE ? 1 : 0;
        char now = from > 0f ? 'u' : to < Draugr ? 'd' : ' ';
        if (now != was)
        {
            times.Add($"{(was != ' ' ? $"-{at / 60f:0.0}" : "")}{(now == ' ' ? "" : $" {(now == 'u' ? "up" : "low")} {at / 60f:0.0}")}");
            was = now;
        }
        at++;
        (lowest, highest) = (Math.Min(lowest, to), Math.Max(highest, from));
        last = p.State == StateKind.Act || !fits ? 0 : last + 1;
    });
    Check(last == 0, $"{Spells.Get(id).Name}: over, blows still find its pose");
    if (Environment.GetEnvironmentVariable("BODIES") != null && under + up > 0)
    {
        Console.WriteLine($"BODY {Spells.Get(id).Name}|{(hold == 3 ? "tapped" : "held")}|top {lowest:0.00}|feet {highest:0.00}|{string.Concat(times).Trim()}");
    }
    return (under / 60f, up / 60f);
}
foreach (Spell s in Spells.Ordered)
{
    foreach (int hold in new[] { 3, 300 })
    {
        Moves(s.Id, hold);
    }
}
foreach (int hold in new[] { 3, 300 })
{
    (float under, float up) = Moves(2006650, hold);
    Check(under > 0.8f && up == 0f, $"Thorns, held {hold}: {under:0.00} s under a draugr's swing, {up:0.00} s in the air");
    (under, up) = Moves(2007820, hold);
    Check(hold == 3 ? up > 0.9f && up < 1.3f : up > 2f && up < 2.5f, $"Messmer's Orb, held {hold}: {up:0.00} s in the air");
    Check(under > 1f, $"Messmer's Orb, held {hold}: {under:0.00} s low after it");
}
Check(Moves(4000, 3) == (0f, 0f), "Glintstone Pebble ducks or leaps");
// Cast as they are, Wrath of Gold, Wrath from Afar and Agheel's Flame lift no one over a blow; Bayle's Tyranny does (1.05 m up): over those of a greydwarf (1.8 m
// tall, its blow up to 1.4 m), a draugr and a skeleton, not over a greydwarf brute's, a troll's or an elite draugr's (their prefabs').
foreach ((int id, bool raised) in new[] { (6410, false), (2006690, false), (7001, false), (2007000, true) })
{
    bool any = false;
    Whole(id, 300, new Vec3(0f, 1f, 8f), true, (p, c) => any |= Found(p, out float from, out _) && CastBody.Raised(p, from));
    Check(any == raised, $"{Spells.Get(id).Name}: {(any ? "over blows" : "never over blows")}");
}
foreach ((string who, float tall, float top, bool under) in new[] { ("greydwarf", 1.8f, 1.4f, true), ("draugr", 1.9f, 1.2f, true), ("skeleton", 1.9f, 1.8f, true), ("boar", 1.4f, 1.15f, true), ("greydwarf brute", 2.6f, 1.9f, false), ("troll", 6.6f, 4.3f, false), ("draugr elite", 2.5f, 1.2f, false), ("fuling berserker", 3.5f, 2.3f, false) })
{
    Check(CastBody.Under(1.05f, top, tall) == under, $"a {who}'s blow {(under ? "reaches" : "goes under")} Bayle's Tyranny");
}
// A staff and a seal strike with no spell equipped (three light blows, the heavy button's too, the left hand's, a jump attack), and never with one.
foreach (string kind in new[] { "Staff", "Seal" })
{
    int weapon = Array.FindIndex(ErData.Weapons, w => w.Name == kind), sword = Array.FindIndex(ErData.Weapons, w => w.Name == "Longsword");
    HashSet<string> Struck(int spell, string button, bool jump, Grip grip, int skill = -1)
    {
        bool left = button == "left";
        var p = new Player(new Vec3(0f, 0f, 0f)) { Weapon = left ? sword : weapon, Left = left ? weapon : ErData.FIST, CastsRight = !left, CastsLeft = left, Grip = grip, Spell = spell, FirstSpell = spell, Skill = skill };
        var acts = new HashSet<string>();
        for (int t = 0; t < 60 * 5; t++)
        {
            bool now = t % 10 == 0 && (!jump || t == 20);
            var b = new Button { Pressed = now, Held = t % 10 < 3 && (!jump || t >= 20 && t < 23) };
            p.Stamina = 100f;
            p.Step(new Input { Jump = new Button { Pressed = jump && t == 0, Held = jump && t < 5 }, Light = button == "light" ? b : default, Heavy = button == "heavy" ? b : default, Guard = left ? b : default }, BlockLevel.Arena(), null, false);
            if (p.AirAttackState.HasValue)
            {
                acts.Add(p.AirAttackState.Value.Heavy ? "AirHeavy" : "AirLight");
            }
            else if (p.State == StateKind.Act && (p.Act.Id.IsAttack || Player.IsCast(p.Act.Id)))
            {
                acts.Add(Player.IsCast(p.Act.Id) ? "cast" : p.Act.Id.Kind.ToString());
            }
        }
        return acts;
    }
    foreach (Grip grip in new[] { Grip.OneHand, Grip.TwoHandRight })
    {
        foreach (string button in new[] { "light", "heavy" })
        {
            HashSet<string> blows = Struck(0, button, false, grip), air = Struck(0, button, true, grip), casts = Struck(kind == "Staff" ? 4000 : 6000, button, false, grip);
            Check(blows.SetEquals(new[] { "Light1", "Light2", "Light3" }), $"{kind}, {button} {grip}: {string.Join(" ", blows)}");
            Check(air.Contains("AirHeavy") && !air.Contains("AirLight"), $"{kind}, {button} {grip}, in the air: {string.Join(" ", air)}");
            Check(casts.SetEquals(new[] { "cast" }), $"{kind} with a spell, {button} {grip}: {string.Join(" ", casts)}");
        }
    }
    HashSet<string> off = Struck(0, "left", false, Grip.OneHand);
    Check(off.SetEquals(new[] { "LeftLight1", "LeftLight2", "LeftLight3" }), $"{kind} in the left hand: {string.Join(" ", off)}");
    // The staffs' skill is the one it was.
    int spin = ErData.SkillIndex("Carian Spinning Weapon");
    Check(kind == "Seal" || ErData.Action(ActionId.SkillAction(weapon, spin, AttackKind.Skill1))?.Hits.Length == ErData.Action(ActionId.SkillAction(sword, spin, AttackKind.Skill1)).Hits.Length, $"{kind} has no Carian Spinning Weapon");
    // Without its FP: 55% a blow (Elden Ring's a799_040005), no XP, no blue, and the sound of the spin without its magic's.
    Hit[] unpaid = ErData.Action(ActionId.SkillAction(weapon, spin, AttackKind.Skill1Weak)).Hits;
    Check(unpaid.Length == 4 && unpaid.All(h => Math.Abs(h.Mv - 0.55f) < 0.001f), $"{kind}: Carian Spinning Weapon without adrenaline strikes {string.Join(" ", unpaid.Select(h => h.Mv))}");
    Check(!Player.FullSkill(ActionId.SkillAction(weapon, spin, AttackKind.Skill1Weak)) && Regex.IsMatch(Plugin("Combat.cs"), @"if \(!struckWith && !\(SkillName\(p\) == Settings\.StaffSkill && !SimPlayer\.FullSkill\(p\.Act\.Id\)\)\)\s*\{\s*vp\.RaiseSkill\("), "Carian Spinning Weapon teaches without adrenaline");
    // With it, Elden Ring's magic on each blow (30, 30, 30, 35 against a pebble's 152): 24% more in all; where the staff is drawn is where it strikes.
    Hit[] paid = ErData.Action(ActionId.SkillAction(weapon, spin, AttackKind.Skill1)).Hits;
    float before = paid.Sum(h => h.Mv), magic = (3f * 30f + 35f) / 152f;
    Check(kind == "Seal" || paid.Length == 4 && Math.Abs(before - 3.45f) < 0.001f && Math.Abs((before + magic) / before - 1.238f) < 0.001f, $"{kind}: Carian Spinning Weapon strikes {before}, with its magic {before + magic}");
    Check(Plugin("Combat33.cs").Contains("SpinMagic = 30f / 152f, SpinMagicLast = 35f / 152f") && Regex.IsMatch(Plugin("Combat.cs"), @"SkillName\(p\) == Settings\.StaffSkill && SimPlayer\.FullSkill\(p\.Act\.Id\)\)\s*\{[^}]*_window == 3 \? SpinMagicLast : SpinMagic\) / motion")
          && Plugin("Combat.cs").Contains("SpinDisc(vp.transform, Item(vp, main), full,") && Plugin("SkillFx35.cs").Contains("SpinDisc(_body, item, SimPlayer.FullSkill(_sim.Act.Id),"), "Carian Spinning Weapon's magic or reach");
    Check(Plugin("SkillFx35.cs").Contains("skill == Settings.StaffSkill && SimPlayer.FullSkill(_sim.Act.Id)") && Plugin("SkillFx.cs").Contains("plain && s.Part == AttackKind.Skill1 && s.Id != 450412 && s.Id != 450415"), "Carian Spinning Weapon without adrenaline has its magic's look or sound");
}
// Whatever ends a cast stands the body up again.
foreach ((string how, Action<Player> ends) in new (string, Action<Player>)[] { ("knocked down", p => p.Knockdown(new Vec3(0f, 0f, 3f))), ("dead", p => p.State = StateKind.Dead), ("falling", p => p.State = StateKind.Air) })
{
    foreach (int id in new[] { 2006650, 2007820 })
    {
        bool shaped = false, done = false;
        Whole(id, 3, new Vec3(0f, 1f, 8f), true, (p, c) =>
        {
            if (!done && Found(p, out float from, out float to) && (id == 2006650 ? to < Draugr : from > 1f))
            {
                (shaped, done) = (true, true);
                ends(p);
                Check(!CastBody.Fit(p, 1f, 1.1f, Stands, Crouched, out from, out to) && from == 0f && to == Stands && !CastBody.Raised(p, 1f), $"{Spells.Get(id).Name}, {how}: the body stays from {from:0.00} to {to:0.00} m");
            }
        });
        Check(shaped, $"{Spells.Get(id).Name} never has its pose");
    }
}

// The rings turn ten metres out, Surge, O Flame! stays as high as the hand, and glintstone shards go for someone not locked on (Ambush Shard, whose row doesn't say so, doesn't).
foreach (int id in new[] { 6700, 6701 })
{
    float far = 0f;
    Whole(id, 3, new Vec3(0f, 1f, 60f), true, (p, c) => far = Math.Max(far, c.Shots.Select(b => b.At.Length()).DefaultIfEmpty(0f).Max()));
    Check(far > 9f && far < 12.5f, $"{Spells.Get(id).Name} goes {far:0.0} m out");
}
float low = 9f;
Whole(6220, 120, new Vec3(0f, 1f, 60f), true, (p, c) => low = Math.Min(low, c.Shots.Select(b => b.At.Y).DefaultIfEmpty(9f).Min()));
Check(low > 1.2f && low < 1.4f, $"Surge, O Flame! comes down to {low:0.00} m");
foreach (int id in new[] { 4000, 4001, 4020, 4021, 4030, 4600, 4610, 4620, 4010 })
{
    float aside = 0f;
    Whole(id, 3, new Vec3(3f, 1f, 9f), false, (p, c) => aside = Math.Max(aside, c.Shots.Select(b => Math.Abs(b.At.X)).DefaultIfEmpty(0f).Max()));
    Check(id == 4600 ? aside < 1f : aside > 1f, $"{Spells.Get(id).Name}, not locked on, goes {aside:0.0} m aside");
}
// So do these, by the game's rows (Watchful Spirit by its own words), and no other.
var goes = new List<int>();
foreach (Spell s in Spells.Ordered)
{
    double[] ways = new[] { -3f, 3f }.Select(x =>
    {
        double sum = 0.0;
        Whole(s.Id, 3, new Vec3(x, 8f, 20f), false, (p, c) => sum += c.Shots.Sum(b => b.At.X + 3.0 * b.At.Y + 7.0 * b.At.Z));
        return sum;
    }).ToArray();
    if (Math.Abs(ways[0] - ways[1]) > 0.5)
    {
        goes.Add(s.Id);
    }
}
Check(goes.ToHashSet().SetEquals(new[] { 4000, 4010, 4001, 4020, 4021, 4030, 4040, 4050, 4390, 2004310, 4370, 4610, 4620, 4830, 4400, 4720, 4721, 2004700, 4700, 2004500, 2004510, 2007410, 4910, 2004910,
    5000, 5001, 6530, 6720, 2006700, 2006900, 6930, 6110, 2007800, 7210, 7200, 2007210, 2007700, 2007720, 2007600 }), "not locked on, go for someone: " + string.Join(", ", goes.Select(id => $"{id} {Spells.Get(id).Name}")));
// Thrown at someone locked on, they come down on them, near or far, level with the caster or not.
foreach (int id in new[] { 4080, 2006210, 4800, 4820, 6010, 6100, 6210, 6810, 5110 })
{
    foreach (Vec3 at in new[] { new Vec3(0f, 1f, 2f), new Vec3(0f, 1f, 5f), new Vec3(0f, 1f, 11f), new Vec3(0f, 3f, 8f) })
    {
        Check(Whole(id, 3, at, true).Field.Dealt > 0, $"{Spells.Get(id).Name}, locked on, misses {at}");
    }
}
// ...in the arc they fly when aimed by hand: up some 20 to 40 degrees at someone far, and never quicker.
foreach (int id in new[] { 4080, 2006210 })
{
    foreach (bool locked in new[] { true, false })
    {
        (Vec3 from, float up, float top, float speed) = (Vec3.Zero, -99f, 0f, 0f);
        Whole(id, 3, locked ? new Vec3(0f, 1f, 20f) : new Vec3(0f, 1f, 300f), locked, (p, c) =>
        {
            if (c.Shots.FirstOrDefault(b => b.Of.F32(0x20) > 0f && b.Goes.Length() > 5f) is Flying shot)
            {
                (up, speed) = up == -99f ? ((float)(Math.Asin(shot.Goes.NormalizeOrZero().Y) * 180.0 / Math.PI), shot.Goes.Length()) : (up, speed);
                top = Math.Max(top, shot.At.Y);
            }
        });
        Console.WriteLine($"{Spells.Get(id).Name}, {(locked ? "locked on 20 m away" : "aimed level")}: let go {up:0} degrees up at {speed:0.0} m/s, {top:0.0} m up at its highest");
        Check(!locked || up > 15f && up < 45f && top > 2f, $"{Spells.Get(id).Name}, locked on: {up:0} degrees up, {top:0.0} m at its highest");
    }
}
// Every one of Pest Threads' thirty and both of Pest-Thread Spears strike whom they are cast at, once each, near and far.
foreach (float far in new[] { 1.4f, 2.4f, 4f, 8f, 12f, 15f })
{
    foreach ((int id, int hold, int all) in new[] { (7200, 3, 30), (2007210, 3, 2), (2007210, 120, 2) })
    {
        int struck = Whole(id, hold, new Vec3(0f, 0.6f, far), true).Field.Struck.Values.Sum();
        Check(struck == all, $"{Spells.Get(id).Name}, held {hold}, at {far} m: {struck} of {all} strike");
    }
}
// Starlight's light, as FxDraw.Lights makes it, is a third stronger than the table's 5.9 or so.
var star = new EffectPlayer(Kept(523502), Kept, 1);
for (int i = 0; i < 180; i++)
{
    star.Update(1f / 60f);
}
Drawn shines = Seen(star).First(d => d.Look.Kind == Kind.Light);
double Lit(double light) => 1.0 - Math.Exp(-0.06 * Math.Max(shines.Color.X, Math.Max(shines.Color.Y, shines.Color.Z)) * light);
Check(Lit(shines.Light) / Lit(5.94) is double more3 && more3 > 1.25 && more3 < 1.42, $"Starlight's light is {Lit(shines.Light) / Lit(5.94):0.00} of what it was");
// Rock Sling's rocks turn to whom they are for by and by, and keep the look they rose with.
{
    var last = new Dictionary<EffectPlayer, Quat>();
    float most180 = 0f;
    int looks = 0;
    Whole(4710, 3, new Vec3(4f, 1f, 12f), true, (p, c) =>
    {
        foreach (EffectPlayer b in c.Playing)
        {
            if (last.TryGetValue(b, out Quat was))
            {
                most180 = Math.Max(most180, (float)(Math.Acos(Math.Min(1f, (was * Vec3.UnitZ).Dot(b.Turn * Vec3.UnitZ))) * 180.0 / Math.PI));
            }
            looks += last.ContainsKey(b) ? 0 : 1;
            last[b] = b.Turn;
        }
    }, effect => effect == 530132 ? Kept(effect) : null);
    Check(looks == 3 && most180 < 3f, $"Rock Sling: {looks} rocks are drawn, one turns {most180:0} degrees at once");
}
// Shattering Crystal's crystals point the way they fly.
{
    var look = new EffectPlayer(Kept(523197), Kept, 1) { Turn = Quat.Euler(-20f, 50f, 0f) };
    for (int i = 0; i < 6; i++)
    {
        look.Update(1f / 60f);
    }
    List<Drawn> crystals = Seen(look).Where(d => d.Look.Model == 84016).ToList();
    Check(crystals.Count > 0 && crystals.All(d => d.Z.NormalizeOrZero().Dot(look.Turn * Vec3.UnitZ) > 0.99f), $"{crystals.Count} crystals point {string.Join(" ", crystals.Take(4).Select(d => d.Z.NormalizeOrZero()))}");
}
// Looking down, they burst at the caster's feet.
foreach (int id in new[] { 4080, 2006210, 5110 })
{
    float lands = 0f;
    Whole(id, 3, new Vec3(0f, 1f, 60f), false, (p, c) => lands = Math.Max(lands, c.Shots.Where(b => b.Id < 210621002 || b.Id > 210621010).Select(b => b.At.Z).DefaultIfEmpty(0f).Max()), pitch: -80f);
    Check(lands < 2f, $"{Spells.Get(id).Name}, aimed at the feet, goes {lands:0.0} m");
}
// What was let go at someone stays theirs, whoever else is locked on by then; all three of the Trio's strike.
foreach ((int id, int hits) in new[] { (4380, 1), (4390, 1), (2004310, 3), (4220, 12), (2004710, 1) })
{
    Field f = null;
    int dealt = Whole(id, 3, new Vec3(3f, 1f, 11f), true).Field.Struck.Values.Sum();
    var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = id, CastsRight = true };
    f = new Field { By = p, Target = new Vec3(3f, 1f, 11f) };
    var caster = new Caster(f, _ => null, 1);
    bool shot = false;
    for (int t = 0; t < 60 * 12; t++)
    {
        p.Stamina = 100f;
        p.Step(new Input { Light = new Button { Pressed = t == 0, Held = t < 3, Released = t == 3 } }, BlockLevel.Arena(), null, false);
        caster.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
        shot |= f.Paid > 0;
        f.Sees = !shot || id == 2004310 && caster.Shots.Count(b => b.Id == 210431003) + f.Struck.Count < 3 && t < 60 * 2;
    }
    Check(dealt >= hits && f.Struck.Values.Sum() >= hits, $"{Spells.Get(id).Name}: strikes {dealt} times, {f.Struck.Values.Sum()} with no one locked on any more");
}
// Founding Rain of Stars comes down round whom it is for.
var rain = new List<Vec3>();
Whole(4210, 3, new Vec3(4f, 1f, 14f), true, (p, c) => rain.AddRange(c.Shots.Where(b => b.Id == 10421006).Select(b => b.At)));
Check(rain.Count > 20 && rain.All(v => v.Distance(new Vec3(4f, 0f, 14f)) < 8f), $"Founding Rain of Stars: {rain.Count} stars, {rain.Select(v => v.Distance(new Vec3(4f, 0f, 14f))).DefaultIfEmpty(0f).Max():0.0} m off at most");
string repo = Path.Combine(Path.GetDirectoryName(Here()), "..", ".."), readme = File.ReadAllText(Path.Combine(repo, "README.md"));
// Twelve give Eitr for good, each once: a fight in parts by one of its names, a boss beaten again not again. All of them, with what one begins with: 88.
{
    string settings = System.IO.File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "Settings.cs"));
    float standard(string key) => float.Parse(Regex.Match(settings, $@"COMBAT, ""{key}"", (\d+)f").Groups[1].Value);
    var kills = new Dictionary<string, float> { ["$enemy_eikthyr"] = 3f, ["$enemy_frozenking"] = 2f, ["$enemy_goblinbrute_hildircombined"] = 1f, ["$enemy_goblin_hildir"] = 1f, ["$enemy_goblinbrute_hildir"] = 1f, ["$enemy_troll"] = 9f };
    Check(BossCredit.Beaten(n => kills.TryGetValue(n, out float k) ? k : 0f) == 2, "Eikthyr three times, and Zil and Thungr, aren't two bosses");
    Check(BossCredit.Names.Distinct().Count() == 12 && standard("StartingEitr") + standard("EitrPerBoss") * BossCredit.Beaten(_ => 1f) == 88f && BossCredit.Counts("$enemy_charred_melee_Dyrnwyn"), "the bosses that give Eitr");
    // The defaults of before, 20 and 10, then 15 and 5, go; a value that is someone's own stays, the old numbers too once they are chosen again.
    string[] File(string standard, string value) => new[] { "[6 - Combat (server)]", "", "## Eitr = all of it.", "# Setting type: Single", "# Default value: 7", "Other = 20", "", "# Setting type: Single", "# Default value: " + standard, "StartingEitr = " + value };
    Check(SettingsFile.AtOldDefault(File("20", "20"), "StartingEitr", 20f) && !SettingsFile.AtOldDefault(File("20", "35"), "StartingEitr", 20f)
        && !SettingsFile.AtOldDefault(File("15", "20"), "StartingEitr", 20f) && !SettingsFile.AtOldDefault(File("20", "20"), "Other", 20f) && !SettingsFile.AtOldDefault(new string[0], "StartingEitr", 20f), "a settings file's old defaults");
    Check(SettingsFile.AtOldDefault(File("15", "15"), "StartingEitr", 15f) && !SettingsFile.AtOldDefault(File("15", "150"), "StartingEitr", 15f) && !SettingsFile.AtOldDefault(File("16", "15"), "StartingEitr", 15f)
        && new[] { "(\"StartingEitr\", 20f)", "(\"EitrPerBoss\", 10f)", "(\"StartingEitr\", 15f)", "(\"EitrPerBoss\", 5f)" }.All(settings.Contains), "a settings file's defaults of 15 and 5");
    // A new character carries four, Urgent Heal among them: there is room, no school's lock holds them back, and the first seal casts it from full Eitr, at no other price than its own.
    string magic = System.IO.File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "ControllerMagic.cs")), kinds = System.IO.File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "Catalysts.cs"));
    int room = int.Parse(Regex.Match(settings, @"COMBAT, ""MemorySlots"", (\d+)").Groups[1].Value);
    Spell[] first = Spells.Carried(Regex.Match(magic, @"FirstSpells = ""([\d,]+)""").Groups[1].Value, room);
    Check(first.Select(s => s.Name).SequenceEqual(new[] { "Glintstone Pebble", "Glintstone Arc", "Catch Flame", "Urgent Heal" }) && first.All(s => Array.IndexOf(Spells.OfClasses, s.Id) >= 0), "the first spells: " + string.Join(", ", first.Select(s => s.Name)));
    Check(!first[3].Sorcery && first[3].Fp == 16 && first[3].Fp <= standard("StartingEitr") && magic.Contains("Held().Distinct().Where(k => s.Sorcery)") && magic.Contains("_vp.GetEitr() < Cost(s, more)")
        && Regex.IsMatch(kinds, @"New\(1, 34\d+, ""\w+"", ""Finger Seal"""), $"a new character can't cast Urgent Heal with the Finger Seal: {first[3].Fp} Eitr");
}
// What goes round is the stretch the recording says, and it meets its own beginning without a step (a click).
{
    float[] all = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(i * 0.013) * 0.5f).ToArray();
    float[] cut = Eldenheim.Fx.SoundLoop.Cut(all, 1, 5000, 40001, 48000);
    float jump = Enumerable.Range(0, cut.Length).Max(i => Math.Abs(cut[(i + 1) % cut.Length] - cut[i]));
    Check(cut.Length == 35001 && cut[0] == all[5000] && cut[20000] == all[25000] && jump < 0.02f, $"a sound's loop isn't cut where it says, or steps by {jump:0.000}");
    Check(Eldenheim.Fx.SoundLoop.Cut(all, 1, 0, 99999, 48000).Length == 48000, "a loop longer than its recording");
}
// A volley sounds once, and so does a star that only begins to seek.
foreach ((int id, int sound, int times) in new[] { (4090, 523937, 1), (4040, 523857, 3), (4500, 523197, 1) })
{
    int heard = Whole(id, 3, new Vec3(0f, 1f, 9f), true, null, Kept).Field.Heard.Count(h => h == sound);
    Check(heard >= 1 && heard <= times, $"{Spells.Get(id).Name}: sound {sound} is heard {heard} times");
}
// Where Valheim's explosion is shown: once a cast.
foreach ((int id, int hold, int blast) in new[] { (6100, 3, 10610001), (6100, 300, 10610051), (6110, 3, 10611005), (2007820, 3, 210782001), (2007820, 300, 210782051) })
{
    int born = Whole(id, hold, new Vec3(0f, 1f, 8f), true).Field.Births.Count(b => b == blast);
    Check(born == 1, $"{Spells.Get(id).Name}'s blast {blast} comes {born} times");
}
// An effect its event is too short to end ends by itself.
var lives = new Dictionary<int, bool>();
Fxr Kept(int id) => fxrs.TryGetValue(id, out Fxr f) ? f : fxrs[id] = Load(id);
bool Stays(int id)
{
    if (!lives.TryGetValue(id, out bool stays) && Kept(id) is Fxr f)
    {
        var look = new EffectPlayer(f, Kept, 1);
        for (int i = 0; i < 450 && !look.Over; i++)
        {
            look.Update(1f / 30f);
            look.Sounds.Clear();
        }
        lives[id] = stays = !look.Over;
    }
    return stays;
}
foreach (int id in Spells.Ordered.SelectMany(s => Enumerable.Range(0, 256).Select(part => Spells.Cast(Spells.CastId(s.Motion, 0, part)))).Where(c => c != null)
    .SelectMany(c => c.Events).Where(e => (e.Type == 96 || e.Type == 118 || e.Type == 119 || e.Type == 121) && e.To - e.From <= 3f).Select(e => e.I32(0)).Distinct())
{
    Check(!Stays(id) || Caster.Endless.Contains(id), $"effect {id} never ends");
}
List<Drawn> Seen(EffectPlayer look)
{
    var drawn = new List<Drawn>();
    look.Draw(new Camera { At = new Vec3(0f, 1f, -10f), Turn = Quat.Identity }, drawn);
    return drawn;
}
// A sound stops with its part of the effect, not when the last spark is out.
foreach (int id in new[] { 525000, 525030, 525560, 525661 })
{
    var look = new EffectPlayer(Kept(id), Kept, 1);
    for (int i = 0; i < 12; i++)
    {
        look.Update(1f / 60f);
    }
    int sound = look.Sounds.Select(s => s.Key).DefaultIfEmpty(-1).First();
    bool sang = look.Sings(sound) != null;
    look.Stop();
    look.Update(1f / 60f);
    look.Update(1f / 60f);
    Check(sang && look.Sings(sound) == null, $"effect {id}'s sound {sound}: {(sang ? "goes on after it" : "ends before it")}");
}
// Honed Bolt's bolt comes down on someone right before the caster too.
foreach (float far in new[] { 0.8f, 1.2f, 3f, 10f })
{
    float off = float.MaxValue;
    Whole(6930, 3, new Vec3(0f, 1f, far), true, (p, c) => off = Math.Min(off, c.Shots.Where(b => b.Id == 10693001).Select(b => Math.Abs(b.At.Z - far)).DefaultIfEmpty(off).Min()));
    Check(off < 0.3f, $"Honed Bolt comes down {off:0.0} m off one {far} m away");
}
// Knight's Lightning Spear: the one thrown and the four that follow it all strike.
foreach (float far in new[] { 2f, 3f, 8f, 15f })
{
    Field f = Whole(2006900, 3, new Vec3(0f, 1f, far), true).Field;
    Check(f.Struck.TryGetValue(210690006, out int first) && first == 1 && f.Struck.TryGetValue(210690005, out int more) && more == 4, $"Knight's Lightning Spear at {far} m: {string.Join(" ", f.Struck.Select(s => $"{s.Key}x{s.Value}"))}");
}
// Fire Serpent rises before it goes at them, and strikes.
float rose = 0f;
Field serpent = Whole(2007800, 3, new Vec3(0f, 1f, 9f), true, (p, c) => rose = Math.Max(rose, c.Shots.Select(b => b.At.Y).DefaultIfEmpty(0f).Max())).Field;
Check(rose > 3.5f && rose < 6f && serpent.Dealt > 0, $"Fire Serpent rises {rose:0.0} m, deals {serpent.Dealt}");
// Rain of Fire's flames fall with their drops, and lie along that. (Turned and drawn out but let go along the world's Z, they flew sideways.)
var drops = new EffectPlayer(Kept(542023), Kept, 1) { Turn = Quat.Look(new Vec3(0f, -1f, 0.001f), Vec3.UnitZ) };
for (int i = 0; i < 12; i++)
{
    drops.At += new Vec3(0f, -40f / 60f, 0f);
    drops.Update(1f / 60f);
}
List<Drawn> flames = Seen(drops).Where(d => d.Look.Kind == Kind.Layers).ToList();
float Long(Drawn d) => new[] { d.X, d.Y }.OrderBy(v => v.Length()).Select(v => Math.Abs(v.NormalizeOrZero().Y)).Last();
Check(flames.Count > 3 && flames.Count(d => Long(d) > 0.8f) > flames.Count * 0.8f, $"Rain of Fire's flames: {flames.Count(d => Long(d) > 0.8f)} of {flames.Count} upright");
Vec3 Middle(EffectPlayer e) => Seen(e).Where(d => d.Look.Kind == Kind.Layers).Select(d => d.At).Aggregate(Vec3.Zero, (a, b) => a + b) * (1f / Seen(e).Count(d => d.Look.Kind == Kind.Layers));
drops.Stop();
Vec3 middle = Middle(drops);
drops.Update(0.05f);
Vec3 fell = (Middle(drops) - middle) * 20f;
Check(fell.Y < -8f && Math.Abs(fell.X) + Math.Abs(fell.Z) < 2f, $"Rain of Fire's flames go {fell} m/s by themselves");
// Of each of the game's groups of buffs one lasts at a time, cast held after tapped too; what is of none (Law of Causality, Unseen Form...) goes with all.
int[][] groups =
{
    new[] { 1605000, 1606000, 1627000, 1633000, 1634000, 1645000, 1646000, 1647000, 1697001, 1697100, 1733000, 1790000, 1790010, 1790300, 21692000, 21692010 },  // body
    new[] { 1660000, 21691000 }, new[] { 1643000, 1643001, 1643100, 1643101, 1685000 }, new[] { 1651000, 1651002 },  // auras, slow healing, quiet steps
    new[] { 1446000, 1449000, 1466000, 1626000, 1632000, 1677000, 1696000, 1697000, 1723000 }, new[] { 1447000, 1674000 },  // armament, shield
};
int[] free = { 1414000, 1467000, 1467002, 1676000, 1676010, 21490000, 21490001, Spells.ShardsStatus }, buffs = groups.SelectMany(g => g).Concat(free).ToArray();
foreach (int a in buffs)
{
    foreach (int b in buffs.Where(b => b != a))
    {
        bool one = groups.Any(g => g.Contains(a) && g.Contains(b));
        Check(Spells.Ends(Spells.Lasting[a], Spells.Lasting[b], false) == one && Spells.Ends(Spells.Lasting[a], Spells.Lasting[b], true) == one, $"buff {a} {(one ? "doesn't end" : "ends")} {b}");
    }
    Check(!Spells.Ends(Spells.Lasting[a], Spells.Lasting[a], true), $"buff {a} ends itself");
}
// (Adula's Moonblade brings two of a group on whom it strikes.)
Check(!Spells.Ends(Spells.Lasting[1443101], Spells.Lasting[1443100], true) && Spells.Ends(Spells.Lasting[1443101], Spells.Lasting[1501000], false), "what one blow brings ends itself");
Check(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here()), "..", "..", "src", "Eldenheim", "SpellStatus.cs")).Contains("Spells.Ends(_rows[0], old._rows[0], old._spell == _spell)"), "buffs don't end those of their group");
// Electrocharge's pulse is Elden Ring's (541133, 541138): so many bolts, scattered all round, each sweeping about the caster in a long arc, no two pulses alike, out to where it strikes (2.5 m, and who is struck
// has a body of its own), and no circle that grows. Together they come to a broken circle: seen from above, most of the way round.
foreach ((int id, int bolts, int shot, int does) in new[] { (541133, 12, 210692001, 45), (541138, 16, 210692051, 59) })
{
    Row struck = Spells.Attacks[Spells.Bullets[shot].I32(0)];
    Check(Spells.Bullets[shot].I32(4) == id && Spells.Bullets[shot].F32(0x44) == 2.5f && struck.U16(0x56) == does && struck.F32(0x84) == 0f && struck.U8(0x72) == 0, $"Electrocharge's shot {shot} isn't as expected");
    var (outs, longs, rounds, beginnings) = (new List<float>(), new List<float>(), new List<int>(), new HashSet<string>());
    for (uint seed = 1; seed <= 20; seed++)
    {
        var pulse = new EffectPlayer(Kept(id), Kept, seed);
        int seenAtOnce = 0, seenTo = 0, round = 0;
        for (int frames = 0; frames < 60; frames++)
        {
            pulse.Update(1f / 60f);
            List<Drawn> now = Seen(pulse);
            Check(now.TrueForAll(d => d.Look.Kind == Kind.Trail || d.Look.Kind == Kind.Light || d.Look.Kind == Kind.Sprite), $"Electrocharge's pulse {id} has more than its bolts, flashes and light");
            Check(now.Where(d => d.Look.Kind == Kind.Sprite).All(d => d.At.Length() > 2.4f), $"Electrocharge's pulse {id} has something in the middle");
            List<Drawn> lit = now.Where(d => d.Look.Kind == Kind.Trail && d.Color.W * d.Alpha > 0.05f).ToList();
            seenAtOnce = Math.Max(seenAtOnce, lit.Count);
            seenTo = now.Any(d => d.Color.W * d.Alpha > 0.01f && d.Look.Kind != Kind.Light) ? frames : seenTo;
            // (Of 24 parts of the way round, those a bolt goes through.)
            var ways = new HashSet<int>();
            longs.AddRange(lit.Select(d => Enumerable.Range(1, d.Trail.Count - 1).Sum(i => d.Trail[i].At.Distance(d.Trail[i - 1].At))));
            foreach (Vec3 at in lit.SelectMany(d => d.Trail).Select(t => t.At))
            {
                outs.Add((float)Math.Sqrt(at.X * at.X + at.Z * at.Z));
            }
            foreach (Drawn d in lit)
            {
                for (int i = 1; i < d.Trail.Count; i++)
                {
                    for (float f = 0f; f <= 1f; f += 0.1f)
                    {
                        Vec3 at = d.Trail[i - 1].At + (d.Trail[i].At - d.Trail[i - 1].At) * f;
                        ways.Add((int)((Math.Atan2(at.X, at.Z) + Math.PI) * 12 / Math.PI) % 24);
                    }
                }
            }
            round = Math.Max(round, ways.Count);
            if (frames == 0)
            {
                beginnings.Add(string.Join(" ", lit.Select(d => d.Trail[0].At)));
            }
        }
        Check(seenAtOnce > bolts / 2 && seenAtOnce <= bolts && seenTo < 40, $"Electrocharge's pulse {id}: {seenAtOnce} bolts at once, seen for {seenTo} frames");
        rounds.Add(round);
    }
    outs.Sort();
    longs.Sort();
    Check(longs[longs.Count / 2] > 2f, $"Electrocharge's bolts {id} are only {longs[longs.Count / 2]:0.0} m long");
    Check(beginnings.Count == 20, $"Electrocharge's bolts {id} aren't scattered: {beginnings.Count} of 20 pulses their own");
    Check(rounds.Min() >= 17 && rounds.Average() > 21, $"Electrocharge's bolts {id} don't come to a circle: {rounds.Min()} of 24 parts of it at least, {rounds.Average():0.0} on average");
    Check(Kept(id).Sounds().Contains(id) && soundNames.Contains("s" + id), $"Electrocharge's pulse {id} has no sound");
    Check(outs[0] > 1.3f && Math.Abs(outs[outs.Count / 2] - 2.5f) < 0.2f && Math.Abs(outs[(int)(outs.Count * 0.95f)] - 3.2f) < 0.2f && outs[^1] < 4f,
        $"Electrocharge's bolts {id} are {outs[0]:0.00} to {outs[^1]:0.00} m out, half within {outs[outs.Count / 2]:0.00}");
}
Check(System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here()), "..", "..", "src", "Eldenheim", "ControllerMagic.cs")).Contains("ChargeReach = 2.5f, ChargeEvery = 1f"), "Electrocharge doesn't strike as far and as often as in Elden Ring");
// A blade of glintstone let go breaks into sparks, and those end.
foreach (int id in new[] { 523742, 523762, 523892 })
{
    var look = new EffectPlayer(Kept(id), Kept, 1);
    for (int i = 0; i < 60; i++)
    {
        look.Update(1f / 60f);
    }
    bool before = Seen(look).Any(d => d.Look.Texture == 43011), after = false;
    look.Stop();
    for (int i = 0; i < 180 && !look.Over; i++)
    {
        look.Update(1f / 60f);
        after |= Seen(look).Any(d => d.Look.Texture == 43011);
    }
    Check(!before && after && look.Over, $"effect {id}: splinters before it breaks {before}, as it breaks {after}, over {look.Over}");
}
// Lightning strikes from the sky, not from under the ground, and Death Lightning's blasts are on it.
foreach (int id in new[] { 525532, 525562, 525573, 525672 })
{
    var look = new EffectPlayer(Kept(id), Kept, 1);
    float under = 0f, over = 0f;
    for (int i = 0; i < 12; i++)
    {
        look.Update(1f / 60f);
        foreach (TrailPoint t in Seen(look).Where(d => d.Look.Kind == Kind.Trail).SelectMany(d => d.Trail))
        {
            (under, over) = (Math.Min(under, t.At.Y), Math.Max(over, t.At.Y));
        }
    }
    Check(under > -3f && over > 10f, $"effect {id}: its bolts go from {over:0.0} to {under:0.0} m");
}
float near = 99f, furthest = 0f, high = 0f;
int landed = 0;
var counted = new HashSet<Flying>();
Whole(6921, 3, new Vec3(0f, 1f, 60f), true, (p, c) =>
{
    foreach (Flying b in c.Shots.Where(b => b.Id == 10692111 && counted.Add(b)))
    {
        (near, furthest, high, landed) = (Math.Min(near, b.At.Z), Math.Max(furthest, b.At.Z), Math.Max(high, b.At.Y), landed + 1);
    }
});
Check(near < 6f && furthest > 15f && furthest < 18f && high < 0.3f && landed >= 15, $"Frozen Lightning Spear's {landed} blasts lie {near:0.0} to {furthest:0.0} m out, at most {high:0.0} m up");
float blasts = 0f;
Whole(5040, 3, new Vec3(0f, 1f, 8f), true, (p, c) => blasts = Math.Max(blasts, c.Shots.Where(b => b.Id == 10504001 || b.Id == 10504004).Select(b => b.At.Y).DefaultIfEmpty(0f).Max()));
Check(blasts < 0.3f, $"Death Lightning's blasts are {blasts:0.0} m up");
int most = 0, azur = 0;
var never = new List<string>();
foreach (Spell s in Spells.Ordered.Where(s => shown.Length == 0 || shown.Contains(s.Id)))
{
    bool enchants = ErData.Action(Spells.CastId(s.Motion, 0, Player.Launch)) == null, strikes = false, armed = false, behind = false;
    var dealt = new List<int>();
    int paid = 0;
    foreach (float far in new[] { 2.5f, 5f, 8f, 12f })
    {
        var p = new Player(new Vec3(0f, 0f, 0f)) { Spell = s.Id, CastsRight = !enchants, CastsLeft = enchants };
        var field = new Field { By = p, Target = new Vec3(0f, 1f, far) };
        var caster = new Caster(field, shown.Length > 0 ? Load : _ => null, 1);
        var level = BlockLevel.Arena();
        for (int t = 0; t < 70 * 60 && (t < 10  /* glintblades overhead wait a minute for someone within 7 m */ || p.State == StateKind.Act || !caster.Idle); t++)
        {
            var b = new Button { Pressed = t == 0, Held = t < 300 };
            p.Stamina = 100f;
            p.Step(enchants ? new Input { Guard = b } : new Input { Light = b }, level, null, false);
            caster.Update(1f / 60f, p.State == StateKind.Act && Player.IsCast(p.Act.Id), p.Act.Id, p.Act.F, p.Casting);
            most = Math.Max(most, caster.Shots.Count);
            behind |= s.Id == 2005000 && caster.Shots.Any(x => x.At.Z < 0f);
        }
        Check(caster.Idle, $"{s.Name}: {caster.Shots.Count} shots ({string.Join(" ", caster.Shots.Select(b => b.Id).Distinct().Take(5))}) and {caster.Playing.Count} effects never end");
        Check(field.Paid > 0, s.Name + ": costs nothing");
        Check(!behind, s.Name + ": sets off behind the caster");
        paid = Math.Max(paid, field.Paid);
        azur = s.Id == 4200 ? field.Paid : azur;
        dealt.Add(field.Dealt);
        strikes |= field.Struck.Values.Sum() > 0;
        armed |= field.Armed;
        if (shown.Length > 0)
        {
            Console.WriteLine($"{s.Name} at {far} m: paid {field.Paid}, struck {string.Join(" ", field.Struck.Select(k => $"{k.Key}×{k.Value}"))}");
        }
    }
    if (shown.Length > 0 || Environment.GetEnvironmentVariable("DAMAGE") != null)
    {
        Console.WriteLine($"damage {s.Id} {s.Name}: FP {s.Fp}/{s.FpMore} paid {paid}x, to one enemy {string.Join(" ", dealt)}");
    }
    if (armed && !strikes)
    {
        never.Add($"{s.Id} {s.Name}");
    }
}
Check(shown.Length > 0 || azur >= 8 && azur <= 14, $"Comet Azur, held for five seconds (two of them the beam's), takes its price {azur} times");
// (Carian Slicer is a swing: a hand's reach is shorter than the nearest of those.)
Check(never.TrueForAll(n => n == "4440 Carian Slicer"), "never struck: " + string.Join(", ", never));

// The staffs' and seals' recipes, by the source (the plugin itself needs the game): four things or fewer, no upgrade dearer than half of it, and the README's table the same.
var recipes = Regex.Matches(File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "Catalysts.cs")), @"New\(\d, \w+, ""\w+"", ""([^""]+)"".*\n\s*((?:\(""\w+"", \d+, \d+\)(?:, )?)+)\)")
    .ToDictionary(m => m.Groups[1].Value, m => Regex.Matches(m.Groups[2].Value, @"\(""(\w+)"", (\d+), (\d+)\)").Select(o => (Item: o.Groups[1].Value, Amount: int.Parse(o.Groups[2].Value), More: int.Parse(o.Groups[3].Value))).ToArray());
Check(recipes.Count == 26, $"{recipes.Count} staffs and seals have recipes, not 26");
foreach (var (name, of) in recipes)
{
    Check(of.Length <= 4 && of.Select(o => o.Item).Distinct().Count() == of.Length, $"{name}: more than four things, or one twice");
    Check(of.All(o => o.Amount > 0 && o.More * 2 <= o.Amount), $"{name}: an upgrade costs more than half of making it");
    string row = Regex.Match(readme, $@"(?m)^\| {Regex.Escape(name)} \|[^|]*\|([^|]*)\|").Groups[1].Value;
    Check(Regex.Matches(row, @"\d+").Select(m => int.Parse(m.Value)).SequenceEqual(of.Select(o => o.Amount)), $"{name}: the README says {row.Trim()}");
}

// The Forge of Potential: each one's tier (1 to 8, the biomes) is that of its battle idol (Upgrader0Weapon, the wooden one, to Upgrader7Weapon), and every recipe asks for one there.
string catalysts = File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "Catalysts.cs"));
int[] tiers = Regex.Matches(catalysts, @"(?m)^\s+New\((\d), ").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
Check(tiers.Length == 26 && tiers.Distinct().OrderBy(t => t).SequenceEqual(Enumerable.Range(1, 8)), $"the staffs' and seals' tiers: {string.Join(" ", tiers)}");
Check(catalysts.Contains("Idol => $\"Upgrader{Tier - 1}Weapon\"") && Regex.IsMatch(catalysts, @"m_amount = 1, m_amountPerLevel = 0, m_upgraderResource = true"), "the Forge of Potential doesn't take one battle idol of their tier");
// Durability: 300 new and 50 more a level, all of them (Valheim's sum), and nothing else says so for one of them.
float Says(string field) => Regex.Matches(catalysts, $@"\bs\.{field} = ([\d.]+)f;") is { Count: 1 } said ? float.Parse(said[0].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1f;
Check(Regex.Matches(catalysts, "m_useDurability = ").Count == 1 && catalysts.Contains("s.m_useDurability = true;"), "the staffs and seals have no durability");
foreach (string name in recipes.Keys)
{
    for (int level = 1; level <= 8; level++)
    {
        float lasts = Says("m_maxDurability") + Math.Max(0, level - 1) * Says("m_durabilityPerLevel");
        Check(lasts == 250f + 50f * level, $"{name} at level {level} has a durability of {lasts}");
    }
}
// A cast wears its catalyst by 1, the one that casts it: once however long it is held on, and once for a rapid spell's whole chain of taps.
(Field Field, int Casts) Worn(int id, Func<int, Button> press, Grip grip = Grip.OneHand, bool? withLeft = null, bool can = true)
{
    bool left = withLeft ?? ErData.Action(Spells.CastId(Spells.Get(id).Motion, 0, Player.Launch)) == null;
    int casts = 0;
    var p = new Player(Vec3.Zero) { Spell = id, FirstSpell = id, CastsRight = true, CastsLeft = true, Grip = grip };
    p.CanCast = (_, _, more) =>
    {
        casts += more ? 0 : 1;
        return can;
    };
    var field = new Field { By = p, Target = new Vec3(0f, 1f, 8f) };
    var caster = new Caster(field, _ => null, 1);
    for (int t = 0; t < 60 * 20; t++)
    {
        Button b = press(t);
        p.Stamina = 100f;
        p.Step(left && grip == Grip.OneHand ? new Input { Guard = b } : new Input { Light = b }, BlockLevel.Arena(), null, false);
        bool on = p.State == StateKind.Act && Player.IsCast(p.Act.Id) && !Player.IsFailedCast(p.Act.Id);
        caster.Update(1f / 60f, on, p.Act.Id, p.Act.F, p.Casting);
    }
    return (field, casts);
}
Button Taps(int t, int till, int each) => new Button { Pressed = t < till && t % each == 0, Held = t < till && t % each < 2, Released = t < till && t % each == 2 };
var rapid = new List<string>();
var holds = new List<string>();
foreach (Spell s in Spells.Ordered)
{
    bool lefts = ErData.Action(Spells.CastId(s.Motion, 0, Player.Launch)) == null;
    foreach (int hold in new[] { 3, 600 })
    {
        Field f = Worn(s.Id, t => new Button { Pressed = t == 0, Held = t < hold, Released = t == hold }).Field;
        Check((lefts ? f.WoreLeft : f.WoreRight) == 1 && f.WoreLeft + f.WoreRight == 1, $"{s.Name}, held {hold}: wears {f.WoreRight} right, {f.WoreLeft} left");
        if (hold == 600 && ErData.Action(Spells.CastId(s.Motion, lefts ? 1 : 0, Player.Held)) != null)
        {
            holds.Add(s.Name);
        }
    }
    (Field chain, int casts) = Worn(s.Id, t => Taps(t, 480, 6));
    Check(casts > 1 && chain.WoreLeft + chain.WoreRight == (Player.IsRapid(s) ? 1 : casts), $"{s.Name}, tapped on: {casts} casts wear {chain.WoreLeft + chain.WoreRight}");
    if (Player.IsRapid(s))
    {
        rapid.Add(s.Name);
        (Field apart, int _) = Worn(s.Id, t => t < 480 ? Taps(t, 40, 6) : Taps(t - 480, 40, 6));
        Check(apart.WoreLeft + apart.WoreRight == 2, $"{s.Name}, two chains: wear {apart.WoreLeft + apart.WoreRight}");
    }
    Field none = Worn(s.Id, t => Taps(t, 480, 6), can: false).Field;
    Check(none.WoreLeft + none.WoreRight == 0, $"{s.Name}: wears without being cast");
}
Check(string.Join(", ", rapid.OrderBy(n => n)) == "Divine Bird Feathers, Surge, O Flame!", "the rapid spells: " + string.Join(", ", rapid));
Console.WriteLine($"held on, one cast each: {string.Join(", ", holds)}; and tapped on: {string.Join(", ", rapid)}");
foreach ((Grip grip, bool withLeft) in new[] { (Grip.OneHand, false), (Grip.OneHand, true), (Grip.TwoHandRight, false), (Grip.TwoHandLeft, true) })
{
    Field f = Worn(4000, t => new Button { Pressed = t == 0, Held = t < 3, Released = t == 3 }, grip, withLeft).Field;
    Check((f.WoreLeft, f.WoreRight) == (withLeft ? (1, 0) : (0, 1)), $"a catalyst in each hand, {grip}, left {withLeft}: wears {f.WoreRight} right, {f.WoreLeft} left");
}
string castSource = File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "ControllerMagic.cs"));
Check(castSource.Contains("WearCatalyst(Sim.CastsWithLeft ? Left : Right);") && Regex.Matches(castSource, @"\bWearCatalyst\(").Count == 2, "a cast doesn't wear the catalyst that casts it");
// A block wears by Valheim's damage over block power; a seal, which blocks 1, as a staff of its tier. (The block powers stay.)
Check(catalysts.Contains("Blocks => Staff ? StaffBlocks : 1f;") && catalysts.Contains("StaffBlocks => 4f + 4f * Tier;") && catalysts.Contains("BlockWear => Blocks / StaffBlocks;") && catalysts.Contains("s.m_blockPower = k.Blocks;"), "what the staffs and seals block, or wear by it");
Check(File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "Patches.cs")).Contains("(__state.Had - __state.With.m_durability) * kind.BlockWear"), "a block doesn't wear a seal less");
// Stonedigger sorceries: pickaxe damage to what is weak to it takes the place of their magic, which is all they do.
Spell[] stone = Spells.Ordered.Where(s => s.U8(0x62) == 4).ToArray();
Check(stone.Select(s => s.Id).OrderBy(i => i).SequenceEqual(new[] { 4100, 4110 }), "the Stonedigger sorceries: " + string.Join(", ", stone.Select(s => s.Name)));
foreach (var (id, a) in Spells.Attacks.Where(a => a.Key / 100 == 410 || a.Key / 100 == 411))
{
    Check(a.U16(0x52) > 0 && a.U16(0x50) + a.U16(0x54) + a.U16(0x56) + a.U16(0x188) == 0, $"their attack {id} does more than magic damage");
}
string magicHits = File.ReadAllText(Path.Combine(repo, "src", "Eldenheim", "MagicHits.cs"));
Check(Regex.IsMatch(magicHits, @"== Stonedigger && who\.GetDamageModifiers\(\)\.m_pickaxe"), "they do no pickaxe damage to creatures");

Console.WriteLine($"whole casts: at most {most} shots at once");
Console.WriteLine($"{Spells.Ordered.Length} spells, {Spells.Bullets.Count} bullets, {Spells.Attacks.Count} attacks, {Spells.Lasting.Count} lasting effects; {string.Join(", ", Spells.Catalysts.Select(c => c.Name))}");
Console.WriteLine(wrong == 0 ? "PASS" : $"FAIL: {wrong}");
return wrong == 0 ? 0 : 1;

/// <summary>Bare ground, someone standing on it; every point of the caster's is at chest height ahead.</summary>
internal sealed class Field : IStage
{
    public Player By;
    public Vec3 Target;
    public int Paid;
    /// <summary>Something that deals damage flew or swung.</summary>
    public bool Armed;
    /// <summary>All of its damage to the one who stands there, in the game's own numbers.</summary>
    public int Dealt;
    /// <summary>How big the one who stands there is, about its middle.</summary>
    public float Wide = 0.35f, Tall = 0.6f;
    /// <summary>How often each volley (its bullet, when it was let go) struck.</summary>
    public readonly Dictionary<(int, int), int> Volleys = new Dictionary<(int, int), int>();
    private static int Damage(int attack) => Spells.Attacks[attack] is Row a ? a.U16(0x50) + a.U16(0x52) + a.U16(0x54) + a.U16(0x56) + a.U16(0x188) : 0;
    public readonly SortedDictionary<int, int> Struck = new SortedDictionary<int, int>();

    private static Vec3 Ours(Vec3 v) => new Vec3(-v.X, v.Y, v.Z);
    private static bool Hurts(int attack) => Caster.Hurts(attack);
    public Vec3 Feet => Ours(By.Pos);
    public Quat Facing => Quat.Look(Ours(By.Facing()), Vec3.UnitY);
    /// <summary>The camera's yaw, for a spell aimed by it (as the plugin's: no further than the bow goes).</summary>
    public float Look;
    private Vec3 Looked() => new Vec3((float)Math.Sin(Look), (float)Math.Tan(Pitch / 57.29578f), (float)Math.Cos(Look)) * 30f;
    public Vec3 Aim(Vec3 from) => Sees ? Target : Player.IsSpellBow(By.Casting) ? from + Ours(By.BowWay(Looked())) : from + Facing * Quat.Euler(-Pitch, 0f, 0f) * Vec3.UnitZ * 30f;
    public float Pitch { get; set; }
    /// <summary>Whoever stands there is locked on.</summary>
    public bool Sees = true;
    public Vec3? Locked => Sees ? Target : (Vec3?)null;
    /// <summary>How the one locked on goes on by itself, once it no longer is.</summary>
    public Func<Vec3?> Keeps;
    public Func<Vec3?> Keep(Vec3 at) => Keeps ?? (() => Target);
    public Vec3? Nearest(Vec3 to, float range, Vec3 from = default, Vec3 way = default, float off = 30f) => Target.Distance(to) <= range ? Target : (Vec3?)null;
    public Vec3? Ahead(Vec3 from, Vec3 way, float range) => Nearest(from, range);
    public float Ground(Vec3 at) => 0f;

    public bool Point(int id, out Vec3 at, out Quat turn)
    {
        (at, turn) = (Feet + (id == 900 ? Vec3.Zero : Facing * new Vec3(0f, 1.3f, 0.5f)), Facing);
        return id >= 10000 || Spells.Body.ContainsKey(id);
    }

    public bool Wall(Vec3 from, Vec3 to, out Vec3 at, out Vec3 normal)
    {
        (at, normal) = (to, Vec3.UnitY);
        if (from.Y <= 0f || to.Y > 0f)
        {
            return false;
        }
        at = from + (to - from) * (from.Y / (from.Y - to.Y));
        return true;
    }

    private Vec3 _nearest;

    private bool Near(Vec3 from, Vec3 to, float radius)
    {
        Vec3 way = to - from;
        float t = way.LengthSquared() < 1e-8f ? 0f : Math.Max(0f, Math.Min(1f, (Target - from).Dot(way) / way.LengthSquared()));
        Vec3 apart = Target - (_nearest = from + way * t);
        apart.Y = Math.Max(0f, Math.Abs(apart.Y) - Tall);
        return apart.Length() <= radius + Wide;
    }

    public bool Strike(Flying shot, Vec3 from, Vec3 to)
    {
        Armed |= Hurts(shot.Attack);
        if ((shot.For & 1) == 0 || !Near(from, to, shot.Radius) || shot.Met.TryGetValue(this, out float when) && !(shot.Again > 0f && shot.Now - when >= shot.Again))
        {
            return false;
        }
        shot.Met[this] = shot.Now;
        shot.MetAt = _nearest;
        Teach(shot.By, shot.Attack, shot.Of);
        if (Hurts(shot.Attack))
        {
            Struck[shot.Id] = Struck.TryGetValue(shot.Id, out int n) ? n + 1 : 1;
            Dealt += Damage(shot.Attack);
            var volley = (shot.Id, (int)Math.Round((shot.Now - shot.Age) * 60f));
            Volleys[volley] = Volleys.TryGetValue(volley, out int v) ? v + 1 : 1;
        }
        return true;
    }

    private readonly HashSet<object> _swings = new HashSet<object>();

    public void Swing(int attack, object swing, List<(Vec3 A, Vec3 B, float Radius)> where)
    {
        Armed |= Hurts(attack);
        if (where.Any(w => Near(w.A, w.B, w.Radius)))
        {
            Teach(On?.By, attack, null);
        }
        if (Hurts(attack) && where.Any(w => Near(w.A, w.B, w.Radius)) && _swings.Add(swing))
        {
            Struck[attack] = Struck.TryGetValue(attack, out int n) ? n + 1 : 1;
            Dealt += Damage(attack);
        }
    }

    public readonly HashSet<int> Brought = new HashSet<int>();

    public void Affect(int effect) => Brought.Add(effect);

    /// <summary>Whose shots these are; each payment's first use to the one who stands there teaches.</summary>
    public Caster On;
    public int Taught;
    private sealed class Paying { public bool Used; }

    private void Teach(object by, int attack, Row bullet)
    {
        Spells.Attacks.TryGetValue(attack, out Row a);
        bool Fills(Row e) => e != null && new[] { 0xCC, 0xD0, 0xD4, 0x1A8, 0x33C }.Any(at => e.I32(at) > 0);
        bool Brings(int id) => Spells.Lasting.TryGetValue(id, out Row e) && Spells.IsFor(e, 1)
            && (id == 1502000 || id == 1504001 || id == 1442000 || Fills(e) || Spells.Lasting.TryGetValue(e.I32(0x128), out Row next) && Fills(next));
        bool uses = a != null && (Damage(attack) > 0 || a.F32(0x10) != 0f && a.U8(0x72) != 0)
            || Enumerable.Range(0, 5).Any(i => a != null && Brings(a.I32(0x18 + 4 * i)) || bullet != null && Brings(bullet.I32(0x6C + 4 * i)));
        if (uses && by is Paying p && !p.Used)
        {
            p.Used = true;
            Taught++;
        }
    }

    public float Seconds;
    /// <summary>How often a cast wore the right hand's catalyst, and the left's.</summary>
    public int WoreRight, WoreLeft;
    public void Pay(bool more, float seconds)
    {
        if (By.WearsNow())
        {
            _ = By.CastsWithLeft ? WoreLeft++ : WoreRight++;
        }
        Paid++;
        Seconds += seconds;
        if (On != null)
        {
            On.By = new Paying();
        }
    }

    public readonly List<int> Heard = new List<int>();

    public void Sound(int id, Vec3 at, Func<Vec3?> on = null) => Heard.Add(id);

    public void Shake(int id)
    {
    }

    public readonly List<int> Births = new List<int>();

    public void Born(Flying shot) => Births.Add(shot.Id);

    public void Burst(Flying shot, float radius)
    {
    }
}
