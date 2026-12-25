using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Eldenheim.Maker
{
    /// <summary>An RGBA picture: read from a BC7 texture, cropped, shrunk as Pillow does it and written as a PNG.</summary>
    internal sealed class Picture
    {
        public readonly int Width, Height;
        public readonly byte[] Rgba;

        public Picture(int width, int height)
        {
            Width = width;
            Height = height;
            Rgba = new byte[width * height * 4];
        }

        // ---- BC7 ----

        // Subsets of a block's pixels by partition, 1 and 2 bits a pixel, and each later subset's anchor pixel.
        private static readonly ushort[] Two =
        {
            0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec, 0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000,
            0xf710, 0x008e, 0x7100, 0x08ce, 0x008c, 0x7310, 0x3100, 0x8cce, 0x088c, 0x3110, 0x6666, 0x366c, 0x17e8, 0x0ff0, 0x718e, 0x399c,
            0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a, 0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x0660,
            0x0272, 0x04e4, 0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718, 0xccf0, 0x0fcc, 0x7744, 0xee22,
        };
        private static readonly uint[] Three =
        {
            0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0, 0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500,
            0x90909090, 0x94949494, 0xa4a4a4a4, 0xa9a59450, 0x2a0a4250, 0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454, 0x6a6a4040,
            0xa4a45000, 0x1a1a0500, 0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400, 0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200, 0xa9a58000,
            0x5090a0a8, 0xa8a09050, 0x24242424, 0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444, 0x66660000, 0xa5a0a5a0,
            0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600, 0xaa444444, 0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414,
            0x96960000, 0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000, 0x40804080, 0xa9a8a9a8, 0xaaaaaa44, 0x2a4a5254,
        };
        private static readonly byte[] TwoAnchor =
        {
            15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
            15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
        };
        private static readonly byte[] ThreeAnchorB =
        {
            3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
            8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
        };
        private static readonly byte[] ThreeAnchorC =
        {
            15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
            15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
        };
        private static readonly byte[][] Weights =
        {
            null, null, new byte[] { 0, 21, 43, 64 }, new byte[] { 0, 9, 18, 27, 37, 46, 55, 64 },
            new byte[] { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 },
        };
        // By mode: subsets, partition bits, rotation bits, index selector bit, colour bits, alpha bits, a low bit an endpoint, a low bit a subset, index bits, second index bits.
        private static readonly byte[][] Modes =
        {
            new byte[] { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 }, new byte[] { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
            new byte[] { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 }, new byte[] { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
            new byte[] { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 }, new byte[] { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
            new byte[] { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 }, new byte[] { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
        };

        /// <summary>A DDS file's largest picture: BC7, as all the game's icons are.</summary>
        public static Picture FromDds(Blob d)
        {
            if (!d.Is("DDS ") || d.Ascii(84, 4) != "DX10" || d.I32(128) != 98 && d.I32(128) != 99)
            {
                throw new InvalidDataException("not a BC7 texture");
            }
            var p = new Picture(d.I32(16), d.I32(12));
            int at = 148;
            var block = new byte[64];
            for (int y = 0; y < p.Height; y += 4)
            {
                for (int x = 0; x < p.Width; x += 4, at += 16)
                {
                    Block(d.U64(at), d.U64(at + 8), block);
                    for (int row = 0; row < 4 && y + row < p.Height; row++)
                    {
                        Buffer.BlockCopy(block, row * 16, p.Rgba, ((y + row) * p.Width + x) * 4, Math.Min(4, p.Width - x) * 4);
                    }
                }
            }
            return p;
        }

        private static void Block(ulong low, ulong high, byte[] into)
        {
            int at = 0;
            int Read(int n)
            {
                if (n == 0)
                {
                    return 0;
                }
                ulong v = at >= 64 ? high >> (at - 64) : at == 0 ? low : low >> at | high << (64 - at);
                at += n;
                return (int)(v & ((1UL << n) - 1));
            }
            int mode = 0;
            while (mode < 8 && Read(1) == 0)
            {
                mode++;
            }
            if (mode == 8)
            {
                Array.Clear(into, 0, 64);
                return;
            }
            byte[] m = Modes[mode];
            int subsets = m[0], partition = Read(m[1]), rotation = Read(m[2]), select = Read(m[3]), ends = subsets * 2;
            // Endpoints: channel by channel.
            var e = new int[ends, 4];
            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i < ends; i++)
                {
                    e[i, c] = c < 3 ? Read(m[4]) : m[5] > 0 ? Read(m[5]) : 255;
                }
            }
            int colour = m[4], alpha = m[5];
            if (m[6] + m[7] > 0)
            {
                int bit = 0;
                for (int i = 0; i < ends; i++)
                {
                    bit = m[6] > 0 || (i & 1) == 0 ? Read(1) : bit;
                    for (int c = 0; c < (alpha > 0 ? 4 : 3); c++)
                    {
                        e[i, c] = e[i, c] << 1 | bit;
                    }
                }
                colour++;
                alpha += alpha > 0 ? 1 : 0;
            }
            for (int i = 0; i < ends; i++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int bits = c < 3 ? colour : alpha;
                    if (bits > 0)
                    {
                        int v = e[i, c] << (8 - bits);
                        e[i, c] = v | v >> bits;
                    }
                }
            }
            int Subset(int pixel) => subsets == 1 ? 0 : subsets == 2 ? Two[partition] >> pixel & 1 : (int)(Three[partition] >> (pixel * 2) & 3);
            bool Anchor(int pixel) => pixel == 0 || subsets == 2 && pixel == TwoAnchor[partition]
                || subsets == 3 && (pixel == ThreeAnchorB[partition] || pixel == ThreeAnchorC[partition]);
            var first = new int[16];
            var second = new int[16];
            for (int i = 0; i < 16; i++)
            {
                first[i] = Read(m[8] - (Anchor(i) ? 1 : 0));
            }
            for (int i = 0; m[9] > 0 && i < 16; i++)
            {
                second[i] = Read(m[9] - (i == 0 ? 1 : 0));
            }
            for (int i = 0; i < 16; i++)
            {
                int s = Subset(i) * 2;
                int wc = Weights[m[8]][first[i]], wa = m[9] > 0 ? Weights[m[9]][second[i]] : wc;
                if (select == 1)
                {
                    (wc, wa) = (wa, wc);
                }
                for (int c = 0; c < 4; c++)
                {
                    int w = c < 3 ? wc : wa;
                    into[i * 4 + c] = (byte)((e[s, c] * (64 - w) + e[s + 1, c] * w + 32) >> 6);
                }
                if (rotation > 0)
                {
                    int with = i * 4 + rotation - 1;
                    (into[with], into[i * 4 + 3]) = (into[i * 4 + 3], into[with]);
                }
            }
        }

        // ---- changes ----

        public Picture Crop(int x, int y, int width, int height)
        {
            var p = new Picture(width, height);
            p.Paste(this, -x, -y);
            return p;
        }

        public void Paste(Picture from, int x, int y)
        {
            for (int row = Math.Max(0, y); row < Math.Min(Height, y + from.Height); row++)
            {
                int left = Math.Max(0, x), right = Math.Min(Width, x + from.Width);
                Buffer.BlockCopy(from.Rgba, ((row - y) * from.Width + left - x) * 4, Rgba, (row * Width + left) * 4, (right - left) * 4);
            }
        }

        /// <summary>What's drawn (alpha over 8), in the middle of a square with a 4-pixel edge.</summary>
        public Picture Centred()
        {
            int left = Width, top = Height, right = 0, bottom = 0;
            for (int i = 0; i < Width * Height; i++)
            {
                if (Rgba[i * 4 + 3] > 8)
                {
                    left = Math.Min(left, i % Width);
                    right = Math.Max(right, i % Width + 1);
                    top = Math.Min(top, i / Width);
                    bottom = i / Width + 1;
                }
            }
            int width = Math.Max(0, right - left), height = Math.Max(0, bottom - top), side = Math.Max(width, height) + 8;
            var p = new Picture(side, side);
            if (width > 0)
            {
                p.Paste(Crop(left, top, width, height), (side - width) / 2, (side - height) / 2);
            }
            return p;
        }

        /// <summary>1.6 times as bright, then 1.3 the contrast about the mean (Pillow's ImageEnhance): for dark steel on a dark wheel.</summary>
        public void Brighten()
        {
            byte Clip(double v) => (byte)Math.Max(0.0, Math.Min(255.0, v));
            long grey = 0;
            for (int i = 0; i < Rgba.Length; i += 4)
            {
                for (int c = 0; c < 3; c++)
                {
                    Rgba[i + c] = Clip(Rgba[i + c] * 1.6);
                }
                grey += (Rgba[i] * 19595 + Rgba[i + 1] * 38470 + Rgba[i + 2] * 7471 + 0x8000) >> 16;
            }
            int mean = (int)(grey / (double)(Width * Height) + 0.5);
            for (int i = 0; i < Rgba.Length; i++)
            {
                Rgba[i] = i % 4 == 3 ? Rgba[i] : Clip(mean + 1.3 * (Rgba[i] - mean));
            }
        }

        /// <summary>Shrunk (Lanczos) to fit a square of this side, transparent pixels' colour left out.</summary>
        public Picture Fit(int side)
        {
            int largest = Math.Max(Width, Height);
            if (largest <= side)
            {
                return this;
            }
            int width = Math.Max(1, (int)Math.Round(Width * (double)side / largest)), height = Math.Max(1, (int)Math.Round(Height * (double)side / largest));
            (int From, float[] Share)[] across = Lanczos(Width, width), down = Lanczos(Height, height);
            var rows = new float[Height * width * 4];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    (int from, float[] share) = across[x];
                    int at = (y * Width + from) * 4;
                    foreach (float s in share)
                    {
                        float alpha = Rgba[at + 3] * s, k = alpha / 255f;
                        r += Rgba[at] * k;
                        g += Rgba[at + 1] * k;
                        b += Rgba[at + 2] * k;
                        a += alpha;
                        at += 4;
                    }
                    int o = (y * width + x) * 4;
                    rows[o] = r;
                    rows[o + 1] = g;
                    rows[o + 2] = b;
                    rows[o + 3] = a;
                }
            }
            var p = new Picture(width, height);
            var sum = new float[4];
            for (int y = 0; y < height; y++)
            {
                (int from, float[] share) = down[y];
                for (int x = 0; x < width; x++)
                {
                    Array.Clear(sum, 0, 4);
                    for (int i = 0; i < share.Length; i++)
                    {
                        for (int c = 0, at = ((from + i) * width + x) * 4; c < 4; c++)
                        {
                            sum[c] += rows[at + c] * share[i];
                        }
                    }
                    for (int c = 0; c < 4; c++)
                    {
                        float v = c == 3 ? sum[3] : sum[3] > 0.5f ? sum[c] * 255f / sum[3] : 0f;
                        p.Rgba[(y * width + x) * 4 + c] = (byte)Math.Max(0f, Math.Min(255f, v + 0.5f));
                    }
                }
            }
            return p;
        }

        private static (int From, float[] Share)[] Lanczos(int from, int to)
        {
            double Sinc(double x) => x == 0.0 ? 1.0 : Math.Sin(x * Math.PI) / (x * Math.PI);
            double scale = from / (double)to, support = 3.0 * scale;
            return Enumerable.Range(0, to).Select(i =>
            {
                double centre = (i + 0.5) * scale;
                int first = Math.Max(0, (int)(centre - support + 0.5)), last = Math.Min(from, (int)(centre + support + 0.5));
                double[] k = Enumerable.Range(first, last - first).Select(x => (x + 0.5 - centre) / scale)
                    .Select(x => Math.Abs(x) < 3.0 ? Sinc(x) * Sinc(x / 3.0) : 0.0).ToArray();
                double sum = k.Sum();
                return (first, k.Select(v => (float)(v / sum)).ToArray());
            }).ToArray();
        }

        // ---- PNG ----

        private static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i =>
        {
            uint c = (uint)i;
            for (int b = 0; b < 8; b++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
            }
            return c;
        }).ToArray();

        private static byte[] Big(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

        public byte[] Png()
        {
            using (var o = new MemoryStream())
            {
                void Chunk(string tag, params byte[][] parts)
                {
                    byte[] body = Encoding.ASCII.GetBytes(tag).Concat(parts.SelectMany(p => p)).ToArray();
                    byte[] crc = Big(~body.Aggregate(~0u, (c, b) => Crc[(c ^ b) & 255] ^ c >> 8));
                    o.Write(Big((uint)body.Length - 4), 0, 4);
                    o.Write(body, 0, body.Length);
                    o.Write(crc, 0, 4);
                }
                var raw = new byte[Height * (Width * 4 + 1)];  // each row after a 0: no filter
                for (int y = 0; y < Height; y++)
                {
                    Buffer.BlockCopy(Rgba, y * Width * 4, raw, y * (Width * 4 + 1) + 1, Width * 4);
                }
                uint a = 1, b2 = 0;
                foreach (byte v in raw)
                {
                    a = (a + v) % 65521;
                    b2 = (b2 + a) % 65521;
                }
                byte[] packed;
                using (var m = new MemoryStream())
                {
                    using (var z = new DeflateStream(m, CompressionMode.Compress, true))
                    {
                        z.Write(raw, 0, raw.Length);
                    }
                    packed = m.ToArray();
                }
                o.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
                Chunk("IHDR", Big((uint)Width), Big((uint)Height), new byte[] { 8, 6, 0, 0, 0 });
                Chunk("IDAT", new byte[] { 0x78, 0x9C }, packed, Big(b2 << 16 | a));
                Chunk("IEND");
                return o.ToArray();
            }
        }
    }

    /// <summary>Writes skill_icons/ (tools/skill_icons.py; read by SkillWheel.cs).</summary>
    internal static class IconFiles
    {
        private const int Side = 128, WeaponIcon = 190;  // EquipParamWeapon's iconId

        /// <summary>A TPF texture pack's textures (DDS), by name.</summary>
        internal static Dictionary<string, Blob> Tpf(Archives archives, Blob packed)
        {
            Blob d = archives.Unpack(packed);
            if (!d.Is("TPF\0"))
            {
                throw new InvalidDataException("not a TPF");
            }
            var textures = new Dictionary<string, Blob>();
            for (int i = 0; i < d.I32(8); i++)
            {
                int p = 0x10 + i * 0x14, flags = d.U8(p + 11);
                Blob data = d.Slice(d.I32(p), d.I32(p + 4));
                textures[d.Text(d.U32(p + 12), d.U8(0x0E) == 1)] = flags == 2 || flags == 3 ? archives.Unpack(data) : data;
            }
            return textures;
        }

        public static void Write(string directory, Archives archives, Source src, Action<double> progress)
        {
            string into = Path.Combine(directory, "skill_icons");
            Directory.CreateDirectory(into);

            // Each icon's number, by what it's for; weapons' are brightened.
            var icons = new List<(string Name, int Icon, bool Bright)>();
            foreach ((string name, int skill) in Tables.Skills.Select(s => (s.Name, s.Row)).Concat(new[] { ("No Skill", 10) }))
            {
                if (Tables.IconWeapon.TryGetValue(name, out int weapon))
                {
                    icons.Add((name, src.Weapons[weapon].U16(WeaponIcon), true));
                    continue;
                }
                int row = Tables.IconRow.TryGetValue(name, out int other) ? other : skill;
                // Its Ash of War's (rows under 10000 are unlisted copies), or a unique skill's first weapon's.
                Blob[] gem = src.Gems.Where(g => g.Key >= 10000 && g.Value.I32(24) == row).Select(g => g.Value).Take(1).ToArray();
                Blob[] own = src.Weapons.Where(w => w.Key % 10000 == 0 && w.Value.I32(408) == row).Select(w => w.Value).Take(1).ToArray();
                if (gem.Length > 0)
                {
                    icons.Add((name, gem[0].U16(4), false));
                }
                else if (own.Length > 0 && name != "No Skill")
                {
                    icons.Add((name, own[0].U16(WeaponIcon), true));
                }
            }
            foreach ((string name, int row) in Tables.Weapons)
            {
                icons.Add(("moveset " + name, src.Weapons[Tables.MovesetIcon.TryGetValue(name, out int shown) ? shown : row].U16(WeaponIcon), true));
            }

            // The Ash of War tab's symbol: MENU_Tab_32_MagicStone in the SB_Tab atlas.
            Picture tab = Picture.FromDds(Tpf(archives, archives.ReadFile("/menu/hi/01_common.tpf.dcx"))["SB_Tab"]).Crop(0, 0, 148, 150).Centred();
            File.WriteAllBytes(Path.Combine(into, "_ashofwar.png"), tab.Fit(Side).Png());
            Save(into, archives, icons, progress);
        }

        /// <summary>Icons by their number in the game, as PNGs of these names.</summary>
        public static void Save(string into, Archives archives, List<(string Name, int Icon, bool Bright)> icons, Action<double> progress)
        {
            Func<long, int, Blob> solo = archives.Parts("/menu/hi/00_solo.tpfbdt");
            var places = new Dictionary<string, Packed>();
            foreach (Packed p in Archives.Bhf4(archives.ReadFile("/menu/hi/00_solo.tpfbhd")))
            {
                places[p.File] = p;
            }
            var groups = icons.GroupBy(i => i.Icon).ToArray();
            int done = 0;
            // (A few at a time: each takes some 20 MB.)
            Parallel.ForEach(groups, new ParallelOptions { MaxDegreeOfParallelism = 6 }, group =>
            {
                if (places.TryGetValue($"MENU_Knowledge_{group.Key:00000}.tpf.dcx", out Packed p))
                {
                    Blob dds = Tpf(archives, solo(p.Offset, (int)p.Size)).Values.First();
                    foreach (var look in group.GroupBy(i => i.Bright))
                    {
                        Picture icon = Picture.FromDds(dds);
                        if (look.Key)
                        {
                            icon.Brighten();
                        }
                        byte[] png = icon.Fit(Side).Png();
                        foreach (var i in look)
                        {
                            // (No colon in a file name on Windows.)
                            File.WriteAllBytes(Path.Combine(into, i.Name.Replace(":", "") + ".png"), png);
                        }
                    }
                }
                progress(Interlocked.Increment(ref done) / (double)groups.Length);
            });
        }
    }
}
