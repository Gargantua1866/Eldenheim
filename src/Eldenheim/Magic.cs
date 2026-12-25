using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Eldenheim
{
    /// <summary>The three skills spells are cast with, and the Eitr everyone has for them. (Casting and the hits themselves: still to come.)</summary>
    internal static class Magic
    {
        // (A hit carries its skill as a short.)
        public const Skills.SkillType Intelligence = (Skills.SkillType)2701, Faith = (Skills.SkillType)2702, Arcane = (Skills.SkillType)2703;

        private static readonly Skills.SkillDef[] Defs =
        {
            new Skills.SkillDef { m_skill = Intelligence, m_description = "Sorceries" },
            new Skills.SkillDef { m_skill = Faith, m_description = "Incantations" },
            new Skills.SkillDef { m_skill = Arcane, m_description = "Spells of blood and dragons" },
        };

        public static void Apply(Harmony h)
        {
            void After(Type type, string method, string mine)
            {
                try
                {
                    h.Patch(AccessTools.Method(type, method), postfix: new HarmonyMethod(typeof(Magic), mine));
                }
                catch (Exception e)
                {
                    Plugin.Report($"patch: magic ({type.Name}.{method}) failed: {e.Message}");
                }
            }
            After(typeof(Skills), "Awake", nameof(AddSkills));
            After(typeof(Skills), "IsSkillValid", nameof(Valid));
            After(typeof(Localization), "SetupLanguage", nameof(Words));
            After(typeof(Player), "GetTotalFoodValue", nameof(BaseEitr));
        }

        private static void AddSkills(Skills __instance)
        {
            foreach (Skills.SkillDef def in Defs)
            {
                if (!__instance.m_skills.Contains(def))
                {
                    __instance.m_skills.Add(def);
                }
            }
        }

        /// <summary>(Valheim drops a skill it doesn't know as a character loads.)</summary>
        private static void Valid(Skills.SkillType type, ref bool __result) => __result |= Array.Exists(Defs, d => d.m_skill == type);

        private static readonly System.Reflection.MethodInfo AddWord = AccessTools.Method(typeof(Localization), "AddWord");

        private static void Words(Localization __instance)
        {
            foreach (var word in new Dictionary<string, string> { { "skill_2701", "Intelligence" }, { "skill_2702", "Faith" }, { "skill_2703", "Arcane" } })
            {
                AddWord?.Invoke(__instance, new object[] { word.Key, word.Value });
            }
        }

        private static void BaseEitr(ref float eitr) => eitr += Settings.On ? Settings.BaseEitr.Value : 0f;

        /// <summary>The skills' pictures: the first staff's and the first seal's (the last seal's for Arcane).</summary>
        public static void Icons(UnityEngine.Sprite staff, UnityEngine.Sprite seal, UnityEngine.Sprite arcane)
        {
            (Defs[0].m_icon, Defs[1].m_icon, Defs[2].m_icon) = (staff, seal, arcane);
            // (Valheim may have set its language up before the patches were in.)
            Words(Localization.instance);
        }
    }
}
