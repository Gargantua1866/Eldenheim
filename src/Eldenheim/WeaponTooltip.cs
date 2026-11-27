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
        private const string SpriteName = "eldenheim_aow";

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
            if (appending || item == null || Controller.Local == null || !Controller.Local.Active || !Controller.Playable(item))
            {
                return;
            }
            string moveset = Settings.MenuName(Controller.MovesetClass(item));
            string skill = Controller.Local.SkillNameFor(item);
            string symbol = Symbol() ? $"<sprite name=\"{SpriteName}\"> " : "";
            __result += $"\nMoveset: <color=orange>{moveset}</color>\n{symbol}Skill: <color=orange>{skill ?? "No Skill"}</color>";
        }

        private static bool _made, _ok;

        /// <summary>Makes the symbol's sprite asset once; false if TextMeshPro has no default sprite asset to hang it on.</summary>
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
                Texture2D tex = icon.texture;
                var asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
                asset.name = "EldenheimSprites";
                Traverse.Create(asset).Field("m_Version").SetValue("1.1.0");
                asset.spriteSheet = tex;
                Shader shader = Shader.Find("TextMeshPro/Sprite") ?? Shader.Find("UI/Default");
                var mat = new Material(shader);
                mat.SetTexture(ShaderUtilities.ID_MainTex, tex);
                asset.material = mat;
                // Sized to the text: a line's height (the face's point size is the glyph's), sitting on the baseline.
                float size = tex.height;
                // (Checked in game: at a point size of the picture's height it drew half the text's height, under the line.
                // A smaller point size draws it larger; its top well above the baseline lifts it onto the line.)
                asset.faceInfo = new FaceInfo { pointSize = (int)(size * 0.6f), scale = 1f, lineHeight = size, ascentLine = size * 0.85f, descentLine = -size * 0.15f };
                var glyph = new TMP_SpriteGlyph(0, new GlyphMetrics(tex.width, tex.height, 0f, size * 0.95f, tex.width * 1.05f),
                                                new GlyphRect(0, 0, tex.width, tex.height), 1f, 0);
                asset.spriteGlyphTable.Add(glyph);
                var character = new TMP_SpriteCharacter(0xE000, asset, glyph) { name = SpriteName, scale = 1f };
                asset.spriteCharacterTable.Add(character);
                asset.UpdateLookupTables();
                if (fallbackOf.fallbackSpriteAssets == null)
                {
                    fallbackOf.fallbackSpriteAssets = new List<TMP_SpriteAsset>();
                }
                fallbackOf.fallbackSpriteAssets.Add(asset);
                MaterialReferenceManager.AddSpriteAsset(asset);
                _ok = true;
                Plugin.Report($"tooltip: symbol sprite on {fallbackOf.name} ({shader?.name})");
            }
            catch (System.Exception e)
            {
                Plugin.Report("tooltip: symbol failed: " + e.Message);
            }
            return _ok;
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
