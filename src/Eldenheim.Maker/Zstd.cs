using System;
using System.IO;

namespace Eldenheim.Maker
{
    /// <summary>Zstandard decompression (RFC 8878), without dictionaries: Elden Ring's regulation.bin is packed with it.</summary>
    internal static class Zstd
    {
        private const uint Magic = 0xFD2FB528;

        private static readonly int[] LiteralBase =
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28, 32, 40, 48, 64, 128, 256, 512, 1024, 2048, 4096,
            8192, 16384, 32768, 65536,
        };
        private static readonly int[] LiteralBits =
        {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
        };
        private static readonly int[] MatchBase =
        {
            3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34,
            35, 37, 39, 41, 43, 47, 51, 59, 67, 83, 99, 131, 259, 515, 1027, 2051, 4099, 8195, 16387, 32771, 65539,
        };
        private static readonly int[] MatchBits =
        {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 2, 2, 3, 3, 4, 4, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
        };
        private static readonly Fse DefaultLiteral = new Fse(new[]
        {
            4, 3, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 2, 1, 1, 1, 1, 1, -1, -1, -1, -1,
        }, 36, 6);
        private static readonly Fse DefaultOffset = new Fse(new[]
        {
            1, 1, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1, -1,
        }, 29, 5);
        private static readonly Fse DefaultMatch = new Fse(new[]
        {
            1, 4, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1, -1, -1, -1,
        }, 53, 6);

        private static int HighBit(int v)
        {
            int n = -1;
            for (; v > 0; v >>= 1)
            {
                n++;
            }
            return n;
        }

        private static Exception Bad(string what) => new InvalidDataException("zstd: " + what);

        /// <summary>A bit stream read from its end back to its start; past the start it gives zeros.</summary>
        private struct Backward
        {
            private readonly Blob _d;
            public int Pos;

            public Backward(Blob d)
            {
                _d = d;
                int last = d.Length > 0 ? d.U8(d.Length - 1) : 0;
                if (last == 0)
                {
                    throw Bad("bit stream without an end mark");
                }
                Pos = (d.Length - 1) * 8 + HighBit(last);
            }

            public int Read(int n)
            {
                Pos -= n;
                long v = 0;
                for (int i = 0, b = Pos >> 3; i <= 4; i++)
                {
                    if (b + i >= 0 && b + i < _d.Length)
                    {
                        v |= (long)_d.Data[_d.Start + b + i] << (8 * i);
                    }
                }
                return (int)((v >> (Pos & 7)) & ((1L << n) - 1));
            }
        }

        /// <summary>A finite state entropy table.</summary>
        private sealed class Fse
        {
            public readonly int Log;
            public readonly byte[] Symbol, Bits;
            private readonly int[] _base;

            /// <summary>One symbol always (an RLE table).</summary>
            public Fse(byte symbol)
            {
                Symbol = new[] { symbol };
                Bits = new byte[1];
                _base = new int[1];
            }

            public Fse(int[] counts, int symbols, int log)
            {
                Log = log;
                int size = 1 << log, high = size;
                Symbol = new byte[size];
                Bits = new byte[size];
                _base = new int[size];
                var next = new int[symbols];
                for (int s = 0; s < symbols; s++)
                {
                    if (counts[s] == -1)
                    {
                        Symbol[--high] = (byte)s;
                        next[s] = 1;
                    }
                }
                int step = (size >> 1) + (size >> 3) + 3, pos = 0;
                for (int s = 0; s < symbols; s++)
                {
                    if (counts[s] <= 0)
                    {
                        continue;
                    }
                    next[s] = counts[s];
                    for (int i = 0; i < counts[s]; i++)
                    {
                        Symbol[pos] = (byte)s;
                        do
                        {
                            pos = (pos + step) & (size - 1);
                        }
                        while (pos >= high);
                    }
                }
                for (int i = 0; i < size; i++)
                {
                    int n = next[Symbol[i]]++;
                    Bits[i] = (byte)(log - HighBit(n));
                    _base[i] = (n << Bits[i]) - size;
                }
            }

