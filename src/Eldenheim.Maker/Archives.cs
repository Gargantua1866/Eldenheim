using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Eldenheim.Maker
{
    /// <summary>One file of a BND4 or BHF4 (there Offset is into the .bdt).</summary>
    internal struct Packed
    {
        public string Name;
        public long Offset, Size;
        public Blob Data;

        /// <summary>The name without its folders (and extension).</summary>
        public string File => Name.Substring(Name.LastIndexOfAny(new[] { '\\', '/' }) + 1);
        public string Stem => Path.GetFileNameWithoutExtension(File);
    }

    /// <summary>
    /// Reads files out of Elden Ring's own archives, changing nothing: sandbox/tools/unpack_game_files.py and
    /// erfmt.py, in memory. The BHD5 indexes are RSA-encrypted and the files in the BDTs partly AES-encrypted;
    /// the containers are packed with Oodle (unpacked by the game's own oo2core DLL) or zstd.
    /// </summary>
    internal sealed class Archives : IDisposable
    {
        public const string OodleDll = "oo2core_6_win64.dll";

        private sealed class Entry
        {
            public string Bdt;
            public long Offset;
            public int Size;
            /// <summary>The size with its padding (the only one some entries have).</summary>
            public int Padded;
            public byte[] Key;
            public (long From, long To)[] Ranges = new (long, long)[0];
        }

        // regulation.bin's AES-256 key (SoulsFormats' RegulationDecryptor).
        private static readonly byte[] RegulationKey =
        {
            0x99, 0xBF, 0xFC, 0x36, 0x6A, 0x6B, 0xC8, 0xC6, 0xF5, 0x82, 0x7D, 0x09, 0x36, 0x02, 0xD6, 0x76,
            0xC4, 0x28, 0x92, 0xA0, 0x1C, 0x20, 0x7F, 0xB0, 0x24, 0xD3, 0xAF, 0x4E, 0x49, 0x3F, 0xEF, 0x99,
        };

        private readonly string _game;
        private readonly Dictionary<ulong, Entry>[] _indexes = new Dictionary<ulong, Entry>[5];
        private readonly List<string> _failed = new List<string>();
        private IntPtr _library;
        private OodleLZ_Decompress _oodle;

        public Archives(string game)
        {
            _game = game;
            Parallel.For(0, 5, i =>
            {
                // Data0 to Data3, then the sounds.
                string name = i < 4 ? "Data" + i : "sd";
                string at = Path.Combine(game, i < 4 ? name : Path.Combine("sd", "sd"));
                _indexes[i] = new Dictionary<ulong, Entry>();
                if (File.Exists(at + ".bhd") && File.Exists(at + ".bdt"))
                {
                    try
                    {
                        _indexes[i] = Index(Decrypt(File.ReadAllBytes(at + ".bhd"), Tables.ArchiveKeys[name]), at + ".bdt");
                    }
                    catch (Exception e) when (!(e is OutOfMemoryException))
                    {
                        lock (_failed)
                        {
                            _failed.Add(name + ": " + e.Message);
                        }
                    }
                }
            });
        }

        public void Dispose()
        {
            _oodle = null;
            if (_library != IntPtr.Zero)
            {
                FreeLibrary(_library);
                _library = IntPtr.Zero;
            }
        }

        // ---- the BHD5 indexes ----

        private static Dictionary<ulong, Entry> Index(Blob d, string bdt)
        {
            if (!d.Is("BHD5") || d.I32(4) != 511)
            {
                throw new InvalidDataException("not an index this version reads (has the game been updated?)");
            }
            var found = new Dictionary<ulong, Entry>();
            int buckets = d.I32(16);
            long at = 28 + d.I32(24);
            for (int b = 0; b < buckets; b++, at += 8)
            {
                int count = d.I32(at), from = d.I32(at + 4);
                for (int j = 0; j < count; j++)
                {
                    long p = from + j * 40L, aes = d.I64(p + 32);
                    var e = new Entry { Bdt = bdt, Padded = d.I32(p + 8), Size = d.I32(p + 12), Offset = d.I64(p + 16) };
                    if (aes != 0)
                    {
                        e.Key = d.Slice(aes, 16).ToArray();
                        e.Ranges = new (long, long)[d.I32(aes + 16)];
                        for (int k = 0; k < e.Ranges.Length; k++)
                        {
                            e.Ranges[k] = (d.I64(aes + 20 + k * 16), d.I64(aes + 28 + k * 16));
                        }
                    }
                    found[d.U64(p)] = e;
                }
            }
            return found;
        }

        /// <summary>The hash the game names files by.</summary>
        private static ulong Hash(string path)
        {
            ulong h = 0;
            foreach (char c in path.ToLowerInvariant())
            {
                h = c + 133 * h;
            }
            return h;
        }

        /// <summary>RSA with the public key: each 256-byte block gives 255 bytes.</summary>
        private static Blob Decrypt(byte[] data, string key)
        {
            byte[] der = Convert.FromBase64String(key);
            int at = 0;
            Element(der, ref at);
            BigInteger n = Number(der, ref at), e = Number(der, ref at);
            const int size = 256;
            int blocks = (data.Length + size - 1) / size;
            var plain = new byte[blocks * (size - 1)];
            Parallel.For(0, blocks, b =>
            {
                // Big-endian in the file, little-endian (and a 0 to keep it positive) for BigInteger.
                var block = new byte[size + 1];
                for (int i = 0; i < size && b * size + i < data.Length; i++)
                {
                    block[size - 1 - i] = data[b * size + i];
                }
                byte[] got = BigInteger.ModPow(new BigInteger(block), e, n).ToByteArray();
                for (int i = 0; i < got.Length && i < size - 1; i++)
                {
                    plain[(b + 1) * (size - 1) - 1 - i] = got[i];
                }
            });
            return new Blob(plain);
        }

        /// <summary>Into a DER element: its length, `at` moved to its content.</summary>
        private static int Element(byte[] der, ref int at)
        {
            int length = der[at + 1];
            at += 2;
            if ((length & 0x80) != 0)
            {
                int count = length & 0x7F;
                length = 0;
                for (; count > 0; count--)
                {
                    length = length << 8 | der[at++];
                }
            }
            return length;
        }

        private static BigInteger Number(byte[] der, ref int at)
        {
            int length = Element(der, ref at);
            var little = new byte[length + 1];
            for (int i = 0; i < length; i++)
            {
                little[length - 1 - i] = der[at + i];
            }
            at += length;
            return new BigInteger(little);
        }

        private static void DecryptAes(byte[] buffer, int from, int count, byte[] key, byte[] iv = null)
        {
            // (RijndaelManaged, not Aes.Create(): it is in mscorlib itself.)
            using (var aes = new RijndaelManaged { Mode = iv == null ? CipherMode.ECB : CipherMode.CBC, Padding = PaddingMode.None, BlockSize = 128, KeySize = key.Length * 8 })
            using (ICryptoTransform t = aes.CreateDecryptor(key, iv ?? new byte[16]))
            {
                byte[] plain = t.TransformFinalBlock(buffer, from, count);
                Buffer.BlockCopy(plain, 0, buffer, from, count);
            }
        }

        // ---- files ----

        /// <summary>The first of Data0 to Data3's that has the file, or the last (the later ones hold the patched animations).</summary>
        private Entry Find(string path, bool last)
        {
            Entry found = null;
            for (int i = 0; i < 4 && (found == null || last); i++)
            {
                found = _indexes[i].TryGetValue(Hash(path), out Entry e) ? e : found;
            }
            return found ?? throw new FileNotFoundException(path + " isn't in Elden Ring's archives"
                + (_failed.Count > 0 ? " (couldn't read " + string.Join("; ", _failed) + ")" : "") + ". Is the game fully installed and up to date?");
        }

        /// <summary>Part of a file in a BDT, decrypted.</summary>
        private static byte[] Read(Entry e, long from, int count)
        {
            long start = from & ~15L, end = Math.Min(e.Padded, (from + count + 15) & ~15L);
            var data = new byte[end - start];
            using (var f = new FileStream(e.Bdt, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                f.Seek(e.Offset + start, SeekOrigin.Begin);
                for (int got = 0, n; got < data.Length; got += n)
                {
                    n = f.Read(data, got, data.Length - got);
                    if (n <= 0)
                    {
                        throw new EndOfStreamException(Path.GetFileName(e.Bdt) + " ends early: is the game fully installed?");
                    }
                }
            }
            foreach ((long a, long b) in e.Ranges)
            {
                long lo = Math.Max(a, start), hi = Math.Min(b, end);
                if (a != -1 && b != -1 && lo < hi)
                {
                    DecryptAes(data, (int)(lo - start), (int)(hi - lo), e.Key);
                }
            }
            return start == from && data.Length == count ? data : new Blob(data, (int)(from - start), count).ToArray();
        }

        public Blob ReadFile(string path, bool last = false)
        {
            Entry e = Find(path, last);
            return new Blob(Read(e, 0, e.Padded));
        }

        /// <summary>Reads parts of a file too large to hold.</summary>
        public Func<long, int, Blob> Parts(string path)
        {
            Entry e = Find(path, false);
            return (from, count) => new Blob(Read(e, from, count));
        }

        /// <summary>A sound bank, or null where the game's sounds aren't there.</summary>
        public Blob? Sound(string path) => _indexes[4].TryGetValue(Hash(path), out Entry e) ? new Blob(Read(e, 0, e.Size)) : (Blob?)null;

        /// <summary>regulation.bin's tables, by file name.</summary>
        public Dictionary<string, Blob> Regulation()
        {
            byte[] raw = File.ReadAllBytes(Path.Combine(_game, "regulation.bin"));
            var iv = new byte[16];
            Buffer.BlockCopy(raw, 0, iv, 0, 16);
            var data = new byte[(raw.Length - 16 + 15) & ~15];
            Buffer.BlockCopy(raw, 16, data, 0, raw.Length - 16);
            DecryptAes(data, 0, data.Length, RegulationKey, iv);
            var tables = new Dictionary<string, Blob>();
            foreach (Packed p in Bnd4(Unpack(new Blob(data))))
            {
                tables[p.File] = p.Data;
            }
            return tables;
        }

        // ---- containers ----

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate long OodleLZ_Decompress(IntPtr src, long srcLength, IntPtr dst, long dstLength, int fuzz, int crc, int verbose,
            IntPtr dictionary, long dictionaryLength, IntPtr callback, IntPtr callbackData, IntPtr memory, long memoryLength, int threads);

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Ansi, BestFitMapping = false)]
        private static extern IntPtr GetProcAddress(IntPtr library, string name);

        [DllImport("kernel32")]
        private static extern bool FreeLibrary(IntPtr library);

        private OodleLZ_Decompress Oodle()
        {
            lock (_failed)
            {
                if (_oodle == null)
                {
                    _library = LoadLibraryW(Path.Combine(_game, OodleDll));
                    int error = Marshal.GetLastWin32Error();
                    IntPtr f = _library == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(_library, "OodleLZ_Decompress");
                    if (f == IntPtr.Zero)
                    {
                        throw new DllNotFoundException("Couldn't load Elden Ring's " + OodleDll + " (error " + error + ").");
                    }
                    _oodle = Marshal.GetDelegateForFunctionPointer<OodleLZ_Decompress>(f);
                }
                return _oodle;
            }
        }

        /// <summary>A DCX container's content; anything else as it is.</summary>
        public Blob Unpack(Blob d)
        {
            if (!d.Is("DCX\0"))
            {
                return d;
            }
            int raw = d.BigI32(0x1C);
            Blob packed = d.Slice(0x4C, d.BigI32(0x20));
            string kind = d.Ascii(0x28, 4);
            if (kind == "ZSTD")
            {
                return new Blob(Zstd.Decompress(packed, raw));
            }
            if (kind != "KRAK")
            {
                throw new InvalidDataException("packed with " + kind + ", which this version doesn't read (has the game been updated?)");
            }
            OodleLZ_Decompress oodle = Oodle();
            var output = new byte[raw];
            GCHandle from = GCHandle.Alloc(packed.Data, GCHandleType.Pinned), to = GCHandle.Alloc(output, GCHandleType.Pinned);
            try
            {
                // (Fuzz safe, so a damaged file fails rather than writes outside the buffer.)
                long n = oodle(from.AddrOfPinnedObject() + packed.Start, packed.Length, to.AddrOfPinnedObject(), raw, 1, 0, 0,
                    IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, 3);
                if (n != raw)
                {
                    throw new InvalidDataException("Oodle gave " + n + " bytes, not " + raw);
                }
            }
            finally
            {
                from.Free();
                to.Free();
            }
            return new Blob(output);
        }

        public static List<Packed> Bnd4(Blob d) => Entries(d, "BND4");

        /// <summary>A BHF4 header: its files' places in the .bdt.</summary>
        public static List<Packed> Bhf4(Blob d) => Entries(d, "BHF4");

        private static List<Packed> Entries(Blob d, string magic)
        {
            if (!d.Is(magic))
            {
                throw new InvalidDataException("not a " + magic);
            }
            int count = d.I32(0x0C);
            long size = d.I64(0x20);
            bool unicode = d.U8(0x30) != 0;
            // The format flags are stored bit-reversed.
            int format = 0;
            for (int b = 0; b < 8; b++)
            {
                format |= ((d.U8(0x31) >> b) & 1) << (7 - b);
            }
            bool wide = (format & 0x10) != 0;
            var files = new List<Packed>(count);
            for (int i = 0; i < count; i++)
            {
                long p = 0x40 + i * size + 8;
                var f = new Packed { Size = d.I64(p), Name = "" };
                p += 8 + ((format & 0x20) != 0 ? 8 : 0);
                f.Offset = wide ? d.I64(p) : d.U32(p);
                p += (wide ? 8 : 4) + ((format & 2) != 0 ? 4 : 0);
                if ((format & 0x0C) != 0)
                {
                    f.Name = d.Text(d.U32(p), unicode);
                }
                if (magic == "BND4")
                {
                    f.Data = d.Slice(f.Offset, f.Size);
                }
                files.Add(f);
            }
            return files;
        }

        /// <summary>A .param's rows by id, in their order.</summary>
        public static SortedDictionary<int, Blob> Rows(Blob d)
        {
            int count = d.U16(0x0A);
            var offsets = new long[count];
            for (int i = 0; i < count; i++)
            {
                offsets[i] = d.I64(0x48 + i * 24);
            }
            var sorted = (long[])offsets.Clone();
            Array.Sort(sorted);
            long size = count > 1 ? sorted[1] - sorted[0] : d.U32(0) - sorted[0];
            var rows = new SortedDictionary<int, Blob>();
            for (int i = 0; i < count; i++)
            {
                rows[d.I32(0x40 + i * 24)] = d.Slice(offsets[i], Math.Min(size, d.Length - offsets[i]));
            }
            return rows;
        }
    }
}
