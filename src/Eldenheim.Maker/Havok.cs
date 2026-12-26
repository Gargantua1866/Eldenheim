using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Eldenheim.Maker
{
    internal struct V3
    {
        public double X, Y, Z;

        public V3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    internal struct Q4
    {
        public double X, Y, Z, W;

        public Q4(double x, double y, double z, double w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static Q4 operator *(Q4 a, Q4 b) => new Q4(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        public V3 Rotate(V3 v)
        {
            double tx = 2 * (Y * v.Z - Z * v.Y), ty = 2 * (Z * v.X - X * v.Z), tz = 2 * (X * v.Y - Y * v.X);
            return new V3(v.X + W * tx + (Y * tz - Z * ty), v.Y + W * ty + (Z * tx - X * tz), v.Z + W * tz + (X * ty - Y * tx));
        }
    }

    internal struct Bone
    {
        public V3 Pos;
        public Q4 Rot;
    }

    /// <summary>Python's float arithmetic where C#'s own differs, so the data comes out the same to the byte.</summary>
    internal static class Py
    {
        /// <summary>sum() since Python 3.12: with Neumaier's compensation.</summary>
        public static double Sum(params double[] v)
        {
            double sum = v.Length > 0 ? v[0] : 0.0, c = 0.0;
            for (int i = 1; i < v.Length; i++)
            {
                double x = v[i], t = sum + x;
                c += Math.Abs(sum) >= Math.Abs(x) ? sum - t + x : x - t + sum;
                sum = t;
            }
            return sum + c;
        }

        /// <summary>
        /// round(v, digits) and "%.{digits}f" (scale 10 to 1000): the exact binary value rounded half to even.
        /// </summary>
        public static double Round(double v, int scale)
        {
            long bits = BitConverter.DoubleToInt64Bits(v);
            int shift = 1075 - (int)((bits >> 52) & 0x7FF);
            if (shift <= 0)
            {
                return v;
            }
            ulong n = 0;
            if (shift < 64)
            {
                ulong scaled = (ulong)((bits & 0xFFFFFFFFFFFFFL) | 0x10000000000000L) * (ulong)scale;
                ulong rest = scaled & ((1UL << shift) - 1), half = 1UL << (shift - 1);
                n = scaled >> shift;
                n += rest > half || rest == half && (n & 1) == 1 ? 1UL : 0UL;
            }
            double r = n / (double)scale;
            return bits < 0 ? -r : r;
        }

        /// <summary>a // b for floats.</summary>
        public static double FloorDiv(double a, double b)
        {
            double div = (a - a % b) / b, floor = Math.Floor(div);
            return div - floor > 0.5 ? floor + 1.0 : floor;
        }

        /// <summary>a // b for integers.</summary>
        public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    }

    /// <summary>
    /// Havok 2018 tagfiles as Elden Ring has them (sandbox/tools/hkx.py and hkanim.py): objects are found by their
    /// fixed layouts and the file's item table, not by its types.
    /// </summary>
    internal sealed class Tagfile
    {
        public readonly Blob Data;
        public readonly (int At, int Count)[] Items;

        public Tagfile(Blob d)
        {
            var sections = new Dictionary<string, (int From, int To)>();
            Sections(d, 0, d.Length, sections);
            (int from, int to) = sections["DATA"];
            Data = d.Slice(from, to - from);
            (from, to) = sections["ITEM"];
            Items = new (int, int)[(to - from + 11) / 12];
            for (int i = 0; i < Items.Length; i++)
            {
                Items[i] = (d.I32(from + i * 12 + 4), d.I32(from + i * 12 + 8));
            }
        }

        private static void Sections(Blob d, int at, int end, Dictionary<string, (int, int)> found)
        {
            while (at < end)
            {
                int head = d.BigI32(at), size = head & 0x3FFFFFFF;
                found[d.Ascii(at + 4, 4)] = (at + 8, at + size);
                if ((head >> 30 & 1) == 0 && size > 8)
                {
                    Sections(d, at + 8, at + size, found);
                }
                if (size == 0)
                {
                    break;
                }
                at += size;
            }
        }

        /// <summary>The spline-compressed animation's place, or -1.</summary>
        public int Animation()
        {
            foreach ((int at, int count) in Items)
            {
                if (count == 1 && at >= 0 && at + 0xB0 <= Data.Length && Data.I32(at + 0x18) == 3)
                {
                    int frames = Data.I32(at + 0x40), blocks = Data.I32(at + 0x44), each = Data.I32(at + 0x48);
                    if (0 < frames && frames < 100000 && 0 < blocks && blocks < 10000 && 1 < each && each <= 256)
                    {
                        return at;
                    }
                }
            }
            return -1;
        }

        /// <summary>The root's position at each 1/30 s, or null without a reference frame.</summary>
        public V3[] RootMotion()
        {
            int animation = Animation(), authored = animation < 0 ? -1 : Data.I32(animation + 0x40);
            foreach ((int at, int count) in Items)
            {
                // Up (0, 1, 0, 0) and forward (0, 0, 1, 0).
                if (count != 1 || at + 0x48 > Data.Length || !Is(at + 0x20, 1) || !Is(at + 0x30, 2))
                {
                    continue;
                }
                double duration = Data.F32(at + 0x40);
                for (int i = Items.Length - 1; i >= 0; i--)
                {
                    (int from, int samples) = Items[i];
                    // One sample a frame as authored (some clips are 60 fps): resampled by time.
                    if (samples > 1 && from % 16 == 0 && samples == authored && from + samples * 16L <= Data.Length)
                    {
                        int steps = Math.Max(1, (int)Math.Round(duration * 30.0)), last = samples - 1;
                        var motion = new V3[steps + 1];
                        for (int s = 0; s <= steps; s++)
                        {
                            double x = Math.Min(s / (double)steps, 1.0) * last;
                            int lo = Math.Min((int)x, last), hi = Math.Min(lo + 1, last);
                            double t = x - lo;
                            double Axis(int k)
                            {
                                double a = Data.F32(from + lo * 16 + k * 4), b = Data.F32(from + hi * 16 + k * 4);
                                return a + (b - a) * t;
                            }
                            motion[s] = new V3(Axis(0), Axis(1), Axis(2));
                        }
                        return motion;
                    }
                }
            }
            return null;
        }

        private bool Is(int at, int axis)
        {
            for (int i = 0; i < 4; i++)
            {
                if (Data.F32(at + i * 4) != (i == axis ? 1f : 0f))
                {
                    return false;
                }
            }
            return true;
        }
    }

    internal sealed class Skeleton
    {
        public readonly string[] Names;
        public readonly int[] Parents;
        /// <summary>The reference pose, each bone in its parent's space.</summary>
        public readonly Bone[] Rest;

        public Skeleton(Blob file)
        {
            var tag = new Tagfile(file);
            Blob d = tag.Data;
            // Three arrays in a row of the same length: parents (i16), bones (16 bytes), reference pose (48).
            int i = 0, n;
            for (; ; i++)
            {
                if (i + 2 >= tag.Items.Length)
                {
                    throw new InvalidDataException("skeleton not found");
                }
                (int a, int na) = tag.Items[i];
                (int b, int nb) = tag.Items[i + 1];
                (int c, int nc) = tag.Items[i + 2];
                if (na > 1 && na == nb && nb == nc && c - b == na * 16 && b - a >= na * 2
                    && Enumerable.Range(0, na).All(j => d.I16(a + j * 2) >= -1 && d.I16(a + j * 2) < j))
                {
                    n = na;
                    break;
                }
            }
            Parents = Enumerable.Range(0, n).Select(j => (int)d.I16(tag.Items[i].At + j * 2)).ToArray();
            Rest = new Bone[n];
            for (int j = 0; j < n; j++)
            {
                int p = tag.Items[i + 2].At + j * 48;
                Rest[j].Pos = new V3(d.F32(p), d.F32(p + 4), d.F32(p + 8));
                Rest[j].Rot = new Q4(d.F32(p + 16), d.F32(p + 20), d.F32(p + 24), d.F32(p + 28));
            }
            // The names are the strings after those: the skeleton's own, then each bone's.
            var strings = new List<string>();
            foreach ((int at, int count) in tag.Items.Skip(i + 3))
            {
                if (count > 1 && at + count <= d.Length && d.U8(at + count - 1) == 0
                    && Enumerable.Range(at, count - 1).All(k => d.U8(k) >= 0x20 && d.U8(k) <= 0x7E))
                {
                    strings.Add(d.Ascii(at, count - 1));
                }
            }
            Names = strings.Skip(strings.Count == n ? 0 : 1).Take(n).ToArray();  // (an effect's root bone shares the skeleton's own name)
            if (Names.Length != n)
            {
                throw new InvalidDataException("skeleton names not found");
            }
        }

        public int Index(string bone) => Array.IndexOf(Names, bone) is int i && i >= 0 ? i : throw new InvalidDataException("no bone " + bone);

        /// <summary>The bones on the way to these, parents first (parents precede children).</summary>
        public int[] Chain(IEnumerable<int> bones)
        {
            var needed = new SortedSet<int>();
            foreach (int bone in bones)
            {
                for (int i = bone; i >= 0 && needed.Add(i); i = Parents[i])
                {
                }
            }
            return needed.ToArray();
        }

        /// <summary>The chain's bones from their parents' space into the model's, in `pose`.</summary>
        public void ToModel(int[] chain, Bone[] pose)
        {
            foreach (int i in chain)
            {
                if (Parents[i] >= 0)
                {
                    Bone p = pose[Parents[i]], b = pose[i];
                    V3 r = p.Rot.Rotate(b.Pos);
                    pose[i].Pos = new V3(p.Pos.X + r.X, p.Pos.Y + r.Y, p.Pos.Z + r.Z);
                    pose[i].Rot = p.Rot * b.Rot;
                }
            }
        }
    }

    /// <summary>One clip's spline-compressed tracks.</summary>
    internal sealed class Animation
    {
        /// <summary>The place's axes (or the rotation's parts) at a time: fixed, or a clamped B-spline.</summary>
        private struct Track
        {
            public double[] Points;
            public byte[] Knots;
            public int Degree;

            public void At(double frame, int size, double[] into)
            {
                int n = Points.Length / size - 1;
                if (n == 0)
                {
                    Array.Copy(Points, into, size);
                    return;
                }
                int span = Span(n, frame);
                var basis = new double[Degree + 1];
                basis[0] = 1.0;
                for (int i = 1; i <= Degree; i++)
                {
                    for (int j = i - 1; j >= 0; j--)
                    {
                        int denom = Knots[span + i - j] - Knots[span - j];
                        double a = denom != 0 ? (frame - Knots[span - j]) / denom : 0.0;
                        double part = basis[j] * a;
                        basis[j + 1] += basis[j] - part;
                        basis[j] = part;
                    }
                }
                for (int k = 0; k < size; k++)
                {
                    into[k] = 0.0;
                    for (int i = 0; i <= Degree; i++)
                    {
                        into[k] += Points[(span - i) * size + k] * basis[i];
                    }
                }
            }

            private int Span(int n, double value)
            {
                if (value >= Knots[n + 1])
                {
                    return n;
                }
                if (value <= Knots[0])
                {
                    return Degree;
                }
                int low = Degree, high = n + 1, mid = (low + high) / 2;
                while (value < Knots[mid] || value >= Knots[mid + 1])
                {
                    if (value < Knots[mid])
                    {
                        high = mid;
                    }
                    else
                    {
                        low = mid;
                    }
                    mid = (low + high) / 2;
                }
                return mid;
            }
        }

        private readonly Blob _d;
        private readonly double _duration, _frameTime;
        private readonly int _frames, _each;
        private readonly int[] _bones;
        // By block, then track: place and rotation.
        private readonly (Track Pos, Track Rot, Track Size)[][] _blocks;
        private int _at;

        public Animation(Blob file)
        {
            var tag = new Tagfile(file);
            _d = tag.Data;
            int obj = tag.Animation();
            if (obj < 0)
            {
                throw new InvalidDataException("no spline-compressed animation in file");
            }
            _duration = _d.F32(obj + 0x1C);
            int tracks = _d.I32(obj + 0x20), blocks = _d.I32(obj + 0x44);
            _frames = _d.I32(obj + 0x40);
            _each = _d.I32(obj + 0x48) - 1;
            _frameTime = _d.F32(obj + 0x58);
            int offsets = tag.Items[_d.I32(obj + 0x60)].At, data = tag.Items[_d.I32(obj + 0xA0)].At;

            // Which bone each track moves: an i16 array, rising, with one entry a track.
            _bones = Enumerable.Range(0, tracks).ToArray();
            foreach ((int at, int count) in tag.Items)
            {
                if (count != tracks || count <= 1 || at + count * 2L > _d.Length || _d.I16(at) < 0)
                {
                    continue;
                }
                int i = 1;
                while (i < count && _d.I16(at + i * 2) > _d.I16(at + i * 2 - 2))
                {
                    i++;
                }
                if (i == count && _d.I16(at + i * 2 - 2) < 1000)
                {
                    _bones = Enumerable.Range(0, count).Select(k => (int)_d.I16(at + k * 2)).ToArray();
                    break;
                }
            }

            _blocks = new (Track, Track, Track)[blocks][];
            for (int b = 0; b < blocks; b++)
            {
                int start = data + _d.I32(offsets + b * 4), masks = start;
                _at = start + tracks * 4;
                _blocks[b] = new (Track, Track, Track)[tracks];
                for (int t = 0; t < tracks; t++)
                {
                    int quant = _d.U8(masks + t * 4);
                    _blocks[b][t].Pos = Vector(start, _d.U8(masks + t * 4 + 1), quant & 3, 0.0);
                    _blocks[b][t].Rot = Rotation(start, _d.U8(masks + t * 4 + 2), (quant >> 2) & 15);
                    _blocks[b][t].Size = Vector(start, _d.U8(masks + t * 4 + 3), (quant >> 6) & 3, 1.0);
                }
            }
        }

        private double F32()
        {
            _at += 4;
            return _d.F32(_at - 4);
        }

        private void Align(int n, int start) => _at += (n - (_at - start) % n) % n;

        private Track Spline(int points, int size)
        {
            var t = new Track { Points = new double[points * size], Degree = _d.U8(_at++) };
            t.Knots = _d.Slice(_at, points + t.Degree + 1).ToArray();
            _at += t.Knots.Length;
            return t;
        }

        private Track Vector(int start, int types, int quant, double standard)
        {
            var t = new Track { Points = new[] { standard, standard, standard } };
            if ((types & 0x70) == 0)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    if ((types & 1 << axis) != 0)
                    {
                        t.Points[axis] = F32();
                    }
                }
                Align(4, start);
                return t;
            }
            int points = _d.U16(_at) + 1;
            _at += 2;
            double[] fixedAt = t.Points, low = new double[3], high = new double[3];
            t = Spline(points, 3);
            Align(4, start);
            for (int axis = 0; axis < 3; axis++)
            {
                if ((types & 0x10 << axis) != 0)
                {
                    low[axis] = F32();
                    high[axis] = F32();
                }
                else if ((types & 1 << axis) != 0)
                {
                    fixedAt[axis] = F32();
                }
            }
            for (int p = 0; p < points; p++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    double v = fixedAt[axis];
                    if ((types & 0x10 << axis) != 0)
                    {
                        double share = quant == 0 ? _d.U8(_at) / 255.0 : _d.U16(_at) / 65535.0;
                        _at += quant == 0 ? 1 : 2;
                        v = low[axis] + (high[axis] - low[axis]) * share;
                    }
                    t.Points[p * 3 + axis] = v;
                }
            }
            Align(4, start);
            return t;
        }

        private static readonly int[] RotationAlign = { 4, 1, 2, 1, 2, 4 };

        private Track Rotation(int start, int types, int quant)
        {
            var t = new Track { Points = new[] { 0.0, 0.0, 0.0, 1.0 } };
            if ((types & 0xF0) != 0)
            {
                int points = _d.U16(_at) + 1;
                _at += 2;
                t = Spline(points, 4);
                Align(RotationAlign[quant], start);
                for (int p = 0; p < points; p++)
                {
                    Quaternion(quant, t.Points, p * 4);
                }
            }
            else if ((types & 0x0F) != 0)
            {
                Align(RotationAlign[quant], start);
                Quaternion(quant, t.Points, 0);
                // (A still rotation isn't normalised, a spline's is: no knots tell them apart.)
            }
            Align(4, start);
            return t;
        }

        private void Quaternion(int kind, double[] into, int at)
        {
            double a, b, c;
            int missing;
            bool negative;
            if (kind == 1)
            {
                long raw = _d.U32(_at) | (long)_d.U8(_at + 4) << 32;
                _at += 5;
                const double scale = 0.000345436;
                double Part(int shift) => ((int)(raw >> shift & 4095) - 2047) * scale;
                (a, b, c) = (Part(0), Part(12), Part(24));
                missing = (int)(raw >> 36 & 3);
                negative = (raw >> 38 & 1) != 0;
            }
            else if (kind == 2)
            {
                int x = _d.U16(_at), y = _d.U16(_at + 2), z = _d.U16(_at + 4);
                _at += 6;
                const double scale = 0.000043161;
                double Part(int v) => ((v & 32767) - 16383) * scale;
                (a, b, c) = (Part(x), Part(y), Part(z));
                missing = y >> 14 & 2 | x >> 15 & 1;
                negative = (z >> 15 & 1) != 0;
            }
            else if (kind == 5)
            {
                for (int i = 0; i < 4; i++)
                {
                    into[at + i] = F32();
                }
                return;
            }
            else
            {
                throw new InvalidDataException("rotation packing " + kind);
            }
            double w = Math.Sqrt(Math.Max(0.0, 1.0 - Py.Sum(a * a, b * b, c * c)));
            w = negative ? -w : w;
            int k = at;
            foreach (double v in new[] { a, b, c })
            {
                k += k - at == missing ? 1 : 0;
                into[k++] = v;
            }
            into[at + missing] = w;
        }

        /// <summary>How many 1/30 s steps the clip lasts.</summary>
        public int Frames => Math.Max(1, (int)Math.Round(_duration * 30.0));

        /// <summary>Every animated bone among `wanted` at a 1/30 s step, in its parent's space (the rest are left).</summary>
        public void Sample(int step, HashSet<int> wanted, Bone[] pose)
        {
            double frame = _frameTime <= 0.0 ? 0.0 : step / 30.0 / _frameTime;
            frame = Math.Min(Math.Max(frame, 0.0), _frames - 1);
            int block = Math.Min((int)Py.FloorDiv(frame, _each), _blocks.Length - 1);
            double local = frame - block * _each;
            var v = new double[4];
            for (int t = 0; t < _bones.Length; t++)
            {
                if (!wanted.Contains(_bones[t]))
                {
                    continue;
                }
                (Track pos, Track rot, Track _) = _blocks[block][t];
                pos.At(local, 3, v);
                pose[_bones[t]].Pos = new V3(v[0], v[1], v[2]);
                rot.At(local, 4, v);
                double n = 1.0;
                if (rot.Knots != null)
                {
                    n = Math.Sqrt(Py.Sum(v[0] * v[0], v[1] * v[1], v[2] * v[2], v[3] * v[3]));
                    n = n == 0.0 ? 1.0 : n;
                }
                pose[_bones[t]].Rot = new Q4(v[0] / n, v[1] / n, v[2] / n, v[3] / n);
            }
        }

        /// <summary>How large every animated bone is at a 1/30 s step, beside its parent (the rest are left). Only effects' models have any that change.</summary>
        public void Sizes(int step, V3[] size)
        {
            double frame = _frameTime <= 0.0 ? 0.0 : Math.Min(Math.Max(step / 30.0 / _frameTime, 0.0), _frames - 1);
            int block = Math.Min((int)Py.FloorDiv(frame, _each), _blocks.Length - 1);
            var v = new double[4];
            for (int t = 0; t < _bones.Length; t++)
            {
                _blocks[block][t].Size.At(frame - block * _each, 3, v);
                size[_bones[t]] = new V3(v[0], v[1], v[2]);
            }
        }
    }
}