            public int Next(int state, ref Backward bits) => _base[state] + bits.Read(Bits[state]);

            /// <summary>Reads a table's description at `at` and moves past it.</summary>
            public static Fse Read(Blob d, ref int at, int maxLog, int maxSymbols)
            {
                long bit = at * 8L;
                int Peek(int n)
                {
                    long v = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        long b = (bit >> 3) + i;
                        v |= b < d.Length ? (long)d.U8(b) << (8 * i) : 0;
                    }
                    return (int)((v >> (int)(bit & 7)) & ((1L << n) - 1));
                }
                int log = Peek(4) + 5;
                bit += 4;
                if (log > maxLog)
                {
                    throw Bad("table too precise");
                }
                int left = 1 << log, symbol = 0;
                var counts = new int[maxSymbols];
                while (left > 0)
                {
                    if (symbol >= maxSymbols)
                    {
                        throw Bad("too many symbols");
                    }
                    int bits = HighBit(left + 1) + 1, v = Peek(bits), low = (1 << (bits - 1)) - 1, threshold = (1 << bits) - 1 - (left + 1);
                    if ((v & low) < threshold)
                    {
                        bit += bits - 1;
                        v &= low;
                    }
                    else
                    {
                        bit += bits;
                        if (v > low)
                        {
                            v -= threshold;
                        }
                    }
                    int count = v - 1;
                    left -= Math.Abs(count);
                    counts[symbol++] = count;
                    // A zero is followed by how many more zeros there are, two bits at a time.
                    for (int repeat = count == 0 ? 3 : 0; repeat == 3;)
                    {
                        repeat = Peek(2);
                        bit += 2;
                        symbol += repeat;
                    }
                }
                if (left != 0 || symbol > maxSymbols)
                {
                    throw Bad("bad table");
                }
                at = (int)((bit + 7) >> 3);
                return new Fse(counts, symbol, log);
            }
        }

        private sealed class Huffman
        {
            private readonly int _max;
            private readonly byte[] _symbol, _bits;

            public Huffman(Blob d, ref int at)
            {
                var weights = new int[257];
                int n = 0, head = d.U8(at++);
                if (head >= 128)
                {
                    n = head - 127;
                    for (int i = 0; i < n; i++)
                    {
                        weights[i] = (i & 1) == 0 ? d.U8(at + i / 2) >> 4 : d.U8(at + i / 2) & 15;
                    }
                    at += (n + 1) / 2;
                }
                else
                {
                    Blob part = d.Slice(at, head);
                    at += head;
                    int p = 0;
                    Fse t = Fse.Read(part, ref p, 6, 256);
                    var bits = new Backward(part.From(p));
                    int one = bits.Read(t.Log), two = bits.Read(t.Log);
                    while (n < 254)
                    {
                        weights[n++] = t.Symbol[one];
                        one = t.Next(one, ref bits);
                        if (bits.Pos < 0)
                        {
                            weights[n++] = t.Symbol[two];
                            break;
                        }
                        weights[n++] = t.Symbol[two];
                        two = t.Next(two, ref bits);
                        if (bits.Pos < 0)
                        {
                            weights[n++] = t.Symbol[one];
                            break;
                        }
                    }
                }
                int sum = 0;
                for (int i = 0; i < n; i++)
                {
                    sum += weights[i] > 0 ? 1 << (weights[i] - 1) : 0;
                }
                _max = HighBit(sum) + 1;
                if (sum == 0 || _max > 11 || n > 255)
                {
                    throw Bad("bad literal codes");
                }
                // The last symbol's weight is what is left.
                weights[n++] = HighBit((1 << _max) - sum) + 1;
                _symbol = new byte[1 << _max];
                _bits = new byte[1 << _max];
                int code = 0;
                for (int length = _max; length >= 1; length--)
                {
                    for (int s = 0; s < n; s++)
                    {
                        if (weights[s] > 0 && _max + 1 - weights[s] == length)
                        {
                            for (int i = 0; i < 1 << (_max - length); i++, code++)
                            {
                                _symbol[code] = (byte)s;
                                _bits[code] = (byte)length;
                            }
                        }
                    }
                }
            }

            public void Decode(Blob d, byte[] into, int at, int count)
            {
                var bits = new Backward(d);
                int state = bits.Read(_max), mask = (1 << _max) - 1;
                for (int i = 0; i < count; i++)
                {
                    into[at + i] = _symbol[state];
                    int n = _bits[state];
                    state = ((state << n) | bits.Read(n)) & mask;
                }
                if (bits.Pos != -_max)
                {
                    throw Bad("literals end in the wrong place");
                }
            }
        }

        public static byte[] Decompress(Blob d, int size)
        {
            var output = new byte[size];
            int at = 0, written = 0;
            while (written < size)
            {
                new Frame(d, output).Read(ref at, ref written);
            }
            return output;
        }

        private sealed class Frame
        {
            private readonly Blob _d;
            private readonly byte[] _o;
            private Huffman _huffman;
            private Fse _literal, _offset, _match;
            private int _r1 = 1, _r2 = 4, _r3 = 8, _start;

            public Frame(Blob d, byte[] output)
            {
                _d = d;
                _o = output;
            }

            public void Read(ref int at, ref int written)
            {
                if (_d.U32(at) != Magic)
                {
                    throw Bad("not a frame");
                }
                int flags = _d.U8(at + 4), content = flags >> 6;
                bool single = (flags & 32) != 0, checksum = (flags & 4) != 0;
                at += 5 + (single ? 0 : 1) + new[] { 0, 1, 2, 4 }[flags & 3] + (content == 0 ? single ? 1 : 0 : 1 << content);
                _start = written;
                for (bool last = false; !last;)
                {
                    int head = _d.U8(at) | _d.U8(at + 1) << 8 | _d.U8(at + 2) << 16, type = (head >> 1) & 3, size = head >> 3;
                    last = (head & 1) != 0;
                    at += 3;
                    if (type == 0)
                    {
                        Blob raw = _d.Slice(at, size);
                        Buffer.BlockCopy(raw.Data, raw.Start, _o, written, size);
                        written += size;
                        at += size;
                    }
                    else if (type == 1)
                    {
                        byte v = _d.U8(at++);
                        for (int i = 0; i < size; i++)
                        {
                            _o[written++] = v;
                        }
                    }
                    else if (type == 2)
                    {
                        Block(_d.Slice(at, size), ref written);
                        at += size;
                    }
                    else
                    {
                        throw Bad("reserved block type");
                    }
                }
                at += checksum ? 4 : 0;
            }

            private void Block(Blob b, ref int w)
            {
                int p = 0;
                byte[] literals = Literals(b, ref p);
                int count = b.U8(p++);
                if (count > 127)
                {
                    count = count == 255 ? b.U8(p++) + (b.U8(p++) << 8) + 0x7F00 : ((count - 128) << 8) + b.U8(p++);
                }
                int used = 0;
                if (count > 0)
                {
                    int modes = b.U8(p++);
                    _literal = Table(b, ref p, (modes >> 6) & 3, _literal, DefaultLiteral, 9, 36);
                    _offset = Table(b, ref p, (modes >> 4) & 3, _offset, DefaultOffset, 8, 32);
                    _match = Table(b, ref p, (modes >> 2) & 3, _match, DefaultMatch, 9, 53);
                    var bits = new Backward(b.From(p));
                    int ls = bits.Read(_literal.Log), os = bits.Read(_offset.Log), ms = bits.Read(_match.Log);
                    for (int i = 0; i < count; i++)
                    {
                        int oc = _offset.Symbol[os], mc = _match.Symbol[ms], lc = _literal.Symbol[ls];
                        int far = (1 << oc) + bits.Read(oc);
                        int length = MatchBase[mc] + bits.Read(MatchBits[mc]);
                        int plain = LiteralBase[lc] + bits.Read(LiteralBits[lc]);
                        if (i < count - 1)
                        {
                            ls = _literal.Next(ls, ref bits);
                            ms = _match.Next(ms, ref bits);
                            os = _offset.Next(os, ref bits);
                        }
                        far = Offset(far, plain);
                        Buffer.BlockCopy(literals, used, _o, w, plain);
                        used += plain;
                        w += plain;
                        if (far <= 0 || far > w - _start)
                        {
                            throw Bad("match before the start");
                        }
                        for (int k = 0; k < length; k++, w++)
                        {
                            _o[w] = _o[w - far];
                        }
                    }
                    if (bits.Pos != 0)
                    {
                        throw Bad("sequences end in the wrong place");
                    }
                }
                Buffer.BlockCopy(literals, used, _o, w, literals.Length - used);
                w += literals.Length - used;
            }

            /// <summary>1 to 3 mean one of the last three offsets.</summary>
            private int Offset(int value, int literals)
            {
                int repeat = value > 3 ? 3 : value - 1 + (literals == 0 ? 1 : 0);
                int far = value > 3 ? value - 3 : repeat == 0 ? _r1 : repeat == 1 ? _r2 : repeat == 2 ? _r3 : _r1 - 1;
                if (repeat > 0)
                {
                    _r3 = repeat > 1 ? _r2 : _r3;
                    _r2 = _r1;
                    _r1 = far;
                }
                return far;
            }

            private byte[] Literals(Blob b, ref int p)
            {
                int b0 = b.U8(p), type = b0 & 3, format = (b0 >> 2) & 3;
                if (type < 2)
                {
                    int n = format == 1 ? 2 : format == 3 ? 3 : 1;
                    int size = n == 1 ? b0 >> 3 : (b0 | b.U8(p + 1) << 8 | (n == 3 ? b.U8(p + 2) << 16 : 0)) >> 4;
                    p += n;
                    if (type == 0)
                    {
                        p += size;
                        return b.Slice(p - size, size).ToArray();
                    }
                    var same = new byte[size];
                    byte v = b.U8(p++);
                    for (int i = 0; i < size; i++)
                    {
                        same[i] = v;
                    }
                    return same;
                }
                int bytes = format < 2 ? 3 : format + 2, width = format < 2 ? 10 : format == 2 ? 14 : 18;
                long sizes = 0;
                for (int i = 0; i < bytes; i++)
                {
                    sizes |= (long)b.U8(p + i) << (8 * i);
                }
                int regenerated = (int)((sizes >> 4) & ((1 << width) - 1)), packed = (int)((sizes >> (4 + width)) & ((1 << width) - 1));
                p += bytes;
                Blob part = b.Slice(p, packed);
                p += packed;
                int q = 0;
                if (type == 2)
                {
                    _huffman = new Huffman(part, ref q);
                }
                if (_huffman == null)
                {
                    throw Bad("no literal codes yet");
                }
                var result = new byte[regenerated];
                if (format == 0)
                {
                    _huffman.Decode(part.From(q), result, 0, regenerated);
                    return result;
                }
                int each = (regenerated + 3) / 4, from = q + 6;
                for (int i = 0; i < 4; i++)
                {
                    int length = i < 3 ? part.U16(q + 2 * i) : part.Length - from;
                    _huffman.Decode(part.Slice(from, length), result, each * i, i < 3 ? each : regenerated - each * 3);
                    from += length;
                }
                return result;
            }

            private static Fse Table(Blob b, ref int p, int mode, Fse before, Fse standard, int maxLog, int symbols)
            {
                switch (mode)
                {
                    case 0: return standard;
                    case 1: return new Fse(b.U8(p++));
                    case 2: return Fse.Read(b, ref p, maxLog, symbols);
                    default: return before ?? throw Bad("no table to repeat");
                }
            }
        }
    }
}
