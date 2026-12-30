using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Eldenheim.Fx;

namespace Eldenheim.Maker
{
    /// <summary>
    /// Writes everything the spells need into a folder of their own: spells.bin (read by Eldenheim.Sim's Spells), their
    /// casting animations, effects, sounds and icons, and the catalysts' models.
    /// </summary>
    internal static class SpellFiles
    {
        private const int Version = 2, CastTag = 17;  // ActionTag.Cast

        // Rows' fields, by where they are (Smithbox's definitions).
        private const int Motion = 0x29, GoodsIcon = 0x30, GoodsType = 0x3E, WeaponModel = 0xBC, WeaponIcon = 0xBE, WeaponEffect = 0x1D4, WeaponEffectPoint = 0x1E4;
        private static readonly int[] MagicEffects = { 0x34, 0x38, 0x3C }, MagicCategories = { 0x1E, 0x20, 0x27, 0x2B, 0x49, 0x61, 0x64, 0x65, 0x66, 0x67 },
            MagicRefs = { 0x68, 0x6C, 0x70, 0x78, 0x7C, 0x80, 0x84, 0x88, 0x8C, 0x90 },
            BulletEffects = { 0x04, 0x08, 0x0C, 0xF4 }, BulletNext = { 0x68, 0xAC }, BulletStatus = { 0x60, 0x6C, 0x70, 0x74, 0x78, 0x7C }, BulletSounds = { 0xD8, 0xDC, 0xE0, 0xE4, 0xE8 },
            AttackStatus = { 0x18, 0x1C, 0x20, 0x24, 0x28 },
            StatusNext = { 0x124, 0x128, 0x12C, 0x174, 0x17C }, StatusLooks = { 0x170, 0x18C, 0x190, 0x194, 0x198, 0x19C, 0x1A0, 0x1A4 },
            LookEffects = { 0x00, 0x08, 0x10 }, LookSounds = { 0x04, 0x0C, 0x14 };

        /// <summary>
        /// A cast's parts, as ER numbers them (45000 + part, + 100 for the left hand; 145000 for both, 345000 crouching):
        /// 0 the wind-up, 10 the cast (11 cut short), 12 held, 20 and 30 the next ones (21, 31 cut short), 13 and 14 quick after
        /// a swing from the right and the left, 40 a sprint, 45 a roll, 50 a backstep; 60 (61) in the air; 70-78 quick in the
        /// air (70 on the spot, 71 forward, 72 downward, 73 falling, 74 on landing, and so on); 90-93 rolling away.
        /// </summary>
        private static readonly int[] Parts = { 0, 10, 11, 12, 13, 14, 20, 21, 30, 31, 40, 45, 50, 60, 61, 70, 71, 72, 73, 74, 75, 76, 77, 78, 90, 91, 92, 93 };

        /// <summary>The staves, then the seals (EquipParamWeapon rows): Eldenheim.Catalysts' items.</summary>
        private static readonly int[] Catalysts =
        {
            33040000, 33050000, 33090000, 33120000, 33130000, 33170000, 33180000, 33190000, 33210000, 33230000, 33240000, 33250000, 33260000, 33280000, 33510000, 33520000,
            34000000, 34010000, 34020000, 34030000, 34040000, 34060000, 34080000, 34090000, 34500000, 34510000, 34520000,
        };

        /// <summary>The effects of the Carian Regal Scepter's skill (Eldenheim.SkillFx draws them), and of a Rune Arc used (Eldenheim.BossEitr); its sound.</summary>
        private static readonly int[] SkillEffects = { 450410, 450411, 450412, 304570, 304571, 304573 };
        private const int RuneArc = 304570;
        /// <summary>The Starlight Shards (EquipParamGoods; Eldenheim.Shards' item): using them is a cast of a motion of its own (Sim's Spells.Uses), in one animation, and what it brings.</summary>
        private const int Shards = 1290, ShardsMotion = 254, ShardsAnimation = 50520, ShardsStatus = 501290, GoodsUsed = 65;
        private static readonly int[] ShardsEffects = { 302220, 302221 };
        /// <summary>What Electrocharge lets go each second as it lasts, and held longer (Bullet; Eldenheim's Controller.Charge).</summary>
        private static readonly int[] Pulses = { 210692001, 210692051 };

