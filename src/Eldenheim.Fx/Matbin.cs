using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>What a model's surface is made of (the material packs' .matbin): the pictures and numbers drawn with here.</summary>
    public sealed class Matbin
    {
        /// <summary>Names of the colour, bump and glow pictures, as s34050_a; null where it has none of its own.</summary>
        public string Picture, Bumps, Glow;
        /// <summary>The glow's colour and strength (the material's color_1 and float_1).</summary>
        public Vec4 Glows = Vec4.All(1f);
        /// <summary>The glow round it (Drawing.Halo).</summary>
        public Vec4 Halo = new Vec4(0f, 0f, 0f, -1f);
        /// <summary>A crystal's colour (its picture is grey), or null: how deep it is and how it is lit, together, and as deep again as light that went through it.</summary>
        public Vec3? Crystal;
        /// <summary>The names of all its colour pictures, the world's own too, and how often its shared one repeats.</summary>
        public readonly HashSet<string> Colours = new HashSet<string>();
        public float Across = 1f, Down = 1f;
        /// <summary>The colour of one whose picture is plain white, or null.</summary>
        public Vec3? Plain;
        /// <summary>What such a one shines with, how strongly, the more the further it is turned from the eye, and by what power of that (Maliketh's black blade: a red all over but for black flecks); no power: it doesn't.</summary>
        public Vec4 Edge;
        public float Fall;
        /// <summary>How many times brighter than its picture it is: 20 for the plain glowing kind (S[A]_add), which most shots' tails and rings are of.</summary>
        public float Power = 1f;
        /// <summary>Where the colour picture's alpha is under this there is nothing.</summary>
        public float Cut;

        public Matbin(byte[] d)
        {
            int I(int at) => BitConverter.ToInt32(d, at);
            float F(int at) => BitConverter.ToSingle(d, at);
            string Text(int at)
            {
                int end = at;
                while (d[end] != 0 || d[end + 1] != 0)
                {
                    end += 2;
                }
                return Encoding.Unicode.GetString(d, at, end - at);
            }
            if (d.Length < 0x38 || I(0) != 0x42414D)
            {
                throw new InvalidDataException("not a material of Elden Ring's");
            }
            int numbers = I(0x1C), pictures = I(0x20), p = 0x38;
            Vec3 tint = Vec3.Zero;
            for (int i = 0; i < numbers; i++, p += 0x28)
            {
                string name = Text(I(p));
                int at = I(p + 8);
                if (name == "g_AlphaRef")
                {
                    Cut = I(at) / 255f;
                }
                else if (name == "group_3_CommonUV-UVParam")
                {
                    (Across, Down) = (F(at), F(at + 4));
                }
                else if (name == "g_DiffuseColorPower")
                {
                    Power = F(at);
                }
                else if (name == "g_GlowScale")
                {
                    Halo = new Vec4(F(at), F(at + 4), F(at + 8), F(at + 12));
                }
                else if (name.EndsWith("Crystal_snp_0_color_10") || name.EndsWith("Sun_snp_0_color_0") || name.StartsWith("C_Crystal") && (name.EndsWith("_color_5") || name.EndsWith("_color_6")))
                {
                    tint += new Vec3(F(at), F(at + 4), F(at + 8)) * Math.Min(F(at + 16), 1f);
                }
                else if (name.EndsWith("__Glow_snp_0_color_0"))
                {
                    Plain = new Vec3(F(at) * F(at), F(at + 4) * F(at + 4), F(at + 8) * F(at + 8));
                }
                else if (name.EndsWith("__Falloff_snp_0_color_2"))
                {
                    Plain = new Vec3(F(at), F(at + 4), F(at + 8));
                }
                else if (name.EndsWith("__Falloff_snp_0_color_3"))
                {
                    Edge = new Vec4(F(at) * F(at), F(at + 4) * F(at + 4), F(at + 8) * F(at + 8), Edge.W);
                }
                else if (name.EndsWith("__Falloff_snp_0_float_3"))
                {
                    Edge.W = F(at);
                }
                else if (name.EndsWith("__Falloff_snp_0_float_4"))
                {
                    Fall = F(at);
                }
                else if (name.EndsWith("0_color_1"))
                {
                    Glows = new Vec4(F(at), F(at + 4), F(at + 8), Glows.W);
                }
                else if (name.EndsWith("0_float_1"))
                {
                    Glows.W = F(at);
                }
            }
            if (Math.Max(tint.X, Math.Max(tint.Y, tint.Z)) is float most && most > 0f)
            {
                tint /= most;
                Crystal = new Vec3(tint.X * tint.X, tint.Y * tint.Y, tint.Z * tint.Z);
            }
            for (int i = 0; i < pictures; i++, p += 0x30)
            {
                string kind = Text(I(p)), path = Text(I(p + 8)), file = Name(path);
                if (kind.Contains("AlbedoMap"))
                {
                    Colours.Add(file);
                }
                if (file.Length < 2 || file[0] != 's' || !char.IsDigit(file[1]))  // (the world's own, in packs of their own)
                {
                    continue;
                }
                Picture = kind.Contains("AlbedoMap") ? Picture ?? file : Picture;
                Bumps = kind.Contains("NormalMap") ? Bumps ?? file : Bumps;
                Glow = kind.Contains("EmissiveMap") && file.EndsWith("_em") ? Glow ?? file : Glow;
            }
            Plain = Picture == White ? Plain : null;
            Fall = Plain == null ? 0f : Fall;
        }

        private const string White = "s00001_a";

        /// <summary>A path's file name in small letters without its ending, as the effects' files are named here.</summary>
        public static string Name(string path) => Path.GetFileNameWithoutExtension(path.Replace('\\', '/')).ToLowerInvariant();
    }
}
