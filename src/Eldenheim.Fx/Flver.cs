using System;
using System.IO;
using System.Text;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>
    /// The shape of an effect's model (sfx/*.ffxbnd's .flver): its first mesh at full detail, which is all those
    /// models have.
    /// </summary>
    public sealed class Flver
    {
        public Vec3[] At, Normal, Tangent;
        public Vec4[] Color;
        public float[] U, V;
        public int[] Triangles;
        /// <summary>The colour texture's name, as s34031_a; null if there is none.</summary>
        public string Picture;

        private readonly byte[] _d;

        public Flver(byte[] file)
        {
            _d = file;
            if (file.Length < 0x80 || Encoding.ASCII.GetString(file, 0, 5) != "FLVER")
            {
                throw new InvalidDataException("not a model of Elden Ring's");
            }
            int data = I(0xC), materials = I(0x18), meshes = I(0x20), sets = I(0x50), buffers = I(0x24), layouts = I(0x54), textures = I(0x58);
            int mesh = 0x80 + I(0x14) * 64 + materials * 32 + I(0x1C) * 128, set = mesh + meshes * 48, buffer = set + sets * 32;
            int layout = buffer + buffers * 32, texture = layout + layouts * 16;

            int faces = set + 32 * I(I(mesh + 36));
            for (int i = 0; i < I(mesh + 32) && I(faces) != 0; i++)  // (the others are coarser, for afar)
            {
                faces = set + 32 * I(I(mesh + 36) + 4 * i);
            }
            if (_d[faces + 4] != 0 || I(faces + 24) == 32)
            {
                throw new InvalidDataException("a model made another way than the effects' are");
            }
            Triangles = new int[I(faces + 8)];
            for (int i = 0; i < Triangles.Length; i++)
            {
                Triangles[i] = BitConverter.ToUInt16(_d, data + I(faces + 12) + 2 * i);
            }

            int vb = buffer + 32 * I(I(mesh + 44)), size = I(vb + 8), count = I(vb + 12), from = data + I(vb + 28), parts = layout + 16 * I(vb + 4);
            (At, Normal, Tangent, Color, U, V) = (new Vec3[count], new Vec3[count], new Vec3[count], new Vec4[count], new float[count], new float[count]);
            for (int v = 0; v < count; v++)
            {
                Color[v] = Vec4.All(1f);
                for (int i = 0; i < I(parts); i++)
                {
                    int p = I(parts + 12) + 20 * i, at = from + size * v + I(p + 4), type = I(p + 8);
                    switch (I(p + 12))
                    {
                        case 0 when type == 2:
                            At[v] = new Vec3(F(at), F(at + 4), F(at + 8));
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
                            Color[v] = new Vec4(_d[at] / 255f, _d[at + 1] / 255f, _d[at + 2] / 255f, _d[at + 3] / 255f);
                            break;
                    }
                }
            }
            for (int i = 0; i < textures; i++)
            {
                string name = Path.GetFileNameWithoutExtension(Text(I(texture + 32 * i)).Replace('\\', '/'));
                Picture = Picture == null && name.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? name.ToLowerInvariant() : Picture;
            }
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
