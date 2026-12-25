using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Eldenheim.Sim
{
    /// <summary>
    /// The sandbox's extracted.rs, read from eldenheim_data.bin (written by
    /// tools/simtrace from the sandbox's own tables). Load it once before
    /// stepping anything.
    /// </summary>
    public static class ErData
    {
        public static float WALK_SPEED, RUN_SPEED, RUN_BACK_SPEED, RUN_SIDE_SPEED, SPRINT_SPEED, CROUCH_WALK_SPEED, CROUCH_RUN_SPEED;
        public static float MAX_HP, MAX_STAMINA;
        public static int DEFAULT_WEAPON, SHIELD, FIST, TORCH;
        public static WeaponInfo[] Weapons;
        public static SwapDef[] Swaps;
        /// <summary>Weapon skills, and each weapon class's own (an index into Skills, -1 none).</summary>
        public static SkillInfo[] Skills = new SkillInfo[0];
        public static int[] DefaultSkills = new int[0];
        public static bool Loaded;

        public static int SkillIndex(string name) => Array.FindIndex(Skills, s => s.Name == name);

        private static readonly Dictionary<int, ActionDef> Actions = new Dictionary<int, ActionDef>();
        private static readonly Dictionary<int, AirAttackDef> Airs = new Dictionary<int, AirAttackDef>();

        public static IEnumerable<KeyValuePair<int, ActionDef>> AllActions => Actions;

        public static ActionDef Action(ActionId id) => Actions.TryGetValue(id.Key, out ActionDef d) ? d : null;

        public static ActionDef Attack(int weapon, bool twoHand, AttackKind kind) =>
            Action(new ActionId(ActionTag.Attack, (byte)weapon, (byte)(twoHand ? 1 : 0), (byte)kind));

        /// <summary>kind: 0 light, 1 heavy, 2 paired (with twoHand false).</summary>
        public static AirAttackDef Air(int weapon, bool twoHand, int kind) =>
            Airs.TryGetValue(weapon << 16 | (twoHand ? 1 : 0) << 8 | kind, out AirAttackDef d) ? d : null;

        public static SwapDef Swap(SwapKind kind) => Swaps[(int)kind];

        public static void Load(string path) => Load(File.ReadAllBytes(path));

        public static void Load(byte[] data)
        {
            _data = data;
            Known.Clear(); // (a load that failed left its own)
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "EHDT" || r.ReadUInt32() != 7)
                {
                    throw new IOException("not an eldenheim_data.bin of version 7");
                }
                WALK_SPEED = r.ReadSingle();
                RUN_SPEED = r.ReadSingle();
                RUN_BACK_SPEED = r.ReadSingle();
                RUN_SIDE_SPEED = r.ReadSingle();
                SPRINT_SPEED = r.ReadSingle();
                CROUCH_WALK_SPEED = r.ReadSingle();
                CROUCH_RUN_SPEED = r.ReadSingle();
                MAX_HP = r.ReadSingle();
                MAX_STAMINA = r.ReadSingle();
                DEFAULT_WEAPON = (int)r.ReadUInt32();
                SHIELD = (int)r.ReadUInt32();
                FIST = (int)r.ReadUInt32();
                TORCH = (int)r.ReadUInt32();

                Weapons = new WeaponInfo[r.ReadUInt32()];
                for (int i = 0; i < Weapons.Length; i++)
                {
                    Weapons[i] = new WeaponInfo
                    {
                        Name = Str(r),
                        Category = r.ReadByte(),
                        Attack = r.ReadSingle(),
                        Weight = r.ReadSingle(),
                        Stance = new[] { r.ReadByte(), r.ReadByte() },
                    };
                }

                Actions.Clear();
                uint actions = r.ReadUInt32();
                for (uint i = 0; i < actions; i++)
                {
                    var id = new ActionId((ActionTag)r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                    Actions[id.Key] = ReadAction(r);
                }

                Airs.Clear();
                uint airs = r.ReadUInt32();
                for (uint i = 0; i < airs; i++)
                {
                    int weapon = r.ReadByte(), two = r.ReadByte(), kind = r.ReadByte();
                    Airs[weapon << 16 | two << 8 | kind] = new AirAttackDef
                    {
                        From = r.ReadSingle(),
                        To = r.ReadSingle(),
                        Stamina = r.ReadSingle(),
                        Source = Str(r),
                        Radius = r.ReadSingle(),
                        Blade = Rows(r, 6),
                        Speed = Rows(r, 4),
                        Throw = r.ReadByte(),
                    };
                }

                Swaps = new SwapDef[6];
                for (int i = 0; i < 6; i++)
                {
                    Swaps[i] = new SwapDef
                    {
                        Start = Str(r),
                        End = Str(r),
                        StartLen = r.ReadSingle(),
                        EndLen = r.ReadSingle(),
                        Apply = r.ReadSingle(),
                        FreeFrom = r.ReadSingle(),
                    };
                }

                Skills = new SkillInfo[r.ReadUInt32()];
                for (int i = 0; i < Skills.Length; i++)
                {
                    Skills[i] = new SkillInfo { Name = Str(r), Stance = r.ReadByte() != 0, Fp = new[] { r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle() } };
                }
                for (int skill = 0; skill < Skills.Length; skill++)
                {
                    for (int weapon = 0; weapon < Weapons.Length && Player.StanceDraws(skill); weapon++)
                    {
                        if (Action(ActionId.SkillAction(weapon, skill, AttackKind.SkillLight)) is ActionDef shot)
                        {
                            Actions[ActionId.SkillAction(weapon, skill, AttackKind.SkillLoop).Key] = shot.AsStance();
                        }
                    }
                }
                DefaultSkills = new int[r.ReadUInt32()];
                for (int i = 0; i < DefaultSkills.Length; i++)
                {
                    byte d = r.ReadByte();
                    DefaultSkills[i] = d == 255 ? -1 : d;
                }
            }
            _data = null;
            Known.Clear();
            Loaded = true;
        }

        /// <summary>The spells' casts, from their own file's bytes: actions like the others.</summary>
        internal static List<ActionId> ReadCasts(BinaryReader r, byte[] data)
        {
            _data = data;
            var ids = new List<ActionId>();
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var id = new ActionId((ActionTag)r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                Actions[id.Key] = ReadAction(r);
                ids.Add(id);
            }
            _data = null;
            Known.Clear();
            return ids;
        }

        private static ActionDef ReadAction(BinaryReader r)
        {
            var d = new ActionDef
            {
                Name = Str(r),
                Source = Str(r),
                Total = r.ReadSingle(),
                InputFrom = r.ReadSingle(),
                InputDodgeFrom = r.ReadSingle(),
                CancelLight = r.ReadSingle(),
                CancelHeavy = r.ReadSingle(),
                CancelDodge = r.ReadSingle(),
                CancelJump = r.ReadSingle(),
                CancelGuard = r.ReadSingle(),
                CancelMove = r.ReadSingle(),
                CancelLeft = r.ReadSingle(),
                CancelSkill = r.ReadSingle(),
                IframesFrom = r.ReadSingle(),
                IframesTo = r.ReadSingle(),
                JumpFrames = r.ReadByte() != 0,
                Stamina = r.ReadSingle(),
            };
            d.Hits = new Hit[r.ReadUInt32()];
            for (int i = 0; i < d.Hits.Length; i++)
            {
                d.Hits[i] = new Hit
                {
                    From = r.ReadSingle(),
                    To = r.ReadSingle(),
                    Mv = r.ReadSingle(),
                    GuardDamage = r.ReadSingle(),
                    Stamina = r.ReadSingle(),
                    Stop = r.ReadSingle(),
                    Radius = r.ReadSingle(),
                    Blade = Rows(r, 6),
                    Throw = r.ReadByte(),
                };
            }
            d.HasCharge = r.ReadByte() != 0;
            if (d.HasCharge)
            {
                d.ChargeFrom = r.ReadSingle();
                d.ChargeTo = r.ReadSingle();
            }
            d.NoTurn = Rows(r, 2);
            d.Turn = Rows(r, 3);
            d.Motion = Rows(r, 3);
            d.Speed = Rows(r, 4);
            d.GuardFrom = r.ReadSingle();
            d.GuardTo = r.ReadSingle();
            d.ChainLightFrom = r.ReadSingle();
            d.ChainLightTo = r.ReadSingle();
            d.ChainLightSwing = r.ReadByte();
            d.ChainHeavyFrom = r.ReadSingle();
            d.ChainHeavyTo = r.ReadSingle();
            return d;
        }

        // While loading: the file, and the tables read so far by their bytes' hash (where each is in the file).
        private static byte[] _data;
        private static readonly Dictionary<(ulong, int, int), List<(int At, float[][] Rows)>> Known = new Dictionary<(ulong, int, int), List<(int, float[][])>>();

        /// <summary>
        /// A table, shared by all that are the same (so never write to one). Actions share animations: nine in ten of the 3.3
        /// million rows repeat others, and as objects of their own they slowed every garbage collection of the game.
        /// </summary>
        private static float[][] Rows(BinaryReader r, int width)
        {
            int count = (int)r.ReadUInt32(), at = (int)r.BaseStream.Position, size = count * width * 4;
            r.BaseStream.Position += size;
            ulong hash = 14695981039346656037;
            for (int i = at; i < at + size; i += 4)
            {
                hash = (hash ^ BitConverter.ToUInt32(_data, i)) * 1099511628211;
                hash ^= hash >> 32;
            }
            if (!Known.TryGetValue((hash, count, width), out List<(int At, float[][] Rows)> same))
            {
                Known[(hash, count, width)] = same = new List<(int, float[][])>(1);
            }
            foreach ((int other, float[][] known) in same)
            {
                if (Same(at, other, size))
                {
                    return known;
                }
            }
            var rows = new float[count][];
            for (int i = 0; i < count; i++)
            {
                rows[i] = new float[width];
                Buffer.BlockCopy(_data, at + i * width * 4, rows[i], 0, width * 4);
            }
            same.Add((at, rows));
            return rows;
        }

        private static bool Same(int a, int b, int size)
        {
            for (int i = 0; i < size; i += 4)
            {
                if (BitConverter.ToInt32(_data, a + i) != BitConverter.ToInt32(_data, b + i))
                {
                    return false;
                }
            }
            return true;
        }

        private static string Str(BinaryReader r) => string.Intern(Encoding.UTF8.GetString(r.ReadBytes((int)r.ReadUInt32())));
    }
}
