using System;
using System.Linq;
using HarmonyLib;

namespace Eldenheim
{
    /// <summary>
    /// The server's limits from Eldenheim Manager (another author's mod, Igao.EldenheimManager), when it is installed:
    /// the movesets and skills allowed for each weapon type (a Movesets key). Read from its own lists, which follow the
    /// server's in multiplayer.
    /// </summary>
    internal static class ManagerRules
    {
        private static Func<string, string[]> _movesets, _skills;
        private static bool _looked;

        /// <summary>The movesets (menu names) allowed for a weapon type, or null for any.</summary>
        public static string[] Movesets(string key) => Ask(ref _movesets, key, "Rules");

        /// <summary>The skills allowed for a weapon type, or null for any.</summary>
        public static string[] Skills(string key) => Ask(ref _skills, key, "Ashes");

        public static bool MovesetAllowed(string key, string menuName) => Movesets(key) is string[] allowed ? allowed.Contains(menuName) : true;

        public static bool SkillAllowed(string key, string skill) =>
            Skills(key) is string[] allowed ? allowed.Any(a => a.Replace(",", "") == skill.Replace(",", "")) : true;

        private static string[] Ask(ref Func<string, string[]> allowed, string key, string type)
        {
            if (!_looked)
            {
                _looked = true;
                _movesets = Find("Rules");
                _skills = Find("Ashes");
                Plugin.Report($"Eldenheim Manager: {(_movesets != null || _skills != null ? "its moveset and skill limits apply to the wheels" : "not installed")}");
            }
            try
            {
                return key != null ? allowed?.Invoke(key) : null;
            }
            catch (Exception e)
            {
                Plugin.Report($"Eldenheim Manager's {type} list: {e.Message}");
                allowed = null;
                return null;
            }
        }

        private static Func<string, string[]> Find(string type)
        {
            var method = AccessTools.Method(AccessTools.TypeByName("EldenheimManager." + type), "Allowed", new[] { typeof(string) });
            return method != null && method.IsStatic && method.ReturnType == typeof(string[])
                ? (Func<string, string[]>)Delegate.CreateDelegate(typeof(Func<string, string[]>), method) : null;
        }
    }
}
