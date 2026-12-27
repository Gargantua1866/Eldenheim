using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// The shape of an effect's model (sfx/*.ffxbnd's .flver), at full detail.
    /// </summary>
    public sealed class Flver
    {
        /// <summary>What has one material. Its pictures are the model's own, before the material's; as s34031_a, or null.</summary>
        public sealed class Part
        {
            public int[] Triangles;
            public string Material, Picture, Bumps, Glow;
        }

        /// <summary>A bone's place in the still model.</summary>
        public struct Bone
        {
            public string Name;
            public int Parent;
            public Vec3 At;
            public Quat Turn;
            /// <summary>How large what is on it is (the same each way).</summary>
            public float Size;
        }

        public Bone[] Bones;
        /// <summary>Four bones for each corner, and how much each counts; empty if nothing is to move.</summary>
        public byte[] Holds = new byte[0];
        public float[] Weights = new float[0];
        public Vec3[] At = new Vec3[0], Normal = new Vec3[0], Tangent = new Vec3[0];
        public Vec4[] Color = new Vec4[0];
        public float[] U = new float[0], V = new float[0];
        public Part[] Parts;

        private readonly byte[] _d;

        /// <param name="inBone">What isn't skinned lies in its bone (see Drawing.InBone).</param>
        public Flver(byte[] file, bool inBone = false)
        {
            _d = file;
            if (file.Length < 0x80 || Encoding.ASCII.GetString(file, 0, 5) != "FLVER")
            {
                throw new InvalidDataException("not a model of Elden Ring's");
            }
            int data = I(0xC), materials = I(0x18), meshes = I(0x20), sets = I(0x50), buffers = I(0x24), layouts = I(0x54);
            int mesh = 0x80 + I(0x14) * 64 + materials * 32 + I(0x1C) * 128, set = mesh + meshes * 48, buffer = set + sets * 32;
            int layout = buffer + buffers * 32, texture = layout + layouts * 16;

            Bones = new Bone[I(0x1C)];
            for (int i = 0; i < Bones.Length; i++)
            {
                int p = 0x80 + I(0x14) * 64 + materials * 32 + 128 * i;
                var turn = new Vec3(F(p + 16), F(p + 20), F(p + 24)) * (180f / (float)Math.PI);
                Bone b = Bones[i] = new Bone
                {
                    Name = Text(I(p + 12)), Parent = BitConverter.ToInt16(_d, p + 28), At = new Vec3(F(p), F(p + 4), F(p + 8)), Size = F(p + 32),
                    Turn = Quat.Axis(Vec3.UnitY, turn.Y) * Quat.Axis(Vec3.UnitZ, turn.Z) * Quat.Axis(new Vec3(1f, 0f, 0f), turn.X),
                };
                if (b.Parent >= 0 && b.Parent < i)
                {
                    Bone of = Bones[b.Parent];
                    (Bones[i].At, Bones[i].Turn) = (of.At + of.Turn * b.At, of.Turn * b.Turn);
                }
            }

            Parts = new Part[meshes];
            var made = new int[buffers];  // (vertices from a buffer several parts use are read once)
            int all = 0;
            for (int m = 0; m < meshes; m++, mesh += 48)
            {
                int faces = set + 32 * I(I(mesh + 36));
                for (int i = 0; i < I(mesh + 32) && I(faces) != 0; i++)  // (the others are coarser, for afar)
                {
                    faces = set + 32 * I(I(mesh + 36) + 4 * i);
                }
                if (_d[faces + 4] != 0 || I(faces + 24) == 32)
                {
                    throw new InvalidDataException("a model made another way than the effects' are");
                }
                int which = I(I(mesh + 44));
                if (made[which] == 0)
                {
                    Vertices(buffer + 32 * which, data, layout);
                    if (inBone && _d[mesh] == 0)
                    {
                        Still(all, Math.Max(0, I(mesh + 16)));
                    }
                    made[which] = 1 + all;
                    all = At.Length;
                }
                Part part = Parts[m] = new Part { Triangles = new int[I(faces + 8)] };
                for (int i = 0; i < part.Triangles.Length; i++)
                {
                    part.Triangles[i] = made[which] - 1 + BitConverter.ToUInt16(_d, data + I(faces + 12) + 2 * i);
                }
                int of = 0x80 + I(0x14) * 64 + 32 * I(mesh + 4);
                part.Material = Matbin.Name(Text(I(of + 4)));
                for (int i = I(of + 12); i < I(of + 12) + I(of + 8); i++)
                {
                    string name = Matbin.Name(Text(I(texture + 32 * i)));
                    part.Picture = part.Picture == null && name.EndsWith("_a") ? name : part.Picture;
                    part.Bumps = part.Bumps == null && name.EndsWith("_n") ? name : part.Bumps;
                    part.Glow = part.Glow == null && name.EndsWith("_em") ? name : part.Glow;
                }
            }
        }

        /// <summary>
        /// Glintstone Pebble's tail and the streaks of Comet Azur and Placidusax's Ruin lie along the way they fly by their bones' turns. (Taken as they are, they
        /// stood across it, rolled about it at random.)
        /// </summary>
        private void Still(int first, int node)
        {
            for (int v = first; v < At.Length; v++)
            {
                int bone = Holds.Length > 0 && Holds[4 * v] < Bones.Length ? Holds[4 * v] : node;
                if (bone < Bones.Length)
                {
                    Bone b = Bones[bone];
                    (At[v], Normal[v], Tangent[v]) = (b.At + b.Turn * (At[v] * b.Size), b.Turn * Normal[v], b.Turn * Tangent[v]);
                }
            }
        }

        private void Vertices(int vb, int data, int layout)
        {
            int size = I(vb + 8), count = I(vb + 12), from = data + I(vb + 28), parts = layout + 16 * I(vb + 4);
            int first = At.Length;
            Vertices(first + count);
            for (int v = first; v < first + count; v++)
            {
                Color[v] = Vec4.All(1f);
                for (int i = 0; i < I(parts); i++)
                {
                    int p = I(parts + 12) + 20 * i, at = from + size * (v - first) + I(p + 4), type = I(p + 8);
                    switch (I(p + 12))
                    {
                        case 0 when type == 2:
                            At[v] = new Vec3(F(at), F(at + 4), F(at + 8));
                            break;
                        case 1 when type == 19:
                            for (int k = 0; k < 4; k++)
                            {
                                Weights[4 * v + k] = _d[at + k] / 255f;
                            }
                            break;
                        case 2 when type == 17:
                            Buffer.BlockCopy(_d, at, Holds, 4 * v, 4);
                            break;
                        case 3 when type == 17 || type == 19:
                            Normal[v] = Way(at);
                            break;
                        case 6 when type == 17 || type == 19:
                            Tangent[v] = Way(at);
                            break;
                        case 5 when (type == 21 || type == 22) && I(p + 16) == 0:
                            (U[v], V[v]) = (BitConverter.ToInt16(_d, at) / 2048f, BitConverter.ToInt16(_d, at + 2) / 2048f);
                            break;
                        case 10 when type == 19:
                            Color[v] = new Vec4(1f, 1f, 1f, _d[at + 3] / 255f);  // (the colours are only marks: a whole model magenta or red)
                            break;
                    }
                }
                // (What the file has goes along the picture's height. Taken for its width, every bump of a stone or a staff was lit from a quarter turn beside the light.)
                Tangent[v] = Quat.Cross(Tangent[v], Normal[v]).NormalizeOrZero();
            }
        }

        /// <summary>Closes the open ends wider than this, each with a point in its middle (the shoulder's end of Dragonclaw's arm: the game hides it in smoke).</summary>
        public void Close(float wide)
        {
            var one = new Dictionary<Vec3, int>();
            int Same(int v) => one.TryGetValue(At[v], out int first) ? first : one[At[v]] = v;
            var edges = new HashSet<(int From, int To)>();
            foreach (Part part in Parts)
            {
                for (int i = 0; i < part.Triangles.Length; i++)
                {
                    edges.Add((Same(part.Triangles[i]), Same(part.Triangles[i % 3 == 2 ? i - 2 : i + 1])));
                }
            }
            Dictionary<int, int> next = edges.Where(e => e.From != e.To && !edges.Contains((e.To, e.From))).GroupBy(e => e.From).ToDictionary(e => e.Key, e => e.First().To);
            while (next.Count > 0)
            {
                var rim = new List<int>();
                for (int v = next.Keys.First(); next.TryGetValue(v, out int to); v = to)
                {
                    rim.Add(v);
                    next.Remove(v);
                }
                Vec3 middle = rim.Aggregate(Vec3.Zero, (sum, v) => sum + At[v]) * (1f / rim.Count);
                if (rim.Max(v => At[v].Distance(middle)) < wide)
                {
                    continue;
                }
                int m = At.Length;
                Vertices(m + 1);
                (At[m], Normal[m], Tangent[m], Color[m], U[m], V[m]) = (middle, rim.Aggregate(Vec3.Zero, (sum, v) => sum + Normal[v]).NormalizeOrZero(), Tangent[rim[0]], Color[rim[0]], U[rim[0]], V[rim[0]]);
                Array.Copy(Holds, 4 * rim[0], Holds, 4 * m, 4);
                Array.Copy(Weights, 4 * rim[0], Weights, 4 * m, 4);
                Parts[0].Triangles = Parts[0].Triangles.Concat(rim.SelectMany((v, i) => new[] { rim[(i + 1) % rim.Count], v, m })).ToArray();
            }
        }

        private void Vertices(int count)
        {
            Array.Resize(ref At, count);
            Array.Resize(ref Normal, count);
            Array.Resize(ref Tangent, count);
            Array.Resize(ref Color, count);
            Array.Resize(ref U, count);
            Array.Resize(ref V, count);
            Array.Resize(ref Holds, 4 * count);
            Array.Resize(ref Weights, 4 * count);
        }

        private int I(int at) => BitConverter.ToInt32(_d, at);
        private float F(int at) => BitConverter.ToSingle(_d, at);
        private Vec3 Way(int at) => new Vec3(_d[at] - 127f, _d[at + 1] - 127f, _d[at + 2] - 127f).NormalizeOrZero();

        private string Text(int at)
        {
            int end = at;
            while (_d[end] != 0 || _d[end + 1] != 0)
            {
                end += 2;
            }
            return Encoding.Unicode.GetString(_d, at, end - at);
        }
    }
}
