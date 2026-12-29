using System;
using System.Collections.Generic;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    public enum Kind { None, Sprite, Layers, Line, Trail, Model, Distortion, Blur, Light, Flare, Swarm }

    /// <summary>What an appearance action always looks like (one object per action, so a renderer can key materials by it).</summary>
    public sealed class Drawing
    {
        public Fxr.Action Action;
        public Kind Kind;
        /// <summary>Textures by the game's numbers (s00001_a): the picture or first layer, second and third layer. A model's own: Model.</summary>
        public int Texture, Texture2, Texture3, Normal, Model;
        /// <summary>0, 4 and 7 add, 2 and 6 blend, 1 replaces, 3 multiplies, 5 subtracts.</summary>
        public int Blend = 2;
        /// <summary>How the layers mix, and how colours and texture do: the pixel shader's own switches.</summary>
        public int LayerMode, Layer2, Layer3, ColorMode;
        public bool Premultiply, Lit, Soft;
        /// <summary>A soft edge where it meets the world: this much of its size, and this many metres.</summary>
        public float SoftSize, SoftMetres;
        /// <summary>The glow round it: what its colour is multiplied by, and how strong; below 0 it has none and hides that of others.</summary>
        public Vec4 Halo = new Vec4(0f, 0f, 0f, -1f);
        /// <summary>A distortion's: 0 stirs, 1 and 3 by the normal map, 2 twists; 0 flat, 1 half a ball, 2 a ball.</summary>
        public int Mode, Round;

        /// <summary>
        /// The model's unskinned meshes lie in their bones, as the glowing kind's do (605): all that are rolled about Z are round about it only then. Those drawn
        /// as solid things (10015: skulls, thorns, rocks) lie in the model, as weapons do: the thorns that grow by their height stand up only so.
        /// </summary>
        public bool InBone;
        /// <summary>How a model's bones move: the pack's number (0 if not at all), clip, whether over and over, how fast.</summary>
        public int Pack, Clip;
        public bool Loops;
        internal float Speed;
        internal Drawing[] Layers;
        internal int Orientation, Size = -1, Offset = -1, Angle = -1, Spin = -1, Color = -1, Fade = -1, Frame = -1, Columns = 1, Frames = 1, Depth = -1, Vary = -1;
        internal bool Uniform, ScaleFirst = true, Smooth, ScrollTimes;
        internal int[] Scroll = new int[0];
        /// <summary>A trail's: how long a point of it lasts, how long it takes to fade once its particle is gone, the least time between two points.</summary>
        internal float TrailLife, TrailFade, TrailStep;
        /// <summary>The first that needs the same of a renderer: what has the same one can be one draw.</summary>
        public Drawing Same;
        /// <summary>Sorter's own.</summary>
        internal int Step, Place;
        private static readonly Dictionary<string, Drawing> All = new Dictionary<string, Drawing>();

        public static Drawing Of(Fxr.Action a) => a == null ? Nothing : a.Drawing ?? (a.Drawing = Alike(Make(a)));

        private static readonly Drawing Nothing = Alike(new Drawing());

        private static Drawing Alike(Drawing d)
        {
            foreach (Drawing layer in d.Layers ?? new Drawing[0])
            {
                Alike(layer);
            }
            // (Models are drawn one by one, and their surfaces are kept by look.)
            string key = d.Kind == Kind.Model ? "" : string.Join(" ", d.Kind, d.Texture, d.Texture2, d.Texture3, d.Normal, d.Blend, d.LayerMode, d.Layer2, d.Layer3,
                d.ColorMode, d.Premultiply, d.Lit, d.Halo.X, d.Halo.Y, d.Halo.Z, d.Halo.W, Sorter.Sees(d) ? d.Mode + "/" + d.Round : "");
            lock (All)
            {
                if (key.Length == 0 || !All.TryGetValue(key, out d.Same))
                {
                    d.Same = d;
                    if (key.Length > 0)
                    {
                        All[key] = d;
                    }
                }
            }
            return d;
        }

        private static Drawing Make(Fxr.Action a)
        {
            // Every appearance's second list of fields has the same things in the same places.
            float B(int i) => Fxr.Action.Float(a.B, i);
            int P(int i) => (int)a.P[i].At(0f, 0);  // shortcut: textures and blend modes that vary by particle aren't; none of the spells so far has one
            var d = new Drawing
            {
                Action = a, SoftSize = B(25), SoftMetres = B(26), Premultiply = a.B.Length > 27 && a.B[27] != 0, Lit = a.B.Length > 35 && a.B[35] != -1,
                ColorMode = a.B.Length > 13 ? a.B[13] : 0,
            };
            int halo = a.Type == 10015 ? 4 : 5;
            if (a.Type == 10015 || a.Type == 605 || (a.Type == 602 || a.Type == 603 || a.Type == 604 || a.Type == 606 || a.Type == 10012 || a.Type == 10014) && a.B.Length > 8 && a.B[4] != 0)
            {
                d.Halo = new Vec4(B(halo), B(halo + 1), B(halo + 2), B(halo + 3));
            }
            else if (a.Type == 607 || a.Type == 608)
            {
                d.Halo = new Vec4(0f, 0f, 0f, 0f);  // (they show what is behind them, halo and all)
            }
            switch (a.Type)
            {
                case 600:
                    d.Kind = Kind.Sprite;
                    d.Orientation = 1;
                    d.Texture = P(0);
                    d.Blend = P(1);
                    d.Uniform = true;
                    (d.Size, d.Color) = (2, 3);
                    break;
                case 602:
                    d.Kind = Kind.Line;
                    d.Blend = P(0);
                    break;
                case 603:
                    d.Kind = Kind.Sprite;
                    d.Texture = P(0);
                    d.Blend = P(1);
                    d.Normal = a.A[1];
                    (d.Orientation, d.Uniform, d.ScaleFirst, d.Columns, d.Frames, d.Smooth, d.Soft) = (a.A[0], a.A[4] != 0, a.A[5] != 0, a.A[6], a.A[7], a.A[8] != 0, a.A[12] != 0);
                    (d.Vary, d.Offset, d.Size, d.Color, d.Fade, d.Angle, d.Spin, d.Depth, d.Frame) = (2, 2, 5, 7, 10, 11, 14, 20, 21);
                    break;
                case 604:
                    d.Kind = Kind.Layers;
                    d.Blend = P(0);
                    (d.Texture, d.Texture2, d.Texture3) = (a.A[1], a.A[2], a.A[3]);
                    (d.LayerMode, d.Layer2, d.Layer3) = (a.B[10], a.B[11], a.B[12]);
                    (d.Orientation, d.Uniform, d.ScaleFirst, d.Columns, d.Frames, d.Smooth, d.Soft) = (a.A[0], a.A[4] != 0, a.A[5] != 0, a.A[6], a.A[7], a.A[8] != 0, a.A[11] != 0);
                    (d.Offset, d.Size, d.Angle, d.Spin, d.Color, d.Fade, d.Frame) = (1, 4, 6, 9, 15, 21, 22);
                    d.Scroll = new[] { 24, 25, 30, 31, 36, 37 };
                    break;
                case 605:
                    d.Kind = Kind.Model;
                    d.Model = P(0);
                    d.InBone = true;
                    d.Blend = P(13);
                    (d.Orientation, d.Vary, d.Uniform, d.Columns, d.Frames) = (a.A[0], 1, a.A[4] != 0, a.A[5], a.A[6]);
                    (d.Size, d.Angle, d.Spin, d.Color, d.Frame) = (1, 4, 7, 14, 18);
                    d.Scroll = new[] { 22, 24 };
                    d.ScrollTimes = true;
                    break;
                case 10015:
                    d.Kind = Kind.Model;
                    d.Model = P(0);
                    d.Lit = true;
                    (d.Orientation, d.Vary, d.Uniform) = (a.A[0], 1, a.A[4] != 0);
                    (d.Size, d.Angle, d.Spin, d.Color) = (1, 4, 7, 13);
                    (d.Pack, d.Clip, d.Loops, d.Speed) = (a.A[10], a.A[11], a.A[12] != 0, Fxr.Action.Float(a.A, 13, 1f));
                    d.Scroll = a.P.Length > 26 ? new[] { 23, 25 } : d.Scroll;  // (older ones have no moving texture)
                    d.ScrollTimes = true;
                    break;
                case 607:
                    d.Kind = Kind.Distortion;
                    d.Blend = 2;  // (it shows what is behind it, moved: added to that, it would be there twice)
                    (d.Mode, d.Round, d.Orientation, d.Normal, d.Texture) = (a.A[0], a.A[1], a.A[2], a.A[4], a.A[5]);
                    (d.Vary, d.Uniform, d.Soft) = (6, a.A[9] != 0, true);
                    (d.Offset, d.Size, d.Color) = (1, 4, 7);
                    d.Scroll = new[] { 15, 16 };
                    break;
                case 608:
                    d.Kind = Kind.Blur;
                    d.Blend = 2;
                    d.Texture = P(1);
                    (d.Orientation, d.Uniform, d.Soft) = (1, a.A[0] != 0, true);
                    (d.Offset, d.Size, d.Color) = (2, 5, 7);
                    break;
                case 609:
                    d.Kind = Kind.Light;
                    break;
                case 606:
                case 10012:
                    d.Kind = Kind.Trail;
                    d.Texture = P(0);
                    d.Blend = P(1);
                    d.Orientation = a.A[0];
                    d.Soft = true;
                    (d.TrailLife, d.TrailFade) = (Fxr.Action.Float(a.A, 3), Fxr.Action.Float(a.A, 7));
                    // (The game's own too, where it says one: it was a point each frame, 85 to a trail of Light of Miquella's, of which there are 200.)
                    d.TrailStep = Math.Max(Fxr.Action.Float(a.A, 2), d.TrailLife / 32f);
                    (d.Color, d.Fade, d.Frame, d.Columns, d.Frames) = (6, 9, 10, Math.Max(1, a.A[8]), a.A[9]);
                    d.Scroll = new[] { 13 };
                    break;
                case 10000:
                    d.Kind = Kind.Swarm;
                    d.Texture = a.A[1];
                    d.Blend = a.A[105];
                    d.Premultiply = false;
                    (d.Columns, d.Frames) = (Math.Max(1, a.A[106]), Math.Max(1, a.A[107]));
                    break;
                case 10014:
                    // Up to four pictures at the same spot, each its own thing to draw.
                    d.Kind = Kind.Flare;
                    d.Layers = new Drawing[4];
                    for (int i = 0; i < 4; i++)
                    {
                        d.Layers[i] = new Drawing { Action = a, Kind = Kind.Sprite, Texture = a.A[i], Blend = a.A[4], Halo = d.Halo };
                    }
                    break;
            }
            return d;
        }
    }

    /// <summary>One edge of a trail: its middle, its direction (zero: across the way it goes, seen from the camera).</summary>
    public struct TrailPoint
    {
        public Vec3 At, Side;
        public float Born, U;
    }

    public struct Camera
    {
        public Vec3 At;
        public Quat Turn;
        /// <summary>The tangents of half its angle of view, up and across; 0: it sees all round.</summary>
        public float High, Wide;

        /// <summary>Whether something this large, so far from the camera, is out of its sight or smaller than half a pixel.</summary>
        public bool Misses(Vec3 to, float radius)
        {
            if (High <= 0f)
            {
                return false;
            }
            Vec3 v = Turn.Inverse() * to;
            float z = Math.Max(v.Z, 0f), more = radius * 1.5f;
            return v.Z < -radius || Math.Abs(v.Y) > z * High + more || Math.Abs(v.X) > z * Wide + more || radius < z * High * 0.0004f;
        }
    }

    /// <summary>One thing to draw this frame.</summary>
    public struct Drawn
    {
        public Drawing Look;
        /// <summary>The larger is drawn first.</summary>
        public float Order;
        /// <summary>Its middle, and its width, height and depth as vectors.</summary>
        public Vec3 At, X, Y, Z;
        /// <summary>Colour, far above 1 where it glows. A line's is that of its start, Color2 its end's.</summary>
        public Vec4 Color, Color1, Color2, Color3;
        /// <summary>Each layer's place in its texture: corner (from the top left), size.</summary>
        public Vec4 Uv1, Uv2, Uv3;
        /// <summary>The next frame's corner less this one's, and how much of it to mix in.</summary>
        public Vec4 Next;
        /// <summary>Brightness and opacity over the whole; texture alpha to take off; opacity below which nothing is drawn.</summary>
        public float Light, Alpha, Fade, Cut;
        /// <summary>Metres nearer to the camera than it is, for what hides it.</summary>
        public float Nearer;
        /// <summary>How much of what is dark in it is seen (1 all, 0 hardly any).</summary>
        public float Dark;
        /// <summary>A distortion's or blur's strength; a distortion's edge (0 to 1); a light's reach.</summary>
        public float Strength, Radius;
        public List<TrailPoint> Trail;
        /// <summary>How far into its animation a model is. A trail's: seconds since each point's Born; width; how far (0 to 1) it takes to fade in from its oldest end and out to its newest.</summary>
        public float Age, Width, FadeIn, FadeOut;
    }

    public sealed partial class EffectPlayer
    {
        /// <summary>Some of what there is to draw: each can be drawn on a thread of its own, as nothing moves meanwhile.</summary>
        public sealed class Batch
        {
            private const int Most = 128;

            /// <summary>So many of a node's particles, or of the grains of its Cloud.</summary>
            private struct Run
            {
                public EffectPlayer Player;
                public Live Node;
                public Drawing Look;
                public Vec4 All;
                public Particle Cloud;
                public int From, To;
            }

            private readonly List<Run> _runs = new List<Run>();
            private int _things;
            public readonly List<Drawn> Drawn = new List<Drawn>();

            /// <summary>Lists so many things in batches, on from the first `count` in the list (which grows, and is used again).</summary>
            private static void Add(List<Batch> all, ref int count, EffectPlayer player, Live node, Drawing look, Vec4 every, Particle cloud, int things)
            {
                for (int from = 0, to; from < things; from = to)
                {
                    if (count == 0 || all[count - 1]._things >= Most)
                    {
                        if (count == all.Count)
                        {
                            all.Add(new Batch());
                        }
                        all[count]._runs.Clear();
                        all[count++]._things = 0;
                    }
                    Batch b = all[count - 1];
                    to = Math.Min(things, from + Most - b._things);
                    b._things += to - from;
                    b._runs.Add(new Run { Player = player, Node = node, Look = look, All = every, Cloud = cloud, From = from, To = to });
                }
            }

            internal static void Add(List<Batch> all, ref int count, EffectPlayer player, Live node, Drawing look, Vec4 every)
            {
                if (look.Kind != Kind.Swarm)
                {
                    Add(all, ref count, player, node, look, every, null, node.Particles.Count);
                    return;
                }
                foreach (Particle p in node.Particles)
                {
                    Add(all, ref count, player, node, look, every, p, p.Grains?.Count ?? 0);
                }
            }

            public void Draw(Camera camera)
            {
                Drawn.Clear();
                foreach (Run r in _runs)
                {
                    int first = Drawn.Count;
                    if (r.Cloud != null)
                    {
                        r.Player.DrawSwarm(r.Node, r.Cloud, r.Look, r.All, r.From, r.To, camera, Drawn);
                    }
                    for (int i = r.From; r.Cloud == null && i < r.To; i++)
                    {
                        r.Player.Draw(r.Node, r.Node.Particles[i], r.Look, r.All, camera, Drawn);
                    }
                    for (int i = first; (r.Player.Blue > 0f || r.Player.Thick != 1f) && i < Drawn.Count; i++)
                    {
                        // shortcut: not a line's end nor a layer's own colour (the Rune Arc has none); needed for an effect that does.
                        Drawn d = Drawn[i];
                        // (As bright as the gold, what is thin and half clear was lost in Valheim, by day even its glow. The light it casts, brighter, turned the day's ground white behind it.)
                        bool trail = d.Look.Kind == Kind.Trail, thin = trail || !d.Look.Lit && Math.Min(d.X.Length(), d.Y.Length()) < 0.2f;
                        float blue = d.Look.Lit ? 4f : d.Look.Kind == Kind.Light ? 1.5f : trail ? 2f * r.Player.Blue : r.Player.Blue, thick = thin ? r.Player.Thick : 1f;
                        d.Color = r.Player.Blue <= 0f ? d.Color : new Vec4(d.Color.Z * 0.12f * blue, d.Color.Y * 0.45f * blue, d.Color.X * blue, d.Color.W);
                        (d.X, d.Y, d.Width, d.Alpha) = (d.X * thick, d.Y * thick, d.Width * thick, d.Alpha * (thick * thick));
                        Drawn[i] = d;
                    }
                }
            }
        }

        /// <summary>Adds everything to be seen now.</summary>
        public void Draw(Camera camera, List<Drawn> into)
        {
            var all = new List<Batch>();
            int count = 0;
            Gather(all, ref count);
            foreach (Batch b in all)
            {
                b.Draw(camera);
                into.AddRange(b.Drawn);
            }
        }

        /// <summary>Lists what there is to draw now, on from the first `count` in the list.</summary>
        public void Gather(List<Batch> into, ref int count)
        {
            if (_left > 0f)
            {
                Gather(_root, into, ref count);
            }
        }

        private void Gather(Live n, List<Batch> into, ref int count)
        {
            Fxr.Action a = n[Appearance];
            Drawing look = n.Of.Type == Fxr.Node.Basic ? Drawing.Of(a) : null;
            if (look != null && look.Kind != Kind.None && n.Particles.Count > 0)
            {
                Vec4 all = n[Modifier] == null ? Vec4.All(1f) : n[Modifier].P[4].At4(n.Age, n.Id, _external);
                Batch.Add(into, ref count, this, n, look, all);
            }
            foreach (Live c in n.Nodes)
            {
                Gather(c, into, ref count);
            }
        }

        private void Draw(Live n, Particle p, Drawing look, Vec4 all, Camera camera, List<Drawn> into)
        {
            Fxr.Action a = look.Action;
            float P(int i) => i < 0 ? 0f : a.P[i].At(p.Age, p.Id, _external);
            Vec4 P4(int i) => a.P[i].At4(p.Age, p.Id, _external);
            float Q(int i, float missing) => i < a.Q.Length ? a.Q[i].At(n.Age, n.Id, _external) : missing;
            bool attached = Attached(n);
            Vec3 at = attached ? n.At + n.Turn * p.At : p.At, to = at - camera.At;
            Vec3 ahead = camera.Turn * Vec3.UnitZ;
            var d = new Drawn
            {
                Look = look, At = at, Order = to.Dot(ahead) + (n[Attributes] == null ? 0f : Fxr.Action.Float(n[Attributes].A, 3)),
                Light = Q(0, 1f) * (OfSeal ? 1.33f : 1f), Alpha = Q(1, 1f) * _left, Cut = Q(6, 0f) / 255f, Fade = look.Fade < 0 ? 0f : P(look.Fade) / 255f, Nearer = P(look.Depth), Dark = Dark,
                Color1 = Vec4.All(1f), Color2 = Vec4.All(1f), Color3 = Vec4.All(1f), Uv1 = new Vec4(0f, 0f, 1f, 1f),
            };
            if (look.Kind == Kind.Light)
            {
                d.Color = a.P[0].At4(n.Age, n.Id, _external) * all;
                d.Light = Q(3, 1f) * Flicker(a, n) * _left * (_effect.Id == StarlightsStar ? 1.41f : OfSeal ? 1.38f : 1f);  // (a light's strength levels off: FxDraw.Lights. A seal's is a third stronger so)
                d.Radius = a.P[2].At(n.Age, n.Id, _external);
                into.Add(d);
                return;
            }
            float seen = Seen(a.B, to.Length());
            if (seen <= 0f || _effect.Id == SlungRock && look.Kind == Kind.Distortion)
            {
                return;
            }
            if (look.Kind == Kind.Flare)
            {
                d.Nearer = 1000f;  // shortcut: seen through everything; fade it by whether its source is in sight before one is used in Valheim
                for (int i = 0; i < look.Layers.Length; i++)
                {
                    if (look.Layers[i].Texture > 0)
                    {
                        float F(int k) => Fxr.Action.Float(a.A, 9 + 12 * i + k, 1f);
                        float w = P(3 * i), h = a.A[12 + 12 * i] != 0 ? w : P(3 * i + 1);
                        d.Look = look.Layers[i];
                        d.Color = P4(3 * i + 2).Clamp01() * new Vec4(F(4), F(5), F(6), F(7)) * all;
                        (d.X, d.Y, d.Z) = (camera.Turn * new Vec3(w, 0f, 0f), camera.Turn * new Vec3(0f, h, 0f), ahead);
                        into.Add(d);
                    }
                }
                return;
            }
            // (Nothing more is worked out for what is not in sight: of Scarlet Aeonia's petals a third.)
            float width = 0f, height = 0f, depth = 0f;
            if (look.Size >= 0)
            {
                // (The splinters and sparks a blade of glintstone breaks into: with the game's bloom blots of light, without it dust not to be seen by day.)
                float more = _since > 0f && (look.Texture == 31411 || look.Texture == 43011) ? 2.2f : 1f;
                width = P(look.Size) * p.Scale.X * more;
                height = look.Uniform ? width : P(look.Size + 1) * p.Scale.Y * more;
                depth = look.Uniform || look.Kind != Kind.Model && look.Kind != Kind.Distortion ? width : P(look.Size + 2) * p.Scale.Z;
                float off = look.Offset < 0 ? 0f : Math.Abs(P(look.Offset) * width) + Math.Abs(P(look.Offset + 1) * height) + Math.Abs(P(look.Offset + 2) * depth);
                if (look.Kind != Kind.Model && camera.Misses(to, 0.71f * Math.Max(Math.Abs(width), Math.Abs(height)) + off))
                {
                    return;
                }
            }
            // What is given at emission is kept; brightness goes above 1 only in the third colour.
            Vec4 color = look.Kind == Kind.Line ? P4(3) * P4(4) * P4(9)
                : P4(look.Color).Clamp01() * p.EmitColor * (look.Kind == Kind.Distortion || look.Kind == Kind.Blur ? Vec4.All(1f) : P4(look.Color + 2));
            d.Color = color * all;
            // (Carian Greatsword's blade has no colour of its own in the table: that of Carian Piercer's, which does, else it was white.)
            d.Color = look.Model == Greatsword ? new Vec4(Math.Min(d.Color.X, 0.37f * d.Color.Z), Math.Min(d.Color.Y, 0.58f * d.Color.Z), d.Color.Z, d.Color.W) : d.Color;
            d.Color.W *= seen;
            if (d.Color.W * d.Alpha < 0.002f && look.Blend != 1 && look.Blend != 3 && look.Kind != Kind.Trail)
            {
                return;
            }
            Vec3 going = Going(n, p);
            if (look.Kind == Kind.Line)
            {
                d.Color2 = d.Color * a.P[6].At4(n.Age, n.Id, _external);
                d.Color *= a.P[5].At4(n.Age, n.Id, _external);
                d.X = Quat.Cross(going, to).NormalizeOrZero() * (p.EmitWidth * P(7) * p.Scale.X);
                d.Y = going * (p.EmitLength * P(8) * p.Scale.Y);
                d.At -= d.Y * 0.5f;
                if (!camera.Misses(d.At - camera.At, 0.5f * (d.X.Length() + d.Y.Length())))
                {
                    into.Add(d);
                }
                return;
            }
            if (look.Kind == Kind.Trail)
            {
                (d.Trail, d.Age, d.Width) = (Smooth(p), p.Age, P(2) * p.EmitWidth * p.Scale.X);
                (d.FadeIn, d.FadeOut) = (P(4) / 100f, P(5) / 100f);
                // (One that has come to rest fades to where that is: over the time it has been there, it ended as if cut off.)
                for (int k = d.Trail.Count - 1; d.FadeOut > 0f && k > 1 && d.Trail[k].At.Distance(d.Trail[k - 1].At) < 0.001f; k--)
                {
                    d.Trail.RemoveAt(k);
                }
                int rows = Math.Max(1, look.Frames / look.Columns), row = (int)(P(look.Frame) + P(look.Frame + 1)) % Math.Max(1, look.Frames) / look.Columns;
                // shortcut: a trail's frames are taken as rows; none of the spells' has several to a row
                d.Uv1 = new Vec4(p.Scroll[0], row / (float)rows, a.A[10] != 0 ? P(12) : 0f, 1f / rows);
                d.Alpha *= p.Fading < 0f ? 1f : Math.Max(0f, 1f - p.Fading / look.TrailFade);
                // (A dark one that takes light, about the glowing ones of a swing, is air stirred: the game shows no more than a shimmer there, where it was a grey ribbon.)
                d.Alpha *= look.Lit ? Math.Min(1f, 1.2f * color.X) : 1f;
                (d.Light, d.Alpha) = _effect.Id == LegSwirls ? (4f * d.Light, 5f * d.Alpha) : (d.Light, d.Alpha);
                // (All but the very middle of a bolt is taken off, and the game's bloom makes up for it: by day that was a hair, Death Lightning's gold not to be seen.)
                d.Fade = Dark > 1f && look.Blend != 5 ? Math.Max(0.7f * d.Fade, 1f - 3f * (1f - d.Fade)) : d.Fade;
                into.Add(d);
                return;
            }
            Quat facing = look.Kind == Kind.Model ? ModelFacing(look.Orientation, to, going, n, p, camera) : Facing(look.Orientation, to, attached ? n.Turn : p.NodeTurn, attached ? n.Turn * p.Way : p.Way, camera);
            (float x, float y, float z) = look.Angle < 0 ? (0f, 0f, 0f) : (P(look.Angle) + p.Angles.X, P(look.Angle + 1) + p.Angles.Y, P(look.Angle + 2) + p.Angles.Z);
            if ((_effect.Id == Crystals || _effect.Id == ChargedCrystals) && look.Model == CrystalShard)
            {
                (facing, x, y) = (Turn, 0f, 0f);
            }
            Quat turn = look.Kind == Kind.Model ? Turned(x, y, z) : Quat.Euler(x, y, z);
            Vec3 Axis(Vec3 v, float size)
            {
                Vec3 r = turn * v;
                return facing * (look.ScaleFirst ? r * size : new Vec3(r.X * width, r.Y * height, r.Z * depth));
            }
            d.X = Axis(new Vec3(1f, 0f, 0f), width);
            d.Y = Axis(Vec3.UnitY, height);
            d.Z = Axis(Vec3.UnitZ, depth);
            if (look.Offset >= 0)
            {
                d.At += d.X * P(look.Offset) + d.Y * P(look.Offset + 1) + d.Z * P(look.Offset + 2);
            }
            if (look.Frames > 1)
            {
                float f = Math.Max(0f, Math.Min(P(look.Frame) + P(look.Frame + 1), look.Frames - 1));
                int i = (int)f, j = Math.Min(i + 1, look.Frames - 1), rows = (look.Frames + look.Columns - 1) / look.Columns;
                float w = 1f / look.Columns, h = 1f / rows;
                // (A model's texture coordinates are those of its first frame already.)
                bool whole = look.Kind == Kind.Model;
                d.Uv1 = new Vec4(i % look.Columns * w, i / look.Columns * h, whole ? 1f : w, whole ? 1f : h);
                d.Next = new Vec4((j % look.Columns - i % look.Columns) * w, (j / look.Columns - i / look.Columns) * h, look.Smooth ? f - i : 0f, 0f);
            }
            if (look.Kind == Kind.Layers)
            {
                (d.Color1, d.Color2, d.Color3) = (P4(18).Clamp01(), P4(19).Clamp01(), P4(20).Clamp01());
                Vec4 Layer(int k)  // scaled about the middle, then moved
                {
                    float su = P(28 + 6 * k), sv = P(29 + 6 * k);
                    return new Vec4(0.5f - su / 2f + P(26 + 6 * k) + p.Scroll[2 * k], 0.5f - sv / 2f + P(27 + 6 * k) + p.Scroll[2 * k + 1], su, sv);
                }
                Vec4 one = Layer(0), f = d.Uv1;
                d.Uv1 = new Vec4(f.X + f.Z * one.X, f.Y + f.W * one.Y, f.Z * one.Z, f.W * one.W);
                d.Uv2 = Layer(1);
                d.Uv3 = Layer(2);
            }
            else if (look.Kind == Kind.Model && look.Frames <= 1)
            {
                d.Age = p.Age * look.Speed;
                int uv = a.Type == 605 ? 20 : 21;
                if (look.Scroll.Length > 0)
                {
                    d.Uv1 = new Vec4(P(uv) + p.Scroll[0], P(uv + 1) + p.Scroll[1], 1f, 1f);
                }
                d.Light *= a.Type == 605 ? 1f : a.P[18].At(n.Age, n.Id, _external);
            }
            else if (look.Kind == Kind.Distortion)
            {
                (d.Strength, d.Radius) = (P(9), P(12));
                float su = Q(7, 1f), sv = Q(8, 1f);
                d.Uv2 = new Vec4(P(13) + p.Scroll[0], P(14) + p.Scroll[1], su, sv);
                d.Color1 = Vec4.All(p.Age * P(11));  // (how far it is stirred, in degrees)
            }
            else if (look.Kind == Kind.Blur)
            {
                d.Strength = P(9);
            }
            into.Add(d);
        }

        /// <summary>
        /// A particle's trail, bent where it turns: a sword's swing is over in a few frames, and straight from each to the next it had corners.
        /// (Catmull and Rom's curve through the points; the list is the particle's own, used again each frame.)
        /// </summary>
        private static List<TrailPoint> Smooth(Particle p)
        {
            List<TrailPoint> all = p.Trail, into = p.Smoothed = p.Smoothed ?? new List<TrailPoint>();
            into.Clear();
            for (int i = 0; i < all.Count; i++)
            {
                into.Add(all[i]);
                if (i + 1 == all.Count)
                {
                    break;
                }
                TrailPoint b = all[i], c = all[i + 1];
                Vec3 a = i > 0 ? all[i - 1].At : 2f * b.At - c.At, d = i + 2 < all.Count ? all[i + 2].At : 2f * c.At - b.At, on = c.At - b.At;
                int parts = Math.Min(8, 1 + (int)(Math.Max(Apart(b.At - a, on), Apart(on, d - c.At)) / 0.12f));
                for (int k = 1; k < parts; k++)
                {
                    float t = k / (float)parts, u = t * t, v = u * t;
                    into.Add(new TrailPoint
                    {
                        At = 0.5f * (2f * b.At + (c.At - a) * t + (2f * a - 5f * b.At + 4f * c.At - d) * u + (3f * b.At - a - 3f * c.At + d) * v),
                        Side = b.Side + (c.Side - b.Side) * t, Born = b.Born + (c.Born - b.Born) * t, U = b.U + (c.U - b.U) * t,
                    });
                }
            }
            return into;
        }

        /// <summary>The angle between two ways, in radians (0 where one is none).</summary>
        private static float Apart(Vec3 a, Vec3 b)
        {
            float l = a.Length() * b.Length();
            return l < 1e-8f ? 0f : (float)Math.Acos(Math.Max(-1f, Math.Min(1f, a.Dot(b) / l)));
        }

        /// <summary>Which way a particle goes in the world.</summary>
        private static Vec3 Going(Live n, Particle p)
        {
            Vec3 way = Attached(n) ? n.Turn * p.Way : p.Way, v = way * p.Speed - Vec3.UnitY * p.Faller;
            return p.Faller == 0f || v.LengthSquared() < 1e-8f ? way : v.Normalize();
        }

        /// <summary>
        /// Rain of Fire's drops: their flames are let go the way each falls. Their node, that takes its place alone from what it hangs on and not its turn, let them go
        /// along the world's Z, level, at 13 to 35 m/s: the drops fell, and their flames flew sideways.
        /// </summary>
        private const int FireRain = 542023;
        /// <summary>Starlight's star: its light on what is about the caster comes out a third stronger so (FxDraw.Lights takes the strong ones down).</summary>
        private const int StarlightsStar = 523502;
        /// <summary>What is always on a seal in the hand (490000 to 490080), a third brighter here.</summary>
        private bool OfSeal => _effect.Id / 100 == 4900;
        /// <summary>Rock Sling's rock: the air stirred about it is what is behind it, without it, and cut a crescent out of it.</summary>
        private const int SlungRock = 530132;
        /// <summary>Shattering Crystal's first crystals: each lies along its flight (they stuck out every way).</summary>
        private const int Crystals = 523197, ChargedCrystals = 523192, CrystalShard = 84016;
        /// <summary>The gold that winds about the legs as Wrath of Gold and Wrath from Afar are cast: hardly to be seen by Valheim's day.</summary>
        private const int LegSwirls = 525315;
        private const int Greatsword = 88301;

        /// <summary>A flat particle's: its Z points away from who should see it.</summary>
        private static Quat Facing(int mode, Vec3 to, Quat node, Vec3 way, Camera camera)
        {
            switch (mode)
            {
                case 1: return camera.Turn;
                case 2: return node;
                case 4: return Quat.Look(new Vec3(to.X, 0f, to.Z), Vec3.UnitY);
                case 5: return Quat.Euler(0f, -90f, 0f);
                case 6: return Quat.Look(to, camera.Turn * Vec3.UnitY);
                case 7:
                    // Its X along the way it was sent, turned about that to be seen: streaks and lightning lie along their pictures' width, and flames, whose pictures
                    // stand, are all rolled by -90. (About the emitter's Y, Catch Flame's four tongues were a blob, and the wind behind a boulder went across it.)
                    Vec3 seen = to - way * to.Dot(way);
                    return Quat.Look(seen, Quat.Cross(seen, way));
                default: return Quat.Identity;
            }
        }

        private static Quat ModelFacing(int mode, Vec3 to, Vec3 going, Live n, Particle p, Camera camera)
        {
            switch (mode)
            {
                case 1: return camera.Turn;
                case 2:
                    Quat q = Attached(n) ? n.Turn * p.Turn : p.Turn;  // (as emitted, until something turns it aside)
                    return (q * Vec3.UnitZ).Dot(going) > 0.9999f ? q : Quat.Look(going, Vec3.UnitY);
                case 3:
                case 5: return Quat.Look(new Vec3(0f, to.Y, to.Z), Vec3.UnitY);
                case 4: return Quat.Look(new Vec3(to.X, 0f, to.Z), Vec3.UnitY);
                default: return Quat.Identity;
            }
        }

        /// <summary>How much is seen from this far: too near and too far fade it (-1: no limit).</summary>
        private static float Seen(int[] fields, float distance)
        {
            float B(int i) => Fxr.Action.Float(fields, i, -1f);
            if (B(18) >= 0f && distance < B(18) || B(19) >= 0f && distance > B(19))
            {
                return 0f;
            }
            float seen = 1f;
            if (B(14) >= 0f && B(15) >= 0f && B(14) > B(15))
            {
                seen *= Math.Max(0f, Math.Min(1f, (distance - B(15)) / (B(14) - B(15))));
            }
            if (B(16) >= 0f && B(17) >= 0f && B(17) > B(16))
            {
                seen *= Math.Max(0f, Math.Min(1f, (B(17) - distance) / (B(17) - B(16))));
            }
            return seen;
        }

        /// <summary>A light's: between full and its least, changing at random intervals (their course is a guess).</summary>
        private static float Flicker(Fxr.Action a, Live n)
        {
            float each = (Fxr.Action.Float(a.B, 7) + Fxr.Action.Float(a.B, 8, 1f)) / 2f;
            if (a.B[1] == 0 || each <= 0f)
            {
                return 1f;
            }
            int i = (int)(n.Age / each);
            float x = n.Age / each - i, low = Fxr.Action.Float(a.B, 9, 1f);
            float from = Fxr.Property.Random(n.Id, i), to = Fxr.Property.Random(n.Id, i + 1);
            return low + (1f - low) * (from + (to - from) * x);
        }

        /// <summary>What a particle gets at emission from its appearance.</summary>
        private void Dress(Live n, Particle p, Drawing look)
        {
            Fxr.Action a = look.Action;
            if (look.Color >= 0)
            {
                Vec4 c = a.P[look.Color + 1].At4(look.Kind == Kind.Distortion || look.Kind == Kind.Blur ? 0f : n.Age, p.Id, _external);
                p.EmitColor = c.Clamp01();
            }
            float Vary(int i) => 1f + (Fxr.Action.Float(a.A, look.Vary + i, 1f) - 1f) * Random();
            if (look.Vary >= 0)
            {
                float x = Vary(0), y = Vary(1);
                p.Scale = new Vec3(p.Scale.X * x, p.Scale.Y * y, p.Scale.Z * (look.Kind == Kind.Sprite ? 1f : Vary(2)));
            }
            if (look.Kind == Kind.Line)
            {
                p.EmitWidth = a.P[1].At(n.Age, p.Id, _external);
                p.EmitLength = a.P[2].At(n.Age, p.Id, _external);
            }
            else if (look.Kind == Kind.Trail)
            {
                p.EmitWidth = a.P[3].At(n.Age, p.Id, _external);
                p.Trail = new List<TrailPoint>();
                p.Scroll[0] = Fxr.Action.Float(a.A, 17) * Random();
            }
        }

        private void Extend(Live n, Particle p, Drawing look, float dt)
        {
            if (_effect.Round > 0f)
            {
                const int parts = 8;
                p.Trail.Clear();
                for (int i = 0; i <= parts; i++)
                {
                    float f = i / (float)parts, way = f * Fxr.Arc * (float)Math.PI / 180f;
                    p.Trail.Add(new TrailPoint { At = n.At + n.Turn * new Vec3((float)Math.Sin(way), 0f, (float)Math.Cos(way)) * _effect.Round, Born = p.Age + f * 0.01f, U = f });
                }
                return;
            }
            Fxr.Action a = look.Action;
            float on = a.P[12].At(p.Age, p.Id, _external) * dt / Tick;
            Vec3 at = Attached(n) ? n.At + n.Turn * p.At : p.At;
            if (look.Frames > 1 && p.Trail.Count > 0)
            {
                // A bolt down from the sky in two frames shows its picture, four times as long as wide, no longer than that: drawn out over
                // the 15 m, the lightning was straight lines. (By how the game's bend.)
                on = Math.Max(on, at.Distance(p.Trail[p.Trail.Count - 1].At) / Math.Max(4f * a.P[2].At(p.Age, p.Id, _external) * p.EmitWidth * p.Scale.X, 0.1f));
            }
            float u = p.Trail.Count == 0 ? 0f : p.Trail[p.Trail.Count - 1].U + on;
            Vec3 side = look.Orientation == 1 ? n.Turn * Vec3.UnitZ : look.Orientation == 2 || look.Orientation == 4 ? Vec3.UnitY
                : look.Orientation == 3 ? new Vec3(1f, 0f, 0f) : look.Orientation == 5 ? new Vec3(1f, 1f, 1f).Normalize() : Vec3.Zero;
            p.Trail.RemoveAll(t => p.Age - t.Born > look.TrailLife);
            var now = new TrailPoint
            {
                At = at, Side = side, Born = p.Age, U = u,
            };
            // The newest goes along with the particle until it is far enough from the one before.
            if (p.Trail.Count > 1 && p.Age - p.Trail[p.Trail.Count - 2].Born < look.TrailStep)
            {
                p.Trail[p.Trail.Count - 1] = now;
                return;
            }
            p.Trail.Add(now);
        }
    }
}
