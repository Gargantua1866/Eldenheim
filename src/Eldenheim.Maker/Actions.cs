using System;
using System.Collections.Generic;
using System.Linq;

namespace Eldenheim.Maker
{
    internal sealed class HitDef
    {
        public double From, To, Damage, GuardDamage, Stamina, Stop;
        public double[][] Blade;
        /// <summary>0 a blow; thrown by the right (1) or left hand (2); 3 a skill's bullet.</summary>
        public int Throw;
    }

    internal sealed class ActionDef
    {
        public string Name, Source;
        public double Total, InputFrom, InputDodgeFrom, Light, Heavy, Dodge, Jump, Guard, Move, Left, Skill, Stamina;
        public (double, double) Iframes, GuardWindow, ChainHeavy;
        public (double, double, int) ChainLight;
        public (double, double)? Charge;
        public bool JumpFrames;
        public List<HitDef> Hits = new List<HitDef>();
        public (double, double)[] NoTurn;
        public (double, double, double)[] Turn;
        public (double, double, double, double)[] Speed;
        public V3[] Motion;
    }

    internal sealed class AirDef
    {
        public int Weapon, Kind, Throw;  // Kind: 0 light, 1 heavy, 2 paired
        public bool Two;
        public double From, To, Stamina;
        public string File;
        public int Id;
        public double[][] Blade;
        public (double, double, double, double)[] Speed;
    }

    /// <summary>Elden Ring's actions as the sim plays them, from the animations' events (extract.py).</summary>
    internal sealed class Actions
    {
        public const double Never = 9999.0;

        // ChrActionFlag ids (event type 0).
        private const int NoTurn = 7, Dodging = 8, CancelHand = 4, CancelMove = 11, CancelGuard = 22, InDodge = 25, CancelDodge = 26, CancelJump = 32,
            InCommon = 87, CancelLight = 115, CancelHeavy = 116, JumpFrames = 132, CancelPaired = 117, CancelLeft = 16, CancelSkill = 103,
            FollowSkill = 104, InSkill = 106, Guarding = 3;
        // Event types, and effects of event 67.
        private const int Flag = 0, Attack = 1, Bullet = 2, SetStyle = 32, SwitchWeapon = 33, SkillAttack = 307, Effect = 67, EffectToo = 66, TurnSpeed = 224, AnimSpeed = 608;
        private const int Charging = 100280, ChargingSkill = 100285, NextHeavy2 = 19912;
        private static readonly (int Effect, int Swing)[] NextLight = { (19915, 2), (19903, 3), (19904, 4) };

        private const int TwoHand = 2000, AirLight = 31030, AirHeavy = 31230, AirPaired = 34530;
        private const string RoarFallback = "a23";

        private readonly Source _src;
        public readonly Weapon[] Weapons;
        public readonly List<(int Weapon, bool Two, string Kind, ActionDef Def, string File, int Id)> Attacks = new List<(int, bool, string, ActionDef, string, int)>();
        public readonly List<(int Weapon, int Skill, string Kind, ActionDef Def)> Skills = new List<(int, int, string, ActionDef)>();
        public readonly List<AirDef> Airs = new List<AirDef>();
        public readonly Dictionary<string, ActionDef> Base = new Dictionary<string, ActionDef>();

        public Actions(Source src)
        {
            _src = src;
            Weapons = Tables.Weapons.Select(w =>
            {
                Weapon info = src.Weapon(w.Row);
                var (a, b) = Tables.Blades[w.Name];
                info.Name = w.Name;
                info.File = info.BaseFile = "a" + info.Category;
                info.Blade = (new V3(a.X, a.Y, 0), new V3(b.X, b.Y, 0));
                return info;
            }).ToArray();
            for (int i = 0; i < Weapons.Length; i++)
            {
                if (Tables.Ranged.ContainsKey(Weapons[i].Name))
                {
                    GatherRanged(i, Weapons[i]);
                }
                else
                {
                    Gather(i, Weapons[i]);
                }
            }
        }

