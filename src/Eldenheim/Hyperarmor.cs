using System.Collections.Generic;
using System.IO;
using Eldenheim.Sim;
using SimPlayer = Eldenheim.Sim.Player;

namespace Eldenheim
{
    /// <summary>
    /// Elden Ring's hyperarmor, simplified: through these frames of a skill (and of the roars' heavies) no blow knocks the
    /// player down, however hard. The frames are the game's own (hyperarmor.txt: GameData).
    /// </summary>
    public static class Hyperarmor
    {
        private static Dictionary<string, List<(float From, float To)>> _windows;

        public static bool On(SimPlayer p) =>
            p != null && p.State == StateKind.Act && !p.AirAttackState.HasValue && !Unpaid(p) && Windows().TryGetValue(p.Act.Id.Def().Source, out var windows)
            && windows.Exists(w => p.Act.F >= w.From && p.Act.F < w.To);

        /// <summary>The skills whose hyperarmor is the adrenaline's: Lightning Ram, and Igon's Drake Hunt (paid for only as it looses: while it draws, whether it could be).</summary>
        private static bool Unpaid(SimPlayer p)
        {
            ActionId id = p.Act.Id;
            switch (Combat.SkillName(p))
            {
                case "Lightning Ram": return !SimPlayer.FullSkill(id);
                case "Igon's Drake Hunt": return SimPlayer.StanceDraw(id) && p.SkillPaid != null && !p.SkillPaid(ActionId.SkillAction(id.A, id.Skill, AttackKind.SkillLight));
                default: return false;
            }
        }

        private static Dictionary<string, List<(float From, float To)>> Windows()
        {
            if (_windows != null)
            {
                return _windows;
            }
            _windows = new Dictionary<string, List<(float, float)>>();
            string path = Path.Combine(GameData.Dir, "hyperarmor.txt");
            if (!File.Exists(path))
            {
                Plugin.Report("no hyperarmor.txt; skills have no hyperarmor");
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
