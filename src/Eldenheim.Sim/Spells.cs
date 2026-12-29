using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Eldenheim.Sim
{
    /// <summary>A row of one of the game's tables: read by where a value is in it (Smithbox's definitions say).</summary>
    public class Row
    {
        private byte[] _d;

        internal T Read<T>(BinaryReader r) where T : Row
        {
            _d = r.ReadBytes(r.ReadInt32());
            return (T)this;
        }

        /// <summary>One that is in no table, of these values.</summary>
        internal T Make<T>(params (int At, int Value)[] values) where T : Row
        {
            _d = new byte[256];
            foreach ((int at, int value) in values)
            {
                BitConverter.GetBytes(value).CopyTo(_d, at);
            }
            return (T)this;
        }

        public int I32(int at) => BitConverter.ToInt32(_d, at);
        public float F32(int at) => BitConverter.ToSingle(_d, at);
        public int I16(int at) => BitConverter.ToInt16(_d, at);
        public int U16(int at) => BitConverter.ToUInt16(_d, at);
        public int U8(int at) => _d[at];
        public int I8(int at) => (sbyte)_d[at];
        public bool Bit(int at, int bit) => (_d[at] >> bit & 1) != 0;
        public int Bits(int at, int first, int count) => _d[at] >> first & (1 << count) - 1;
    }

    /// <summary>A sorcery or an incantation (Magic.param).</summary>
    public sealed class Spell : Row
    {
        public int Id, Order;
        public bool Sorcery;
        public string Name, Line, Text;

        public byte Motion => (byte)U8(0x29);
        public int Fp => I16(0x10);
        public int Stamina => I16(0x12);
        /// <summary>One that brings frostbite: how long Valheim's frost of it lasts (s), a second for every 5 FP.</summary>
        public float Frost => F.Clamp(Fp / 5f, 2f, 10f);
        /// <summary>The stronger version's own (0: it has none), and each turn's of one held on.</summary>
        public int FpMore => I16(0x5C);
        public int StaminaMore => I16(0x5E);
        /// <summary>How many memory slots it takes.</summary>
        public int Slots => U8(0x21);
        public int CastEffect => I32(0x34);
        public int FireEffect => I32(0x38);
        public int HitEffect => I32(0x3C);

        private static readonly int[] Kinds = { 0x1E, 0x20, 0x27, 0x2B, 0x49, 0x61, 0x64, 0x65, 0x66, 0x67 }, Ids = { 0x68, 0x6C, 0x70, 0x78, 0x7C, 0x80, 0x84, 0x88, 0x8C, 0x90 };
        public const int Strike = 0, Shot = 1, Lasting = 2;

        /// <summary>What its cast's nth is (Strike: an attack of the hand, Shot: a bullet, Lasting: an effect on the caster) and its row; how it is paid: 0 the spell's price, 1 the stronger one's, 2 not.</summary>
        public (int Kind, int Row, int Pay) Part(int n) => n < 0 || n >= 10 ? (Shot, 0, 2) : (U8(Kinds[n]), I32(Ids[n]), U8(0x94 + n));

        /// <summary>For the weapon in the other hand (or, its second, the shield).</summary>
        public bool Enchants => Bit(0x31, 2) || Bit(0x31, 3);
    }

    /// <summary>What an animation does at a time: Type as the game numbers them (64 casts, 96-123 effects, 66 and 67 lasting effects, 0 flags...).</summary>
    public struct CastEvent
    {
        public int Type;
        public float From, To;
        public byte[] Params;

        public int I32(int at) => BitConverter.ToInt32(Params, at);
        public int I16(int at) => BitConverter.ToInt16(Params, at);
    }

    /// <summary>A cast's animation's events, and the way of the bones only its effects use.</summary>
    public sealed class CastInfo
    {
        public CastEvent[] Events;
        /// <summary>From when the wind-up goes on to the cast; without, and for a cast that is held on, its last frame.</summary>
        public float Next;
        /// <summary>The frames its legs are its own, not the walk's.</summary>
        public float StandFrom = Consts.NEVER, StandTo;
        /// <summary>From when another spell may be cast (flag 29): the follow-up's window opens here, long before a weapon's attack may.</summary>
        public float Again = Consts.NEVER;
        /// <summary>The frames gravity doesn't pull (a spell cast on wings), from the first; 0: the cast doesn't say.</summary>
        public float Hovers;
        public string[] Bones = new string[0];
        /// <summary>For each frame, each bone's place (3) and turn (4), in the game's own axes.</summary>
        public float[][] Tracks = new float[0][];

        /// <summary>How much of the caster is to be seen at a frame, 0 to 1 (event 193): in Rennala's, Ranni's and Rellana's moons none while they are held up.</summary>
        public float Seen(float frame)
        {
            foreach (CastEvent e in Events)
            {
                if (e.Type == 193 && frame >= e.From && frame < e.To)
                {
                    float from = BitConverter.ToSingle(e.Params, 0), to = BitConverter.ToSingle(e.Params, 4);
                    return from + (to - from) * Math.Min(1f, (frame - e.From) / (e.To - e.From));
                }
            }
            return 1f;
        }
    }

    /// <summary>A point on a body or a weapon that effects and bullets come from, from its bone (null: the ground under the body), in the game's own axes.</summary>
    public struct FxPoint
    {
        public string Bone;
        public Vec3 At, Forward, Up;
    }

    public sealed class Catalyst
    {
        public int Id;
        public bool Staff;
        public string Name, Model;
        /// <summary>The effect it always has (a seal's sign), at which of its points; 0 or less none.</summary>
        public int Effect, EffectAt;
        public Dictionary<int, FxPoint> Points;
    }

    /// <summary>The spells' data (spells.bin, SpellFiles in Eldenheim.Maker).</summary>
    public static class Spells
    {
        /// <summary>How much higher (m) the casts with both hands are to be played: their hips are that much lower than the same casts' with one, feet and all.</summary>
        public const float TwoHandLift = 0.67f;
        /// <summary>The motions whose casts with one hand put the other hand's armament away (event 712 of their animations).</summary>
        private static readonly HashSet<byte> PutAway = new HashSet<byte>
        {
            0, 5, 6, 7, 14, 15, 22, 24, 48, 50, 51, 54, 55, 56, 57, 58, 60, 67, 71, 74, 81, 82, 86, 87, 88, 89, 90, 91, 98,
            102, 105, 115, 116, 120, 121, 123, 128, 129, 130, 131, 133, 134, 135, 136, 137, 144, 146, 147, 150, 152, 156, 157, 159, 161,
        };
        /// <summary>Whether this is such a cast of the left (or the right) hand.</summary>
        public static bool PutsAway(ActionId cast, bool left) => cast.Tag == ActionTag.Cast && cast.B == (left ? 1 : 0) && PutAway.Contains(cast.A);
        /// <summary>Left out. Against holy damage, which no creature of Valheim deals: Divine Fortification, Lord's Divine Fortification. For what
        /// Valheim lacks or has its own way: Lucidity, Order Healing, Bestial Constitution, Dragonbolt Blessing, Vyke's Dragonbolt. As asked: Inescapable Frenzy.</summary>
        private static readonly int[] Needless = { 6480, 6490, 4480, 6780, 6850, 6971, 6970, 7300 };
        /// <summary>The motion of the casts that fail.</summary>
        public const byte CantCast = 255;
        /// <summary>The Starlight Shards, an item: using them goes as a spell that has this motion, no price and no shot, and is in no list of spells. What they bring (an effect), and the motion's event at which they are used up.</summary>
        public const int Shards = 1290, ShardsStatus = 501290, UsedUp = 65;
        public const byte Uses = 254;
        /// <summary>What Elden Ring's classes begin with: the Astrologer's Glintstone Pebble and Arc, the Prophet's Heal and Catch Flame, the Confessor's Urgent Heal and Assassin's Approach, the Prisoner's Magic Glintblade.</summary>
        public static readonly int[] OfClasses = { 4000, 4070, 6421, 6000, 6420, 6510, 4390 };

        public static readonly Dictionary<int, Spell> All = new Dictionary<int, Spell>();
        /// <summary>In the game's own order.</summary>
        public static Spell[] Ordered = new Spell[0];
        public static readonly Dictionary<int, Row> Bullets = new Dictionary<int, Row>(), Attacks = new Dictionary<int, Row>(), Lasting = new Dictionary<int, Row>(),
            Looks = new Dictionary<int, Row>(), Behaviours = new Dictionary<int, Row>();
        private static readonly Dictionary<int, CastInfo> Casts = new Dictionary<int, CastInfo>();
        public static readonly Dictionary<int, List<FxPoint>> Body = new Dictionary<int, List<FxPoint>>();
        public static Catalyst[] Catalysts = new Catalyst[0];

        /// <summary>The spells of a character's list ("4000,6421") that there are and that this many memory slots have room for (below 0: any number); the others wait in the list.</summary>
        public static Spell[] Carried(string ids, int room)
        {
            int used = 0;
            return ids.Split(',').Select(id => Array.Find(Ordered, s => s.Id.ToString() == id)).Where(s => s != null).Where(s => (used += s.Slots) <= room || room < 0).ToArray();
        }

        public static Spell Get(int id) => All.TryGetValue(id, out Spell s) ? s : null;
        public static CastInfo Cast(ActionId id) => Casts.TryGetValue(id.Key, out CastInfo c) ? c : null;
        /// <summary>All the casts of a motion: of either hand or both, on the ground and in the air.</summary>
        public static IEnumerable<CastInfo> CastsOf(byte motion) => Casts.Where(c => (c.Key >> 16 & 255) == motion).Select(c => c.Value);
        public static ActionId CastId(byte motion, int hand, int part) => new ActionId(ActionTag.Cast, motion, (byte)hand, (byte)part);

        /// <summary>Whether an attack does damage of any kind.</summary>
        public static bool Hurts(int attack) => Attacks.TryGetValue(attack, out Row a) && a.U16(0x50) + a.U16(0x52) + a.U16(0x54) + a.U16(0x56) + a.U16(0x188) > 0;

        /// <summary>The first of a spell's bullets that hurts, with its attack: it may be of any part, the first ones only to be seen (Magic Glintblade's); nulls: none does.</summary>
        public static (Row Bullet, Row Attack) Blow(Spell s)
        {
            for (int n = 0; s != null && n < 10; n++)
            {
                (int kind, int id, int _) = s.Part(n);
                for (int far = 0; kind == Spell.Shot && far < 10 && Bullets.TryGetValue(id, out Row b); id = b.I32(0x68), far++)
                {
                    if (Hurts(b.I32(0)))
                    {
                        return (b, Attacks[b.I32(0)]);
                    }
                }
            }
            return (null, null);
        }

        /// <summary>What an effect that strikes by itself lets go (its row's number at 0x98): the last of its shots that hurts, the one that flies (a glintblade waits as another), with its attack.</summary>
        public static (Row Bullet, Row Attack)? Judged(int judge)
        {
            (Row, Row)? found = null;
            int id = Behaviours.TryGetValue(judge, out Row of) && of.U8(9) == 1 ? of.I32(0xC) : 0;
            for (int far = 0; far < 10 && Bullets.TryGetValue(id, out Row b); id = b.I32(0x68), far++)
            {
                found = Hurts(b.I32(0)) ? (b, Attacks[b.I32(0)]) : found;
            }
            return found;
        }

        /// <summary>Whom an effect is for, of those its shot or blow reaches: 1 enemies, 2 allies, 4 the caster.</summary>
        private static int For(Row effect) => effect.Bits(0x16C, 0, 3);

        /// <summary>
        /// Which of the game's groups an effect is of (spCategory), of which one lasts at a time, the newest: a body's (151), an aura (160), a slow healing (161), an armament's (162),
        /// a shield's (163), quiet steps (154), what weakens (157), a poison, a rot, a frostbite. Those under 100 go with anything: Law of Causality, Unseen Form, Mantle of Thorns, Starlight (20).
        /// </summary>
        public static int Group(Row effect) => effect.U16(0x13E);

        /// <summary>Whether an effect ends another that lasts. (Above 1000 are what blows bring on enemies: there one spell may bring several of a group at once.)</summary>
        public static bool Ends(Row effect, Row other, bool sameSpell) =>
            effect != other && Group(effect) >= 100 && Group(effect) == Group(other) && (!sameSpell || Group(effect) < 1000);

        public static bool IsFor(Row effect, int whom) => (For(effect) & whom) != 0;

        /// <summary>
        /// The effects a spell brings, as its casting and its shots do and not as they hurt, each with whom it is for (bits: 1 enemies, 2 allies, 4 the caster).
        /// Of one that lasts no time, what it brings on in turn too.
        /// </summary>
        public static Dictionary<int, int> Brings(Spell s)
        {
            var all = new Dictionary<int, int>();
            var seen = new HashSet<int>();
            void Add(int id, int on)
            {
                on = Lasting.TryGetValue(id, out Row first) ? on & For(first) : 0;
                if (on == 0)
                {
                    return;
                }
                for (int far = 0; far < 5 && Lasting.TryGetValue(id, out Row e); far++)
                {
                    all[id] = on | (all.TryGetValue(id, out int had) ? had : 0);
                    id = e.F32(8) == 0f ? e.I32(0x124) : 0;
                }
            }
            void Blow(int id, int on)
            {
                for (int i = 0; i < 5 && Attacks.TryGetValue(id, out Row a); i++)
                {
                    Add(a.I32(0x18 + 4 * i), on);
                }
            }
            void Shot(int id)
            {
                if (!seen.Add(id) || !Bullets.TryGetValue(id, out Row b))
                {
                    return;
                }
                int on = Attacks.TryGetValue(b.I32(0), out Row a) ? a.Bits(0x81, 0, 3) : 1;
                Add(b.I32(0x60), 4);
                Blow(b.I32(0), on);
                for (int i = 0; i < 5; i++)
                {
                    Add(b.I32(0x6C + 4 * i), on);
                }
                Shot(b.I32(0x68));
                Shot(b.I32(0xAC));
            }
            for (int n = 0; n < 10; n++)
            {
                (int kind, int id, int _) = s.Part(n);
                if (kind == Spell.Lasting)
                {
                    Add(id, 4);
                }
                else if (kind == Spell.Shot)
                {
                    Shot(id);
                }
                else
                {
                    Blow(id, 1);
                }
            }
            return all;
        }

        /// <summary>What a coat adds to its weapon's blows, for a weapon of 250: physical, magic, fire, lightning, holy.</summary>
        public static float[] Adds(Row coat) => new float[] { coat.I32(0x58), coat.I32(0x5C), coat.I32(0x60), coat.I32(0x64), coat.I32(0x1E4) };

        public static void Clear()
        {
            All.Clear();
            Ordered = new Spell[0];
            Catalysts = new Catalyst[0];
        }

        /// <summary>After ErData's own load, which its actions join.</summary>
        public static void Load(byte[] data)
        {
            Clear();
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "EHSP" || r.ReadInt32() != 2)
                {
                    throw new IOException("not a spells.bin of version 2");
                }
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var s = new Spell { Id = r.ReadInt32(), Sorcery = r.ReadBoolean(), Order = r.ReadInt32(), Name = Str(r), Line = Str(r), Text = Str(r) };
                    All[s.Id] = s.Read<Spell>(r);
                }
                Ordered = All.Values.Where(s => !Needless.Contains(s.Id)).OrderBy(s => !s.Sorcery).ThenBy(s => s.Order).ThenBy(s => s.Id).ToArray();
                All[Shards] = new Spell { Id = Shards, Name = "Starlight Shards", Line = "Eitr comes back little by little." }.Make<Spell>((0x29, Uses), (0x34, 302220), (0x38, 302221));
                foreach (Dictionary<int, Row> table in new[] { Bullets, Attacks, Lasting, Looks, Behaviours })
                {
                    table.Clear();
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        table[r.ReadInt32()] = new Row().Read<Row>(r);
                    }
                }
                Casts.Clear();
                foreach (ActionId id in ErData.ReadCasts(r, data))
                {
                    CastInfo c = Casts[id.Key] = ReadCast(r, id.Def().Total);
                    foreach (CastEvent e in c.Events.Where(e => id.A == Uses && e.Type == 114))
                    {
                        e.Params[13] = 0;  // (the item's own effects, as a spell's are told of)
                    }
                    for (int i = 0; id.B == 2 && i < c.Bones.Length; i++)
                    {
                        // (Not one that stays on the ground.)
                        if (c.Tracks.Length > 0 && c.Tracks.Min(t => t[i * 7 + 1]) < -0.3f)
                        {
                            Array.ForEach(c.Tracks, t => t[i * 7 + 1] += TwoHandLift);
                        }
                    }
                }
                Body.Clear();
                foreach ((int id, FxPoint p) in Points(r))
                {
                    if (!Body.TryGetValue(id, out List<FxPoint> same))
                    {
                        Body[id] = same = new List<FxPoint>();
                    }
                    same.Add(p);
                }
                Catalysts = new Catalyst[r.ReadInt32()];
                for (int i = 0; i < Catalysts.Length; i++)
                {
                    Catalyst c = Catalysts[i] = new Catalyst { Id = r.ReadInt32(), Name = Str(r), Model = Str(r), Effect = r.ReadInt32(), EffectAt = r.ReadInt32(), Points = new Dictionary<int, FxPoint>() };
                    c.Staff = c.Id < 34000000;
                    foreach ((int id, FxPoint p) in Points(r))
                    {
                        c.Points[id] = p;
                    }
                }
            }
        }

        private static CastInfo ReadCast(BinaryReader r, float total)
        {
            var c = new CastInfo { Events = new CastEvent[r.ReadInt32()], Next = total - Consts.DF };
            for (int i = 0; i < c.Events.Length; i++)
            {
                CastEvent e = c.Events[i] = new CastEvent { Type = r.ReadInt16(), From = r.ReadSingle(), To = r.ReadSingle(), Params = r.ReadBytes(16) };
                if (e.Type == 300)
                {
                    c.Next = e.From;
                }
                else if (e.Type == 0 && e.I32(0) == 89)
                {
                    c.StandFrom = F.Min(c.StandFrom, e.From);
                    c.StandTo = F.Max(c.StandTo, e.To);
                }
                else if (e.Type == 0 && e.I32(0) == 29)
                {
                    c.Again = F.Min(c.Again, e.From);
                }
                else if (e.Type == 67 && e.I32(0) == 35 || e.Type == 66 && e.I32(0) == 35)
                {
                    c.Hovers = F.Max(c.Hovers, e.To);
                }
            }
            c.Bones = new string[r.ReadByte()];
            if (c.Bones.Length > 0)
            {
                c.Tracks = new float[r.ReadInt32()][];
                for (int i = 0; i < c.Bones.Length; i++)
                {
                    c.Bones[i] = Str(r);
                }
                for (int i = 0; i < c.Tracks.Length; i++)
                {
                    float[] row = c.Tracks[i] = new float[c.Bones.Length * 7];
                    for (int k = 0; k < row.Length; k++)
                    {
                        row[k] = r.ReadSingle();
                    }
                }
            }
            return c;
        }

        private static List<(int, FxPoint)> Points(BinaryReader r)
        {
            var points = new List<(int, FxPoint)>();
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                int id = r.ReadInt16();
                string bone = Str(r);
                Vec3 V() => new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                points.Add((id, new FxPoint { Bone = bone == "" ? null : bone, At = V(), Forward = V(), Up = V() }));
            }
            return points;
        }

        internal static string Str(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
    }
}
