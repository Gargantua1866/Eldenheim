using System;
using System.Collections.Generic;
using System.Linq;

namespace Eldenheim.Sim
{
    /// <summary>What Eldenheim's pages of Valheim's radial wheel reckon with: apart from Unity, for the checks.</summary>
    public static class Wheel
    {
        /// <summary>
        /// The spells as the page lists them: the carried (at: a spell's place in their order, MaxValue for none), the favorites that aren't, the rest.
        /// Each of the three by default (way 0) in its own order, or by cost (1: the cheapest first, -1: the dearest), those that cost the same as by default.
        /// </summary>
        public static List<T> Order<T>(IEnumerable<T> spells, Func<T, int> at, Func<T, bool> favorite, Func<T, int> cost, int way) =>
            spells.OrderBy(s => at(s) < int.MaxValue ? 0 : favorite(s) ? 1 : 2).ThenBy(s => way * cost(s)).ThenBy(at).ToList();

        /// <summary>
        /// Past either end of a page of several rounds: true, and the entry come to there (index), with the page turned (offset: how many places on
        /// its first entry stands) so that its last stands just before its first. way: where the pointer goes (1 on, -1 back); per: places in a round;
        /// last: the last entry; layer: the round it was in; was, point: the place it was at and is at, from the first entry's.
        /// </summary>
        public static bool Round(int way, int per, int last, int layer, int was, int point, ref int offset, out int index)
        {
            int Turn(int n) => (n % per + per) % per;
            int from = offset, at = Turn(point + from);
            index = -1;
            if (way < 0 && layer == 0 && point > was)
            {
                index = last - Turn(from - 1 - at);
                offset = Turn(from - 1 - last);
            }
            else if (way > 0 && point + per * (layer + (point < was ? 1 : 0)) > last)
            {
                offset = Turn(last + from + 1);
                index = Turn(at - offset);
            }
            return index >= 0;
        }
    }
}
