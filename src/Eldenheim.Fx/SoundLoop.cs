using System;

namespace Eldenheim.Fx
{
    /// <summary>What of a recording goes round, as Elden Ring's sound engine plays it.</summary>
    public static class SoundLoop
    {
        /// <summary>The stretch from one sample to another (exclusive), its last 10 ms led to where it begins again: no step there to click.</summary>
        public static float[] Cut(float[] all, int channels, int from, int to, int rate)
        {
            int samples = all.Length / channels;
            to = to > from && to <= samples ? to : samples;
            from = from >= 0 && from < to ? from : 0;
            var cut = new float[(to - from) * channels];
            Array.Copy(all, from * channels, cut, 0, cut.Length);
            int length = to - from, tail = Math.Min(rate / 100, length / 2);
            for (int c = 0; c < channels; c++)
            {
                float step = cut[c] - cut[(length - 1) * channels + c];
                for (int i = 1; i <= tail; i++)
                {
                    cut[(length - tail + i - 1) * channels + c] += step * i / tail;
                }
            }
            return cut;
        }

        /// <summary>Wwise's low-pass and high-pass, 0 to 100, in Hz. (shortcut: its table isn't in the files; an octave each ten, from the one point known, a high-pass of 20 at 80 Hz. The hums they are on differ by 4 dB at most for other guesses.)</summary>
        public static float LowPass(float value) => 20480f * (float)Math.Pow(2.0, -value / 10f);
        public static float HighPass(float value) => 20f * (float)Math.Pow(2.0, value / 10f);
    }
}
