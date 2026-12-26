using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Eldenheim
{
    /// <summary>The three skills spells are cast with, the Eitr everyone has for them, and the patches (what spells do: MagicHits).</summary>
    internal static partial class Magic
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
            void After(Type type, string method, string mine, string before = null, string last = null, Type[] of = null)
            {
                try
                {
                    HarmonyMethod My(string name) => name == null ? null : new HarmonyMethod(typeof(Magic), name);
                    h.Patch(AccessTools.Method(type, method, of), My(before), My(mine), finalizer: My(last));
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
            After(typeof(ObjectDB), "GetStatusEffect", nameof(Status));
            After(typeof(Character), "RPC_Damage", null, nameof(Struck), nameof(StruckOver));
            After(typeof(HitData), "ApplyModifier", nameof(Scaled), of: new[] { typeof(float) });
            After(typeof(HitData), "ApplyResistance", nameof(Resisted));
            After(typeof(Character), "AddStaggerDamage", null, nameof(Staggers));
            After(typeof(HotkeyBar), "Update", null, nameof(HotbarWaits));
            After(typeof(Player), "GetStealthFactor", nameof(Stealthy));
        }

        /// <summary>A template for one of Elden Ring's effects, where Valheim has none of that name.</summary>
        private static void Status(int nameHash, ref StatusEffect __result)
        {
            if (__result == null)
            {
                __result = SpellStatus.ByHash(nameHash);
            }
        }

        /// <summary>Upright under Unseen Form: seen from half as far.</summary>
        internal const float UnseenUpright = 0.5f;

        /// <summary>Unseen Form. (Sneaking, the effect itself is asked: SpellStatus.)</summary>
        private static void Stealthy(Player __instance, ref float __result)
        {
            if (!__instance.IsCrouching() && Controller.For(__instance)?.Unseen == true)
            {
                __result *= UnseenUpright;
            }
        }

        /// <summary>The D-pad changes spells with a staff or a seal in hand (SpellSwitching).</summary>
        private static void HotbarWaits()
        {
            foreach (string button in new[] { "JoyHotbarLeft", "JoyHotbarRight", "JoyHotbarUse" })
            {
                if (Controller.Local != null && Controller.Local.HoldsCatalyst && Bindings.PadSwitches(button != "JoyHotbarUse"))
                {
                    ZInput.ResetButtonStatus(button);
                }
            }
        }

        private static void AddSkills(Skills __instance)
        {
            foreach (Skills.SkillDef def in Defs)
            {
                // They rise as fast as Valheim's own: Intelligence and Faith as Elemental magic, Arcane as Blood magic.
                def.m_increseStep = __instance.m_skills.Find(d => d.m_skill == (def.m_skill == Arcane ? Skills.SkillType.BloodMagic : Skills.SkillType.ElementalMagic))?.m_increseStep ?? def.m_increseStep;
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

        private static void BaseEitr(ref float eitr) => eitr += Settings.On ? Settings.StartingEitr.Value + BossEitr.Gained : 0f;

        /// <summary>The skills' pictures: the first staff's and the first seal's (the last seal's for Arcane).</summary>
        public static void Icons(UnityEngine.Sprite staff, UnityEngine.Sprite seal, UnityEngine.Sprite arcane)
        {
            (Defs[0].m_icon, Defs[1].m_icon, Defs[2].m_icon) = (staff, seal, arcane);
            // (Valheim may have set its language up before the patches were in.)
            Words(Localization.instance);
        }
    }
}
