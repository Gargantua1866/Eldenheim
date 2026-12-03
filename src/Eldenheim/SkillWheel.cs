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
            Patch(h, AccessTools.PropertySetter(typeof(ElementInfo), "Alpha"), postfix: nameof(CentreAlpha));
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
            GroupElement movesets = Object.Instantiate(RadialData.SO.GroupElement);
            movesets.Init(MovesetConfig(), __instance, radial);
            elements.Add(movesets);
            // The winged sword a little smaller; the EH a little lower (its letters sat high in the ring).
            if (IconOf(group) is UnityEngine.UI.Image sword)
            {
                sword.rectTransform.localScale *= 0.9f;
            }
            if (IconOf(movesets) is UnityEngine.UI.Image eh)
            {
                float h = eh.rectTransform.rect.height;
                eh.rectTransform.anchoredPosition += new Vector2(0f, -0.07f * (h > 1f ? h : 64f));
            }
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
                radial.Open(OpenMovesets ? (IRadialConfig)MovesetConfig() : Config());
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
                Plugin.Report($"wheel: {Shown[i].Name} | {Shown[i].Description?.Replace('\n', '/')}");
            }
        }

        /// <summary>Test harness: pick an element of the open page.</summary>
        public static void Pick(int i)
        {
            if (i >= 0 && i < Shown.Count && Shown[i] != null)
            {
                bool closes = Shown[i].CloseOnInteract?.Invoke() ?? true;
                Shown[i].Interact?.Invoke();
                if (closes)
                {
                    Hud.instance.m_radialMenu.QueuedClose();
                }
            }
        }

        private static MovesetGroupConfig _movesetConfig;

        private static MovesetGroupConfig MovesetConfig()
        {
            if (_movesetConfig == null)
            {
                _movesetConfig = ScriptableObject.CreateInstance<MovesetGroupConfig>();
                _movesetConfig.GroupName = MovesetTitle;
            }
            return _movesetConfig;
        }

        /// <summary>Test harness: which page Open shows (false: the skills').</summary>
        public static bool OpenMovesets;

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
                _ownCentre = element is ItemElement el && el.m_data != null && Labels.ContainsKey(el.m_data);
                icon.rectTransform.localScale = Vector3.one * (_ownCentre ? 2f : 1f);
                CentreAlpha(__instance, __instance.Alpha);
            }
        }

        private static bool _ownCentre;

        /// <summary>Valheim fades the centre in to 0.8, which leaves ER's dark icons see-through: ours go to full.</summary>
        private static void CentreAlpha(ElementInfo __instance, float value)
        {
            Material m = __instance.IconMaterial;
            Color c = m.color;
            c.a = _ownCentre ? Mathf.Clamp01(value / 0.8f) : value;
            m.color = c;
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
                // (Written without colons: tools/skill_icons.py.)
                string path = Path.Combine(Plugin.Dir, "skill_icons", name.Replace(":", "") + ".png");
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

        private static int _warmed = -1;
        private static string[] _toWarm;

        /// <summary>
        /// Called each frame while playing: the page's icons and texts loaded a few at a time beforehand (all at once, the
        /// first opening of the page stalled some 150 ms decoding them).
        /// </summary>
        public static void WarmUp()
        {
            if (_toWarm == null)
            {
                Text("No Skill");
                _toWarm = new[] { "_ashofwar", "No Skill" }.Concat(Settings.SkillNames).Concat(Settings.BareSkills).Distinct().ToArray();
                _warmed = 0;
            }
            for (int i = 0; i < 2 && _warmed < _toWarm.Length; i++)
            {
                Icon(_toWarm[_warmed++]);
            }
        }

        private static Dictionary<string, string> _texts;
        private static Dictionary<string, int> _order;

        /// <summary>A skill's place in Elden Ring's own order (skill_text.txt's lines); those it lacks after.</summary>
        private static int Order(string skill)
        {
            Text(skill);
            return _order.TryGetValue(skill, out int i) ? i : 1000;
        }

        /// <summary>Elden Ring's description of each skill (skill_text.txt beside the DLL), by name.</summary>
        private static string Text(string skill)
        {
            if (_texts == null)
            {
                _texts = new Dictionary<string, string>();
                _order = new Dictionary<string, int>();
                string path = Path.Combine(Plugin.Dir, "skill_text.txt");
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0)
                        {
                            _texts[line.Substring(0, tab)] = line.Substring(tab + 1).Replace("\\n", "\n");
                            _order[line.Substring(0, tab)] = _order.Count;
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
        internal static string Cost(int skill)
        {
            var info = Eldenheim.Sim.ErData.Skills[skill];
            float[] fp = info.Fp;
            // As spent: times AdrenalineCostScale.
            float k = Settings.AdrenalineCostScale.Value;
            string F(float v) => (Mathf.Max(v, 0f) * k).ToString("0.#");
            string main = F(fp[1]);
            if (info.Stance || info.Name == "Stamp")
            {
                float light = fp[2] >= 0f ? fp[2] : fp[3];
                return $"{main} ( {F(light)} ) ( {F(fp[3])} )";
            }
            return fp[3] >= 0f && info.Name != "Palm Blast" ? $"{main} ( {F(fp[3])} )" : main;
        }

        /// <summary>An elemental skill's buff, as Eldenheim plays it (Combat: ElementAdd, CoatFor); "" for others.</summary>
        private static string Buff(string skill)
        {
            string element;
            if (Combat.CoatSeconds(skill) <= 0f)
            {
                return "";
            }
            switch (Combat.SkillElement(skill))
            {
                case Combat.Element.Fire: element = "fire"; break;
                case Combat.Element.Lightning: element = "lightning"; break;
                case Combat.Element.Poison: element = "poison"; break;
                case Combat.Element.Frost: element = "frost"; break;
                default: return "";
            }
            if (Combat.SkillElement(skill) == Combat.Element.Fire)
            {
                return $"\n\n<color=orange>Buff:</color> for {Combat.CoatSeconds(skill):0} seconds, the armament deals {Combat.FireAdd * 100f:0}% of its damage " +
                       "as additional fire damage and sets enemies ablaze.";
            }
            return $"\n\n<color=orange>Buff:</color> for {Combat.CoatSeconds(skill):0} seconds, the armament deals {Combat.ElementAdd * 100f:0}% of its damage as additional {element} damage.";
        }

        private static readonly System.Action<RadialMenuElement, string> SetName =
            AccessTools.MethodDelegate<System.Action<RadialMenuElement, string>>(AccessTools.PropertySetter(typeof(RadialMenuElement), "Name"));
        private static readonly System.Action<RadialMenuElement, string> SetDescription =
            AccessTools.MethodDelegate<System.Action<RadialMenuElement, string>>(AccessTools.PropertySetter(typeof(RadialMenuElement), "Description"));

        /// <summary>
        /// One element of a page: an ItemElement on a copy of the held item (its icon, unless one is given), the
        /// label under its picture, the info box's orange title and text, equipped when chosen.
        /// </summary>
        private static ItemElement Entry(ItemDrop.ItemData held, string label, string title, string description, Sprite icon, bool chosen,
                                         System.Func<bool> interact, bool closes = true)
        {
            ItemDrop.ItemData copy = held.Clone();
            copy.m_equipped = chosen;
            copy.m_durability = copy.GetMaxDurability();
            Labels[copy] = label;
            ItemElement el = Object.Instantiate(RadialData.SO.ItemElement);
            el.Init(copy);
            if (icon != null)
            {
                IconOf(el).sprite = icon;
                // A third larger than an item's (its name below, IconOf's child, kept its own size).
                IconOf(el).rectTransform.localScale = Vector3.one * IconScale;
            }
            SetName(el, $"<color=orange>{title}</color>");
            SetDescription(el, description);
            el.Interact = interact;
            el.SecondaryInteract = null;
            el.TryOpenSubRadial = null;
            el.HoverMenuInteract = null;
            el.CloseOnInteract = () => closes;
            Shown.Add(el);
            return el;
        }

        /// <summary>A page's first element: its per-weapon switch (F1's), the page shown again as it flips.</summary>
        private static ItemElement Toggle(ItemDrop.ItemData held, BepInEx.Configuration.ConfigEntry<bool> setting, string what, Sprite icon, RadialBase radial)
        {
            bool on = setting.Value;
            string one = what.TrimEnd('s');
            return Entry(held, $"Per weapon: {(on ? "On" : "Off")}", $"Per-weapon {what}: {(on ? "On" : "Off")}",
                $"On: a {one} picked here is for this one weapon only.\nOff: it is for every weapon of its class.\n\n" +
                $"Pick to turn it {(on ? "off" : "on")}.",
                icon, on, () =>
                {
                    setting.Value = !setting.Value;
                    Settings.MovesetVersion++;
                    radial.Refresh();
                    return true;
                }, closes: false);
        }

        /// <summary>Builds a page from its elements, starting on the chosen one (not the switch).</summary>
        private static void Construct(RadialBase radial, List<RadialMenuElement> list)
        {
            int start = list.FindIndex(e => e is ItemElement ie && ie.m_data != null && ie.m_data.m_equipped
                                            && !(Labels.TryGetValue(ie.m_data, out string l) && l.StartsWith("Per weapon")));
            if (start >= 0 && radial.StartItemIndex == -1)
            {
                radial.StartItemIndex = start + 1;
            }
            radial.ConstructRadial(list);
        }

        private const string TypeDefault = "Type default";

        /// <summary>
        /// The skills page: an ItemGroupConfig so Valheim's left info box shows (it does for item pages only), with its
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
                ItemDrop.ItemData item = ctl?.SkillItem;
                ItemDrop.ItemData held = item ?? Player.m_localPlayer?.m_unarmedWeapon?.m_itemData;
                if (ctl == null || held == null || RadialData.SO?.ItemElement == null || Eldenheim.Sim.ErData.Skills.Length == 0)
                {
                    radial.ConstructRadial(list);
                    return;
                }
                bool bare = item == null;
                string key = bare ? "BareHands" : ctl.SkillKey();
                int classSkill = ctl.ClassSkill();
                bool perWeapon = Settings.PerWeaponSkills.Value && !bare && key != null;
                string own = perWeapon ? Settings.ItemChoice(item, Settings.ItemSkill) : null;
                string typeChoice = key != null ? Settings.SkillChoice(key) : "Kick";
                string choice = key == null ? "Kick" : own ?? typeChoice;
                var choices = new List<string>();
                if (bare)
                {
                    // Bare hands: Kick and the hand-to-hand arts' skills.
                    choices.AddRange(Settings.BareSkills);
                }
                else if (key != null)
                {
                    list.Add(Toggle(held, Settings.PerWeaponSkills, "skills", Icon("_ashofwar"), radial));
                    choices.Add(Settings.ClassDefaultSkill);
                    choices.Add(Settings.NoSkill);
                    // In Elden Ring's own order (its Ashes of War's, skill_text.txt's), any it lacks after.
                    choices.AddRange(Settings.SkillNames.Where(n => Eldenheim.Sim.ErData.SkillIndex(n) >= 0).OrderBy(Order));
                }
                else
                {
                    // (No weapon page: kicks.)
                    choices.Add("Kick");
                }
                foreach (string c in choices)
                {
                    string shownAs = c;
                    string skillName = shownAs == Settings.ClassDefaultSkill ? (classSkill >= 0 ? Eldenheim.Sim.ErData.Skills[classSkill].Name : null)
                        : shownAs == Settings.NoSkill ? null : shownAs;
                    int skill = skillName != null ? Eldenheim.Sim.ErData.SkillIndex(skillName) : -1;
                    string label = c == Settings.ClassDefaultSkill ? "Class default" : c == Settings.NoSkill ? "No Skill" : c;
                    string title = c == Settings.ClassDefaultSkill ? $"Class default: {skillName ?? "No Skill"}" : label;
                    string description = skill >= 0
                        ? $"Adrenaline Cost: <color=orange>{Cost(skill)}</color>\n\n{Text(skillName)}{Buff(skillName)}"
                        : Text("No Skill") is string none && none.Length > 0 ? none
                        : "This armament has no skill.\nIf the armament in the other hand has a skill, that skill will be used instead.";
                    string pick = c;
                    list.Add(Entry(held, label, title, description, Icon(skillName ?? "No Skill") ?? Icon("_ashofwar"), c == choice, () =>
                    {
                        // The weapon held now: one swapped to while the page was open gets the pick.
                        Controller now = Controller.Local;
                        ItemDrop.ItemData nowItem = now?.SkillItem;
                        string nowKey = now == null ? null : nowItem == null ? "BareHands" : now.SkillKey();
                        if (nowKey == null)
                        {
                            return true;
                        }
                        if (Settings.PerWeaponSkills.Value && nowItem != null)
                        {
                            Settings.SetItemChoice(nowItem, Settings.ItemSkill, pick);
                            Plugin.Report($"skill wheel: {nowItem.m_shared.m_name} -> {pick}");
                        }
                        else
                        {
                            Settings.SetSkill(nowKey, pick);
                            Plugin.Report($"skill wheel: {nowKey} -> {pick}");
                        }
                        return true;
                    }));
                }
                Construct(radial, list);
            }
        }

        /// <summary>
        /// The Eldenheim page: every moveset (F1's Movesets list, in its order, without its headings) for the held
        /// weapon; picked, the weapon plays it. Its picture is Eldenheim's own (eldenheim_wheel.png beside the DLL).
        /// </summary>
        internal class MovesetGroupConfig : ItemGroupConfig, IRadialConfig
        {
            string IRadialConfig.LocalizedName => MovesetTitle;

            Sprite IRadialConfig.Sprite => PluginIcon("eldenheim_wheel.png");

            void IRadialConfig.InitRadialConfig(RadialBase radial)
            {
                var list = new List<RadialMenuElement>();
                Labels.Clear();
                Shown.Clear();
                Controller ctl = Controller.Local;
                ItemDrop.ItemData item = ctl?.SkillItem;
                ItemDrop.ItemData held = item ?? Player.m_localPlayer?.m_unarmedWeapon?.m_itemData;
                string key = item != null ? ctl?.SkillKey() : "BareHands";
                if (ctl == null || held == null || key == null || RadialData.SO?.ItemElement == null)
                {
                    radial.ConstructRadial(list);
                    return;
                }
                bool perWeapon = Settings.PerWeaponMovesets.Value && item != null;
                if (item != null)
                {
                    list.Add(Toggle(held, Settings.PerWeaponMovesets, "movesets", PluginIcon("eldenheim_wheel.png"), radial));
                }
                string typeChoice = Settings.MovesetChoice(key);
                string choice = (perWeapon ? Settings.ItemChoice(item, Settings.ItemMoveset) : null) ?? (perWeapon ? TypeDefault : typeChoice);
                var choices = new List<string>();
                if (perWeapon)
                {
                    choices.Add(TypeDefault);
                }
                // Bare hands: the fists and the hand-to-hand arts (a weapon's class with nothing in hand has no blade to swing).
                choices.AddRange(item != null ? Settings.ErClasses : Settings.ErClasses.Where(c => c == "Fist" || c == "Dryleaf Arts" || c == "Dane's Footwork"));
                foreach (string c in choices)
                {
                    string label = c == TypeDefault ? "Class Default" : c;
                    string title = c == TypeDefault ? $"Class Default: {typeChoice}" : c;
                    string pick = c;
                    list.Add(Entry(held, label, title, Settings.MovesetDescription(c == TypeDefault ? typeChoice : c), Icon("moveset " + Settings.DataClass(c == TypeDefault ? typeChoice : c)), c == choice, () =>
                    {
                        Controller now = Controller.Local;
                        ItemDrop.ItemData nowItem = now?.SkillItem;
                        string nowKey = nowItem != null ? now?.SkillKey() : "BareHands";
                        if (nowKey == null)
                        {
                            return true;
                        }
                        if (Settings.PerWeaponMovesets.Value && nowItem != null)
                        {
                            Settings.SetItemChoice(nowItem, Settings.ItemMoveset, pick == TypeDefault ? null : pick);
                            Plugin.Report($"moveset wheel: {nowItem.m_shared.m_name} -> {pick}");
                        }
                        else if (pick != TypeDefault)
                        {
                            Settings.SetMoveset(nowKey, pick);
                            Plugin.Report($"moveset wheel: {nowKey} -> {pick}");
                        }
                        return true;
                    }));
                }
                Construct(radial, list);
            }
        }

        private const string MovesetTitle = "Eldenheim";

        private static readonly Dictionary<string, Sprite> PluginIcons = new Dictionary<string, Sprite>();

        /// <summary>A picture shipped beside the DLL, as a sprite (null without it).</summary>
        internal static Sprite PluginIcon(string file)
        {
            if (!PluginIcons.TryGetValue(file, out Sprite sprite))
            {
                string path = Path.Combine(Plugin.Dir, file);
                if (File.Exists(path))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (LoadImage(tex, File.ReadAllBytes(path), false))
                    {
                        tex.wrapMode = TextureWrapMode.Clamp;
                        sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                    }
                }
                PluginIcons[file] = sprite;
            }
            return sprite;
        }
    }
}