        /// <summary>What a cast's animation says that the mod acts on, besides what ActionDef holds.</summary>
        private static readonly int[] Kept = { 64, 66, 67, 96, 110, 112, 114, 115, 118, 119, 120, 121, 122, 123, 138, 139, 145, 193, 320, 795 };
        private static readonly int[] KeptFlags = { 24, 29, 89, 90, 91 };
        /// <summary>Of the event that names the frames something may follow from: the wind-up's cast, and holding on.</summary>
        private const int MayFollow = 300, Follow = 93;

        private sealed class Cast
        {
            public byte[] Key;
            public string File;
            public int Id;
            public ActionDef Def;
            public Event[] Events;
        }

        public static void Write(string directory, Archives archives, Source src, Actions actions, Action<double> progress)
        {
            Directory.CreateDirectory(directory);
            Dictionary<int, string> names = new Dictionary<int, string>(), lines = new Dictionary<int, string>(), texts = new Dictionary<int, string>(), weapons = new Dictionary<int, string>();
            foreach (Packed f in Archives.Bnd4(archives.Unpack(archives.ReadFile("/msg/engus/item_dlc02.msgbnd.dcx"))))
            {
                foreach ((string start, Dictionary<int, string> into) in new[] { ("GoodsName", names), ("GoodsInfo", lines), ("GoodsCaption", texts), ("WeaponName", weapons) })
                {
                    if (f.File.StartsWith(start))
                    {
                        foreach (var t in Texts.Fmg(f.Data).Where(t => t.Value.Trim().Length > 0))
                        {
                            into[t.Key] = t.Value;
                        }
                    }
                }
            }

            // Sorceries are goods of the kinds 5 and 17, incantations 16 and 18.
            SortedDictionary<int, Blob> goods = src.Param("EquipParamGoods"), magic = src.Param("Magic");
            int[] spells = magic.Keys.Where(id => goods.ContainsKey(id) && names.ContainsKey(id) && new[] { 5, 16, 17, 18 }.Contains(goods[id].U8(GoodsType))).ToArray();
            List<Cast> casts = spells.Select(id => (int)magic[id].U8(Motion)).Distinct().OrderBy(m => m).SelectMany(m => Casts(src, actions, m)).ToList();
            foreach ((int hand, int id) in new[] { (0, 49990), (1, 49995), (2, 149990) })
            {
                casts.AddRange(Make(src, actions, 255, hand, 0, "a00", id));
            }
            casts.AddRange(Make(src, actions, ShardsMotion, 0, 0, "a00", ShardsAnimation));

            var tables = new Tables5(src);
            var effects = new HashSet<int>();
            var sounds = new HashSet<int>();
            foreach (int id in spells)
            {
                Blob row = magic[id];
                effects.UnionWith(MagicEffects.Select(at => row.I32(at)));
                for (int i = 0; i < MagicRefs.Length; i++)
                {
                    tables.Need(row.U8(MagicCategories[i]) == 1 ? "Bullet" : row.U8(MagicCategories[i]) == 2 ? "SpEffectParam" : "AtkParam_Pc", row.I32(MagicRefs[i]));
                }
            }
            foreach (Event e in casts.SelectMany(c => c.Events))
            {
                if (e.Type == 66 || e.Type == 67)
                {
                    tables.Need("SpEffectParam", e.S32(0));
                }
                else if (e.Type >= 96 && e.Type <= 123)
                {
                    effects.Add(e.S32(0));
                }
            }
            effects.UnionWith(Catalysts.Select(c => src.Weapons[c].I32(WeaponEffect)));
            effects.UnionWith(SkillEffects);
            effects.UnionWith(ShardsEffects);
            tables.Need("SpEffectParam", ShardsStatus);
            Array.ForEach(Pulses, p => tables.Need("Bullet", p));
            sounds.Add(RuneArc);
            tables.Follow(effects, sounds);
            effects.RemoveWhere(id => id <= 0);

            Points(archives, src, out var body);
            var materials = new HashSet<string>();
            using (var w = new DataWriter(File.Create(Path.Combine(directory, "spells.bin"))))
            {
                w.Write(Encoding.ASCII.GetBytes("EHSP"));
                w.Write(Version);
                w.Write(spells.Length);
                foreach (int id in spells)
                {
                    w.Write(id);
                    w.Write(goods[id].U8(GoodsType) == 5 || goods[id].U8(GoodsType) == 17);
                    w.Write(goods[id].I32(0x20));  // its place in the game's own lists
                    w.Str(names[id]);
                    w.Str(lines.TryGetValue(id, out string line) ? line : "");
                    w.Str(texts.TryGetValue(id, out string text) ? text : "");
                    Raw(w, magic[id]);
                }
                tables.Write(w);
                w.Write(casts.Count);
                foreach (Cast c in casts)
                {
                    w.Write(c.Key);
                    w.Action(c.Def);
                }
                foreach (Cast c in casts)
                {
                    w.Write(c.Events.Length);
                    foreach (Event e in c.Events)
                    {
                        w.Write((short)e.Type);
                        w.Num(e.From, 10);
                        w.Num(Math.Min(e.To, 1e6), 10);
                        for (int i = 0; i < 16; i++)
                        {
                            w.Write(i < e.Params.Length ? e.Params.U8(i) : (byte)0);
                        }
                    }
                    Tracks(w, src, c, body, Struck(src, magic, spells, c));
                }
                WritePoints(w, body);
                w.Write(Catalysts.Length);
                foreach (int row in Catalysts)
                {
                    int model = src.Weapons[row].U16(WeaponModel);
                    w.Write(row);
                    w.Str(weapons[row]);
                    w.Str($"wp_a_{model:0000}");
                    w.Write(src.Weapons[row].I32(WeaponEffect));
                    w.Write(src.Weapons[row].I32(WeaponEffectPoint));
                    WritePoints(w, Model(Path.Combine(directory, "catalysts"), archives, $"wp_a_{model:0000}", materials));
                }
            }
            // The clouds in crystal, of the game's pictures that all weapons share.
            File.WriteAllBytes(Path.Combine(directory, "catalysts", "aat100_crystal_g.dds"), IconFiles.Tpf(archives, archives.ReadFile("/parts/common_body.tpf.dcx"))["AAT100_Crystal_g"].ToArray());
            progress(0.1);

            var icons = spells.Select(id => (id.ToString(), (int)goods[id].U16(GoodsIcon), false)).Concat(Catalysts.Select(c => (c.ToString(), (int)src.Weapons[c].U16(WeaponIcon), false)))
                .Append((Shards.ToString(), (int)goods[Shards].U16(GoodsIcon), false)).ToList();
            Directory.CreateDirectory(Path.Combine(directory, "icons"));
            IconFiles.Save(Path.Combine(directory, "icons"), archives, icons, p => progress(0.1 + 0.2 * p));
            var clips = casts.Select(c => (c.File, c.Id)).Distinct().ToList();
            AnimsFile.Write(Path.Combine(directory, "anims.bin"), src, clips, p => progress(0.3 + 0.4 * p));
            EffectFiles.Write(archives, Path.Combine(directory, "effects"), effects, sounds, materials);
            progress(0.8);
            SoundFiles.Write(directory, archives, src, actions, clips, sounds.Where(s => s > 0).OrderBy(s => s).Select(s => ('s', s)), new uint[0], _ => true, true);
        }