        /// <summary>The actions no weapon decides, and the weapon skills: what the animation baker doesn't need.</summary>
        public void GatherRest()
        {
            foreach ((string name, string file, int id) in Tables.Base)
            {
                Base[name] = Define(name.Replace("Load::", "").Replace("Dir::", "").Replace("JumpKind::", ""), file, id, null);
            }
            foreach ((string name, string file, int id) in Tables.Reactions)
            {
                Base[name] = Define(name.Replace("HurtLevel::", "").Replace("Dir::", ""), file, id, null, reaction: true);
            }
            // A unique skill's home variation: the first weapon of the game's that has it.
            var home = new Dictionary<int, int>();
            foreach (KeyValuePair<int, Blob> row in _src.Weapons)
            {
                int skill = row.Value.I32(408);
                if (skill >= 1000 && !home.ContainsKey(skill))
                {
                    home[skill] = row.Value.I32(0x04);
                }
            }
            for (int w = 0; w < Weapons.Length; w++)
            {
                for (int s = 0; s < Tables.Skills.Length; s++)
                {
                    (string _, int row, string layout) = Tables.Skills[s];
                    _src.SkillVariation = row >= 1000 && home.TryGetValue(row, out int v) ? v : 0;
                    foreach ((string kind, string file, int id) in SkillParts(row, layout, Weapons[w].Category))
                    {
                        ActionDef def = Define(kind, file, id, Weapons[w], skill: true,
                            charging: layout == "charge" || layout == "chargechain" ? ChargingSkill : Charging, arrows: Shot(layout) ? 3 : 0);
                        if (def != null)
                        {
                            Skills.Add((w, s, kind, def));
                        }
                    }
                }
            }
            _src.SkillVariation = 0;
        }

        private void GatherRanged(int index, Weapon w)
        {
            foreach ((string kind, bool two, string style, int id) in Tables.Ranged[w.Name])
            {
                string file = style ?? w.BaseFile;
                Attacks.Add((index, two, kind, Define(kind, file, id, w, arrows: kind.Contains("Left") ? 2 : 1), file, id));
            }
            if (Tables.RangedAir.TryGetValue(w.Name, out var airs))
            {
                foreach ((bool two, string style, int id) in airs)
                {
                    string file = style ?? w.BaseFile;
                    double start = Bullets(_src.Anim(file, id))[0].From;
                    Airs.Add(Air(index, two, 0, start, start + 2.0, 0.0, _src.Blade(file, id, start, start + 2.0, false, w.Blade), 1, file, id));
                }
            }
        }

        private void Gather(int index, Weapon w)
        {
            foreach (bool two in new[] { false, true })
            {
                int offset = two ? TwoHand : 0;
                foreach ((string kind, int baseId) in Tables.Attacks)
                {
                    // Off-hand and paired attacks only exist with a weapon in each hand.
                    if (two && (Starts(kind, "Left") || Starts(kind, "Paired")))
                    {
                        continue;
                    }
                    int id = baseId + offset;
                    w.File = StyleFile(w, id);
                    if ((Starts(kind, "Roar") || Starts(kind, "Barb")) && !_src.Has(w.File, id))
                    {
                        w.File = RoarFallback;
                    }
                    ActionDef def = Define(kind, w.File, id, w, throws: Tables.Throws.Contains(w.Name), spins: w.Category == 24);
                    // One that can never connect is left out, so the moveset falls back to another attack.
                    if (def != null && (def.Hits.Count > 0 || kind.EndsWith("Short")))
                    {
                        Attacks.Add((index, two, kind, def, w.File, id));
                    }
                }
                foreach (bool heavy in new[] { false, true })
                {
                    int id = (heavy ? AirHeavy : AirLight) + offset;
                    w.File = StyleFile(w, id);
                    if (!_src.Has(w.File, id) || AirThrow(index, two, heavy ? 1 : 0, w, id))
                    {
                        continue;
                    }
                    var hits = Hits(_src.Anim(w.File, id));
                    if (hits.Length > 0 && _src.Judge(w.Variation, hits[0].Judge) is Judged got)
                    {
                        Airs.Add(Air(index, two, heavy ? 1 : 0, hits[0].From, hits[0].To, got.Cost,
                            _src.Strike(w.File, id, hits[0].From, hits[0].To, got.LeftHand, w.Blade, got.Anchor), 0, w.File, id));
                    }
                }
            }
            // The paired jump attack: its first damaging hit.
            w.File = StyleFile(w, AirPaired);
            if (_src.Has(w.File, AirPaired) && !AirThrow(index, false, 2, w, AirPaired))
            {
                foreach ((double from, double to, int judge) in Hits(_src.Anim(w.File, AirPaired)))
                {
                    if (_src.Judge(w.Variation, judge) is Judged got && got.Damage > 0.0)
                    {
                        Airs.Add(Air(index, false, 2, from, to, got.Cost,
                            _src.Strike(w.File, AirPaired, from, to, LeftHanded("Paired", judge, got.LeftHand), w.Blade, got.Anchor), 0, w.File, AirPaired));
                        break;
                    }
                }
            }
        }

