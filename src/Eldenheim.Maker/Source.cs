using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Eldenheim.Maker
{
    /// <summary>A weapon class, from its EquipParamWeapon row.</summary>
    internal sealed class Weapon
    {
        public string Name, BaseFile, File;
        public int Category, Variation, Attack, StanceOne, StanceTwo, Style, SkillRow;
        public double Weight;
        public (V3 A, V3 B) Blade;
    }

    /// <summary>A blow's values, from its BehaviorParam and AtkParam (or Bullet) rows.</summary>
    internal sealed class Judged
    {
        public double Cost, Damage, GuardDamage, Stop;
        public bool LeftHand;
        public int Anchor = -1;
    }

    /// <summary>The game files the data is made from, and lookups in them (extract.py's Source).</summary>
    internal sealed class Source
    {
        private const int FirstSkillJudge = 3000;

        public Skeleton Skeleton { get; private set; }
        public readonly Dictionary<string, Blob> Hkx = new Dictionary<string, Blob>();
        public readonly SortedDictionary<int, Blob> Weapons, Arts, Gems;
        private readonly Dictionary<string, Blob> _taeRaw = new Dictionary<string, Blob>(), _params;
        private readonly Dictionary<string, Dictionary<int, AnimEvents>> _tae = new Dictionary<string, Dictionary<int, AnimEvents>>();
        private readonly SortedDictionary<int, Blob> _behaviour, _attack, _bullets;

        /// <summary>A unique skill's own variation (its weapon's); 0 for Ashes of War.</summary>
        public int SkillVariation;

        // Poses of the bones hits are placed by, per clip and frame.
        private static readonly string[] StrikingBones = { "L_Weapon", "R_Weapon", "R_Forearm", "R_Hand", "L_Forearm", "L_Hand", "R_Calf", "R_Toe0", "L_Calf", "L_Toe0" };
        private int[] _chain, _bone;
        private HashSet<int> _wanted;
        private readonly Dictionary<(string, int), Bone[]> _poses = new Dictionary<(string, int), Bone[]>();
        private string _lastName;
        private Animation _last;

        /// <summary>The weapon and skill tables; the animations are LoadAnimations', which take far more memory.</summary>
        public Source(Archives archives)
        {
            _params = archives.Regulation();
            _behaviour = Param("BehaviorParam_PC");
            _attack = Param("AtkParam_Pc");
            _bullets = Param("Bullet");
            Weapons = Param("EquipParamWeapon");
            Arts = Param("SwordArtsParam");
            Gems = Param("EquipParamGem");
        }

        public void LoadAnimations(Archives archives)
        {
            string[] packs = new[] { "c0000" }.Concat(Tables.Packs).ToArray();
            var files = new List<Packed>[packs.Length];
            Parallel.For(0, packs.Length, i =>
                files[i] = Archives.Bnd4(archives.Unpack(archives.ReadFile("/chr/" + packs[i] + ".anibnd.dcx", last: true))));
            for (int i = 0; i < packs.Length; i++)
            {
                foreach (Packed f in files[i])
                {
                    bool tae = f.Name.EndsWith(".tae");
                    if (i == 0 && f.Name.EndsWith("Skeleton.hkx"))
                    {
                        Skeleton = new Skeleton(f.Data);
                    }
                    Dictionary<string, Blob> into = tae ? _taeRaw : i > 0 && f.Name.EndsWith(".hkx") ? Hkx : null;
                    if (into != null && !into.ContainsKey(f.Stem))
                    {
                        into[f.Stem] = f.Data;
                    }
                }
            }
            _bone = StrikingBones.Select(Skeleton.Index).ToArray();
            _chain = Skeleton.Chain(_bone);
            _wanted = new HashSet<int>(_chain);
        }

        public SortedDictionary<int, Blob> Param(string name) =>
            _params.TryGetValue(name + ".param", out Blob d) ? Archives.Rows(d) : throw new InvalidDataException("no " + name + " in regulation.bin");

        // ---- animations ----

        /// <summary>A TAE file's own animations ("a23").</summary>
        private Dictionary<int, AnimEvents> Table(string file)
        {
            if (!_tae.TryGetValue(file, out Dictionary<int, AnimEvents> t))
            {
                _tae[file] = t = _taeRaw.TryGetValue(file, out Blob d) ? Tae.Parse(d) : new Dictionary<int, AnimEvents>();
            }
            return t;
        }

        public static string ClipName(string file, int id) => ClipName(int.Parse(file.Substring(1)), id);

        private static string ClipName(int category, int id) => $"a{category:000}_{id:000000}";

        /// <summary>The end of an animation's import chain (which can cross files).</summary>
        private (string File, int Id, AnimEvents Anim) Imported(string file, int id)
        {
            Table(file).TryGetValue(id, out AnimEvents anim);
            for (int i = 0; i < 4 && anim != null && anim.ImportFrom >= 0; i++)
            {
                string next = "a" + anim.ImportFrom / 1000000;
                if (!Table(next).TryGetValue(anim.ImportFrom % 1000000, out AnimEvents found))
                {
                    break;
                }
                (file, id, anim) = (next, anim.ImportFrom % 1000000, found);
            }
            return (file, id, anim);
        }

        /// <summary>The animation whose events apply, or null.</summary>
        public AnimEvents Anim(string file, int id) => Imported(file, id).Anim;

        /// <summary>
        /// The HKX an animation plays: the one it borrows, its own or the imported one's; null without. (Some that borrow have an unused
        /// one of their own too, which their events don't fit: the great hammers' guard counters struck behind the player.)
        /// </summary>
        public string HkxName(string file, int id)
        {
            string Borrowed(AnimEvents a) => a != null && a.HkxFrom >= 0 && Hkx.ContainsKey(ClipName(a.HkxFrom / 1000000, a.HkxFrom % 1000000))
                ? ClipName(a.HkxFrom / 1000000, a.HkxFrom % 1000000) : null;
            Table(file).TryGetValue(id, out AnimEvents entry);
            if (Borrowed(entry) is string first)
            {
                return first;
            }
            string own = ClipName(file, id);
            if (Hkx.ContainsKey(own))
            {
                return own;
            }
            (string from, int target, AnimEvents anim) = Imported(file, id);
            if (Hkx.ContainsKey(ClipName(from, target)))
            {
                return ClipName(from, target);
            }
            return Borrowed(anim);
        }

        public bool Has(string file, int id) => Anim(file, id) != null && HkxName(file, id) != null;

        public Animation Animation(string hkx)
        {
            if (_lastName != hkx)
            {
                _last = new Animation(Hkx[hkx]);
                _lastName = hkx;
            }
            return _last;
        }

        /// <summary>The root's way: left, up, forward, a step each 1/30 s.</summary>
        public V3[] Motion(string file, int id)
        {
            string name = HkxName(file, id);
            V3[] samples = new Tagfile(Hkx[name]).RootMotion();
            // Without a reference frame it stays in place, as long as its animation.
            return samples != null ? samples.Select(s => new V3(s.X, s.Y, -s.Z)).ToArray() : new V3[Animation(name).Frames + 1];
        }

        /// <summary>How many frames the animation blends in over.</summary>
        public double Blend(string file, int id)
        {
            Event e = Anim(file, id)?.Events.FirstOrDefault(v => v.Type == 16);
            return e != null ? e.End * 30.0 : 4.0;
        }

        private Bone[] Pose(string hkx, int frame)
        {
            if (!_poses.TryGetValue((hkx, frame), out Bone[] kept))
            {
                var pose = (Bone[])Skeleton.Rest.Clone();
                Animation(hkx).Sample(frame, _wanted, pose);
                Skeleton.ToModel(_chain, pose);
                _poses[(hkx, frame)] = kept = _bone.Select(b => pose[b]).ToArray();
            }
            return kept;
        }

        private Bone[][] Poses(string file, int id, double start, double end)
        {
            string hkx = HkxName(file, id);
            return Enumerable.Range((int)start, (int)Math.Ceiling(end) - (int)start + 1).Select(f => Pose(hkx, f)).ToArray();
        }

        /// <summary>The weapon's striking line on each frame of a hit window: its two ends, in the character's space.</summary>
        public double[][] Blade(string file, int id, double start, double end, bool left, (V3 A, V3 B) line) =>
            Poses(file, id, start, end).Select(pose =>
            {
                Bone b = pose[left ? 0 : 1];
                V3 across = b.Rot.Rotate(new V3(1, 0, 0)), along = b.Rot.Rotate(new V3(0, 1, 0));
                if (left)
                {
                    // The left-hand bone is the right one mirrored: its tip is the other way.
                    along = new V3(-along.X, -along.Y, -along.Z);
                }
                var row = new double[6];
                for (int i = 0; i < 2; i++)
                {
                    V3 p = i == 0 ? line.A : line.B;
                    row[i * 3] = b.Pos.X + across.X * p.X + along.X * p.Y;
                    row[i * 3 + 1] = b.Pos.Y + across.Y * p.X + along.Y * p.Y;
                    row[i * 3 + 2] = -(b.Pos.Z + across.Z * p.X + along.Z * p.Y);
                }
                return row;
            }).ToArray();

        /// <summary>The hand or foot a body point of the hand-to-hand arts' is on (extract.py's LIMBS), 0 none.</summary>
        public static int Limb(int anchor) => anchor == 1 || anchor == 2 ? 2 : anchor == 5 || anchor == 6 ? 6 : 0;

        /// <summary>
        /// A hit's striking line: the weapon's, or for the body's points the limb's (from midway to just past its
        /// end), of the two sides' the one whose end goes furthest through the window.
        /// </summary>
        public double[][] Strike(string file, int id, double start, double end, bool left, (V3 A, V3 B) line, int anchor)
        {
            int limb = Limb(anchor);
            if (limb == 0)
            {
                return Blade(file, id, start, end, left, line);
            }
            double past = limb == 2 ? 0.12 : 0.06, furthest = -1.0;
            Bone[][] poses = Poses(file, id, start, end);
            double[][] best = null;
            for (int side = limb; side < limb + 4; side += 2)
            {
                double[][] rows = poses.Select(pose =>
                {
                    V3 a = pose[side].Pos, b = pose[side + 1].Pos, d = new V3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                    double n = Math.Max(Math.Sqrt(Py.Sum(d.X * d.X, d.Y * d.Y, d.Z * d.Z)), 1e-6);
                    return new[]
                    {
                        (a.X + b.X) / 2, (a.Y + b.Y) / 2, -((a.Z + b.Z) / 2),
                        b.X + d.X / n * past, b.Y + d.Y / n * past, -(b.Z + d.Z / n * past),
                    };
                }).ToArray();
                double travel = Py.Sum(rows.Skip(1).Select((r, i) => Math.Sqrt(Py.Sum(
                    Math.Pow(r[3] - rows[i][3], 2), Math.Pow(r[4] - rows[i][4], 2), Math.Pow(r[5] - rows[i][5], 2)))).ToArray());
                if (travel > furthest)
                {
                    (best, furthest) = (rows, travel);
                }
            }
            return best;
        }

        // ---- weapons and blows ----

        public Weapon Weapon(int row)
        {
            Blob d = Weapons[row];
            return new Weapon
            {
                Category = d.U8(0xE7),
                Variation = d.I32(0x04),
                Attack = d.U16(0xC8),
                Weight = d.F32(0x10),
                // (The Hand Ballista is only shot two-handed in Elden Ring; one-handed here it's held as a crossbow.)
                StanceOne = row == 44000000 ? 0 : d.U8(0xF0),
                StanceTwo = d.U8(0xF1),
                Style = d.U16(0xEE),
                SkillRow = d.I32(408),
            };
        }

        private Blob? Behaviour(int variation, int judge)
        {
            // Weapons without their own rows fall back to their class's. Skills' judges (3000 on) have rows by thousands.
            int[] rows = judge >= FirstSkillJudge
                ? new[] { judge / 1000 * 100000000 + judge % 1000, judge / 1000 * 100000000 + SkillVariation * 1000 + judge % 1000 }
                : new[] { 100000000 + variation * 1000 + judge, 100000000 + Py.FloorDiv(variation, 100) * 100000 + judge };
            foreach (int row in rows)
            {
                if (_behaviour.TryGetValue(row, out Blob d))
                {
                    return d;
                }
            }
            return null;
        }

        private static ushort[] FlatDamage(Blob attack) =>
            Enumerable.Range(0, 4).Select(i => attack.U16(0x50 + i * 2)).Where(v => v != 0xFFFF).ToArray();

        /// <summary>A blow's values; null without a behaviour row.</summary>
        public Judged Judge(int variation, int judge)
        {
            if (!(Behaviour(variation, judge) is Blob row) || !_attack.TryGetValue(row.I32(0x0C), out Blob attack))
            {
                return null;
            }
            return Values(row, attack, judge, cap: 300, anchor: attack.I16(0x2C));
        }

        /// <summary>As Judge, for a thrown weapon or a bullet: through its Bullet row's attack.</summary>
        public Judged ThrowJudge(int variation, int judge)
        {
            if (!(Behaviour(variation, judge) is Blob row) || row.U8(0x09) != 1)
            {
                return null;
            }
            // A bullet that only waits strikes through the one it makes (HitBulletID): the first with an attack.
            int id = row.I32(0x0C);
            for (int i = 0; i <= 8; i++)
            {
                if (i > 0 && id <= 100 || !_bullets.TryGetValue(id, out Blob bullet))
                {
                    return null;
                }
                int hit = bullet.I32(0x00);
                if (_attack.TryGetValue(hit != 0 ? hit : -1, out Blob attack))
                {
                    return Values(row, attack, judge, cap: int.MaxValue, anchor: -1);
                }
                id = bullet.I32(0x68);
            }
            return null;
        }

        private static Judged Values(Blob row, Blob attack, int judge, int cap, int anchor)
        {
            int damage = attack.U16(0x3E), guard = attack.U16(0x46);
            if (judge >= FirstSkillJudge && damage == 0)
            {
                // A skill's attack of flat values where the weapon's have corrections, read as one; its stagger is
                // capped at 3x, the heaviest weapon blow's, unless it's a bullet's.
                ushort[] flat = FlatDamage(attack);
                int stagger = attack.U16(0x58);
                damage = flat.Length > 0 ? flat.Max() : 0;
                guard = guard != 0 ? guard : stagger != 0xFFFF ? Math.Min(stagger, cap) : 100;
            }
            // Points 10000 to 10999 are on the left-hand weapon.
            return new Judged
            {
                Cost = row.I32(0x14), Damage = damage / 100.0, GuardDamage = guard / 100.0, Stop = attack.F32(0x14),
                LeftHand = anchor >= 10000 && anchor < 11000, Anchor = anchor,
            };
        }
    }
}
