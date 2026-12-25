// Casts every spell in the simulation, with each hand, tapped and held, from the made data.
//
//     dotnet run --project tests/Eldenheim.Spells.Check -c Release -- DATA_DIR [SPELL_ID...]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eldenheim.Sim;

ErData.Load(Path.Combine(args[0], "eldenheim_data.bin"));
Spells.Load(File.ReadAllBytes(Path.Combine(args[0], "spells", "spells.bin")));
int[] shown = args.Skip(1).Select(int.Parse).ToArray();
int wrong = 0;
void Check(bool ok, string what)
{
    if (!ok)
    {
        wrong++;
        Console.WriteLine("WRONG " + what);
    }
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
Check(Spells.Ordered.Length == 213, $"{Spells.Ordered.Length} spells");
Check(Cast(4080, 0, 0, 1, (_, _, _) => false)[0].Part == -1, "one that can't be cast is cast");
int[] Parts(int id, int hold, int presses) => Cast(id, 0, hold, presses).Select(p => p.Part).ToArray();
Check(Parts(4080, 0, 1).SequenceEqual(new[] { 0, 10, 11 }), "Cannon of Haima, tapped, isn't cut short");
Check(Parts(6421, 0, 1).SequenceEqual(new[] { 0, 10, 11 }), "Heal, tapped, isn't cast");
Check(Parts(4080, 400, 1).SequenceEqual(new[] { 0, 10 }), "Cannon of Haima, held, isn't charged");
Check(Parts(6810, 0, 5).Take(4).SequenceEqual(new[] { 0, 10, 20, 30 }), "Stone of Gurranq doesn't go on: " + string.Join(" ", Parts(6810, 0, 5)));
Check(Parts(4200, 400, 1).Take(3).SequenceEqual(new[] { 0, 10, 12 }), "Comet Azur isn't held on");
Check(Spells.Get(4080).Fp == 38 && Spells.Get(6001).Fp == 16 && Spells.Get(4460).Fp == 25 && Spells.Get(6810).Fp == 15, "the four spells' prices");
Check(Spells.Catalysts.Length == 14 && Spells.Catalysts[0].Name == "Astrologer's Staff" && Spells.Catalysts[7].Name == "Finger Seal", "the catalysts");
Console.WriteLine($"{Spells.Ordered.Length} spells, {Spells.Bullets.Count} bullets, {Spells.Attacks.Count} attacks, {Spells.Lasting.Count} lasting effects; {string.Join(", ", Spells.Catalysts.Select(c => c.Name))}");
Console.WriteLine(wrong == 0 ? "PASS" : $"FAIL: {wrong}");
return wrong == 0 ? 0 : 1;