        private AirDef Air(int weapon, bool two, int kind, double from, double to, double stamina, double[][] blade, int thrown, string file, int id) =>
            new AirDef { Weapon = weapon, Two = two, Kind = kind, From = from, To = to, Stamina = stamina, Blade = blade, Throw = thrown, File = file, Id = id, Speed = Speeds(_src.Anim(file, id)) };

        /// <summary>A Smithscript jump attack's first throw, if it has one.</summary>
        private bool AirThrow(int index, bool two, int kind, Weapon w, int id)
        {
            var events = Tables.Throws.Contains(w.Name) ? Bullets(_src.Anim(w.File, id)) : new (double From, double To, int Judge, int Hand)[0];
            if (events.Length == 0)
            {
                return false;
            }
            (double from, double to, int judge, int hand) = events[0];
            double cost = _src.ThrowJudge(w.Variation, judge)?.Cost ?? 20.0;
            Airs.Add(Air(index, two, kind, from, to, cost, _src.Blade(w.File, id, from, to, hand == 2, w.Blade), hand, w.File, id));
            return true;
        }

        private static bool Starts(string s, string with) => s.StartsWith(with, StringComparison.Ordinal);
        private static bool Shot(string layout) => layout == "bow" || layout == "crossbow";

        /// <summary>The weapon's own style where it has this animation, else its category's.</summary>
        private string StyleFile(Weapon w, int id) =>
            w.Style != 0 && !Tables.CategoryOnly.Contains(w.Name) && _src.Has("a" + w.Style, id) ? "a" + w.Style : w.BaseFile;

        // ---- weapon skills ----

        private string SkillFile(int row) => "a" + (600 + _src.Arts[row].U16(24));

        /// <summary>A skill's parts for a weapon category: which animation each is.</summary>
        private List<(string Kind, string File, int Id)> SkillParts(int row, string layout, int category)
        {
            string file = SkillFile(row);
            // Bows have the bows' skills (and RangedSkills) and nothing else, crossbows theirs, and no other weapon has either.
            string own = category == 44 || category == 45 || category == 51 ? "bow" : category == 46 || category == 52 ? "crossbow" : null;
            if (own != (Shot(layout) ? layout : null) && !(Tables.RangedSkills.TryGetValue(row, out int[] too) && too.Contains(category)))
            {
                return new List<(string, string, int)>();
            }
            if (Shot(layout))
            {
                // Some shots have a greatbow's version, +4500 (Radahn's Rain only that).
                return Tables.Layouts[layout].Select(p =>
                {
                    bool big = p.Offset >= 60 && _src.HkxName(file, 44500 + p.Offset) != null && (category == 45 || _src.HkxName(file, 40000 + p.Offset) == null);
                    return (p.Kind, file, (big ? 44500 : 40000) + p.Offset);
                }).ToList();
            }
            bool sized = layout == "chain" || layout == "stamp" || layout == "charge" || layout == "chargechain";
            int size = sized && Tables.SkillFamily.TryGetValue(category, out int family) && _src.Anim(file, 40000 + family) != null ? family : 0;
            var parts = Tables.Layouts[layout].Select(p => (p.Kind, File: file, Id: 40000 + size + p.Offset)).ToList();
            if (layout == "stamp")
            {
                string upward = SkillFile(106);
                parts.Add(("SkillHeavy", upward, 40010));
                parts.Add(("SkillHeavyWeak", upward, 40015));
            }
            return parts.Where(p => _src.Has(p.File, p.Id)).ToList();
        }