        private static IEnumerable<Cast> Casts(Source src, Actions actions, int motion)
        {
            string file = "a" + (400 + motion);
            foreach (int part in Parts)
            {
                foreach (Cast c in Make(src, actions, motion, 0, part, file, 45000 + part).Concat(Make(src, actions, motion, 1, part, file, 45100 + part)).Concat(Make(src, actions, motion, 2, part, file, 145000 + part)))
                {
                    yield return c;
                }
            }
            foreach (int part in new[] { 0, 10 })
            {
                foreach (Cast c in Make(src, actions, motion, 0, 100 + part, file, 345000 + part).Concat(Make(src, actions, motion, 1, 100 + part, file, 345100 + part)))
                {
                    yield return c;
                }
            }
        }

        private static IEnumerable<Cast> Make(Source src, Actions actions, int motion, int hand, int part, string file, int id)
        {
            // The effects during which another press is the next cast of the spell, and holding on is the stronger one.
            const int second = 100600, third = 100601, left = 5, holding = 100610;
            ActionDef d = actions.Define($"Cast {motion} {hand} {part}", file, id, null);
            if (d == null)
            {
                yield break;
            }
            AnimEvents anim = src.Anim(file, id);
            (double From, double To)? During(int effect) =>
                anim.Events.Where(e => (e.Type == 66 || e.Type == 67) && e.S32(0) == effect).OrderBy(e => e.Start).Select(e => ((double, double)?)(e.From, e.To)).FirstOrDefault();
            d.Charge = During(holding);
            foreach ((int effect, int next) in new[] { (second, 2), (third, 3) })
            {
                if (During(effect + (hand == 1 ? left : 0)) is var (from, to))
                {
                    d.ChainLight = (from, to, next);
                }
            }
            yield return new Cast
            {
                Key = new[] { (byte)CastTag, (byte)motion, (byte)hand, (byte)part }, File = file, Id = id, Def = d,
                Events = anim.Events.Where(e => e.Type == 0 ? KeptFlags.Contains(e.S32(0)) : e.Type == MayFollow ? e.Params.I16(0) == Follow : Kept.Contains(e.Type) || e.Type == GoodsUsed && motion == ShardsMotion).OrderBy(e => e.Start).ToArray(),
            };
        }

