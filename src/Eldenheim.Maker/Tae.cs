using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Eldenheim.Maker
{
    /// <summary>One animation event, its times in seconds.</summary>
    internal sealed class Event
    {
        public int Type;
        public double Start, End;
        public Blob Params;

        public int S32(int i) => Params.I32(i * 4);
        public double F32(int i) => Params.F32(i * 4);
        /// <summary>The frames it's on, as the data has them.</summary>
        public double From => Frames(Start);
        public double To => Frames(End);

        private static double Frames(double t) => Py.Round(t * 30.0, 100);
    }

    internal sealed class AnimEvents
    {
        public readonly List<Event> Events = new List<Event>();
        /// <summary>The animation (category * 1000000 + id) this one imports, events and HKX; -1 none.</summary>
        public int ImportFrom = -1;
        /// <summary>The animation whose HKX this one plays; -1 its own.</summary>
        public int HkxFrom = -1;
    }

    /// <summary>Elden Ring's TAE3 animation event files (sandbox/tools/tae.py).</summary>
    internal static class Tae
    {
        public static Dictionary<int, AnimEvents> Parse(Blob d)
        {
            if (!d.Is("TAE ") || d.U8(7) != 0xFF)
            {
                throw new InvalidDataException("not a 64-bit little-endian TAE");
            }
            int count = d.I32(0x54);
            long table = d.I64(0x58);
            var anims = new Dictionary<int, AnimEvents>();
            var raw = new List<(AnimEvents Anim, int Type, long Start, long End, long Params)>();
            // Parameters have no stored length: each runs up to the next structure.
            var bounds = new List<long>();
            for (int i = 0; i < count; i++)
            {
                long at = d.I64(table + i * 16 + 8), events = d.I64(at), file = d.I64(at + 24);
                int n = d.I32(at + 32);
                var anim = anims[(int)d.I64(table + i * 16)] = new AnimEvents();
                long body = d.I64(file + 8);
                if (d.I64(file) == 1)
                {
                    anim.ImportFrom = Math.Max(-1, d.I32(body + 8));
                }
                else if (d.U8(body + 9) != 0)
                {
                    anim.HkxFrom = Math.Max(-1, d.I32(body + 12));
                }
                for (int j = 0; j < n; j++)
                {
                    long data = d.I64(events + j * 24 + 16), p = d.I64(data + 8);
                    raw.Add((anim, (int)d.I64(data), d.I64(events + j * 24), d.I64(events + j * 24 + 8), p));
                    bounds.Add(p);
                    bounds.Add(data);
                }
                if (n > 0)
                {
                    bounds.Add(events);
                }
            }
            long[] starts = bounds.Distinct().OrderBy(b => b).ToArray();
            foreach ((AnimEvents anim, int type, long start, long end, long p) in raw)
            {
                int next = Array.BinarySearch(starts, p) + 1;
                long to = Math.Min(next < starts.Length ? starts[next] : p + 16, p + 64);
                anim.Events.Add(new Event { Type = type, Start = d.F32(start), End = d.F32(end), Params = d.Slice(p, Math.Min(to, d.Length) - p) });
            }
            return anims;
        }
    }
}
