using System;
using System.Collections.Generic;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// Action 10000: a cloud of many simple sprites, which the game moves on the graphics card. Here they are moved like
    /// the rest. Its own numbers for what happens to a grain; what the reference doesn't know the use of is left out,
    /// and so are bouncing off things and being drawn as streaks.
    /// </summary>
    public sealed partial class EffectPlayer
    {
        internal sealed class Grain
        {
            public Vec3 At, Speed, Gain;
            public Quat Heading = Quat.Identity;
            public float Age, Next, Angle, Width, Height;
            public int Frame;
        }

        /// <summary>Emits (as long as its node lives) and moves the grains; false when there will be no more.</summary>
        private bool Swarm(Live n, Particle p, float dt, bool emits)
        {
            Fxr.Action a = n[Appearance];
            float F(int i, float missing = 0f) => Fxr.Action.Float(a.A, i, missing);
            float P(int i, float age) => a.P[i].At(age, p.Id, _external);
            float Between(float low, float high) => low + (high - low) * Random();
            Vec3 Among(int low, int high) => new Vec3(Between(F(low), F(high)), Between(F(low + 1), F(high + 1)), Between(F(low + 2), F(high + 2)));
            float life = a.A[31] * Tick;
            p.Grains = p.Grains ?? new List<Grain>();
            p.NextTurn -= dt;
            while (emits && p.NextTurn <= 0.0001f && (a.A[28] == 0 || p.Emissions < a.A[29]))
            {
                p.Emissions++;
                p.NextTurn += Math.Max(1f, Between(a.A[26], a.A[27])) * Tick;
                for (int i = a.A[22] + (int)Math.Round(Between(a.A[23], a.A[24])); i > 0; i--)
                {
                    // Anywhere in the box but for its inmost part (the other shapes are taken as boxes).
                    Vec3 at;
                    int tries = 0;
                    do
                    {
                        at = new Vec3(2f * Random() - 1f, 2f * Random() - 1f, 2f * Random() - 1f);
                    }
                    while (Math.Max(Math.Max(Math.Abs(at.X), Math.Abs(at.Y)), Math.Abs(at.Z)) < F(15) && ++tries < 20);
                    at = new Vec3(at.X * F(6) / 2f, at.Y * F(7) / 2f, at.Z * F(8) / 2f);
                    at = Quat.Euler(F(9), F(10), F(11)) * at + new Vec3(F(34), F(35), F(36)) + Among(37, 40);
                    float width = F(71, 1f) + Between(F(74), F(77));
                    p.Grains.Add(new Grain
                    {
                        At = n.At + n.Turn * at, Speed = n.Turn * (new Vec3(F(43), F(44), F(45)) + Among(46, 49)), Gain = n.Turn * Among(52, 55), Angle = F(60) * (2f * Random() - 1f),
                        Width = width, Height = a.A[70] != 0 ? width : F(72, 1f) + Between(F(75), F(78)), Frame = a.A[108] == 0 ? -1 : (int)(Random() * (Math.Max(a.A[110], 0) + 1)),
                    });
                }
            }
            for (int i = p.Grains.Count - 1; i >= 0; i--)
            {
                Grain g = p.Grains[i];
                g.Age += dt;
                if (g.Age >= life)
                {
                    p.Grains.RemoveAt(i);
                    continue;
                }
                g.Next -= dt;
                if (a.A[146] != 0 && g.Next <= 0f)
                {
                    g.Next += Math.Max(1f, Random() * a.A[147]) * Tick;
                    g.Heading *= Aside(P(19, g.Age) * Random());
                }
                Vec3 more = g.Gain + n.Turn * new Vec3(P(4, g.Age), P(5, g.Age), P(6, g.Age));
                g.Speed += (more - Vec3.UnitY * P(18, g.Age)) * dt;
                g.At += g.Heading * g.Speed * dt;
                g.Width += P(10, g.Age) * dt;
                g.Height += P(a.A[70] != 0 ? 10 : 11, g.Age) * dt;
            }
            return emits || p.Grains.Count > 0;
        }

        private void DrawSwarm(Live n, Particle p, Drawing look, Vec4 color, int from, int to, Camera camera, List<Drawn> into)
        {
            Fxr.Action a = look.Action;
            float Q(int i) => i < a.Q.Length ? a.Q[i].At(n.Age, n.Id, _external) : 1f;
            color.W *= Seen(a.B, ((Attached(n) ? n.At + n.Turn * p.At : p.At) - camera.At).Length());
            var all = new Drawn
            {
                Look = look, Light = Q(0) * Fxr.Action.Float(a.A, 95, 1f), Alpha = Q(1) * _left * Fxr.Action.Float(a.A, 96, 1f), Cut = a.Q.Length > 6 ? Q(6) / 255f : 0f, Dark = Dark,
                Color1 = Vec4.All(1f), Color2 = Vec4.All(1f), Color3 = Vec4.All(1f),
            };
            if (color.W <= 0f)
            {
                return;
            }
            for (int i = from; i < to; i++)
            {
                Grain g = p.Grains[i];
                if (camera.Misses(g.At - camera.At, 0.71f * Math.Max(Math.Abs(g.Width), Math.Abs(g.Height))))
                {
                    continue;
                }
                Quat turn = camera.Turn * Quat.Euler(0f, 0f, g.Angle);
                all.At = g.At;
                all.Order = (g.At - camera.At).Dot(camera.Turn * Vec3.UnitZ);
                all.Color = color * a.P[13].At4(g.Age, p.Id, _external);
                (all.X, all.Y, all.Z) = (turn * new Vec3(g.Width, 0f, 0f), turn * new Vec3(0f, g.Height, 0f), turn * Vec3.UnitZ);
                int frame = g.Frame >= 0 ? g.Frame : (int)Math.Max(0f, Math.Min(a.P[15].At(g.Age, p.Id, _external), look.Frames - 1)), rows = Math.Max(1, look.Frames / look.Columns);
                all.Uv1 = new Vec4(frame % look.Columns / (float)look.Columns, frame / look.Columns / (float)rows, 1f / look.Columns, 1f / rows);
                into.Add(all);
            }
        }
    }
}