        private static void Raw(BinaryWriter w, Blob row)
        {
            w.Write(row.Length);
            w.Write(row.ToArray());
        }

        /// <summary>The rows the spells use of the game's tables of bullets, attacks, lasting effects and those effects' looks.</summary>
        private sealed class Tables5
        {
            private static readonly string[] Names = { "Bullet", "AtkParam_Pc", "SpEffectParam", "SpEffectVfxParam", "BehaviorParam_PC" };
            private readonly Dictionary<string, SortedDictionary<int, Blob>> _all;
            private readonly Dictionary<string, SortedSet<int>> _needed = Names.ToDictionary(n => n, _ => new SortedSet<int>());
            private readonly Queue<(string Table, int Row)> _todo = new Queue<(string, int)>();

            public Tables5(Source src)
            {
                _all = Names.ToDictionary(n => n, src.Param);
            }

            public void Need(string table, int row)
            {
                if (row > 0 && _all[table].ContainsKey(row) && _needed[table].Add(row))
                {
                    _todo.Enqueue((table, row));
                }
            }

            /// <summary>Everything those refer to, and the effects and sounds of it all.</summary>
            public void Follow(HashSet<int> effects, HashSet<int> sounds)
            {
                while (_todo.Count > 0)
                {
                    (string table, int id) = _todo.Dequeue();
                    Blob row = _all[table][id];
                    void Each(string next, params int[] at) => at.ToList().ForEach(a => Need(next, row.I32(a)));
                    switch (table)
                    {
                        case "Bullet":
                            Each("AtkParam_Pc", 0);
                            Each("Bullet", BulletNext);
                            Each("SpEffectParam", BulletStatus);
                            effects.UnionWith(BulletEffects.Select(a => row.I32(a)));
                            sounds.UnionWith(BulletSounds.Select(a => row.I32(a)));
                            break;
                        case "AtkParam_Pc":
                            Each("SpEffectParam", AttackStatus);
                            break;
                        case "SpEffectParam":
                            Each("SpEffectParam", StatusNext);
                            Each("SpEffectVfxParam", StatusLooks);
                            Need("BehaviorParam_PC", row.I32(0x98));
                            break;
                        case "SpEffectVfxParam":
                            effects.UnionWith(LookEffects.Select(a => row.I32(a)));
                            sounds.UnionWith(LookSounds.Select(a => row.I32(a)));
                            break;
                        case "BehaviorParam_PC":
                            Need(row.U8(0x09) == 1 ? "Bullet" : row.U8(0x09) == 2 ? "SpEffectParam" : "AtkParam_Pc", row.I32(0x0C));
                            break;
                    }
                }
            }