        /// <summary>Every animation the skills play, for any class.</summary>
        public IEnumerable<(string File, int Id)> SkillClips()
        {
            int[] categories = Weapons.Select(w => w.Category).Except(Tables.NoSkills).Distinct().OrderBy(c => c).ToArray();
            return Tables.Skills.SelectMany(s => categories.SelectMany(c => SkillParts(s.Row, s.Layout, c))).Select(p => (p.File, p.Id)).Distinct();
        }

        /// <summary>A class's own skill (an index into the skills), or -1.</summary>
        public int DefaultSkill(Weapon w)
        {
            int row = Tables.ClassSkills.TryGetValue(w.Name, out int chosen) ? chosen : Tables.SkillAliases.TryGetValue(w.SkillRow, out int same) ? same : w.SkillRow;
            return Tables.NoSkills.Contains(w.Category) ? -1 : Array.FindIndex(Tables.Skills, s => s.Row == row);
        }

        // ---- reading the events ----

        private static (double From, double To)[] Windows(AnimEvents anim, int flag) =>
            Sorted(anim.Events.Where(e => e.Type == Flag && e.S32(0) == flag));

        private static (double From, double To)[] Sorted(IEnumerable<Event> events) =>
            events.Select(e => (e.From, e.To)).OrderBy(w => w.From).ThenBy(w => w.To).ToArray();

        public static double First(AnimEvents anim, params int[] flags) =>
            flags.SelectMany(f => Windows(anim, f)).Select(w => w.From).DefaultIfEmpty(Never).Min();

        /// <summary>The frames an effect (event 67) is on; zeros without.</summary>
        private static (double From, double To) EffectWindow(AnimEvents anim, int effect) =>
            Sorted(anim.Events.Where(e => e.Type == Effect && e.S32(0) == effect)).FirstOrDefault();

        private static (double, double, int) LightNext(AnimEvents anim)
        {
            foreach ((int effect, int swing) in NextLight)
            {
                if (anim.Events.Exists(e => e.Type == Effect && e.S32(0) == effect))
                {
                    (double from, double to) = EffectWindow(anim, effect);
                    return (from, to, swing);
                }
            }
            return (0.0, 0.0, 0);
        }

        /// <summary>Hits: event 1, and 307 (its judge third too; read for skills' judges only).</summary>
        private static (double From, double To, int Judge)[] Hits(AnimEvents anim) =>
            anim.Events.Where(e => e.Type == Attack || e.Type == SkillAttack && e.S32(2) >= 3000).Select(e => (e.From, e.To, Judge: e.S32(2)))
                .OrderBy(h => h.From).ThenBy(h => h.To).ThenBy(h => h.Judge).ToArray();

        /// <summary>Bullets, with the hand they leave: 1 the right, 2 the left.</summary>
        private static (double From, double To, int Judge, int Hand)[] Bullets(AnimEvents anim) =>
            anim.Events.Where(e => e.Type == Bullet).Select(e => (e.From, e.To, Judge: e.S32(2), Hand: e.S32(0) == 2 ? 2 : 1))
                .OrderBy(b => b.From).ThenBy(b => b.To).ThenBy(b => b.Judge).ThenBy(b => b.Hand).ToArray();

