using System;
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
            p != null && p.State == StateKind.Act && !p.AirAttackState.HasValue && !Unpaid(p) && (SimPlayer.IsCast(p.Act.Id) ? Cast(p.Act) : Skill(p));

        /// <summary>A cast's own events say (the same two as a skill's: extra poise, or never staggered).</summary>
        private static bool Cast(Act a) =>
            Spells.Cast(a.Id) is CastInfo c && Array.Exists(c.Events, e => (e.Type == 795 && e.Params[1] != 0 || e.Type == 0 && e.I32(0) == 24) && a.F >= e.From && a.F < e.To);

        private static bool Skill(SimPlayer p) =>
            Windows().TryGetValue(p.Act.Id.Def().Source, out var windows)
            && windows.Exists(w => p.Act.F >= w.From && p.Act.F < w.To);

        /// <summary>A skill used without its adrenaline has none. In a stance, which is paid for only as it strikes or looses: one that couldn't be.</summary>
        private static bool Unpaid(SimPlayer p)
        {
            ActionId id = p.Act.Id;
            if (!SimPlayer.IsSkill(id))
            {
                return false;
            }
            AttackKind? pays = SimPlayer.StanceDraw(id) ? AttackKind.SkillLight
                : id.Kind == AttackKind.SkillStance || id.Kind == AttackKind.SkillStanceEnd ? AttackKind.SkillLoop : (AttackKind?)null;
            return pays.HasValue ? p.SkillPaid != null && !p.SkillPaid(ActionId.SkillAction(id.A, id.Skill, pays.Value)) : !SimPlayer.FullSkill(id);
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
