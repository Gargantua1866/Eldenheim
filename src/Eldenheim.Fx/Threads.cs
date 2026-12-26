using System;
using System.Threading.Tasks;

namespace Eldenheim.Fx
{
    /// <summary>Work shared out between the processor's cores. (One is left for the game's own.)</summary>
    public static class Threads
    {
        private static readonly ParallelOptions Most = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1)) };

        /// <summary>Does so many things, in any order; a few of them right here.</summary>
        public static void Each(int count, Action<int> one)
        {
            if (count > 2)
            {
                Parallel.For(0, count, Most, one);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                one(i);
            }
        }
    }
}
