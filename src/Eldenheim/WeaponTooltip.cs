using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace Eldenheim
{
    /// <summary>
    /// Under a weapon's stats in its tooltip (damage, block force...): the moveset it plays, then the Ash of War
    /// symbol and its skill's name. The symbol is an inline TextMeshPro sprite (&lt;sprite name="eldenheim_aow"&gt;)
    /// from a sprite asset made here at runtime and added to TextMeshPro's default sprite asset's fallbacks.
    /// </summary>
    internal static class WeaponTooltip
    {
        private const string SpriteName = "eldenheim_aow", LogoName = "eldenheim_logo";

        public static void Apply(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
                        new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(WeaponTooltip), nameof(After)));
            }
            catch (System.Exception e)
            {
                Plugin.Report("patch: weapon tooltip failed: " + e.Message);
            }
        }

        private static void After(ItemDrop.ItemData item, bool appending, ref string __result)
        {
            Catalysts.Kind kind = Catalysts.Of(item);
            if (kind != null)
            {
                __result = __result.Replace("$inventory_damage", "Spell Scaling");
            }
            if (appending || item == null || Controller.Local == null || !Controller.Local.Active || !Controller.Playable(item))
            {
                return;
            }
            if (kind != null)
            {
                __result += $"\nCasts: <color=orange>{(kind.Both ? "Sorceries and Incantations" : kind.Staff ? "Sorceries" : "Incantations")}</color>";
                return;
            }
            string moveset = Settings.MenuName(Controller.MovesetClass(item));
            string skill = Controller.Local.SkillNameFor(item);
            bool sprites = Symbol();
            string symbol = sprites ? $"<sprite name=\"{SpriteName}\"> " : "";
            string logo = sprites && _logo ? $"<sprite name=\"{LogoName}\"> " : "";
            int index = skill != null ? Eldenheim.Sim.ErData.SkillIndex(skill) : -1;
            // The adrenaline cost after the name, each follow-up's in brackets: "Wild Strikes 2 (10) (15)".
            string cost = index >= 0 ? " " + SkillWheel.Cost(index).Replace("( ", "(").Replace(" )", ")") : "";
            __result += $"\n{logo}Moveset: <color=orange>{moveset}</color>\n{symbol}Skill: <color=orange>{skill ?? "No Skill"}</color>{cost}";
        }

        private static bool _made, _ok, _logo;

        /// <summary>Makes the symbols' sprite assets once; false if TextMeshPro has no default sprite asset to hang them on.</summary>
        private static bool Symbol()
        {
            if (_made)
            {
                return _ok;
            }
            _made = true;
            try
            {
                Sprite icon = SkillWheel.Icon("_ashofwar");
                TMP_SpriteAsset fallbackOf = TMP_Settings.defaultSpriteAsset;
                if (icon == null || fallbackOf == null)
                {
                    Plugin.Report($"tooltip: no symbol ({(icon == null ? "no icon" : "no default sprite asset")})");
                    return false;
                }
                if (fallbackOf.fallbackSpriteAssets == null)
                {
                    fallbackOf.fallbackSpriteAssets = new List<TMP_SpriteAsset>();
                }
                fallbackOf.fallbackSpriteAssets.Add(Asset(SpriteName, icon.texture));
                Texture2D eh = Logo();
                if (eh != null)
                {
                    fallbackOf.fallbackSpriteAssets.Add(Asset(LogoName, eh));
                    _logo = true;
                }
                _ok = true;
                Plugin.Report($"tooltip: symbols on {fallbackOf.name} (logo {_logo})");
            }
            catch (System.Exception e)
            {
                Plugin.Report("tooltip: symbol failed: " + e.Message);
            }
            return _ok;
        }

        /// <summary>
        /// The EH logo for the text: its picture's letters (about half its height) cropped to fill 60% of it, so they
        /// draw a little larger at the same line height, mipmapped so they don't alias at text size.
        /// </summary>
        private static Texture2D Logo()
        {
            Sprite eh = SkillWheel.PluginIcon("eldenheim_wheel.png");
            if (eh == null)
            {
                return null;
            }
            Texture2D src = eh.texture;
            Color32[] px = src.GetPixels32();
            int w = src.width, h = src.height, x0 = w, x1 = -1, y0 = h, y1 = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (px[y * w + x].a > 8)
                    {
                        x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                    }
                }
            }
            if (x1 < 0)
            {
                return src;
            }
            int ch = Mathf.Min(h, Mathf.CeilToInt((y1 - y0 + 1) / 0.6f)), cy = Mathf.Clamp((y0 + y1 + 1 - ch) / 2, 0, h - ch);
            int cw = Mathf.Min(w, x1 - x0 + 1 + 4), cx = Mathf.Clamp(x0 - 2, 0, w - cw);
            var tex = new Texture2D(cw, ch, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels(src.GetPixels(cx, cy, cw, ch));
            tex.Apply(true);
            return tex;
        }

        /// <summary>
        /// One picture as an inline sprite, drawn about the text's cap height on its baseline: small enough that the line
        /// it sits on keeps the list's spacing (TextMeshPro draws a sprite at its height times font size / point size).
        /// </summary>
        private static TMP_SpriteAsset Asset(string name, Texture2D tex)
        {
            var asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            asset.name = "Eldenheim_" + name;
            Traverse.Create(asset).Field("m_Version").SetValue("1.1.0");
            asset.spriteSheet = tex;
            var mat = new Material(Shader.Find("TextMeshPro/Sprite") ?? Shader.Find("UI/Default"));
            mat.SetTexture(ShaderUtilities.ID_MainTex, tex);
            asset.material = mat;
            // Drawn at 0.95 of the font size, its line metrics inside the font's own (so the line grows no taller).
            float h = tex.height, w = tex.width * h / Mathf.Max(1f, tex.height);
            asset.faceInfo = new FaceInfo { pointSize = (int)(h * 1.05f), scale = 1f, lineHeight = h, ascentLine = h * 0.8f, descentLine = -h * 0.15f };
            var glyph = new TMP_SpriteGlyph(0, new GlyphMetrics(w, h, 0f, h * 0.85f, w * 1.05f), new GlyphRect(0, 0, tex.width, tex.height), 1f, 0);
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xE000, asset, glyph) { name = name, scale = 1f });
            asset.UpdateLookupTables();
            MaterialReferenceManager.AddSpriteAsset(asset);
            return asset;
        }

        /// <summary>Test harness: text drawn mid-screen in the HUD's font for 10 s (its sprites as the tooltip would draw them).</summary>
        public static void Show(string text)
        {
            Hud hud = Hud.instance;
            if (hud == null)
            {
                return;
            }
            var go = new GameObject("EldenheimTooltipTest", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(hud.m_rootObject.transform, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = hud.m_gpName.font;
            tmp.fontSize = 22f;
            tmp.color = Color.white;
            tmp.text = text;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(700f, 700f);
            Object.Destroy(go, 10f);
        }

        /// <summary>Test harness: the tooltip text for an item, as the inventory would show it.</summary>
        public static string Text(ItemDrop.ItemData item) => ItemDrop.ItemData.GetTooltip(item, item.m_quality, false, item.m_worldLevel);
    }
}
