using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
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
            var method = AccessTools.Method(Plugin.TypeNamed("EldenheimManager." + type), "Allowed", new[] { typeof(string) });
            return method != null && method.IsStatic && method.ReturnType == typeof(string[])
                ? (Func<string, string[]>)Delegate.CreateDelegate(typeof(Func<string, string[]>), method) : null;
        }

        // --- Bows and crossbows in the Manager ---------------------------------------------------
        //
        // Its weapon types are a fixed list of the melee ones (0.1.2), and it offers every type the same movesets and skills.
        // Ours are added to that list, with their own choices, before any of its code has run: its config, its panel, what it
        // sends the players and its limits all go by the list. A version that has them itself is left alone.

        private static readonly string[] Ranged = { "Bows", "Crossbows" };

        /// <summary>Its weapon types, with ours.</summary>
        private static string[] _types;
        /// <summary>The type whose movesets are asked for (null: every type's).</summary>
        private static string _asked;
        private static readonly string[] AllClasses = Settings.ErClasses.Concat(Ranged.SelectMany(Settings.ClassesFor)).Distinct().ToArray();
        private static string[][] _skillsOf;
        /// <summary>The skills with a comma in their names, by their names without: its lists are split at commas.</summary>
        private static readonly Dictionary<string, string> Commas = Settings.AllSkills.Where(s => s.Contains(",")).ToDictionary(s => s.Replace(",", ""));

        /// <summary>Before the Manager is loaded (BepInEx loads by id: com.gargantua.eldenheim before Igao.EldenheimManager).</summary>
        public static void Apply() => AppDomain.CurrentDomain.AssemblyLoad += Loaded;

        private static void Loaded(object sender, AssemblyLoadEventArgs args)
        {
            if (!(args.LoadedAssembly.GetType("EldenheimManager.Rules") is Type rules))
            {
                return;
            }
            AppDomain.CurrentDomain.AssemblyLoad -= Loaded;
            try
            {
                AddRanged(args.LoadedAssembly, rules);
            }
            catch (Exception e)
            {
                Plugin.Report("Eldenheim Manager: bows and crossbows not added to its lists: " + e.Message);
            }
        }

        private static void AddRanged(Assembly manager, Type rules)
        {
            Type ashes = manager.GetType("EldenheimManager.Ashes", true), panel = manager.GetType("EldenheimManager.Panel", true),
                drawer = manager.GetType("EldenheimManager.Drawer", true), book = manager.GetType("EldenheimManager.RuleBook", true);
            string[] had = (string[])AccessTools.Field(rules, "Types").GetValue(null);
            if (had.Contains(Ranged[0]))
            {
                return;
            }
            // (All looked up before anything is changed: a version built otherwise keeps working as it is.)
            FieldInfo[] perType = new[] { "RawNow", "Parsed", "AppliedRaw" }.Select(n => Needed(AccessTools.Field(rules, n), n)).ToArray();
            FieldInfo names = Needed(AccessTools.Field(panel, "NamesEn"), "NamesEn"), shown = Needed(AccessTools.Field(panel, "Names"), "Names");
            MethodInfo known = Needed(AccessTools.PropertyGetter(rules, "Known"), "Known"), knownSkills = Needed(AccessTools.Method(ashes, "Known"), "Ashes.Known"),
                allowed = Needed(AccessTools.Method(rules, "Allowed"), "Allowed"), allowedSkills = Needed(AccessTools.Method(ashes, "Allowed"), "Ashes.Allowed"),
                draw = Needed(AccessTools.Method(drawer, "Draw"), "Draw"), lists = Needed(AccessTools.Method(panel, "DrawLists"), "DrawLists");

            _types = had.Concat(Ranged).ToArray();
            _skillsOf = new string[_types.Length][];
            AccessTools.Field(rules, "Types").SetValue(null, _types);
            foreach (FieldInfo f in perType)
            {
                f.SetValue(null, Array.CreateInstance(f.FieldType.GetElementType(), _types.Length));
            }
            names.SetValue(null, ((string[])names.GetValue(null)).Concat(Ranged).ToArray());
            shown.SetValue(null, new string[_types.Length]);

            var h = new Harmony(Plugin.Guid + ".manager");
            HarmonyMethod Ours(string name) => new HarmonyMethod(typeof(ManagerRules), name);
            h.Patch(known, postfix: Ours(nameof(Known)));
            h.Patch(knownSkills, postfix: Ours(nameof(KnownSkills)));
            h.Patch(allowed, prefix: Ours(nameof(AskType)), finalizer: Ours(nameof(Asked)));
            h.Patch(draw, prefix: Ours(nameof(AskEntry)), finalizer: Ours(nameof(Asked)));
            h.Patch(allowedSkills, postfix: Ours(nameof(FullNames)));
            h.Patch(lists, prefix: Ours(nameof(TypesOwn)));

            // Its panel shows a setting of a (server) section by its bare key and F1 text, which is too long for it, without these.
            MethodInfo label = AccessTools.Method(book, "M");
            foreach (string[] l in Labels)
            {
                label?.Invoke(null, new object[] { l[0], l[1], l[2], l[3], "" });
            }
            Plugin.Report("Eldenheim Manager: bows and crossbows added to its lists");
        }

        private static readonly string[][] Labels =
        {
            new[] { "FeintIframes", "Combat", "Feint invincibility", "On: the first 7 frames (0.23 s) of a feint are invincible. Off (Elden Ring): feints have no invincibility." },
            new[] { "AutoReload", "Combat", "Crossbows reload by themselves", "On (Valheim): a held crossbow reloads by itself after each shot. Off: attack reloads it." },
            new[] { "BowBlock", "Combat", "Block with bows", "On (Valheim): the guard button blocks with the bow or crossbow. Off: it aims over the shoulder." },
            new[] { "BowWalkSpeed", "Combat", "Bow movement speed", "On (Valheim): players jog while they draw, aim, shoot and reload. Off (Elden Ring): a slow walk." },
            new[] { "WarfareBowHeavies", "Combat", "Warfare's bow heavies", "On: heavy attack makes the Warfare bow's own heavy attack. Off: it shoots the next kind of arrow." },
            new[] { "WarfareThrowing", "Combat", "Warfare's throwing weapons", "On: javelins and throwing axes use Eldenheim's movesets. Off: they use Warfare's own attacks." },
            new[] { "IdleArrow", "Combat", "Arrow in hand", "On: players hold the next arrow while they aren't shooting. Only a visual." },
            new[] { "WeaponPenalties", "Stamina", "Weapon weight penalties", "On: held weapons and shields slow the player and cost more stamina, armor doesn't. No effect when gear weight penalties are on." },
        };

        private static T Needed<T>(T member, string name) where T : class => member ?? throw new MissingMemberException(name);

        private static void AskType(string __0) => _asked = __0;

        private static void AskEntry(ConfigEntryBase __0) => _asked = __0.Definition.Key;

        private static void Asked() => _asked = null;

        private static void Known(ref string[] __result) => __result = _asked != null ? Settings.ClassesFor(_asked) : AllClasses;

        // (Bare hands', its first type: its own list.)
        private static void KnownSkills(int __0, ref string[] __result)
        {
            if (__0 > 0)
            {
                __result = _skillsOf[__0] ?? (_skillsOf[__0] = Settings.SkillsFor(_types[__0]).Select(s => s.Replace(",", "")).ToArray());
            }
        }

        private static void FullNames(string[] __result)
        {
            for (int i = 0; i < (__result?.Length ?? 0); i++)
            {
                if (Commas.TryGetValue(__result[i], out string full))
                {
                    __result[i] = full;
                }
            }
        }

        // Its panel's page: only the chosen type's movesets.
        private static void TypesOwn(object __6, ref string[] __7)
        {
            if (__7 == AllClasses)
            {
                __7 = Settings.ClassesFor(_types[Traverse.Create(__6).Field("Sel").GetValue<int>()]);
            }
        }
    }
}