        /// <summary>Where the animation plays at another speed, going from the first to the second across the event.</summary>
        private static (double, double, double, double)[] Speeds(AnimEvents anim) =>
            anim == null ? new (double, double, double, double)[0] : anim.Events
                .Where(e => e.Type == AnimSpeed && e.F32(0) > 0.0 && e.F32(1) > 0.0 && e.End > e.Start && !(e.F32(0) == 1.0 && e.F32(1) == 1.0))
                .Select(e => (e.From, e.To, A: Py.Round(e.F32(0), 1000), B: Py.Round(e.F32(1), 1000)))
                .OrderBy(s => s.From).ThenBy(s => s.To).ThenBy(s => s.A).ThenBy(s => s.B).ToArray();

        /// <summary>
        /// Whether a hit is the left-hand weapon's. Off-hand attacks always are; paired attacks number their hits
        /// x0 for the right hand and x5 for the left.
        /// </summary>
        private static bool LeftHanded(string kind, int judge, bool byAnchor) =>
            Starts(kind, "Left") || (Starts(kind, "Paired") ? judge % 10 >= 5 : byAnchor);

        private sealed class Blow
        {
            public (bool, int, int) Key;
            public double From, To;
            public Judged Values;
            public bool Left;
        }

        /// <summary>
        /// One animation as an action, or null where there is none. Reactions (hurt, guard) have no input window of
        /// their own and their flags mean less: input is heard from the start (the guard's keep theirs), dodging
        /// isn't invincibility, and a hurt frees everything where it frees movement. A knockdown's flags are taken
        /// as written.
        /// </summary>
        internal ActionDef Define(string name, string file, int id, Weapon weapon, bool reaction = false, bool throws = false,
            bool spins = false, bool skill = false, int charging = Charging, int arrows = 0)
        {
            if (!_src.Has(file, id))
            {
                return null;
            }
            AnimEvents anim = _src.Anim(file, id);
            V3[] motion = _src.Motion(file, id);
            var d = new ActionDef { Name = name, Source = Eldenheim.Maker.Source.ClipName(file, id), Motion = motion, Total = motion.Length - 1 };
            // Only the first dodging window counts; later ones carry a state condition.
            d.Iframes = Windows(anim, Dodging).FirstOrDefault();
            double common = First(anim, InCommon), inDodge = First(anim, InDodge);
            if (skill)
            {
                common = Math.Min(common, First(anim, InSkill));
            }
            d.Light = First(anim, CancelLight, CancelHand);
            d.Heavy = First(anim, CancelHeavy, CancelHand);
            d.Dodge = First(anim, CancelDodge);
            d.Jump = First(anim, CancelJump);
            d.Guard = First(anim, CancelGuard);
            d.Move = First(anim, CancelMove);
            d.Left = First(anim, CancelPaired, CancelLeft);
            d.Left = d.Left == Never ? d.Light : d.Left;
            if (reaction)
            {
                if (!Starts(name, "Guard"))
                {
                    common = inDodge = 0.0;
                }
                if (name.Contains("Knockdown"))
                {
                    // ER gives a knockdown no input window: nothing is heard before its first way out (the roll up).
                    common = inDodge = new[] { d.Light, d.Heavy, d.Dodge, d.Jump, d.Guard, d.Move, d.Left }.Min();
                }
                else
                {
                    d.Iframes = (0.0, 0.0);
                    if (Starts(name, "Hurt"))
                    {
                        d.Light = d.Heavy = d.Dodge = d.Jump = d.Guard = d.Left = d.Move;
                    }
                }
            }
            if (weapon != null)
            {
                Blows(d, name, file, id, weapon, anim, spins);
                if (throws)
                {
                    Throws(d, name, file, id, weapon, anim);
                }
            }
            if (arrows != 0)
            {
                Arrows(d, name, file, id, weapon, anim, arrows);
                if (Starts(name, "Draw") || Starts(name, "Hold") || Starts(name, "Reload"))
                {
                    // Left at any time by a dodge or a jump, as Valheim's draw and reload are. The greatbow's draw keeps its own.
                    common = inDodge = 0.0;
                    if (!Starts(d.Source, "a045"))
                    {
                        d.Dodge = d.Jump = 0.0;
                    }
                }
            }
            else if (skill)
            {
                // A skill's bullets (Storm Stomp's blast): hits of their own, which Eldenheim strikes as an area.
                foreach ((double from, double to, int judge, int _) in Bullets(anim))
                {
                    if (_src.ThrowJudge(weapon.Variation, judge) is Judged got && got.Damage > 0.0)
                    {
                        d.Hits.Add(Hit(from, to, got, _src.Blade(file, id, from, to, false, weapon.Blade), 3));
                    }
                }
            }
            d.InputFrom = common;
            d.InputDodgeFrom = Math.Min(common, inDodge);
            // The skill button: a skill's own follow-up window (and, on its last part, starting over), else wherever
            // a light attack may cut in.
            double follow = First(anim, CancelSkill);
            follow = follow == Never ? First(anim, CancelHeavy) : follow;
            d.Skill = Math.Min(skill ? First(anim, FollowSkill) : Never, follow == Never ? d.Light : follow);
            d.JumpFrames = Windows(anim, JumpFrames).Length > 0;
            d.Charge = Sorted(anim.Events.Where(e => (e.Type == Effect || e.Type == EffectToo && charging == ChargingSkill) && e.S32(0) == charging))
                .Select(w => ((double, double)?)w).FirstOrDefault();
            d.NoTurn = Windows(anim, NoTurn);
            d.Turn = anim.Events.Where(e => e.Type == TurnSpeed).Select(e => (e.From, e.To, Speed: Py.Round(e.F32(0), 10)))
                .OrderBy(t => t.From).ThenBy(t => t.To).ThenBy(t => t.Speed).ToArray();
            d.Speed = Speeds(anim);
            d.GuardWindow = weapon != null ? Windows(anim, Guarding).FirstOrDefault() : (0.0, 0.0);
            d.ChainLight = LightNext(anim);
            d.ChainHeavy = EffectWindow(anim, NextHeavy2);
            return d;
        }

