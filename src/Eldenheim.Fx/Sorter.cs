using System;
using System.Collections.Generic;

namespace Eldenheim.Fx
{
    /// <summary>
    /// The order to draw things in: solid models first, then what shows the screen behind it if there is much of that (it
    /// takes a copy of the whole screen each time), then the rest from the back to the front. Things that can be one draw
    /// and are about as far away as each other come together: Scarlet Aeonia's petals and sparks took turns two thousand
    /// times a frame.
    /// </summary>
    public sealed class Sorter
    {
        /// <summary>Further apart than this, what is nearer is always drawn later.</summary>
        public const float Step = 0.75f;
        /// <summary>So many that show the screen are drawn where they belong, each with a copy of its own.</summary>
        public const int Copies = 2;

        private long[] _keys = new long[0];
        private Drawing[] _looks = new Drawing[0];
        private readonly List<Drawing> _here = new List<Drawing>();
        private readonly List<int> _starts = new List<int>();
        private int _step;

        /// <summary>The numbers of all but the lights. True: what shows the screen comes before the rest, one copy for all.</summary>
        public bool Order(List<Drawn> all, List<int> into)
        {
            into.Clear();
            if (_keys.Length < all.Count)
            {
                (_keys, _looks) = (new long[all.Count * 2], new Drawing[all.Count * 2]);
            }
            int count = 0, see = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Drawn d = all[i];
                _looks[i] = d.Look.Same;
                if (d.Look.Kind != Kind.Light)
                {
                    see += Sees(d.Look) ? 1 : 0;
                    // The farthest first (in millimetres); of two as far the later one.
                    // (Lightning's own dark, which takes light away, before what glows in the same place: Death Lightning's gold was all behind its black.)
                    float far = d.Order + (d.Dark > 1f && d.Look.Blend == 5 ? 2f * Step : 0f);
                    long near = (long)((1e5f - Math.Max(-1e5f, Math.Min(1e5f, far))) * 1000.0);
                    _keys[count++] = (Solid(d.Look) ? 0L : 2L) << 60 | near << 24 | (uint)(all.Count - 1 - i);
                    into.Add(0);
                }
            }
            if (see > Copies)
            {
                for (int k = 0; k < count; k++)
                {
                    _keys[k] -= Sees(_looks[Number(_keys[k], all.Count)]) ? 1L << 60 : 0L;
                }
            }
            Array.Sort(_keys, 0, count);
            for (int from = 0, to; from < count; from = to)
            {
                _step++;
                long last = (_keys[from] >> 24) + (long)(Step * 1000f);
                for (to = from; to < count && _keys[to] >> 24 < last; to++)
                {
                    Drawing look = _looks[Number(_keys[to], all.Count)];
                    if (look.Step != _step)
                    {
                        (look.Step, look.Place) = (_step, _here.Count);
                        _here.Add(look);
                        _starts.Add(0);
                    }
                    _starts[look.Place]++;
                }
                for (int k = 0, at = from; k < _starts.Count; k++)
                {
                    (at, _starts[k]) = (at + _starts[k], at);
                }
                for (int k = from; k < to; k++)
                {
                    int i = Number(_keys[k], all.Count);
                    into[_starts[_looks[i].Place]++] = i;
                }
                _here.Clear();
                _starts.Clear();
            }
            return see > Copies;
        }

        private static int Number(long key, int all) => all - 1 - (int)(key & 0xFFFFFF);

        public static bool Solid(Drawing look) => look.Action?.Type == 10015;
        public static bool Sees(Drawing look) => look.Kind == Kind.Distortion || look.Kind == Kind.Blur;
    }
}