            public void Write(BinaryWriter w)
            {
                foreach (string name in Names)
                {
                    w.Write(_needed[name].Count);
                    foreach (int id in _needed[name])
                    {
                        w.Write(id);
                        Raw(w, _all[name][id]);
                    }
                }
            }
        }

        // ---- the points effects and bullets come from ----

        private struct Point
        {
            public int Id;
            /// <summary>The bone it's on, null for the ground under the character (a model's: itself); where, from the bone; its forward and up.</summary>
            public string Bone;
            public V3 At, Forward, Up;
        }

        /// <summary>A model's points, each from the bone it moves with.</summary>
        private static List<Point> Read(Blob d)
        {
            var points = new List<Point>();
            Flver.Bone[] bones = new Flver(d.ToArray()).Bones;
            for (int i = 0; i < d.I32(0x14); i++)
            {
                int p = 0x80 + i * 64, parent = d.I16(p + 30), on = d.I16(p + 44);
                Sim.Vec3 V(int at) => new Sim.Vec3(d.F32(at), d.F32(at + 4), d.F32(at + 8));
                Sim.Vec3 at0 = V(p), forward = V(p + 16), up = V(p + 32);
                if (parent >= 0)
                {
                    (at0, forward, up) = (bones[parent].At + bones[parent].Turn * at0, bones[parent].Turn * forward, bones[parent].Turn * up);
                }
                if (on >= 0)
                {
                    Quat back = bones[on].Turn.Inverse();
                    (at0, forward, up) = (back * (at0 - bones[on].At), back * forward, back * up);
                }
                V3 W(Sim.Vec3 v) => new V3(v.X, v.Y, v.Z);
                points.Add(new Point { Id = d.I16(p + 28), Bone = on >= 0 ? bones[on].Name : null, At = W(at0), Forward = W(forward.NormalizeOrZero()), Up = W(up.NormalizeOrZero()) });
            }
            return points;
        }