        private static HitDef Hit(double from, double to, Judged j, double[][] blade, int thrown) => new HitDef
        {
            From = from, To = to, Damage = j.Damage, GuardDamage = j.GuardDamage, Stamina = j.Cost, Stop = j.Stop, Blade = blade, Throw = thrown,
        };

        /// <summary>
        /// Every hit that does damage. Windows of one limb or weapon that overlap or follow on at once are one blow
        /// (the game's several capsules for a swing), at the first one's values; not where it spins (twinblades):
        /// each window there is another turn.
        /// </summary>
        private void Blows(ActionDef d, string name, string file, int id, Weapon w, AnimEvents anim, bool spins)
        {
            var blows = new List<Blow>();
            foreach ((double from, double to, int judge) in Hits(anim))
            {
                // (No motion value: a marker, not a hit.)
                if (!(_src.Judge(w.Variation, judge) is Judged got) || got.Damage <= 0.0)
                {
                    continue;
                }
                bool left = LeftHanded(name, judge, got.LeftHand);
                // The body's points are each their own limb, the weapons' go by thousands.
                bool body = Eldenheim.Maker.Source.Limb(got.Anchor) != 0;
                (bool, int, int) key = (left, body ? 1 : 0, body ? got.Anchor : Py.FloorDiv(got.Anchor, 1000));
                Blow same = spins ? null : blows.FindLast(b => b.Key.Equals(key) && from <= b.To);
                if (same != null)
                {
                    same.To = Math.Max(same.To, to);
                }
                else
                {
                    blows.Add(new Blow { Key = key, From = from, To = to, Values = got, Left = left });
                }
            }
            foreach (Blow b in blows)
            {
                d.Hits.Add(Hit(b.From, b.To, b.Values, _src.Strike(file, id, b.From, b.To, b.Left, w.Blade, b.Values.Anchor), 0));
            }
            d.Stamina = blows.Count > 0 ? blows[0].Values.Cost : 0.0;
        }

