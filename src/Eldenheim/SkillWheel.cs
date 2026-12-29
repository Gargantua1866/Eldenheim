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
    /// texts: GameData), and the chosen one shows as equipped. More skills than a ring holds wrap
    /// round in layers, as the emotes do.
    ///
    /// Each element is an ItemElement on its own copy of the held weapon's item (so only the chosen one shows
    /// equipped, and nothing else, a drop or a throw page, can reach the real item); its little stack label
    /// shows the skill's name instead (SetAmount), its durability bar none.
    ///
    /// With a staff or a seal in hand a "Spells" page too, where the spells to carry are chosen.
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
                new[] { typeof(RadialMenuElement), Plugin.TypeNamed("Valheim.UI.RadialMenuAnimationManager") }), postfix: nameof(CentreIcon));
            Patch(h, AccessTools.PropertySetter(typeof(ElementInfo), "Alpha"), postfix: nameof(CentreAlpha));
            Patch(h, AccessTools.Method(typeof(RadialBase), "Update"), postfix: nameof(Updated));
            Patch(h, AccessTools.Method(typeof(RadialBase), "UpdateSelectionIndex"), prefix: nameof(GoRound));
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
            GroupElement spells = Object.Instantiate(RadialData.SO.GroupElement);
            spells.Init(SpellConfig(), __instance, radial);
            elements.Add(spells);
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

        /// <summary>Test harness: the open page's entries in order, starred ones marked.</summary>
        public static void List() =>
            Plugin.Report("wheel: " + string.Join(", ", Shown.Select(e => e == null ? "?" :
                (Labels.TryGetValue(e.m_data, out string l) ? l : e.Name) + (Starrable.TryGetValue(e, out var s) && Favorites(s.list).Contains(s.name) ? "*" : ""))));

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

        /// <summary>How many places on the open page's first entry stands, once gone round; kept as the page is shown again (Valheim forgets it).</summary>
        private static int _turned;
        private static readonly System.Action<RadialBase> Lay = AccessTools.MethodDelegate<System.Action<RadialBase>>(AccessTools.Method(typeof(RadialBase), "SetRadialLayout"));

        /// <summary>
        /// Back past a long page's first entry (Back, at the top) comes its last, and on past the last the first: Valheim stops there.
        /// The entries are laid anew, so that the last stands just before the first. (A page of one round is a ring already.)
        /// </summary>
        private static void GoRound(RadialBase __instance, RadialArray<RadialMenuElement> ___m_elements, int ___m_nrOfLayers, int ___m_inputDirection,
                                    ref int ___m_closestPoint, ref int ___m_previousClosestPoint, ref int ___m_currentLayer, ref bool ___m_cursorLocked, ref bool ___m_reFade)
        {
            if (___m_nrOfLayers == 0 || ___m_inputDirection == 0 || !(__instance.CurrentConfig is SkillGroupConfig || __instance.CurrentConfig is MovesetGroupConfig || __instance.CurrentConfig is SpellGroupConfig))
            {
                return;
            }
            int per = __instance.MaxElementsPerLayer;
            if (!Eldenheim.Sim.Wheel.Round(___m_inputDirection, per, ___m_elements.MaxIndex, ___m_currentLayer, ___m_previousClosestPoint, ___m_closestPoint, ref _turned, out int index))
            {
                return;
            }
            __instance.StartOffset = _turned;
            Lay(__instance);
            ___m_currentLayer = index / per;
            ___m_previousClosestPoint = ___m_closestPoint = index % per;
            ___m_cursorLocked = false;
            ___m_reFade = true;
        }

        // --- Favourites: middle click stars an entry; starred ones list first (after the per-weapon switch), in the order starred.

        private static readonly Dictionary<RadialMenuElement, (BepInEx.Configuration.ConfigEntry<string> list, string name)> Starrable =
            new Dictionary<RadialMenuElement, (BepInEx.Configuration.ConfigEntry<string>, string)>();

        private static List<string> Favorites(BepInEx.Configuration.ConfigEntry<string> list) =>
            list.Value.Split('|').Where(n => n.Length > 0).ToList();

        /// <summary>The starred entries when the page was opened: one starred on the open page moves to the front the next time.</summary>
        private static List<string> _front = new List<string>();

        /// <summary>The page's entries with the starred ones first, in the order starred.</summary>
        private static List<string> Starred(RadialBase radial, BepInEx.Configuration.ConfigEntry<string> list, List<string> choices)
        {
            if (!radial.IsRefresh)
            {
                _front = Favorites(list);
            }
            List<string> favorites = _front.Where(choices.Contains).ToList();
            return favorites.Concat(choices.Where(c => !favorites.Contains(c))).ToList();
        }

        /// <summary>Each frame of the open wheel. Middle click on one of our pages: the hovered entry starred (to the end of the starred), or unstarred.</summary>
        private static void Updated(RadialBase __instance)
        {
            if (!__instance.Active)
            {
                return;
            }
            if (UnityEngine.InputSystem.Mouse.current?.middleButton.wasPressedThisFrame == true)
            {
                ToggleStar(__instance);
            }
            if (__instance.CurrentConfig is SpellGroupConfig && (ZInput.GetButtonDown(SortKey) || ZInput.GetButtonDown(SortPad)))
            {
                Sort(__instance);
            }
            Drag(__instance);
            Hint(__instance);
        }

        // --- The spells listed by what they cost. (Their own order, numbers and all, stays.)

        /// <summary>Valheim's walk key (C) and its inventory button (Y): neither does anything while the wheel is open.</summary>
        private const string SortKey = "ToggleWalk", SortPad = "JoyInventory";
        /// <summary>0: as ever, 1: the cheapest first, -1: the dearest first.</summary>
        private static int _byCost;

        private static readonly AccessTools.FieldRef<RadialBase, RadialArray<RadialMenuElement>> ElementsOf =
            AccessTools.FieldRefAccess<RadialBase, RadialArray<RadialMenuElement>>("m_elements");

        /// <summary>The next way to list them, from the front: a long page's first round, at the place pointed at.</summary>
        private static void Sort(RadialBase radial)
        {
            _byCost = _byCost == 0 ? 1 : _byCost == 1 ? -1 : 0;
            _front = Favorites(Settings.FavoriteSpells);
            RadialArray<RadialMenuElement> all = ElementsOf(radial);
            int per = radial.MaxElementsPerLayer;
            if (all.Count > per)
            {
                radial.StartItemIndex = radial.Selected == null ? 1 : Mathf.Max(1, (all.IndexOf(radial.Selected) + _turned) % per);
                _turned = 0;
            }
            radial.Refresh();
        }

        // --- The spells' order: a carried one dragged onto another takes its place.

        /// <summary>The carried spell the mouse button went down on, until it is let go. (Valheim's wheel picks as the button comes up: the drop.)</summary>
        private static Eldenheim.Sim.Spell _grabbed;
        private static UnityEngine.UI.Image _dragged;

        private static void Drag(RadialBase radial)
        {
            Eldenheim.Sim.Spell on = radial.CurrentConfig is SpellGroupConfig && radial.Selected != null && Starrable.TryGetValue(radial.Selected, out var entry)
                ? System.Array.Find(Eldenheim.Sim.Spells.Ordered, s => s.Name == entry.name) : null;
            if (ZInput.GetMouseButtonDown(0))
            {
                _grabbed = Controller.Local?.Equipped.Contains(on) == true ? on : null;
            }
            else if (!ZInput.GetMouseButton(0))
            {
                _grabbed = null;
            }
            // Its picture goes along with the mouse, once off its own place.
            bool shown = _grabbed != null && on != _grabbed;
            if (shown && _dragged == null)
            {
                _dragged = new GameObject("EldenheimDraggedSpell", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
                _dragged.rectTransform.SetParent(radial.transform, false);
                _dragged.rectTransform.sizeDelta = Vector2.one * 80f;
                _dragged.raycastTarget = false;
            }
            if (_dragged != null)
            {
                _dragged.gameObject.SetActive(shown);
            }
            if (shown)
            {
                _dragged.sprite = Controller.Picture(_grabbed.Id);
                _dragged.transform.position = ZInput.pointerPosition;
            }
        }

        // --- What can be done on our pages besides picking, in a box at the right.

        private static TMPro.TMP_Text _hint;

        private static readonly AccessTools.FieldRef<RadialBase, ElementInfo> InfoOf = AccessTools.FieldRefAccess<RadialBase, ElementInfo>("m_elementInfo");
        private static readonly AccessTools.FieldRef<ElementInfo, RadialInventoryInfo> LeftOf = AccessTools.FieldRefAccess<ElementInfo, RadialInventoryInfo>("m_inventoryInfo");
        private static readonly AccessTools.FieldRef<RadialInventoryInfo, TMPro.TextMeshProUGUI> TooltipOf = AccessTools.FieldRefAccess<RadialInventoryInfo, TMPro.TextMeshProUGUI>("m_itemTooltipText");

        private static void Hint(RadialBase radial)
        {
            IRadialConfig page = radial.CurrentConfig;
            TMPro.TMP_Text tooltip = TooltipOf(LeftOf(InfoOf(radial)));
            const float Wide = 360f, Edge = 47f, Inside = 20f;
            if (_hint == null)
            {
                var box = new GameObject("EldenheimHint", typeof(RectTransform), typeof(CanvasGroup)).AddComponent<UnityEngine.UI.Image>();
                box.color = new Color(0f, 0f, 0f, 0.8f);
                box.raycastTarget = false;
                box.rectTransform.SetParent(radial.transform, false);
                box.rectTransform.anchorMin = box.rectTransform.anchorMax = box.rectTransform.pivot = new Vector2(1f, 0.5f);
                _hint = Object.Instantiate(tooltip, box.transform, false);
                _hint.name = "Text";
                _hint.alpha = 1f;
                _hint.raycastTarget = false;
                _hint.rectTransform.anchorMin = Vector2.zero;
                _hint.rectTransform.anchorMax = Vector2.one;
                _hint.rectTransform.pivot = Vector2.one * 0.5f;
                _hint.rectTransform.offsetMin = Vector2.one * Inside;
                _hint.rectTransform.offsetMax = -Vector2.one * Inside;
            }
            var around = (RectTransform)_hint.transform.parent;
            bool spells = page is SpellGroupConfig;
            // (No page any more: the wheel is closing, and fades out.)
            if (page != null)
            {
                around.gameObject.SetActive(spells || page is SkillGroupConfig || page is MovesetGroupConfig);
            }
            around.GetComponent<CanvasGroup>().alpha = tooltip.alpha;
            // As far from the right edge as Valheim's own info is from the left one; left of the wheel where that is at the edge.
            var wheel = (RectTransform)InfoOf(radial).transform;
            float taken = RadialData.SO.RadialSize == RadialSizeSetting.SmallEdge
                ? ((RectTransform)radial.transform).rect.width / 2f - wheel.anchoredPosition.x + RadialData.SO.RadialReferenceWidth * wheel.localScale.x / 2f : Edge;
            around.anchoredPosition = new Vector2(-taken, 0f);
            if (page == null || !around.gameObject.activeSelf)
            {
                return;
            }
            string text = Hints("Middle click", "Favorite");
            if (spells)
            {
                string Key(string name) => Localization.instance.GetBoundKeyString(name, true);
                text += "\n" + Hints(ZInput.IsGamepadActive() ? $"<mspace=0.6em>{Key("JoyUse")}</mspace> + <mspace=0.6em>{Key("JoyRadialInteract")}</mspace>" : $"{Key("Use")} + Left click", "Set as spell #1")
                    + "\n" + Hints("Drag an equipped spell", "Reorder")
                    + "\n" + Hints(ZInput.IsGamepadActive() ? $"<mspace=0.6em>{Key(SortPad)}</mspace>" : Key(SortKey),
                        $"Sort by Eitr cost ({(_byCost == 0 ? "off" : _byCost > 0 ? "lowest first" : "highest first")})");
            }
            if (_hint.text != text)
            {
                _hint.text = text;
                around.sizeDelta = new Vector2(Wide, _hint.GetPreferredValues(text, Wide - 2f * Inside, Mathf.Infinity).y + 2f * Inside);
            }
        }

        private static string Hints(string press, string does) => $"<color=orange>{press}</color>: {does}";

        /// <summary>The hovered entry starred or unstarred (also the test harness's wheelstar).</summary>
        public static void ToggleStar(RadialBase __instance)
        {
            if (__instance.Selected == null || !Starrable.TryGetValue(__instance.Selected, out var entry))
            {
                return;
            }
            List<string> favorites = Favorites(entry.list);
            if (!favorites.Remove(entry.name))
            {
                favorites.Add(entry.name);
            }
            entry.list.Value = string.Join("|", favorites);
            Plugin.Report($"wheel: {entry.name} {(favorites.Contains(entry.name) ? "starred" : "unstarred")}");
            Mark(__instance.Selected);
        }

        private static Sprite _star;

        /// <summary>A gold five-pointed star with a dark rim, drawn once.</summary>
        private static Sprite StarSprite()
        {
            if (_star != null)
            {
                return _star;
            }
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var points = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? 0.48f : 0.2f;
                points[i] = new Vector2(0.5f + r * Mathf.Cos(a), 0.47f + r * Mathf.Sin(a)) * n;
            }
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Inside(points, p) ? -EdgeDistance(points, p) : EdgeDistance(points, p);
                    // Gold inside, a dark rim 3 px wide, clear outside (a pixel's soft edge).
                    Color c = d < -3f ? new Color(1f, 0.82f, 0.2f, 1f) : new Color(0.12f, 0.08f, 0f, 1f);
                    c.a = Mathf.Clamp01(0.5f - d);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            _star = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            return _star;
        }

        private static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static float EdgeDistance(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[j], ab = poly[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
            return best;
        }

        /// <summary>The entry made starrable, with a little star in its box's top right corner when starred.</summary>
        private static ItemElement Star(ItemElement el, BepInEx.Configuration.ConfigEntry<string> list, string name)
        {
            Starrable[el] = (list, name);
            Mark(el);
            return el;
        }

        /// <summary>An entry's star, shown or gone as its setting now has it.</summary>
        private static void Mark(RadialMenuElement el)
        {
            var (list, name) = Starrable[el];
            Transform old = el.transform.Find("EldenheimStar");
            if (!Favorites(list).Contains(name))
            {
                if (old != null)
                {
                    Object.Destroy(old.gameObject);
                }
            }
            else if (old == null)
            {
                var go = new GameObject("EldenheimStar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(el.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                float size = ((RectTransform)el.transform).rect.width;
                size = size > 1f ? size : 90f;
                rt.sizeDelta = Vector2.one * size * 0.22f;
                rt.anchoredPosition = new Vector2(size * 0.3f, size * 0.3f);
                var image = go.GetComponent<UnityEngine.UI.Image>();
                image.sprite = StarSprite();
                image.raycastTarget = false;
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

        private static SpellGroupConfig _spellConfig;

        private static SpellGroupConfig SpellConfig()
        {
            if (_spellConfig == null)
            {
                _spellConfig = ScriptableObject.CreateInstance<SpellGroupConfig>();
                _spellConfig.GroupName = "Spells";
            }
            return _spellConfig;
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
        /// Elden Ring's icon for a skill (skill_icons/&lt;name&gt;.png: GameData), or
        /// "_ashofwar" for the Ash of War tab symbol; null without one.
        /// </summary>
        public static Sprite Icon(string name)
        {
            if (name == null || GameData.Dir == null)
            {
                return null;
            }
            if (!Icons.TryGetValue(name, out Sprite sprite))
            {
                // (Written without colons: Eldenheim.Maker's IconFiles.)
                Icons[name] = sprite = Load(Path.Combine(GameData.Dir, "skill_icons", name.Replace(":", "") + ".png"));
            }
            return sprite;
        }

        /// <summary>A picture's file as a sprite; null if there is none.</summary>
        internal static Sprite Load(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!File.Exists(path) || !LoadImage(tex, File.ReadAllBytes(path), false))
            {
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            sprite.name = "Eldenheim " + Path.GetFileNameWithoutExtension(path);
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
                _toWarm = new[] { "_ashofwar", "No Skill" }.Concat(Settings.AllSkills).Concat(Settings.BareSkills).Distinct().ToArray();
                _warmed = 0;
            }
            for (int i = 0; i < 2 && _warmed < _toWarm.Length; i++)
            {
                Icon(_toWarm[_warmed++]);
            }
            if (_warmed >= _toWarm.Length && _warmed - _toWarm.Length < Eldenheim.Sim.Spells.Ordered.Length)
            {
                Controller.Picture(Eldenheim.Sim.Spells.Ordered[_warmed++ - _toWarm.Length].Id);
            }
        }

        private static Dictionary<string, string> _texts;
        private static readonly Dictionary<string, int> _order = new Dictionary<string, int>();

        /// <summary>A skill's place in Elden Ring's own order (skill_text.txt's lines); those it lacks after.</summary>
        private static int Order(string skill)
        {
            Text(skill);
            return _order.TryGetValue(skill, out int i) ? i : 1000;
        }

        /// <summary>Elden Ring's description of each skill (skill_text.txt), by name.</summary>
        private static string Text(string skill)
        {
            if (_texts == null && GameData.Dir != null)
            {
                _texts = new Dictionary<string, string>();
                string path = Path.Combine(GameData.Dir, "skill_text.txt");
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
                    Plugin.Report("skill wheel: no skill_text.txt; the wheel shows names only");
                }
            }
            return _texts != null && _texts.TryGetValue(skill, out string t) ? t : "";
        }

        /// <summary>A moveset's Elden Ring text, where skill_text.txt has one (the crossbows'), then Eldenheim's.</summary>
        private static string MovesetText(string menuName) => (Text("moveset " + Settings.DataClass(menuName)) + "\n\n" + Settings.MovesetDescription(menuName)).Trim();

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
            if (Settings.ShotSkills.Contains(info.Name))
            {
                // Aiming is free, and both buttons shoot the same.
                return F(fp[2]);
            }
            if (info.Stance || info.Name == "Stamp")
            {
                float light = fp[2] >= 0f ? fp[2] : fp[3];
                return $"{main} ( {F(light)} ) ( {F(fp[3])} )";
            }
            return fp[3] >= 0f && info.Name != "Palm Blast" ? $"{main} ( {F(fp[3])} )" : main;
        }

        /// <summary>The arrows or bolts a bow or crossbow skill takes, paid for, where that is more than one.</summary>
        private static string Ammo(int skill)
        {
            string name = Eldenheim.Sim.ErData.Skills[skill].Name;
            if (!Settings.ShotSkills.Contains(name))
            {
                return "";
            }
            int uses = Combat.AmmoUsed(skill);
            return uses > 1 ? $"\n{(name == "Repeating Fire" ? "Bolts" : "Arrows")} Used: <color=orange>{uses}</color>" : "";
        }

        /// <summary>An elemental skill's buff, as Eldenheim plays it (Combat: ElementAdd, CoatFor); "" for others.</summary>
        private static string Buff(string skill)
        {
            string element;
            bool bow = Controller.Local?.SkillItem is ItemDrop.ItemData held && held.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow;
            if (bow && skill == "Flare, O Serpent")
            {
                return $"\n\n<color=orange>Buff:</color> your next shot within {Combat.CoatSeconds(skill):0} seconds explodes where it lands. The explosion deals {Combat.FlareShare * 100f:0}% of the shot's damage " +
                       $"to every enemy within {Combat.FlareRadius:0.#} m and sets them ablaze.";
            }
            if (Combat.RoarSeconds(skill) > 0f)
            {
                string roar = $"\n\n<color=orange>Buff:</color> for {Combat.RoarSeconds(skill):0} seconds, ";
                if (bow)
                {
                    // (A bow's strong attack stays the next arrow.)
                    return roar + (skill == "Braggart's Roar" ? "shots deal 10% more damage, damage taken is 10% less and stamina recovers 20% faster." : "shots deal 7.5% more damage.");
                }
                return skill == "Braggart's Roar"
                    ? roar + "the armament deals 10% more damage, its strong attacks change to charging attacks, damage taken is 10% less and stamina recovers 20% faster. Used on both held weapons, the last two stack."
                    : roar + "the armament deals 7.5% more damage and its strong attacks change.";
            }
            if (skill == "Flower Dragonbolt")
            {
                return $"\n\n<color=orange>Mark:</color> for {Combat.DragonboltFor:0} seconds, the enemy struck takes {(Combat.DragonboltQuick - 1f) * 100f:0}% more lightning damage " +
                       $"({(Combat.DragonboltCharged - 1f) * 100f:0}% charged).";
            }
            if (Combat.CoatSeconds(skill) <= 0f)
            {
                return "";
            }
            string extra = skill == "Flare, O Serpent" ? " The first strong attack explodes." : skill == "Moonlight Greatsword" ? " Charged strong attacks, feints and guard counters send out a wave of moonlight." : "";
            switch (Combat.SkillElement(skill))
            {
                case Combat.Element.Fire: element = "fire"; break;
                case Combat.Element.Lightning: element = "lightning"; break;
                case Combat.Element.Poison: element = "poison"; break;
                case Combat.Element.Moon:
                case Combat.Element.Frost: element = "frost"; break;
                case Combat.Element.IceLightning: element = "frost and lightning"; break;
                case Combat.Element.BlackFire: element = "fire"; break;
                default: return "";
            }
            if (element == "fire")
            {
                return $"\n\n<color=orange>Buff:</color> for {Combat.CoatSeconds(skill):0} seconds, the armament deals {Combat.FireAdd * 100f:0}% of its damage " +
                       "as additional fire damage and sets enemies ablaze." + extra;
            }
            return $"\n\n<color=orange>Buff:</color> for {Combat.CoatSeconds(skill):0} seconds, the armament deals {Combat.ElementAdd * 100f:0}% of its damage as additional {element} damage." + extra;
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
            _turned = radial.IsRefresh ? _turned : 0;
            radial.StartOffset = _turned;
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
                Starrable.Clear();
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
                bool staff = key == Settings.Staffs, perWeapon = Settings.PerWeaponSkills.Value && !bare && key != null && !staff;
                string own = perWeapon ? Settings.ItemChoice(item, Settings.ItemSkill) : null;
                string typeChoice = key != null ? Settings.SkillChoice(key) : "Kick";
                string choice = key == null ? "Kick" : staff ? Settings.StaffSkill : own ?? typeChoice;
                var choices = new List<string>();
                if (bare)
                {
                    // Bare hands: Kick and the hand-to-hand arts' skills.
                    choices.AddRange(Settings.BareSkills);
                }
                else if (staff)
                {
                    choices.Add(Settings.StaffSkill);  // (the only one they have)
                }
                else if (key != null)
                {
                    list.Add(Toggle(held, Settings.PerWeaponSkills, "skills", Icon("_ashofwar"), radial));
                    choices.Add(Settings.ClassDefaultSkill);
                    choices.Add(Settings.NoSkill);
                    // A bow's own shots first, then in Elden Ring's own order (its Ashes of War's, skill_text.txt's), any it lacks after.
                    choices.AddRange(Settings.SkillsFor(key).Where(n => Eldenheim.Sim.ErData.SkillIndex(n) >= 0 && ctl.SkillSuits(n))
                        .OrderBy(n => Settings.ShotSkills.Contains(n) ? 0 : 1).ThenBy(Order));
                }
                else
                {
                    // (No weapon page: kicks.)
                    choices.Add("Kick");
                }
                // Only what the server allows (Eldenheim Manager). Class default, when its skill is; no skill is always a choice.
                string limitKey = bare ? "BareHands" : key;
                string defaultSkill = bare ? Settings.BareClassSkill(Settings.ClassFor("BareHands") ?? "Fist")
                    : classSkill >= 0 ? Eldenheim.Sim.ErData.Skills[classSkill].Name : null;
                choices = choices.Where(c => c == Settings.NoSkill || ManagerRules.SkillAllowed(limitKey, c == Settings.ClassDefaultSkill ? defaultSkill ?? "" : c)).ToList();
                choices = Starred(radial, Settings.FavoriteSkills, choices);
                foreach (string c in choices)
                {
                    string shownAs = c;
                    string skillName = shownAs == Settings.ClassDefaultSkill ? (classSkill >= 0 ? Eldenheim.Sim.ErData.Skills[classSkill].Name : null)
                        : shownAs == Settings.NoSkill ? null : shownAs;
                    int skill = skillName != null ? Eldenheim.Sim.ErData.SkillIndex(skillName) : -1;
                    string label = c == Settings.ClassDefaultSkill ? "Class default" : c == Settings.NoSkill ? "No Skill" : c;
                    string title = c == Settings.ClassDefaultSkill ? $"Class default: {skillName ?? "No Skill"}" : label;
                    // (The buff first: the box cuts a long text short.)
                    string description = skill >= 0
                        ? $"Adrenaline Cost: <color=orange>{Cost(skill)}</color>{Ammo(skill)}{Buff(skillName)}\n\n{Text(skillName)}"
                        : Text("No Skill") is string none && none.Length > 0 ? none
                        : "This armament has no skill.\nIf the armament in the other hand has a skill, that skill will be used instead.";
                    string pick = c;
                    list.Add(Star(Entry(held, label, title, description, Icon(skillName ?? "No Skill") ?? Icon("_ashofwar"), c == choice, () =>
                    {
                        // The weapon held now: one swapped to while the page was open gets the pick.
                        Controller now = Controller.Local;
                        ItemDrop.ItemData nowItem = now?.SkillItem;
                        string nowKey = now == null ? null : nowItem == null ? "BareHands" : now.SkillKey();
                        if (nowKey == null || nowKey == Settings.Staffs)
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
                    }), Settings.FavoriteSkills, c));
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
                Starrable.Clear();
                Controller ctl = Controller.Local;
                ItemDrop.ItemData item = ctl?.SkillItem;
                ItemDrop.ItemData held = item ?? Player.m_localPlayer?.m_unarmedWeapon?.m_itemData;
                string key = item != null ? ctl?.SkillKey() : "BareHands";
                if (ctl == null || held == null || key == null || key == Settings.Staffs || RadialData.SO?.ItemElement == null)
                {
                    radial.ConstructRadial(list);
                    return;
                }
                bool perWeapon = Settings.PerWeaponMovesets.Value && item != null;
                if (item != null)
                {
                    list.Add(Toggle(held, Settings.PerWeaponMovesets, "movesets", PluginIcon("eldenheim_wheel.png"), radial));
                }
                string set = Settings.MovesetChoice(key);
                // What the class default entry plays: per weapon, its type's choice.
                string typeChoice = Settings.HasClassDefault(key) && (!perWeapon || set == Settings.ClassDefault) ? Controller.UniqueMoveset(item, key) ?? Settings.TypeDefault(key) : set;
                string choice = (perWeapon ? Settings.ItemChoice(item, Settings.ItemMoveset) : null) ?? (perWeapon || set == Settings.ClassDefault ? TypeDefault : set);
                var choices = new List<string>();
                if (perWeapon || Settings.HasClassDefault(key))
                {
                    choices.Add(TypeDefault);
                }
                // Bare hands: the fists and the hand-to-hand arts (a weapon's class with nothing in hand has no blade to swing).
                choices.AddRange(item != null ? Settings.ClassesFor(key) : Settings.ErClasses.Where(c => c == "Fist" || c == "Dryleaf Arts" || c == "Dane's Footwork"));
                // Only what the server allows (Eldenheim Manager); the type's own choice is kept to those.
                choices = choices.Where(c => c == TypeDefault || ManagerRules.MovesetAllowed(key, c)).ToList();
                choices = Starred(radial, Settings.FavoriteMovesets, choices);
                foreach (string c in choices)
                {
                    string label = c == TypeDefault ? "Class Default" : c;
                    string title = c == TypeDefault ? $"Class Default: {typeChoice}" : c;
                    string pick = c;
                    list.Add(Star(Entry(held, label, title, MovesetText(c == TypeDefault ? typeChoice : c), Icon("moveset " + Settings.DataClass(c == TypeDefault ? typeChoice : c)), c == choice, () =>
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
                        else
                        {
                            Settings.SetMoveset(nowKey, pick == TypeDefault ? Settings.ClassDefault : pick);
                            Plugin.Report($"moveset wheel: {nowKey} -> {pick}");
                        }
                        return true;
                    }), Settings.FavoriteMovesets, c));
                }
                Construct(radial, list);
            }
        }

        /// <summary>
        /// The spells to carry: those carried, in their order, those starred, then all the staff or the seal in hand casts
        /// (every one without either), in Elden Ring's; or each of the three by cost (Sort).
        /// Picking one takes it up or puts it away, with the Use key held it becomes the first; one dragged onto another takes its place. The page stays open.
        /// </summary>
        internal class SpellGroupConfig : ItemGroupConfig, IRadialConfig
        {
            string IRadialConfig.LocalizedName => "Spells";

            Sprite IRadialConfig.Sprite => Controller.Local?.Equipped.FirstOrDefault() is Eldenheim.Sim.Spell first ? Controller.Picture(first.Id)
                : Eldenheim.Sim.Spells.Ordered.Length > 0 ? Controller.Picture(Eldenheim.Sim.Spells.Ordered[0].Id) : null;

            void IRadialConfig.InitRadialConfig(RadialBase radial)
            {
                var list = new List<RadialMenuElement>();
                Labels.Clear();
                Shown.Clear();
                Starrable.Clear();
                Controller ctl = Controller.Local;
                ItemDrop.ItemData held = ctl?.SkillItem ?? Player.m_localPlayer?.m_unarmedWeapon?.m_itemData;
                if (ctl == null || held == null || RadialData.SO?.ItemElement == null)
                {
                    radial.ConstructRadial(list);
                    return;
                }
                bool Suits(Eldenheim.Sim.Spell s) => !ctl.HoldsCatalyst || Catalysts.Of(ctl.Right)?.Casts(s) == true || Catalysts.Of(ctl.Left)?.Casts(s) == true;
                var entries = new List<(Eldenheim.Sim.Spell Spell, ItemElement El)>();
                // Which are carried, and how many slots are left, on the page as it stands.
                void Say()
                {
                    Player by = Player.m_localPlayer;
                    foreach ((Eldenheim.Sim.Spell s, ItemElement el) in entries)
                    {
                        int at = System.Array.IndexOf(ctl.Equipped, s);
                        Magic.Cast cast = by == null ? null : Magic.Begin(by, s, new[] { ctl.Left, ctl.Right }.FirstOrDefault(i => Catalysts.Of(i)?.Casts(s) == true));
                        string numbers = by == null ? "" : SpellStatus.Numbers(s, Magic.Strength(cast, false), Magic.Coats(cast));
                        el.m_data.m_equipped = at >= 0;
                        Catalysts.Kind[] opens = by != null && Catalysts.Locked(s, by) ? Catalysts.Opens(s) : null;
                        Labels[el.m_data] = at >= 0 ? $"{at + 1}. {s.Name}" : opens != null ? $"{s.Name} (locked)" : s.Name;
                        SetDescription(el, (opens != null ? $"<color=orange>Locked</color> until you have had this: {string.Join(" or ", opens.Select(k => k.Name))}\n" : "") + $"Eitr Cost: <color=orange>{ctl.Cost(s)}{(s.FpMore > 0 ? $" ( {ctl.Cost(s, true)} )" : "")}</color>\n" +
                            $"Memory Slots: <color=orange>{s.Slots}</color> ({ctl.SlotsSay})\n" + (s.U8(0x62) == Magic.Stonedigger ? "Can mine Valheim's rocks and ore.\n" : "")
                            // (The numbers first: the box cuts a long text short.)
                            + (numbers.Length > 0 ? $"\n{numbers}\n" : "") + $"\n{s.Text}");
                    }
                }
                List<string> names = ctl.Equipped.Concat(Eldenheim.Sim.Spells.Ordered.Where(s => Suits(s) && !ctl.Equipped.Contains(s))).Select(s => s.Name).ToList();
                int At(string name) => System.Array.FindIndex(ctl.Equipped, s => s.Name == name) is int at && at >= 0 ? at : int.MaxValue;
                Eldenheim.Sim.Spell Named(string name) => System.Array.Find(Eldenheim.Sim.Spells.Ordered, s => s.Name == name);
                foreach (string name in Eldenheim.Sim.Wheel.Order(Starred(radial, Settings.FavoriteSpells, names), At, _front.Contains, n => ctl.Cost(Named(n)), _byCost))
                {
                    Eldenheim.Sim.Spell spell = Named(name);
                    ItemElement el = Entry(held, spell.Name, spell.Name, "", Controller.Picture(spell.Id), false, () =>
                    {
                        if (_grabbed != null && _grabbed != spell)
                        {
                            // (Let go on one that isn't carried: nothing.)
                            int to = System.Array.IndexOf(ctl.Equipped, spell);
                            if (to >= 0)
                            {
                                ctl.Place(_grabbed, to);
                                Say();
                            }
                            return true;
                        }
                        if (Player.m_localPlayer is Player me && Catalysts.Locked(spell, me))
                        {
                            me.Message(MessageHud.MessageType.Center, $"Locked: needs the {string.Join(" or ", Catalysts.Opens(spell).Select(k => k.Name))}");
                            return true;
                        }
                        bool room = ZInput.GetButton("Use") || ZInput.GetButton("JoyUse") ? ctl.Place(spell, 0) : ctl.Equip(spell);
                        Player.m_localPlayer?.Message(room ? MessageHud.MessageType.TopLeft : MessageHud.MessageType.Center,
                            $"{(room ? "Memory slots" : "Not enough memory slots")}: {ctl.SlotsSay}");
                        Say();
                        return true;
                    }, closes: false);
                    entries.Add((spell, el));
                    list.Add(Star(el, Settings.FavoriteSpells, name));
                }
                Say();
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
                PluginIcons[file] = sprite = Load(Path.Combine(Plugin.Dir, file));
            }
            return sprite;
        }
    }
}
