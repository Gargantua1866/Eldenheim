using System;
using System.IO;
using System.Text;

namespace Eldenheim.Maker
{
    /// <summary>Part of a byte array, read little-endian; reading outside it throws.</summary>
    internal readonly struct Blob
    {
        public readonly byte[] Data;
        public readonly int Start, Length;

        public Blob(byte[] data) : this(data, 0, data.Length)
        {
        }

        public Blob(byte[] data, int start, int length)
        {
            if (start < 0 || length < 0 || (long)start + length > data.Length)
            {
                throw new InvalidDataException("a file points outside itself");
            }
            Data = data;
            Start = start;
            Length = length;
        }

        private int At(long at, int size) =>
            at >= 0 && at + size <= Length ? Start + (int)at : throw new InvalidDataException("read past the end of the data");

        public Blob Slice(long at, long length) => new Blob(Data, At(at, checked((int)length)), (int)length);
        public Blob From(long at) => Slice(at, Length - at);
        public byte U8(long at) => Data[At(at, 1)];
        public sbyte I8(long at) => (sbyte)U8(at);
        public ushort U16(long at) => BitConverter.ToUInt16(Data, At(at, 2));
        public short I16(long at) => BitConverter.ToInt16(Data, At(at, 2));
        public int I32(long at) => BitConverter.ToInt32(Data, At(at, 4));
        public uint U32(long at) => BitConverter.ToUInt32(Data, At(at, 4));
        public long I64(long at) => BitConverter.ToInt64(Data, At(at, 8));
        public ulong U64(long at) => BitConverter.ToUInt64(Data, At(at, 8));
        public float F32(long at) => BitConverter.ToSingle(Data, At(at, 4));
        public int BigI32(long at) => U8(at) << 24 | U8(at + 1) << 16 | U8(at + 2) << 8 | U8(at + 3);
        public string Ascii(long at, int length) => Encoding.ASCII.GetString(Data, At(at, length), length);
        public bool Is(string tag) => Length >= tag.Length && Ascii(0, tag.Length) == tag;

        /// <summary>A zero-ended string, UTF-16 or (names only) ASCII.</summary>
        public string Text(long at, bool unicode = true)
        {
            long end = at;
            if (unicode)
            {
                while (U16(end) != 0)
                {
                    end += 2;
                }
                return Encoding.Unicode.GetString(Data, At(at, 0), (int)(end - at));
            }
            while (U8(end) != 0)
            {
                end++;
            }
            return Ascii(at, (int)(end - at));
        }

        public byte[] ToArray()
        {
            var copy = new byte[Length];
            Buffer.BlockCopy(Data, Start, copy, 0, Length);
            return copy;
        }
    }
}