        /// <summary>
        /// The Smithscript weapons throw themselves: each throw is a hit of its own, flagged with its hand. The
        /// Spear's and Axe's throwing heavies only throw; the Hammer's spin first; every Dagger attack throws.
        /// </summary>
        private void Throws(ActionDef d, string name, string file, int id, Weapon w, AnimEvents anim)
        {
            foreach ((double from, double to, int judge, int hand) in Bullets(anim))
            {
                Judged got = _src.ThrowJudge(w.Variation, judge);
                if (got == null || got.Damage <= 0.0)
                {
                    // No row: an estimate, a charged throw hitting harder by as much as the moveset's own charged
                    // swing does (the class's second heavy). After a swing it costs nothing more.
                    double boost = 1.0;
                    if (name.EndsWith("Charge"))
                    {
                        double charged = Damage(w, id + 10), quick = Damage(w, id + 15);
                        boost = charged > 0.0 && quick > 0.0 ? charged / quick : 1.0;
                    }
                    got = new Judged { Cost = d.Hits.Count > 0 ? 0.0 : 20.0, Damage = 1.3 * boost, GuardDamage = 1.0, Stop = 0.08 };
                }
                d.Hits.Add(Hit(from, to, got, _src.Blade(file, id, from, to, hand == 2, w.Blade), hand));
                d.Stamina = d.Hits.Count == 1 ? got.Cost : d.Stamina;
            }
        }

        private double Damage(Weapon w, int id) => !(_src.Anim(w.BaseFile, id) is AnimEvents anim) ? 0.0 :
            Py.Sum(Hits(anim).Select(h => _src.Judge(w.Variation, h.Judge)).Where(j => j != null).Select(j => j.Damage).ToArray());

        /// <summary>A bow's or crossbow's shots: one hit a frame (Fan Shot's eight leave together). Eldenheim fires the arrows and gives them their damage.</summary>
        private void Arrows(ActionDef d, string name, string file, int id, Weapon w, AnimEvents anim, int by)
        {
            d.Hits.Clear();
            if (Starts(name, "Reload"))
            {
                return;
            }
            foreach (double start in Bullets(anim).Select(b => b.From).Distinct())
            {
                d.Hits.Add(Hit(start, start + 2.0, new Judged { Damage = 1.0, GuardDamage = 1.0 }, _src.Blade(file, id, start, start + 2.0, by == 2, w.Blade), by));
            }
        }

        // ---- the rest ----

        /// <summary>When a grip or weapon change takes effect in its reach.</summary>
        public double Applies(int id) => _src.Anim("a00", id).Events.First(e => e.Type == SetStyle || e.Type == SwitchWeapon).From;

        /// <summary>When a light attack may cut into a grip or weapon change's settle.</summary>
        public double Free(int id) => First(_src.Anim("a00", id), CancelHand);

        public int Length(int id) => _src.Animation(_src.HkxName("a00", id)).Frames;

        /// <summary>The starting class's most health and stamina: a Vagabond's vigor and endurance.</summary>
        public (int Health, int Stamina) Vitals()
        {
            Blob stats = _src.Param("CharaInitParam")[3000];
            var graphs = _src.Param("CalcCorrectGraph");
            return ((int)Curve(graphs[100], stats.U8(0xC2)), (int)Curve(graphs[104], stats.U8(0xC4)));
        }

        /// <summary>Five (stat, value) knots, with an exponent shaping each span (negative ones curve the other way).</summary>
        private static double Curve(Blob d, double stat)
        {
            for (int i = 0; i < 4; i++)
            {
                double from = d.F32(i * 4), to = d.F32(i * 4 + 4), low = d.F32(20 + i * 4), high = d.F32(24 + i * 4), shape = d.F32(40 + i * 4);
                if (stat <= to)
                {
                    double t = Math.Max(0.0, (stat - from) / (to - from));
                    t = shape > 0 ? Math.Pow(t, shape) : 1 - Math.Pow(1 - t, -shape);
                    return low + (high - low) * t;
                }
            }
            return d.F32(36);
        }
    }
}
