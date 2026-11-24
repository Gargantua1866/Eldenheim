using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Valheim.UI;

namespace Eldenheim
{
    /// <summary>
    /// A "Weapon Skill" page on Valheim's radial wheel, beside Weapons &amp; Tools: every skill (and Class
    /// default, None) for the held weapon's type, picked there instead of in F1 (Weapon Skills). Its elements
    /// are Valheim's own item elements, so the page looks like Weapons &amp; Tools: the left box shows the
    /// skill's name, its adrenaline cost and Elden Ring's own description (skill_text.txt, from the game's
    /// texts: tools/skill_text.py), and the chosen one shows as equipped. More skills than a ring holds wrap
    /// round in layers, as the emotes do.
    ///
    /// Each element is an ItemElement on its own copy of the held weapon's item (so only the chosen one shows
    /// equipped, and nothing else, a drop or a throw page, can reach the real item); its little stack label
    /// shows the skill's name instead (SetAmount), its durability bar none.
    /// </summary>
    internal static class SkillWheel
    {
        private const string Title = "Weapon Skill";

        public static void Apply(Harmony h)
        {
            Patch(h, AccessTools.Method(typeof(ValheimRadialConfig), "AddItemGroup"), postfix: nameof(AfterItemGroup));
            Patch(h, AccessTools.Method(typeof(ItemElement), "SetAmount"), prefix: nameof(SetAmount));
            Patch(h, AccessTools.Method(typeof(ItemElement), "SetDurability"), prefix: nameof(SetDurability));
        }

        private static void Patch(Harmony h, System.Reflection.MethodInfo method, string prefix = null, string postfix = null)
        {
            try
            {
                h.Patch(method, prefix: prefix != null ? new HarmonyMethod(typeof(SkillWheel), prefix) : null,
                        postfix: postfix != null ? new HarmonyMethod(typeof(SkillWheel), postfix) : null);
            }
            catch (System.Exception e)
            {
                Plugin.Report($"patch: skill wheel ({method?.Name}) failed: {e.Message}");
            }
        }

        // The page, right after Weapons & Tools on the main wheel.
        private static void AfterItemGroup(ValheimRadialConfig __instance, RadialBase radial, List<RadialMenuElement> elements, string groupName)
        {
            if (groupName != "weaponstools" || RadialData.SO == null || RadialData.SO.GroupElement == null || Controller.Local == null || !Controller.Local.Active)
            {
                return;
            }
            GroupElement group = Object.Instantiate(RadialData.SO.GroupElement);
            group.Init(Config(), __instance, radial);
            elements.Add(group);
        }

        private static SkillGroupConfig _config;
        private static Opener _opener;

        // As Valheim opens its radials (an OpenRadialConfig resets the last close's fades).
        private class Opener : OpenRadialConfig, IRadialConfig
        {
            void IRadialConfig.InitRadialConfig(RadialBase radial)
            {
                radial.OnInteractionDelay = delay => PlayerController.SetTakeInputDelay(delay);
                radial.ShouldAnimateIn = true;
                radial.Open(Config());
            }
        }

        /// <summary>Test harness: the page on its own.</summary>
        public static void Open()
        {
            RadialBase radial = Hud.instance?.m_radialMenu;
            if (radial == null)
            {
                return;
            }
            radial.CanOpen = true;
            if (_opener == null)
            {
                _opener = ScriptableObject.CreateInstance<Opener>();
            }
            radial.Open(_opener, null);
        }

        private static readonly List<ItemElement> Shown = new List<ItemElement>();
        private static readonly System.Action<RadialBase, RadialMenuElement> SetSelected =
            AccessTools.MethodDelegate<System.Action<RadialBase, RadialMenuElement>>(AccessTools.PropertySetter(typeof(RadialBase), "Selected"));

        /// <summary>Test harness: hover an element of the open page.</summary>
        public static void Hover(int i)
        {
            if (i >= 0 && i < Shown.Count && Shown[i] != null)
            {
                SetSelected(Hud.instance.m_radialMenu, Shown[i]);
            }
        }

        /// <summary>Test harness: pick an element of the open page.</summary>
        public static void Pick(int i)
        {
            if (i >= 0 && i < Shown.Count && Shown[i] != null)
            {
                Shown[i].Interact?.Invoke();
                Hud.instance.m_radialMenu.QueuedClose();
            }
        }

        private static SkillGroupConfig Config()
        {
            if (_config == null)
            {
                _config = ScriptableObject.CreateInstance<SkillGroupConfig>();
                _config.GroupName = Title;
            }
            return _config;
        }

        // Each element's item copy: the label its stack text shows.
        private static readonly Dictionary<ItemDrop.ItemData, string> Labels = new Dictionary<ItemDrop.ItemData, string>();

        private static bool SetAmount(ItemElement __instance, ItemDrop.ItemData item)
        {
            if (item == null || !Labels.TryGetValue(item, out string label))
            {
                return true;
            }
            TMPro.TMP_Text text = __instance.m_amount;
            if (text != null && text.text != label)
            {
                text.gameObject.SetActive(true);
                text.enableAutoSizing = true;
                text.fontSizeMin = 8f;
                text.fontSizeMax = Mathf.Max(text.fontSizeMax, 14f);
                text.enableWordWrapping = true;
                text.text = label;
            }
            return false;
        }

        private static bool SetDurability(ItemElement __instance, ItemDrop.ItemData item)
        {
            if (item == null || !Labels.ContainsKey(item))
            {
                return true;
            }
            __instance.m_durability?.gameObject.SetActive(false);
            return false;
        }

