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
            Patch(h, AccessTools.Method(typeof(ElementInfo), "Set",
                new[] { typeof(RadialMenuElement), AccessTools.TypeByName("Valheim.UI.RadialMenuAnimationManager") }), postfix: nameof(CentreIcon));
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
                // White, a little larger, below the icon (on it, it hid the picture).
                text.gameObject.SetActive(true);
                text.color = Color.white;
                text.enableAutoSizing = true;
                text.fontSizeMin = 10f;
                text.fontSizeMax = 17f;
                text.enableWordWrapping = true;
                text.alignment = TMPro.TextAlignmentOptions.Top;
                Transform icon = IconOf(__instance)?.transform;
                if (icon != null)
                {
                    var rt = text.rectTransform;
                    rt.SetParent(icon, false);
                    rt.anchorMin = new Vector2(-0.35f, 0f);
                    rt.anchorMax = new Vector2(1.35f, 0f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.anchoredPosition = new Vector2(0f, -2f);
                    rt.sizeDelta = new Vector2(0f, 40f);
                    rt.localScale = Vector3.one / IconScale;
                }
                text.text = label;
            }
            return false;
        }

        private static readonly AccessTools.FieldRef<ElementInfo, UnityEngine.UI.Image> CentreIconOf =
            AccessTools.FieldRefAccess<ElementInfo, UnityEngine.UI.Image>("m_icon");

        /// <summary>The wheel's centre shows the hovered skill's icon twice an item's size.</summary>
        private static void CentreIcon(ElementInfo __instance, RadialMenuElement element)
        {
            UnityEngine.UI.Image icon = CentreIconOf(__instance);
            if (icon != null)
            {
                icon.rectTransform.localScale = Vector3.one * (element is ItemElement el && el.m_data != null && Labels.ContainsKey(el.m_data) ? 2f : 1f);
            }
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

        private static readonly AccessTools.FieldRef<RadialMenuElement, UnityEngine.UI.Image> IconOf =
            AccessTools.FieldRefAccess<RadialMenuElement, UnityEngine.UI.Image>("m_icon");

        // (Bound by reflection: the compiler can't pick among Unity's overloads without System.Memory's spans.)
        private static readonly System.Func<Texture2D, byte[], bool, bool> LoadImage =
            AccessTools.MethodDelegate<System.Func<Texture2D, byte[], bool, bool>>(
                AccessTools.Method(typeof(ImageConversion), "LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) }));

        private const float IconScale = 1.3f;

        private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();

        /// <summary>
        /// Elden Ring's icon for a skill (skill_icons/&lt;name&gt;.png beside the DLL, from tools/skill_icons.py), or
        /// "_ashofwar" for the Ash of War tab symbol; null without one.
        /// </summary>
        public static Sprite Icon(string name)
        {
            if (name == null)
            {
                return null;
            }
            if (!Icons.TryGetValue(name, out Sprite sprite))
            {
                string path = Path.Combine(Plugin.Dir, "skill_icons", name + ".png");
                if (File.Exists(path))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (LoadImage(tex, File.ReadAllBytes(path), false))
                    {
                        tex.wrapMode = TextureWrapMode.Clamp;
                        sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                        sprite.name = "Eldenheim " + name;
                    }
                }
                Icons[name] = sprite;
            }
            return sprite;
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

        /// <summary>
        /// A skill's adrenaline cost as Controller.SkillFp spends it: the skill button's, then each follow-up's in
        /// its own brackets (a stance's or the Stamp's light, then heavy; a chain's next part), even when it costs
        /// the same.
        /// </summary>
        private static string Cost(int skill)
        {
            var info = Eldenheim.Sim.ErData.Skills[skill];
            float[] fp = info.Fp;
            string main = Mathf.Max(fp[1], 0f).ToString("0");
            if (info.Stance || info.Name == "Stamp")
            {
                float light = fp[2] >= 0f ? fp[2] : fp[3];
                return $"{main} ( {Mathf.Max(light, 0f):0} ) ( {Mathf.Max(fp[3], 0f):0} )";
            }
            return fp[3] >= 0f && info.Name != "Palm Blast" ? $"{main} ( {fp[3]:0} )" : main;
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

            Sprite IRadialConfig.Sprite => Icon("_ashofwar") ?? ObjectDB.instance?.GetItemPrefab("SwordIron")?.GetComponent<ItemDrop>()?.m_itemData.GetIcon();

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
                    string label = c == Settings.ClassDefaultSkill ? "Class default" : c == Settings.NoSkill ? "No Skill" : c;
                    Labels[copy] = label;
                    ItemElement el = Object.Instantiate(RadialData.SO.ItemElement);
                    el.Init(copy);
                    Sprite icon = Icon(skillName ?? "No Skill") ?? Icon("_ashofwar");
                    if (icon != null)
                    {
                        IconOf(el).sprite = icon;
                        // A third larger than an item's (its name below, IconOf's child, kept its own size).
                        IconOf(el).rectTransform.localScale = Vector3.one * IconScale;
                    }
                    string title = c == Settings.ClassDefaultSkill ? $"Class default: {skillName ?? "No Skill"}" : label;
                    SetName(el, $"<color=orange>{title}</color>");
                    SetDescription(el, skill >= 0
                        ? $"Adrenaline Cost: <color=orange>{Cost(skill)}</color>\n\n{Text(skillName)}"
                        : Text("No Skill") is string none && none.Length > 0 ? none
                        : "This armament has no skill.\nIf the armament in the other hand has a skill, that skill will be used instead.");
                    string pick = c;
                    el.Interact = () =>
                    {
                        // The weapon held now: one swapped to while the page was open gets the pick.
                        string now = Controller.Local?.SkillKey();
                        if (now != null)
                        {
                            Settings.SetSkill(now, pick);
                            Plugin.Report($"skill wheel: {now} → {pick}");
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
