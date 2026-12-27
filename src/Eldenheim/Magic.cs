using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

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
            After(typeof(Character), "AddFrostDamage", null, nameof(Freezes));
            After(typeof(SEMan), "AddStatusEffect", null, nameof(Chills), of: new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) });
            After(typeof(HitData), "ApplyModifier", nameof(Scaled), of: new[] { typeof(float) });
            After(typeof(HitData), "ApplyResistance", nameof(Resisted));
            After(typeof(Character), "AddStaggerDamage", null, nameof(Staggers));
            After(typeof(HotkeyBar), "Update", null, nameof(HotbarWaits));
            After(typeof(Player), "GetStealthFactor", nameof(Stealthy));
            After(typeof(BaseAI), "CanSeeTarget", nameof(Finds), of: new[] { typeof(Transform), typeof(Vector3), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(Character) });
            After(typeof(BaseAI), "CanHearTarget", nameof(Finds), of: new[] { typeof(Transform), typeof(float), typeof(Character) });
            After(typeof(Character), "GetNoiseRange", nameof(Unheard));
            After(typeof(FootStep), "DoEffect", null, nameof(Treads));
            After(typeof(MonsterAI), "UpdateTarget", nameof(Forgets));
            After(typeof(Player), "SetupPlacementGhost", nameof(NotThere));
            After(typeof(Player), "RaiseSkill", null, nameof(Teaches));
            After(typeof(Skills), "CheatRaiseSkill", null, nameof(CheatRaise));
            After(typeof(Skills), "CheatResetSkill", null, nameof(CheatReset));
            After(typeof(Terminal.ConsoleCommand), "GetTabOptions", nameof(Names));
        }

        /// <summary>Only casting teaches a spell's skills: with Eldenheim off, Valheim's own blows with a staff or a seal did too.</summary>
        private static bool Teaches(Skills.SkillType skill) => Settings.On || skill != Intelligence && skill != Faith && skill != Arcane;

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

        private static bool IsQuiet(Character c) => c is Player p && Controller.For(p)?.Quiet == true;

        /// <summary>Assassin's Approach: what was heard of them before it, the cast itself, isn't any more.</summary>
        private static void Unheard(Character __instance, ref float __result) => __result = __result > 0f && IsQuiet(__instance) ? 0f : __result;

        /// <summary>...and their steps and landings make no sound (nor dust).</summary>
        private static bool Treads(Character ___m_character) => !IsQuiet(___m_character);

        /// <summary>Darkness: no one finds a player who stands in its cloud, and an enemy it touched finds no one for a while. Bosses do, as in the game.</summary>
        private static bool Hides(Character from, Character target) => from != null && target != null && !from.IsBoss()
            && (target.IsPlayer() && Controller.InDarkness(target.transform.position) || from.GetSEMan().HaveStatusEffect(Blinded));

        private static readonly int Blinded = SpellStatus.Hash(SpellStatus.Dark);

        private static void Finds(Transform me, Character target, ref bool __result) => __result = __result && !Hides(me.GetComponent<Character>(), target);

        /// <summary>(One already after them, or sent to hunt them, too.)</summary>
        private static void Forgets(Character ___m_character, ref Character ___m_targetCreature, ref bool canHearTarget, ref bool canSeeTarget)
        {
            if (Hides(___m_character, ___m_targetCreature))
            {
                ___m_targetCreature = null;
                canHearTarget = canSeeTarget = false;
            }
        }

        /// <summary>A build preview's creature (TWIG's) isn't one yet: nothing seeks or strikes it.</summary>
        private static void NotThere(GameObject ___m_placementGhost)
        {
            foreach (Character c in ___m_placementGhost != null ? ___m_placementGhost.GetComponentsInChildren<Character>(true) : new Character[0])
            {
                Character.GetAllCharacters().Remove(c);
            }
        }

        private static readonly Func<Skills, Skills.SkillType, Skills.Skill> GetSkill = AccessTools.MethodDelegate<Func<Skills, Skills.SkillType, Skills.Skill>>(AccessTools.Method(typeof(Skills), "GetSkill"));

        /// <summary>"raiseskill intelligence 20" and "all": Valheim's own go by the names of its list, which these aren't in. False: that was all it was for.</summary>
        private static bool CheatRaise(Skills __instance, string name, float value) => Cheat(name, type =>
        {
            Skills.Skill skill = GetSkill(__instance, type);
            skill.m_level = Mathf.Clamp(skill.m_level + value, 0f, 100f);
            return $"= {skill.m_level}";
        });

        private static bool CheatReset(Skills __instance, string name) => Cheat(name, type =>
        {
            __instance.ResetSkill(type);
            return "reset";
        });

        private static bool Cheat(string name, Func<Skills.SkillType, string> does)
        {
            bool all = name.ToLower() == "all";
            foreach (KeyValuePair<Skills.SkillType, string> skill in Named.Where(s => all || s.Value.ToLower() == name.ToLower()))
            {
                string done = $"Skill {skill.Value} {does(skill.Key)}";
                if (!all)
                {
                    Console.instance.Print(done);
                    return false;
                }
            }
            return true;
        }

        private static void Names(Terminal.ConsoleCommand __instance, List<string> __result)
        {
            if ((__instance.Command == "raiseskill" || __instance.Command == "resetskill") && __result != null && !__result.Contains(Named[Intelligence]))
            {
                __result.AddRange(Named.Values);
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

        private static readonly Dictionary<Skills.SkillType, string> Named = new Dictionary<Skills.SkillType, string> { { Intelligence, "Intelligence" }, { Faith, "Faith" }, { Arcane, "Arcane" } };

        private static readonly System.Reflection.MethodInfo AddWord = AccessTools.Method(typeof(Localization), "AddWord");

        private static void Words(Localization __instance)
        {
            foreach (KeyValuePair<Skills.SkillType, string> skill in Named)
            {
                AddWord?.Invoke(__instance, new object[] { "skill_" + (int)skill.Key, skill.Value });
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