        private static Dictionary<string, string> _texts;

        /// <summary>Elden Ring's description of each skill (skill_text.txt beside the DLL), by name.</summary>
        private static string Text(string skill)
        {
            if (_texts == null)
            {
                _texts = new Dictionary<string, string>();
                string path = Path.Combine(Plugin.Dir, "skill_text.txt");
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0)
                        {
                            _texts[line.Substring(0, tab)] = line.Substring(tab + 1).Replace("\\n", "\n");
                        }
                    }
                }
                else
                {
                    Plugin.Report("skill wheel: no skill_text.txt (see README); the wheel shows names only");
                }
            }
            return _texts.TryGetValue(skill, out string t) ? t : "";
        }

        /// <summary>A skill's adrenaline cost as Elden Ring shows FP: the skill button's, then its follow-ups' (R2) in brackets.</summary>
        private static string Cost(int skill)
        {
            float[] fp = Eldenheim.Sim.ErData.Skills[skill].Fp;
            string main = Mathf.Max(fp[1], 0f).ToString("0");
            float more = fp[3];
            return more > 0f && more != fp[1] && Eldenheim.Sim.ErData.Skills[skill].Name != "Palm Blast" ? $"{main} ( {more:0} )" : main;
        }

        private static readonly System.Action<RadialMenuElement, string> SetName =
            AccessTools.MethodDelegate<System.Action<RadialMenuElement, string>>(AccessTools.PropertySetter(typeof(RadialMenuElement), "Name"));
        private static readonly System.Action<RadialMenuElement, string> SetDescription =
            AccessTools.MethodDelegate<System.Action<RadialMenuElement, string>>(AccessTools.PropertySetter(typeof(RadialMenuElement), "Description"));

        /// <summary>
        /// The page: an ItemGroupConfig so Valheim's left info box shows (it does for item pages only), with its
        /// own elements (IRadialConfig re-implemented: Valheim calls it through the interface).
        /// </summary>
        internal class SkillGroupConfig : ItemGroupConfig, IRadialConfig
        {
            string IRadialConfig.LocalizedName => Title;

            Sprite IRadialConfig.Sprite => ObjectDB.instance?.GetItemPrefab("SwordIron")?.GetComponent<ItemDrop>()?.m_itemData.GetIcon();

            void IRadialConfig.InitRadialConfig(RadialBase radial)
            {
                var list = new List<RadialMenuElement>();
                Labels.Clear();
                Shown.Clear();
                Controller ctl = Controller.Local;
                ItemDrop.ItemData held = ctl?.SkillItem ?? Player.m_localPlayer?.m_unarmedWeapon?.m_itemData;
                if (ctl == null || held == null || RadialData.SO?.ItemElement == null || Eldenheim.Sim.ErData.Skills.Length == 0)
                {
                    radial.ConstructRadial(list);
                    return;
                }
                string key = ctl.SkillKey();
                int classSkill = ctl.ClassSkill();
                string choice = key != null ? Settings.SkillChoice(key) : "Kick";
                var choices = new List<string>();
                if (key != null)
                {
                    choices.Add(Settings.ClassDefaultSkill);
                    choices.Add(Settings.NoSkill);
                    choices.AddRange(Settings.SkillNames.Where(n => Eldenheim.Sim.ErData.SkillIndex(n) >= 0));
                }
                else
                {
                    // Bare hands always kick.
                    choices.Add("Kick");
                }
                int start = -1;
                foreach (string c in choices)
                {
                    string skillName = c == Settings.ClassDefaultSkill ? (classSkill >= 0 ? Eldenheim.Sim.ErData.Skills[classSkill].Name : null)
                        : c == Settings.NoSkill ? null : c;
                    int skill = skillName != null ? Eldenheim.Sim.ErData.SkillIndex(skillName) : -1;
                    ItemDrop.ItemData copy = held.Clone();
                    copy.m_equipped = c == choice;
                    copy.m_durability = copy.GetMaxDurability();
                    string label = c == Settings.ClassDefaultSkill ? "Class default" : c;
                    Labels[copy] = label;
                    ItemElement el = Object.Instantiate(RadialData.SO.ItemElement);
                    el.Init(copy);
                    string title = c == Settings.ClassDefaultSkill ? $"Class default: {skillName ?? "none"}" : c;
                    SetName(el, $"<color=orange>{title}</color>");
                    SetDescription(el, skill >= 0
                        ? $"Adrenaline Cost: <color=orange>{Cost(skill)}</color>\n\n{Text(skillName)}"
                        : "No weapon skill: the Skill button does nothing with these weapons.");
                    string pick = c;
                    el.Interact = () =>
                    {
                        if (key != null)
                        {
                            Settings.SetSkill(key, pick);
                            Plugin.Report($"skill wheel: {key} → {pick}");
                        }
                        return true;
                    };
                    el.SecondaryInteract = null;
                    el.TryOpenSubRadial = null;
                    el.HoverMenuInteract = null;
                    el.CloseOnInteract = () => true;
                    if (copy.m_equipped)
                    {
                        start = list.Count;
                    }
                    list.Add(el);
                    Shown.Add(el);
                }
                if (start >= 0 && radial.StartItemIndex == -1)
                {
                    radial.StartItemIndex = start + 1;
                }
                radial.ConstructRadial(list);
            }
        }
    }
}
