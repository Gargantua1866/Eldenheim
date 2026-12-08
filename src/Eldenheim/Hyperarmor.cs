using System.Collections.Generic;
using System.IO;
using Eldenheim.Sim;
using SimPlayer = Eldenheim.Sim.Player;

namespace Eldenheim
{
    /// <summary>
    /// Elden Ring's hyperarmor, simplified: through these frames of a skill (and of the roars' heavies) no blow knocks the
    /// player down, however hard. The frames are the game's own (hyperarmor.txt beside the DLL: tools/hyperarmor.py).
    /// </summary>
    public static class Hyperarmor
    {
        private static Dictionary<string, List<(float From, float To)>> _windows;

        public static bool On(SimPlayer p) =>
            p != null && p.State == StateKind.Act && !p.AirAttackState.HasValue && Windows().TryGetValue(p.Act.Id.Def().Source, out var windows)
            && windows.Exists(w => p.Act.F >= w.From && p.Act.F < w.To);

        private static Dictionary<string, List<(float From, float To)>> Windows()
        {
            if (_windows != null)
            {
                return _windows;
            }
            _windows = new Dictionary<string, List<(float, float)>>();
            string path = Path.Combine(Plugin.Dir, "hyperarmor.txt");
            if (!File.Exists(path))
            {
                Plugin.Report("no hyperarmor.txt: make the data again (EldenheimSetup, or the README's steps); skills have no hyperarmor");
                return _windows;
            }
            foreach (string line in File.ReadAllLines(path))
            {
                // ANIMATION FROM-TO FROM-TO...
                string[] parts = line.Split(' ');
                var held = _windows[parts[0]] = new List<(float, float)>();
                for (int i = 1; i < parts.Length; i++)
                {
                    string[] ends = parts[i].Split('-');
                    held.Add((int.Parse(ends[0]), int.Parse(ends[1])));
                }
            }
            return _windows;
        }
    }
}
