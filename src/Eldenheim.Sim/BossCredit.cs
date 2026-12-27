using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Eldenheim.Sim
{
    /// <summary>Which of Valheim's bosses and minibosses give Eitr for good, each once.</summary>
    public static class BossCredit
    {
        /// <summary>
        /// By the names their kills are counted under. A fight in parts counts by one of them: the Frozen King by his last self, Zil and Thungr by the two as one
        /// (the game's own mark of Hildir's third quest; Zil goes on alone after it).
        /// </summary>
        public static readonly string[] Names =
        {
            "$enemy_eikthyr", "$enemy_gdking", "$enemy_bonemass", "$enemy_dragon", "$enemy_goblinking", "$enemy_seekerqueen", "$enemy_fader", "$enemy_frozenking_p3",
            // Hildir's: Brenna, Geirrhafa, Zil and Thungr. Then Lord Reto.
            "$enemy_skeletonfire", "$enemy_fenringcultist_hildir", "$enemy_goblinbrute_hildircombined", "$enemy_charred_melee_Dyrnwyn",
        };

        public static bool Counts(string name) => Array.IndexOf(Names, name) >= 0;

        /// <summary>How many of them a character has beaten, however often each.</summary>
        public static int Beaten(Func<string, float> kills) => Names.Count(n => kills(n) > 0f);
    }

    /// <summary>What BepInEx's settings file says of a setting.</summary>
    public static class SettingsFile
    {
        /// <summary>
        /// Whether a setting still is at an earlier default that no one chose: BepInEx writes above each value the default it was saved with. Once saved with the
        /// new default, the same number is the player's own choice and stays.
        /// </summary>
        public static bool AtOldDefault(IEnumerable<string> lines, string key, float was)
        {
            const string said = "# Default value: ";
            bool Is(string text) => float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) && n == was;
            string standard = null;
            foreach (string line in lines)
            {
                int equals = line.IndexOf('=');
                if (line.StartsWith(said))
                {
                    standard = line.Substring(said.Length);
                }
                else if (!line.StartsWith("#") && equals > 0)
                {
                    if (line.Substring(0, equals).Trim() == key)
                    {
                        return standard != null && Is(standard) && Is(line.Substring(equals + 1));
                    }
                    standard = null;
                }
            }
            return false;
        }
    }
}