        private static void Points(Archives archives, Source src, out List<Point> body)
        {
            Packed flver = Archives.Bnd4(archives.Unpack(archives.ReadFile("/chr/c0000.chrbnd.dcx"))).First(f => f.File.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
            body = Read(flver.Data).Where(p => p.Bone == null || src.Skeleton.Names.Contains(p.Bone)).ToList();
        }

        private static void WritePoints(DataWriter w, List<Point> points)
        {
            w.Write(points.Count);
            foreach (Point p in points)
            {
                w.Write((short)p.Id);
                w.Str(p.Bone ?? "");
                foreach (double v in new[] { p.At.X, p.At.Y, p.At.Z, p.Forward.X, p.Forward.Y, p.Forward.Z, p.Up.X, p.Up.Y, p.Up.Z })
                {
                    w.Write((float)v);
                }
            }
        }

        /// <summary>The points a cast's own blows (a dragon's tail, not a shot) are between: its spells' attacks say.</summary>
        private static IEnumerable<int> Struck(Source src, SortedDictionary<int, Blob> magic, int[] spells, Cast c)
        {
            SortedDictionary<int, Blob> attacks = src.Param("AtkParam_Pc");
            foreach (int part in c.Events.Where(e => e.Type == 64).Select(e => (int)e.Params.U8(8)).Where(p => p < MagicRefs.Length).Distinct())
            {
                foreach (Blob spell in spells.Select(id => magic[id]).Where(m => m.U8(Motion) == c.Key[1]))
                {
                    if (spell.U8(MagicCategories[part]) != 1 && spell.U8(MagicCategories[part]) != 2 && attacks.TryGetValue(spell.I32(MagicRefs[part]), out Blob attack))
                    {
                        foreach (int at in Enumerable.Range(0, 8))
                        {
                            yield return attack.I16(0x2C + 2 * at);
                        }
                    }
                }
            }
        }

        /// <summary>The way of the bones only spells use (a dragon's head, the ground a claw strikes), for the points of theirs this cast has.</summary>
        private static void Tracks(DataWriter w, Source src, Cast c, List<Point> body, IEnumerable<int> struck)
        {
            var used = new HashSet<int>(c.Events.SelectMany(e => e.Type == 114 || e.Type == 115 ? new[] { (int)e.Params.I16(6) } : e.Type == 64 ? new[] { e.S32(0) } : e.Type >= 96 && e.Type <= 123 ? new[] { (int)e.Params.I16(4) } : new int[0]).Concat(struck));
            int[] bones = body.Where(p => used.Contains(p.Id) && p.Bone != null && !Tables.LeanBones.Contains(p.Bone)).Select(p => src.Skeleton.Index(p.Bone)).Distinct().OrderBy(b => b).ToArray();
            w.Write((byte)bones.Length);
            if (bones.Length == 0)
            {
                return;
            }
            // (Where the body has moved to is the simulation's: RootPos, taken off.)
            int root = src.Skeleton.Index("RootPos");
            int[] chain = src.Skeleton.Chain(bones.Append(root).ToArray());
            var needed = new HashSet<int>(chain);
            Animation anim = src.Animation(src.HkxName(c.File, c.Id));
            w.Write(anim.Frames + 1);
            foreach (int b in bones)
            {
                w.Str(src.Skeleton.Names[b]);
            }
            for (int i = 0; i <= anim.Frames; i++)
            {
                var pose = (Bone[])src.Skeleton.Rest.Clone();
                anim.Sample(i, needed, pose);
                src.Skeleton.ToModel(chain, pose);
                foreach (Bone b in bones.Select(b => pose[b]))
                {
                    foreach (double v in new[] { b.Pos.X - pose[root].Pos.X, b.Pos.Y, b.Pos.Z - pose[root].Pos.Z, b.Rot.X, b.Rot.Y, b.Rot.Z, b.Rot.W })
                    {
                        w.Write((float)v);
                    }
                }
            }
        }

        /// <summary>Copies a weapon's model and pictures, and adds what it is made of; its points.</summary>
        private static List<Point> Model(string directory, Archives archives, string name, HashSet<string> materials)
        {
            Directory.CreateDirectory(directory);
            var points = new List<Point>();
            foreach (Packed f in Archives.Bnd4(archives.Unpack(archives.ReadFile("/parts/" + name + ".partsbnd.dcx"))))
            {
                if (f.File.EndsWith(".flver", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllBytes(Path.Combine(directory, name + ".flver"), f.Data.ToArray());
                    points = Read(f.Data);
                    materials.UnionWith(new Flver(f.Data.ToArray()).Parts.Select(p => p.Material + ".matbin"));
                }
                else if (f.File.EndsWith(".tpf", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (KeyValuePair<string, Blob> t in IconFiles.Tpf(archives, f.Data))
                    {
                        File.WriteAllBytes(Path.Combine(directory, t.Key.ToLowerInvariant() + ".dds"), t.Value.ToArray());
                    }
                }
            }
            return points;
        }
    }
}
