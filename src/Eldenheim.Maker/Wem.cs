using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Eldenheim.Maker
{
    /// <summary>
    /// Wwise Vorbis (.wem) to Ogg Vorbis without re-encoding: sandbox/tools/wem.py, itself a port of ww2ogg by Adam
    /// Gashlin (BSD-3-Clause, sandbox/tools/ww2ogg/COPYING), for the format Elden Ring uses.
    /// </summary>
    internal static class Wem
    {
        /// <summary>Least significant bit of each byte first.</summary>
        private struct BitReader
        {
            private readonly Blob _d;
            public int Pos;

            public BitReader(Blob d)
            {
                _d = d;
                Pos = 0;
            }

            public int Left => _d.Length * 8 - Pos;

            public uint Read(int n)
            {
                if (n > Left)
                {
                    throw new InvalidDataException("read past the end of a packet");
                }
                ulong v = 0;
                for (int got = -(Pos & 7), at = Pos >> 3; got < n; got += 8, at++)
                {
                    ulong b = _d.U8(at);
                    v |= got < 0 ? b >> -got : b << got;
                }
                Pos += n;
                return (uint)(v & ((1UL << n) - 1));
            }
        }

        private sealed class BitWriter
        {
            private readonly List<byte> _out = new List<byte>();
            private int _bits;

            public void Write(uint v, int n)
            {
                for (int done = 0; done < n;)
                {
                    int at = _bits & 7, take = Math.Min(8 - at, n - done);
                    if (at == 0)
                    {
                        _out.Add(0);
                    }
                    _out[_out.Count - 1] |= (byte)(((v >> done) & ((1u << take) - 1)) << at);
                    _bits += take;
                    done += take;
                }
            }

            public void Text(string s)
            {
                foreach (char c in s)
                {
                    Write(c, 8);
                }
            }

            public byte[] Bytes() => _out.ToArray();
        }

        private static int Log(uint v)
        {
            int n = 0;
            for (; v > 0; v >>= 1)
            {
                n++;
            }
            return n;
        }

        // ---- the codebooks the game's files leave out ----

        private static readonly Lazy<Blob[]> Codebooks = new Lazy<Blob[]>(() =>
        {
            using (Stream s = typeof(Wem).Assembly.GetManifestResourceStream("codebooks"))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                var d = new Blob(m.ToArray());
                int table = d.I32(d.Length - 4);
                return Enumerable.Range(0, (d.Length - table) / 4 - 1)
                    .Select(i => d.Slice(d.I32(table + i * 4), d.I32(table + i * 4 + 4) - d.I32(table + i * 4))).ToArray();
            }
        });

        /// <summary>Tremor's _book_maptype1_quantvals: the most values whose power is within the entries.</summary>
        private static int Values(uint entries, int dimensions)
        {
            int v = 1;
            while (Enumerable.Repeat(v + 1.0, dimensions).Aggregate(1.0, (a, b) => a * b) <= entries)
            {
                v++;
            }
            return v;
        }

        private static void Codebook(int index, BitWriter o)
        {
            if (index >= Codebooks.Value.Length)
            {
                throw new InvalidDataException("no codebook " + index);
            }
            var r = new BitReader(Codebooks.Value[index]);
            uint Copy(ref BitReader from, int n, int to)
            {
                uint v = from.Read(n);
                o.Write(v, to);
                return v;
            }
            o.Write(0x564342, 24);
            int dimensions = (int)Copy(ref r, 4, 16);
            uint entries = Copy(ref r, 14, 24);
            if (Copy(ref r, 1, 1) == 1)
            {
                Copy(ref r, 5, 5);
                uint current = 0;
                while (current < entries)
                {
                    int bits = Log(entries - current);
                    current += Copy(ref r, bits, bits);
                }
                if (current > entries)
                {
                    throw new InvalidDataException("codebook entry count overrun");
                }
            }
            else
            {
                int bits = (int)r.Read(3);
                if (bits == 0 || bits > 5)
                {
                    throw new InvalidDataException("nonsense codeword length");
                }
                bool sparse = Copy(ref r, 1, 1) == 1;
                for (uint i = 0; i < entries; i++)
                {
                    if (!sparse || Copy(ref r, 1, 1) == 1)
                    {
                        Copy(ref r, bits, 5);
                    }
                }
            }
            if (Copy(ref r, 1, 4) == 1)
            {
                Copy(ref r, 32, 32);
                Copy(ref r, 32, 32);
                int bits = (int)Copy(ref r, 4, 4) + 1;
                Copy(ref r, 1, 1);
                for (int i = Values(entries, dimensions); i > 0; i--)
                {
                    Copy(ref r, bits, bits);
                }
            }
            if (r.Pos / 8 + 1 != Codebooks.Value[index].Length)
            {
                throw new InvalidDataException("codebook size mismatch");
            }
        }

        // ---- Ogg ----

        private static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i =>
        {
            uint r = (uint)i << 24;
            for (int b = 0; b < 8; b++)
            {
                r = (r & 0x80000000) != 0 ? r << 1 ^ 0x04C11DB7 : r << 1;
            }
            return r;
        }).ToArray();

        /// <summary>One packet a page, as ww2ogg writes them.</summary>
        private sealed class OggWriter
        {
            public readonly MemoryStream Out = new MemoryStream();
            private int _pages;

            public void Page(byte[] packet, long granule, bool last = false)
            {
                if (packet.Length > 255 * 255)
                {
                    throw new InvalidDataException("packet too big for one page");
                }
                using (var m = new MemoryStream())
                using (var w = new BinaryWriter(m))
                {
                    w.Write(Encoding.ASCII.GetBytes("OggS"));
                    w.Write((byte)0);
                    w.Write((byte)((_pages == 0 ? 2 : 0) | (last ? 4 : 0)));
                    w.Write(granule);
                    w.Write(1);
                    w.Write(_pages++);
                    w.Write(0);  // the checksum's place
                    w.Write((byte)(packet.Length / 255 + 1));
                    for (int i = packet.Length / 255; i > 0; i--)
                    {
                        w.Write((byte)255);
                    }
                    w.Write((byte)(packet.Length % 255));
                    w.Write(packet);
                    w.Flush();
                    byte[] page = m.ToArray();
                    uint crc = page.Aggregate(0u, (c, b) => c << 8 ^ Crc[c >> 24 ^ b]);
                    Buffer.BlockCopy(BitConverter.GetBytes(crc), 0, page, 22, 4);
                    Out.Write(page, 0, page.Length);
                }
            }
        }

        // ---- WEM ----

        private static Dictionary<string, (int At, int Size)> Chunks(Blob d)
        {
            var chunks = new Dictionary<string, (int At, int Size)>();
            for (long at = 12; at + 8 <= d.U32(4) + 8L; at += 8 + d.U32(at + 4))
            {
                chunks[d.Ascii(at, 4)] = ((int)at + 8, d.I32(at + 4));
            }
            return chunks;
        }

        /// <summary>The stretch the game plays over and over, in samples (To: the first after it): what comes before is heard once, what comes after never. All of it where the recording doesn't say.</summary>
        public static (int From, int To) Loop(Blob d)
        {
            Dictionary<string, (int At, int Size)> chunks = Chunks(d);
            int samples = d.I32(chunks["fmt "].At + 0x18);
            // (Its end is written two short of the first sample after: one over a whole recording of n ends at n - 2.)
            return chunks.TryGetValue("smpl", out var s) && s.Size >= 52 && d.I32(s.At + 28) > 0 && d.I32(s.At + 44) < d.I32(s.At + 48)
                ? (d.I32(s.At + 44), Math.Min(samples, d.I32(s.At + 48) + 2)) : (0, samples);
        }

        /// <summary>The recording as an Ogg Vorbis file; InvalidDataException where it can't be.</summary>
        public static byte[] ToOgg(Blob d)
        {
            if (!d.Is("RIFF") || d.Ascii(8, 4) != "WAVE")
            {
                throw new InvalidDataException("not a little-endian RIFF WAVE");
            }
            Dictionary<string, (int At, int Size)> chunks = Chunks(d);
            if (!chunks.TryGetValue("fmt ", out var fmt) || !chunks.TryGetValue("data", out var data) || d.U16(fmt.At) != 0xFFFF || chunks.ContainsKey("vorb") || fmt.Size != 0x42)
            {
                throw new InvalidDataException("not Wwise 2019 Vorbis");
            }
            int channels = d.U16(fmt.At + 2), vorb = fmt.At + 0x18;
            uint signal = d.U32(vorb + 4);
            // ww2ogg: these values mean standard packets; anything else, modified ones.
            bool modified = signal != 0x4A && signal != 0x4B && signal != 0x69 && signal != 0x70;
            int setup = data.At + d.I32(vorb + 0x10), audio = data.At + d.I32(vorb + 0x14);
            int small = d.U8(vorb + 0x28), large = d.U8(vorb + 0x29);
            var ogg = new OggWriter();

            var w = new BitWriter();
            w.Write(1, 8);
            w.Text("vorbis");
            w.Write(0, 32);
            w.Write((uint)channels, 8);
            w.Write(d.U32(fmt.At + 4), 32);
            w.Write(0, 32);
            w.Write(d.U32(fmt.At + 8) * 8, 32);
            w.Write(0, 32);
            w.Write((uint)small, 4);
            w.Write((uint)large, 4);
            w.Write(1, 1);
            ogg.Page(w.Bytes(), 0);

            const string vendor = "converted from Audiokinetic Wwise (ww2ogg port)";
            w = new BitWriter();
            w.Write(3, 8);
            w.Text("vorbis");
            w.Write((uint)vendor.Length, 32);
            w.Text(vendor);
            w.Write(0, 32);
            w.Write(1, 1);
            ogg.Page(w.Bytes(), 0);

            w = new BitWriter();
            bool[] longBlock = Setup(d, setup, audio, channels, w);
            ogg.Page(w.Bytes(), 0);

            var packets = new List<Blob>();
            int end = data.At + data.Size;
            for (int at = audio; at + 2 <= end;)
            {
                int size = d.U16(at);
                packets.Add(d.Slice(at + 2, Math.Min(size, d.Length - at - 2)));
                at += 2 + size;
            }
            int modeBits = Log((uint)longBlock.Length - 1), modes = (1 << modeBits) - 1;
            long granule = 0;
            int before = -1;
            bool longBefore = false;
            for (int i = 0; i < packets.Count; i++)
            {
                Blob p = packets[i];
                byte[] packet;
                int block;
                if (modified && p.Length > 0)
                {
                    // Put back the bits Wwise leaves out: the packet's type, and a long block's neighbours' sizes.
                    var r = new BitReader(p);
                    uint mode = r.Read(modeBits);
                    w = new BitWriter();
                    w.Write(0, 1);
                    w.Write(mode, modeBits);
                    if (longBlock[mode])
                    {
                        bool next = i + 1 < packets.Count && packets[i + 1].Length > 0 && longBlock[packets[i + 1].U8(0) & modes];
                        w.Write(longBefore ? 1u : 0u, 1);
                        w.Write(next ? 1u : 0u, 1);
                    }
                    for (int left; (left = r.Left) > 0;)
                    {
                        int n = Math.Min(left, 24);
                        w.Write(r.Read(n), n);
                    }
                    packet = w.Bytes();
                    longBefore = longBlock[mode];
                    block = 1 << (longBefore ? large : small);
                }
                else
                {
                    packet = p.ToArray();
                    block = 1 << (longBlock[p.Length > 0 ? p.U8(0) >> 1 & modes : 0] ? large : small);
                }
                // Each packet after the first completes (previous + current) / 4 samples.
                granule += before >= 0 ? (before + block) / 4 : 0;
                before = block;
                bool last = i == packets.Count - 1;
                ogg.Page(packet, last ? Math.Min(granule, d.U32(vorb)) : granule, last);
            }
            return ogg.Out.ToArray();
        }

        /// <summary>The setup header, rebuilt from the stripped one. Returns which modes are long blocks.</summary>
        private static bool[] Setup(Blob d, int at, int audio, int channels, BitWriter w)
        {
            int size = d.U16(at);
            var r = new BitReader(d.Slice(at + 2, size));
            int Copy(int n, int to = 0)
            {
                uint v = r.Read(n);
                w.Write(v, to > 0 ? to : n);
                return (int)v;
            }
            void Check(bool ok, string what)
            {
                if (!ok)
                {
                    throw new InvalidDataException("invalid " + what);
                }
            }
            w.Write(5, 8);
            w.Text("vorbis");
            int books = Copy(8) + 1;
            for (int i = 0; i < books; i++)
            {
                Codebook((int)r.Read(10), w);
            }
            w.Write(0, 6);  // one time value, a dummy
            w.Write(0, 16);

            for (int floors = Copy(6) + 1; floors > 0; floors--)
            {
                w.Write(1, 16);  // floor type 1
                int[] classes = new int[Copy(5)];
                for (int i = 0; i < classes.Length; i++)
                {
                    classes[i] = Copy(4);
                }
                int[] sizes = new int[classes.DefaultIfEmpty(-1).Max() + 1];
                for (int c = 0; c < sizes.Length; c++)
                {
                    sizes[c] = Copy(3) + 1;
                    int sub = Copy(2);
                    Check(sub == 0 || Copy(8) < books, "floor masterbook");
                    for (int i = 0; i < 1 << sub; i++)
                    {
                        Check(Copy(8) - 1 < books, "floor subclass book");
                    }
                }
                Copy(2);  // multiplier - 1
                int range = Copy(4);
                foreach (int c in classes)
                {
                    for (int i = 0; i < sizes[c]; i++)
                    {
                        Copy(range);
                    }
                }
            }

            for (int residues = Copy(6) + 1; residues > 0; residues--)
            {
                Check(Copy(2, 16) <= 2, "residue type");
                Copy(24);
                Copy(24);
                Copy(24);
                int[] cascade = new int[Copy(6) + 1];
                Copy(8);
                for (int i = 0; i < cascade.Length; i++)
                {
                    cascade[i] = Copy(3);
                    cascade[i] += Copy(1) == 1 ? Copy(5) * 8 : 0;
                }
                foreach (int bits in cascade)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        Check((bits & 1 << k) == 0 || Copy(8) < books, "residue book");
                    }
                }
            }

            for (int mappings = Copy(6) + 1; mappings > 0; mappings--)
            {
                w.Write(0, 16);  // mapping type 0
                int submaps = Copy(1) == 1 ? Copy(4) + 1 : 1;
                if (Copy(1) == 1)
                {
                    int bits = Log((uint)channels - 1);
                    for (int steps = Copy(8) + 1; steps > 0; steps--)
                    {
                        Copy(bits);
                        Copy(bits);
                    }
                }
                Check(Copy(2) == 0, "mapping reserved field");
                for (int c = 0; submaps > 1 && c < channels; c++)
                {
                    Copy(4);
                }
                for (int i = 0; i < submaps * 3; i++)
                {
                    Copy(8);  // time, floor, residue
                }
            }

            var longBlock = new bool[Copy(6) + 1];
            for (int i = 0; i < longBlock.Length; i++)
            {
                longBlock[i] = Copy(1) == 1;
                w.Write(0, 32);  // window and transform types
                Copy(8);  // mapping
            }
            w.Write(1, 1);  // framing
            Check((r.Pos + 7) / 8 == size, "setup packet size");
            Check(at + 2 + size == audio, "setup packet place");
            return longBlock;
        }
    }
}
