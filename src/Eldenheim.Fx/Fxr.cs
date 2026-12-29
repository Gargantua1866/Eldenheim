using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Eldenheim.Fx
{
    /// <summary>
    /// One of Elden Ring's effects (sfx/*.ffxbnd's .fxr, version 5): states, and a tree of nodes whose configs hold
    /// numbered actions. The layout and the actions' meanings are EvenTorset/fxr's (Unlicense); each action's
    /// fields and properties are named where they are used (EffectPlayer.cs, Drawn.cs).
    /// </summary>
    public sealed class Fxr
    {
        public int Id;
        public State[] States;
        public Node Root;

        private readonly byte[] _d;

        public Fxr(byte[] file)
        {
            _d = file;
            if (file.Length < 0x80 || I32(0) != 0x00525846 || I16(6) != 5)
            {
                throw new InvalidDataException("not an effect of Elden Ring's");
            }
            Id = I32(0xC);
            States = List(I32(0x18), I32(0x1C), 0x10, ReadState);
            Root = ReadNode(I32(0x28));
        }

        private Fxr(int id, Fxr of, Node[] nodes)
        {
            (Id, States) = (id, of.States);
            Root = new Node { Type = of.Root.Type, Configs = of.Root.Configs, Actions = of.Root.Actions, Nodes = nodes };
        }

        /// <summary>
        /// Electrocharge as it lasts: the game's own pulse for it (541133, and 541138 of one held longer), which the data made from the game doesn't have, of the parts that are
        /// in its cast's blast too (541132, 541137), with the pulse's own numbers: bolts let go all round, 1.5 m out and 0.5 to 1.5 m up, sweeping round and outward, then
        /// flashes 2.5 m out, and the light. Two of its parts are left out, a glow on the ground and one upright that grow from 2.25 to 3 m: no expanding circle was asked for.
        /// Null: not one of the two, or there is no blast.
        /// </summary>
        public static Fxr Pulse(int id, Func<int, Fxr> load)
        {
            bool held = id == 541138;
            if (id != 541133 && !held || !(load(id - 1) is Fxr blast))
            {
                return null;
            }
            Property Is(float v) => new Property { Kind = 2, Size = 1, Values = new[] { v }, Modifiers = new Modifier[0] };
            // An action like that one, with other fields, and other properties from the first on.
            Action Like(Action of, (int At, float To)[] fields = null, params float[] p)
            {
                var a = new Action { Type = of.Type, A = (int[])of.A.Clone(), B = of.B, P = p.Select(Is).Concat(of.P.Skip(p.Length)).ToArray(), Q = (Property[])of.Q.Clone(), Lists = of.Lists };
                Array.ForEach(fields ?? new (int, float)[0], f => a.A[f.At] = BitConverter.ToInt32(BitConverter.GetBytes(f.To), 0));
                return a;
            }
            Action New(int type, int[] fields, params float[] p) => new Action { Type = type, A = fields, B = new int[0], P = p.Select(Is).ToArray(), Q = new Property[0], Lists = new int[0][] };
            Action Bright(Action of, float light, float alpha)
            {
                Action a = Like(of);
                (a.Q[0], a.Q[1]) = (Is(light), Is(alpha));
                return a;
            }
            Node Of(Action[] config) => new Node { Type = Node.Basic, Configs = new[] { config }, Actions = new Action[0], Nodes = new Node[0] };
            Action[][] parts = Below(blast.Root).SelectMany(n => n.Configs).Select(c => (Action[])c.Clone()).ToArray();
            var nodes = new List<Node>();
            // (The blast has these twice, let go in a ball: each time one lot that turns one way and one the other.)
            foreach (Action[] bolts in parts.Where(c => c.Any(a => a.Type == 10012) && c.Any(a => a.Type == 65)).Take(2))
            {
                bolts[1] = Like(bolts[1], new[] { (1, 1f), (3, 0f) });
                bolts[4] = Like(bolts[4], null, 1f / 30f, 2f, held ? 4f : 3f);
                bolts[5] = New(405, new[] { 0, 0, 1 }, 1.5f, 1f);
                bolts[6] = New(501, new[] { 1 }, 90f, 0f);
                // (They go round with what lets them go, half a turn and less and less: in Elden Ring they sweep about the caster in long arcs. By its own field for it, 0,
                // they would not turn, and so it is read for all other effects.)
                bolts[10] = Like(bolts[10], new[] { (2, 1f) });
                bolts[9] = Bright(bolts[9], held ? 30f : 20f, held ? 15f : 10f);
                nodes.Add(Of(bolts));
            }
            const int flash = 33015;
            Action[] flashes = parts.First(c => c.Any(a => a.Type == 603 && a.P[0].Kind == 2 && a.P[0].Values[0] == flash));
            flashes[0] = Like(flashes[0], new[] { (0, 1f / 3f) }, 0.2f);
            flashes[4] = Like(flashes[4], null, 0f, held ? 6f : 3f);
            flashes[5] = New(405, new[] { 0, 0, 1 }, 2.5f, 1f);
            flashes[6] = New(502, new[] { 1 }, 90f, 22.5f, 0f);
            flashes[9] = Bright(flashes[9], held ? 50f : 37.5f, held ? 25f : 18.75f);
            flashes[10] = Like(flashes[10], null, 0f, 0f);
            nodes.Add(Of(flashes));
            Action[] light = parts.First(c => c.Any(a => a.Type == 609));
            light[0] = Like(light[0], new[] { (0, 1f / 3f) });
            float glow = held ? 6.4f : 3.2f;
            light[8] = Like(light[8], null, 0.3f);
            light[9] = Bright(light[9], 2.5f, 1f);
            light[9].Q[3] = light[9].Q[4] = new Property { Kind = 4, Size = 1, Times = new[] { 0f, 0.1f, 0.3f }, Values = new[] { glow, 2f * glow, 0f }, Modifiers = new Modifier[0] };
            nodes.Add(Of(light));
            return new Fxr(id, blast, nodes.ToArray());
        }

        /// <summary>The ids of the sounds it can play.</summary>
        public IEnumerable<int> Sounds() => Below(Root).SelectMany(n => n.Configs).SelectMany(c => c).Where(a => a.Type == 75 && a.A.Length > 0).Select(a => a.A[0]);

        private static IEnumerable<Node> Below(Node n) => new[] { n }.Concat(n.Nodes.SelectMany(Below));

        private short I16(int at) => BitConverter.ToInt16(_d, at);
        private int I32(int at) => BitConverter.ToInt32(_d, at);

        private static T[] List<T>(int at, int count, int size, Func<int, T> read)
        {
            var list = new T[count];
            for (int i = 0; i < count; i++)
            {
                list[i] = read(at + i * size);
            }
            return list;
        }

        private State ReadState(int p) => new State { Conditions = List(I32(p + 8), I32(p + 4), 0x60, ReadCondition) };

        private Condition ReadCondition(int p) => new Condition
        {
            Operator = I16(p) & 3, Target = I32(p + 8),
            Left = ReadOperand(p + 0x10), Right = ReadOperand(p + 0x38),
        };

        private Operand ReadOperand(int p)
        {
            bool has = I32(p + 8) != 0;
            int at = I32(p + 0x10);
            return new Operand { Type = I16(p), Value = has ? BitConverter.ToSingle(_d, at) : 0f, Id = has ? I32(at) : 0 };
        }

        private Node ReadNode(int p) => new Node
        {
            Type = I16(p),
            Configs = List(I32(p + 0x18), I32(p + 8), 0x20, ReadConfig),
            Actions = List(I32(p + 0x20), I32(p + 0xC), 0x40, ReadAction),
            Nodes = List(I32(p + 0x28), I32(p + 0x10), 0x30, ReadNode),
        };

        private Action[] ReadConfig(int p) => List(I32(p + 0x18), I32(p + 0xC), 0x40, ReadAction);

        private Action ReadAction(int p)
        {
            int fields = I32(p + 8), more = I32(p + 0x14), at = I32(p + 0x20), props = I32(p + 0x30);
            return new Action
            {
                Type = I16(p),
                A = List(at, fields, 4, I32), B = List(at + fields * 4, more, 4, I32),
                P = List(props, I32(p + 0x10), 0x28, q => ReadProperty(q, true)),
                Q = List(props + I32(p + 0x10) * 0x28, I32(p + 0x1C), 0x28, q => ReadProperty(q, true)),
                Lists = List(I32(p + 0x28), I32(p + 0xC), 0x10, q => List(I32(q), I32(q + 8), 4, I32)),
            };
        }

        private Property ReadProperty(int p, bool modifiable)
        {
            int type = I16(p), values = (type & 3) + 1, count = I32(p + 8), at = I32(p + 0x10);
            var v = new Property
            {
                Kind = (type >> 4) & 15, Loop = (type & 0x1000) != 0, Size = values,
                Modifiers = modifiable ? List(I32(p + 0x18), I32(p + 0x20), 0x20, ReadModifier) : new Modifier[0],
            };
            if (v.Kind > 6)
            {
                throw new InvalidDataException("a property of kind " + v.Kind);
            }
            float F(int q) => BitConverter.ToSingle(_d, q);
            if (v.Kind <= 2)
            {
                v.Values = v.Kind == 2 ? List(at, count, 4, F) : new float[0];
                return v;
            }
            int keys = I32(at), first = 1 + 2 * values;  // (after the values' own minima and maxima)
            v.Times = List(at + first * 4, keys, 4, F);
            v.Values = List(at + (first + keys) * 4, count - first - keys, 4, F);
            return v;
        }

        private Modifier ReadModifier(int p)
        {
            int type = (ushort)I16(p), at = I32(p + 0x10), values = (type & 3) + 1;
            var m = new Modifier { Kind = (type >> 12 & 3) << 4 | type >> 4 & 15 };
            switch (m.Kind)
            {
                case Modifier.Delta:
                case Modifier.Fraction:
                case Modifier.Range:
                    m.Seeds = List(at, values, 4, I32);
                    m.Low = List(at + values * 4, values, 4, q => BitConverter.ToSingle(_d, q));
                    m.High = m.Kind == Modifier.Range ? List(at + values * 8, values, 4, q => BitConverter.ToSingle(_d, q)) : null;
                    break;
                case Modifier.External1:
                case Modifier.External2:
                    m.Id = I32(at);
                    m.By = ReadProperty(I32(p + 0x18), false);
                    break;
                default:
                    throw new InvalidDataException("a modifier of kind " + m.Kind);
            }
            return m;
        }

        public sealed class State
        {
            public Condition[] Conditions;
        }

        /// <summary>Goes to the state Target (-1 ends the effect) when Left (operator) Right.</summary>
        public sealed class Condition
        {
            public int Operator, Target;
            public Operand Left, Right;

            public bool True(float time, Func<int, float> external)
            {
                float a = Left.Get(time, external), b = Right.Get(time, external);
                return Operator == 0 ? a == b : Operator == 1 ? a != b : Operator == 2 ? a < b : a <= b;
            }
        }

        public struct Operand
        {
            public int Type, Id;
            public float Value;

            public float Get(float time, Func<int, float> external) => Type == -4 ? Value : Type == -3 ? external(Id) : Type == -1 ? time : 0f;
        }

        public sealed class Node
        {
            public const int RootNode = 2000, Proxy = 2001, Distance = 2002, Basic = 2200, Emitter = 2202;

            public int Type;
            public Action[][] Configs;
            public Action[] Actions;
            public Node[] Nodes;

            /// <summary>The config a state uses, or null.</summary>
            public Action[] Config(int state)
            {
                int[] map = Actions.Length == 1 && Actions[0].Type == 199 ? Actions[0].Lists[0] : null;
                int i = map == null || map.Length == 0 ? 0 : map[Math.Min(state, map.Length - 1)];
                return i >= 0 && i < Configs.Length ? Configs[i] : null;
            }
        }

        /// <summary>An action's two field lists (A, B), two property lists (P, Q) and number lists.</summary>
        public sealed class Action
        {
            public int Type;
            public int[] A, B;
            public Property[] P, Q;
            public int[][] Lists;
            internal Drawing Drawing;

            public static float Float(int[] fields, int i, float missing = 0f) => i < fields.Length ? new Bits { Int = fields[i] }.Float : missing;

            /// <summary>(BitConverter would make an array each time, and this is asked thousands of times a frame.)</summary>
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
            private struct Bits
            {
                [System.Runtime.InteropServices.FieldOffset(0)] public int Int;
                [System.Runtime.InteropServices.FieldOffset(0)] public float Float;
            }
        }

        public sealed class Modifier
        {
            public const int Delta = 21, Range = 24, External1 = 38, External2 = 39, Fraction = 53;

            public int Kind, Id;
            public int[] Seeds;
            public float[] Low, High;
            public Property By;
        }

        /// <summary>A number, or up to four, that can change with time and vary by particle.</summary>
        public sealed class Property
        {
            public int Kind, Size;
            public bool Loop;
            public float[] Times, Values;
            public Modifier[] Modifiers;

            public float At(float time, uint who, Func<int, float> external = null) => One(0, time, who, external);

            public Vec4 At4(float time, uint who, Func<int, float> external = null) => Size == 1
                ? Vec4.All(One(0, time, who, external))
                : new Vec4(One(0, time, who, external), One(1, time, who, external), Size > 2 ? One(2, time, who, external) : 0f, Size > 3 ? One(3, time, who, external) : 1f);

            private float One(int c, float time, uint who, Func<int, float> external)
            {
                float v = Kind == 2 ? Values[c] : Kind < 2 ? Kind : Base(c, time);
                if (Modifiers.Length == 0)
                {
                    return v;
                }
                foreach (Modifier m in Modifiers)
                {
                    switch (m.Kind)
                    {
                        case Modifier.Delta:
                            v += m.Low[c] * (2f * Random(who, m.Seeds[c]) - 1f);
                            break;
                        case Modifier.Range:
                            v += m.Low[c] + (m.High[c] - m.Low[c]) * Random(who, m.Seeds[c]);
                            break;
                        case Modifier.Fraction:
                            v += v * m.Low[c] * (2f * Random(who, m.Seeds[c]) - 1f);
                            break;
                        default:
                            v *= m.By.Base(m.By.Size > c ? c : 0, external == null ? 0f : external(m.Id));
                            break;
                    }
                }
                return v;
            }

            private float Base(int c, float t)
            {
                if (Kind <= 2)
                {
                    return Kind == 2 ? Values[c] : Kind;
                }
                int n = Times.Length;
                float last = Times[n - 1];
                if (Loop && last > 0f)
                {
                    t %= last;
                }
                if (n == 1 || t >= last || t < Times[0])
                {
                    return Values[(t < Times[0] ? 0 : n - 1) * Size + c];
                }
                int i = 0;
                while (Times[i + 1] <= t)
                {
                    i++;
                }
                float a = Values[i * Size + c], b = Values[(i + 1) * Size + c], x = (t - Times[i]) / (Times[i + 1] - Times[i]);
                switch (Kind)
                {
                    case 3:
                        return a;
                    case 4:
                        return a + (b - a) * x;
                    case 5:
                        float out1 = Values[(n + i) * Size + c] / 3f, in2 = Values[(2 * n + i + 1) * Size + c] / 3f, k = 1f - x;
                        return k * k * k * a + 3f * x * k * (k * (a + out1) + x * (b - in2)) + x * x * x * b;
                    default:
                        return a + (b - a) * Curve.Ease(Values[(n + i) * Size + c], Values[(2 * n + i) * Size + c], x);
                }
            }

            /// <summary>0 to 1, the same each time for the same particle (or node) and seed.</summary>
            internal static float Random(uint who, int seed)
            {
                uint h = who * 0x9E3779B1u ^ (uint)seed * 0x85EBCA77u;
                h = (h ^ h >> 15) * 0x2C1B3C6Du;
                h = (h ^ h >> 12) * 0x297A2D39u;
                return ((h ^ h >> 15) & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>
        /// The curve between two keys that each have a tangent angle (0 to pi/2). The game's exact formula isn't
        /// known: this is the fxr library's approximation, blended from nine bezier curves.
        /// </summary>
        private static class Curve
        {
            private const int Steps = 64;

            private static readonly float[][] Nine =
            {
                Table(0.3, 0.1, 0.7, 0.9), Table(0.135, 0.135, 0.525, 1), Table(0.015, 0.675, 0.33, 1),
                Table(0.475, 0, 0.865, 0.865), Table(0, 0, 1, 1), Table(0.015, 0.9, 0.5, 0.5),
                Table(0.71, 0, 0.985, 0.37), Table(0.525, 0.525, 0.965, 0.07), Table(0.065, 1.4, 0.935, -0.4),
            };

            private static float[] Table(double x1, double y1, double x2, double y2)
            {
                double Bezier(double a, double b, double t) => t * ((t + 3 * (a - b) * t + (3 * b - 6 * a)) * t + 3 * a);
                var table = new float[Steps + 1];
                for (int i = 0; i <= Steps; i++)
                {
                    double low = 0, high = 1;
                    for (int j = 0; j < 40; j++)
                    {
                        double mid = (low + high) / 2;
                        if (Bezier(x1, x2, mid) < (double)i / Steps)
                        {
                            low = mid;
                        }
                        else
                        {
                            high = mid;
                        }
                    }
                    table[i] = (float)Bezier(y1, y2, (low + high) / 2);
                }
                return table;
            }

            public static float Ease(float from, float to, float x)
            {
                float a = from * 4f / (float)Math.PI, b = to * 4f / (float)Math.PI;  // 0 to 2 for 0 to pi/2
                int i = a < 1f ? 0 : 1, j = b < 1f ? 0 : 1;
                float At(int k)
                {
                    float s = x * Steps;
                    int n = Math.Min((int)s, Steps - 1);
                    return Nine[k][n] + (Nine[k][n + 1] - Nine[k][n]) * (s - n);
                }
                float low = At(i + 3 * j) + (At(i + 1 + 3 * j) - At(i + 3 * j)) * (a - i);
                float high = At(i + 3 * j + 3) + (At(i + 4 + 3 * j) - At(i + 3 * j + 3)) * (a - i);
                return low + (high - low) * (b - j);
            }
        }
    }
}
