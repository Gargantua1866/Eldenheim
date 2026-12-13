using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Eldenheim.Maker
{
    /// <summary>Writes eldenheim_data.bin (tools/export_data.py; read by Eldenheim.Sim's ErData).</summary>
    internal static class DataFile
    {
        private const int Version = 7;

        private static readonly string[] Loads = { "Light", "Medium", "Heavy" }, Dirs = { "Front", "Back", "Left", "Right" },
            Levels = { "Small", "Middle", "Large", "Knockdown" },
            Jumps = { "Stand", "Walk", "WalkBack", "WalkLeft", "WalkRight", "Run", "RunBack", "RunLeft", "RunRight", "Sprint" };

        /// <summary>The base actions in the file's order: their name in Tables and their key.</summary>
        private static IEnumerable<(string Name, int Tag, int A, int B)> BaseKeys()
        {
            for (int l = 0; l < 3; l++)
            {
                for (int d = 0; d < 4; d++)
                {
                    yield return ($"Roll(Load::{Loads[l]}, Dir::{Dirs[d]})", 0, l, d);
                    yield return ($"CrouchRoll(Load::{Loads[l]}, Dir::{Dirs[d]})", 1, l, d);
                }
            }
            yield return ("Backstep", 2, 0, 0);
            yield return ("SprintStop", 3, 0, 0);
            for (int k = 0; k < Jumps.Length; k++)
            {
                yield return ($"Jump(JumpKind::{Jumps[k]})", 4, k, 0);
            }
            yield return ("LandLight", 5, 0, 0);
            yield return ("LandRun", 6, 0, 0);
            yield return ("LandSprint", 7, 0, 0);
            for (int d = 0; d < 4; d++)
            {
                yield return ($"LandStrafeWalk(Dir::{Dirs[d]})", 8, d, 0);
            }
            for (int d = 0; d < 4; d++)
            {
                yield return ($"LandStrafe(Dir::{Dirs[d]})", 9, d, 0);
            }
            yield return ("LandHeavy", 10, 0, 0);
            yield return ("LandFall", 11, 0, 0);
            yield return ("GuardHit", 13, 0, 0);
            yield return ("GuardBreak", 14, 0, 0);
            yield return ("GuardBlow", 16, 0, 0);
            for (int l = 0; l < 4; l++)
            {
                for (int d = 0; d < 4; d++)
                {
                    yield return ($"Hurt(HurtLevel::{Levels[l]}, Dir::{Dirs[d]})", 15, l, d);
                }
            }
        }

        public static void Write(string path, Source src, Actions actions)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                // Every number is rounded as the Python tools' text form of it.
                void Num(double v, int scale) => w.Write((float)Py.Round(v, scale));
                void Str(string s)
                {
                    byte[] raw = Encoding.UTF8.GetBytes(s);
                    w.Write(raw.Length);
                    w.Write(raw);
                }
                void Rows(double[][] rows)
                {
                    w.Write(rows.Length);
                    foreach (double v in rows.SelectMany(r => r))
                    {
                        Num(v, 1000);
                    }
                }
                void Speed((double, double, double, double)[] speed)
                {
                    w.Write(speed.Length);
                    foreach ((double from, double to, double a, double b) in speed)
                    {
                        Num(from, 10);
                        Num(to, 10);
                        Num(a, 1000);
                        Num(b, 1000);
                    }
                }
                void Action(ActionDef d)
                {
                    Str(d.Name);
                    Str(d.Source);
                    foreach (double v in new[] { d.Total, d.InputFrom, d.InputDodgeFrom, d.Light, d.Heavy, d.Dodge, d.Jump, d.Guard, d.Move, d.Left, d.Skill, d.Iframes.Item1, d.Iframes.Item2 })
                    {
                        Num(v, 10);
                    }
                    w.Write(d.JumpFrames);
                    Num(d.Stamina, 10);
                    w.Write(d.Hits.Count);
                    foreach (HitDef h in d.Hits)
                    {
                        Num(h.From, 10);
                        Num(h.To, 10);
                        Num(h.Damage, 100);
                        Num(h.GuardDamage, 100);
                        Num(h.Stamina, 10);
                        Num(h.Stop, 1000);
                        Num(BladeRadius, 100);
                        Rows(h.Blade);
                        w.Write((byte)h.Throw);
                    }
                    w.Write(d.Charge.HasValue);
                    if (d.Charge.HasValue)
                    {
                        Num(d.Charge.Value.Item1, 10);
                        Num(d.Charge.Value.Item2, 10);
                    }
                    w.Write(d.NoTurn.Length);
                    foreach ((double from, double to) in d.NoTurn)
                    {
                        Num(from, 10);
                        Num(to, 10);
                    }
                    w.Write(d.Turn.Length);
                    foreach ((double from, double to, double speed) in d.Turn)
                    {
                        Num(from, 10);
                        Num(to, 10);
                        Num(speed, 10);
                    }
                    w.Write(d.Motion.Length);
                    foreach (V3 m in d.Motion)
                    {
                        Num(m.X, 1000);
                        Num(m.Y, 1000);
                        Num(m.Z, 1000);
                    }
                    Speed(d.Speed);
                    Num(d.GuardWindow.Item1, 10);
                    Num(d.GuardWindow.Item2, 10);
                    Num(d.ChainLight.Item1, 10);
                    Num(d.ChainLight.Item2, 10);
                    w.Write((byte)d.ChainLight.Item3);
                    Num(d.ChainHeavy.Item1, 10);
                    Num(d.ChainHeavy.Item2, 10);
                }

                w.Write(Encoding.ASCII.GetBytes("EHDT"));
                w.Write(Version);
                foreach ((string _, int id) in Tables.Speeds)
                {
                    V3[] motion = src.Motion("a00", id);
                    V3 end = motion[motion.Length - 1];
                    Num(Math.Sqrt(end.X * end.X + end.Z * end.Z) / ((motion.Length - 1) / 30.0), 1000);
                }
                (int health, int stamina) = actions.Vitals();
                w.Write((float)health);
                w.Write((float)stamina);
                int Class(string name) => Array.FindIndex(actions.Weapons, x => x.Name == name);
                w.Write(Class("Longsword"));
                w.Write(actions.Weapons.Length - 1);  // the shield
                w.Write(Class("Fist"));
                w.Write(Class("Torch"));
                w.Write(actions.Weapons.Length);
                foreach (Weapon x in actions.Weapons)
                {
                    Str(x.Name);
                    w.Write((byte)x.Category);
                    Num(x.Attack, 10);
                    Num(x.Weight, 10);
                    w.Write((byte)x.StanceOne);
                    w.Write((byte)x.StanceTwo);
                }

                var all = new List<(byte[] Key, ActionDef Def)>();
                foreach ((string name, int tag, int a, int b) in BaseKeys())
                {
                    if (actions.Base.TryGetValue(name, out ActionDef d))
                    {
                        all.Add((new[] { (byte)tag, (byte)a, (byte)b, (byte)0 }, d));
                    }
                }
                // Attacks and skills by weapon, grip (or 2 + the skill) and kind; the first of a kind counts.
                var keyed = actions.Attacks.Select(x => (x.Weapon, Grip: x.Two ? 1 : 0, Kind: Array.IndexOf(Tables.Kinds, x.Kind), x.Def));
                var skills = actions.Skills.Select(x => (x.Weapon, Grip: 2 + x.Skill, Kind: Array.IndexOf(Tables.Kinds, x.Kind), x.Def));
                foreach (var set in new[] { keyed, skills })
                {
                    all.AddRange(set.GroupBy(x => (x.Weapon, x.Grip, x.Kind)).Select(g => g.First()).OrderBy(x => x.Weapon).ThenBy(x => x.Grip).ThenBy(x => x.Kind)
                        .Select(x => (new[] { (byte)12, (byte)x.Weapon, (byte)x.Grip, (byte)x.Kind }, x.Def)));
                }
                w.Write(all.Count);
                foreach ((byte[] key, ActionDef d) in all)
                {
                    w.Write(key);
                    Action(d);
                }

                AirDef[] airs = actions.Airs.GroupBy(x => (x.Weapon, x.Two, x.Kind)).Select(g => g.First())
                    .OrderBy(x => x.Weapon).ThenBy(x => x.Kind == 2).ThenBy(x => x.Two).ThenBy(x => x.Kind).ToArray();
                w.Write(airs.Length);
                foreach (AirDef d in airs)
                {
                    w.Write((byte)d.Weapon);
                    w.Write(d.Two);
                    w.Write((byte)d.Kind);
                    Num(d.From, 10);
                    Num(d.To, 10);
                    Num(d.Stamina, 10);
                    Str(Source.ClipName(d.File, d.Id));
                    Num(BladeRadius, 100);
                    Rows(d.Blade);
                    Speed(d.Speed);
                    w.Write((byte)d.Throw);
                }

                foreach ((string _, int start, int end) in Tables.Swaps)
                {
                    Str(Source.ClipName("a00", start));
                    Str(Source.ClipName("a00", end));
                    Num(actions.Length(start), 10);
                    Num(actions.Length(end), 10);
                    Num(actions.Applies(start), 10);
                    Num(actions.Free(end), 10);
                }
                w.Write(Tables.Skills.Length);
                foreach ((string name, int row, string layout) in Tables.Skills)
                {
                    Str(name);
                    w.Write(layout.StartsWith("stance") || layout == "bow" || layout == "crossbow");
                    for (int i = 0; i < 4; i++)
                    {
                        w.Write((float)src.Arts[row].I16(16 + i * 2));
                    }
                }
                w.Write(actions.Weapons.Length);
                foreach (Weapon x in actions.Weapons)
                {
                    w.Write((sbyte)actions.DefaultSkill(x));
                }
            }
        }

        /// <summary>
        /// Thickness of the hit capsule around a weapon's striking line (extract.py: an estimate, slimmer than the
        /// game's, whose targets are slim too).
        /// </summary>
        private const double BladeRadius = 0.1;
    }

    /// <summary>Writes eldenheim_anims_all.bin (tools/bake_unity.py --all; read by Anim/Clips.cs).</summary>
    internal static class AnimsFile
    {
        /// <summary>Every clip the mod plays, in a stable order (bake_anims.py's wanted_clips).</summary>
        public static List<(string File, int Id)> Wanted(Source src, Actions actions)
        {
            var wanted = new List<(string File, int Id)>();
            wanted.AddRange(Tables.Base.Concat(Tables.Reactions).Select(b => (b.File, b.Id)));
            wanted.AddRange(Tables.ExtraClips);
            wanted.AddRange(Tables.Swaps.SelectMany(s => new[] { ("a00", s.Start), ("a00", s.End) }));
            foreach (Weapon w in actions.Weapons)
            {
                // A stance is an idle (0) and a guard (100), and for both hands a full set of locomotion.
                string one = $"a{w.StanceOne:00}", two = $"a{w.StanceTwo:00}";
                wanted.AddRange(new[] { (one, 0), (one, 100), (two, 0), (two, 100) });
                wanted.AddRange(Tables.StanceLocomotion.Select(id => (two, id)));
            }
            wanted.RemoveAll(w => src.HkxName(w.File, w.Id) == null);
            wanted.AddRange(actions.Attacks.Select(a => (a.File, a.Id)));
            wanted.AddRange(actions.Airs.Select(a => (a.File, a.Id)));
            wanted.AddRange(actions.SkillClips());
            return wanted.Distinct().ToList();
        }

        public static void Write(string path, Source src, List<(string File, int Id)> wanted, Action<double> progress)
        {
            Skeleton s = src.Skeleton;
            int[] index = Tables.LeanBones.Select(s.Index).ToArray();
            int[] positioned = Tables.PositionedBones.Select(b => Array.IndexOf(Tables.LeanBones, b)).ToArray();
            int[] chain = s.Chain(index);
            var needed = new HashSet<int>(chain);

            // The game's model space (+X left, -Z forward) to Unity's (+X right, +Z forward): turned half round.
            void Pos(BinaryWriter w, Bone b)
            {
                w.Write((float)-b.Pos.X);
                w.Write((float)b.Pos.Y);
                w.Write((float)-b.Pos.Z);
            }

            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(Encoding.ASCII.GetBytes("EHAN"));
                w.Write(2);
                w.Write(index.Length);
                w.Write(wanted.Count);
                foreach (string b in Tables.LeanBones)
                {
                    w.Write(b);
                }
                var rest = (Bone[])s.Rest.Clone();
                s.ToModel(chain, rest);
                foreach (int i in index)
                {
                    Pos(w, rest[i]);
                    Q4 q = rest[i].Rot;
                    w.Write((float)-q.X);
                    w.Write((float)q.Y);
                    w.Write((float)-q.Z);
                    w.Write((float)q.W);
                }
                w.Write(positioned.Length);
                foreach (int i in positioned)
                {
                    w.Write((ushort)i);
                }

                // Looked up first (the lookups keep tables), then baked side by side, a batch at a time.
                var clips = wanted.Select(c =>
                {
                    string name = Source.ClipName(c.File, c.Id), file = $"a{int.Parse(name.Substring(1, 3)):00}";
                    return (Name: name, Hkx: src.HkxName(file, c.Id) ?? name, Blend: src.Blend(file, c.Id));
                }).ToArray();
                const int batch = 64;
                for (int from = 0; from < clips.Length; from += batch)
                {
                    var baked = new byte[Math.Min(batch, clips.Length - from)][];
                    Parallel.For(0, baked.Length, i =>
                    {
                        var clip = clips[from + i];
                        var anim = new Animation(src.Hkx[clip.Hkx]);
                        int frames = anim.Frames + 1;
                        using (var m = new MemoryStream(frames * (index.Length * 8 + positioned.Length * 12) + 64))
                        using (var o = new BinaryWriter(m))
                        {
                            o.Write(clip.Name);
                            o.Write((float)clip.Blend);
                            o.Write(frames);
                            var pose = new Bone[s.Rest.Length];
                            for (int f = 0; f < frames; f++)
                            {
                                Array.Copy(s.Rest, pose, pose.Length);
                                anim.Sample(f, needed, pose);
                                s.ToModel(chain, pose);
                                foreach (int b in index)
                                {
                                    Q4 q = pose[b].Rot;
                                    o.Write(Short(-q.X));
                                    o.Write(Short(q.Y));
                                    o.Write(Short(-q.Z));
                                    o.Write(Short(q.W));
                                }
                                foreach (int p in positioned)
                                {
                                    Pos(o, pose[index[p]]);
                                }
                            }
                            o.Flush();
                            baked[i] = m.ToArray();
                        }
                    });
                    foreach (byte[] b in baked)
                    {
                        w.Write(b);
                    }
                    progress((from + baked.Length) / (double)clips.Length);
                }
            }
        }

        private static short Short(double v) => (short)Math.Max(-32767, Math.Min(32767, Math.Round(v * 32767.0)));
    }
}
