using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldenheim
{
    /// <summary>Valheim's button hints in the screen's corner, while it shows a weapon's: what the attack and guard buttons do with what is held, changing spells, the weapon skill; and the button that dodges.</summary>
    internal static class ButtonHints
    {
        private static KeyHints _on;
        // The gamepad's and the keyboard's.
        private static GameObject[] _spell, _skill, _heavy;
        private static float _next;

        public static void Apply(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(KeyHints), "UpdateHints"), postfix: new HarmonyMethod(typeof(ButtonHints), nameof(Show)));

        /// <summary>The attack and guard hints have Eldenheim's words: Warfare's own (Multi-Shot, Sight) stay away until Valheim's are back.</summary>
        public static bool Ours { get; private set; }

        private static void Show(KeyHints __instance)
        {
            if (!__instance.m_combatHints.activeSelf || Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + 0.25f;
            if (_on != __instance)
            {
                _on = __instance;
                _skill = Make("EldenheimSkillHint");
                _spell = Make("EldenheimSpellHint");
                _heavy = Make("EldenheimHeavyHint");
            }
            Controller c = Controller.Local;
            bool active = c != null && c.Active && c.Sim != null;
            Set(_skill, active && c.Sim.Skill >= 0 && (c.Right != null || c.Left != null), "Weapon skill", Button("Skill", true), Button("Skill", false));
            string key = Button("SpellSwitch", false);
            Set(_spell, active && c.HoldsCatalyst && c.Equipped.Length > 1, "Switch spell", PadSpell(), key.Length > 0 ? key : Button("NextSpell", false));
            Dodge(active);
            Attacks(active ? c.Sim : null);
        }

        /// <summary>Valheim's "Attack", "Secondary attack" and "Block", as they are with what is held. Null: Valheim's own again.</summary>
        private static void Attacks(Sim.Player p)
        {
            if (p == null && !Ours)
            {
                return;
            }
            Ours = p != null;
            _ = Echo.On;  // (Warfare's hints are kept off from the first: it remembers the words it finds as Valheim's.)
            (string light, string heavy, string left) = p != null ? p.Hints() : default;
            if (left == "Aim" && Settings.BowBlock.Value)
            {
                left = "Sight";  // BowBlock leaves Warfare's crossbows their sight.
            }
            Transform keys = _on.m_primaryAttackKB.transform.parent, pad = _on.m_primaryAttackGP.transform.parent;
            Name(_on.m_primaryAttackGP.transform, _on.m_primaryAttackKB.transform, light, "$settings_attack", "Attack", "LightAttack");
            Name(_on.m_secondaryAttackGP.transform, _on.m_secondaryAttackKB.transform, heavy, "$settings_secondaryattack", "SecondaryAttack", "HeavyAttack");
            Name(pad.Find("Text - Block"), keys.Find("Block"), left, "$settings_block", "Block", "Guard");
            // (Valheim has no secondary attack hint for bows, crossbows and most staffs.)
            Set(_heavy, heavy != null && !_on.m_secondaryAttackKB.activeSelf, heavy, Button("HeavyAttack", true), Button("HeavyAttack", false));
        }

        private static void Name(Transform pad, Transform key, string what, string own, string valheim, string action)
        {
            string label = Localization.instance.Localize(what ?? own);
            if (pad != null)
            {
                Say(pad.GetComponent<TMP_Text>(), $"{label} <mspace=0.6em> {(Ours ? Button(action, true) : Localization.instance.GetBoundKeyString("Joy" + valheim, true))}</mspace>");
            }
            if (key != null)
            {
                Say(key.Find("Text").GetComponent<TMP_Text>(), label);
            }
        }

        private static bool _dodge;

        /// <summary>Valheim's "Dodge": its block and jump together, or, while Eldenheim moves the character, the one button that does it.</summary>
        private static void Dodge(bool ours)
        {
            if (!ours && !_dodge)
            {
                return;
            }
            string pad = Button("Dodge", true), key = Button("Dodge", false);
            if (_on.m_dodgeKey != null)
            {
                if (ours)
                {
                    Say(_on.m_dodgeKey, $"{Localization.instance.Localize("$settings_dodge")} <mspace=0.6em> {pad}</mspace>");
                }
                else
                {
                    _on.SetGamePadBindings();
                }
                _on.m_dodgeKey.gameObject.SetActive(!ours || pad.Length > 0);
            }
            // The keyboard's: "key_bkg" + "plus" + "key_bkg (2)", the last alone.
            Transform hint = _on.m_primaryAttackKB.transform.parent.Find("Dodge");
            if (hint != null && hint.Find("key_bkg (2)") is Transform last && last != null)
            {
                hint.Find("key_bkg")?.gameObject.SetActive(!ours);
                hint.Find("plus")?.gameObject.SetActive(!ours);
                Say(last.GetComponentInChildren<TMP_Text>(true), ours ? key : Localization.instance.Localize("$KEY_Jump"));
                hint.gameObject.SetActive(!ours || key.Length > 0);
            }
            _dodge = ours;
        }

        /// <summary>A hint of each kind, a copy of the bow's (one text; one text and one key), after the secondary attack's.</summary>
        private static GameObject[] Make(string name)
        {
            GameObject Copy(GameObject from, GameObject after)
            {
                GameObject hint = Object.Instantiate(from, from.transform.parent, false);
                hint.name = name;
                hint.transform.SetSiblingIndex(after.transform.GetSiblingIndex() + 1);
                return hint;
            }
            return new[] { Copy(_on.m_bowDrawGP, _on.m_secondaryAttackGP), Copy(_on.m_bowDrawKB, _on.m_secondaryAttackKB) };
        }

        private static void Set(GameObject[] hint, bool shown, string what, string pad, string key)
        {
            hint[0].SetActive(shown && pad.Length > 0);
            hint[1].SetActive(shown && key.Length > 0);
            if (shown)
            {
                Say(hint[0].GetComponentInChildren<TMP_Text>(true), $"{what} <mspace=0.6em> {pad}</mspace>");
                TMP_Text[] texts = hint[1].GetComponentsInChildren<TMP_Text>(true);
                Say(texts[0], what);
                Say(texts[texts.Length - 1], key);
            }
        }

        // (Valheim puts its own text back when the language or the gamepad changes.)
        private static void Say(TMP_Text label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        /// <summary>The gamepad's way to the next spell, as SpellSwitching has it.</summary>
        private static string PadSpell()
        {
            if (Settings.SpellSwitch.Value == SpellSwitching.SkillButton)
            {
                return $"{Button("Skill", true)} + {Button("LightAttack", true)}";
            }
            string action = Settings.SpellSwitch.Value == SpellSwitching.Dpad || Settings.Gamepad["SpellSwitch"].Value.Length == 0 ? "NextSpell" : "SpellSwitch";
            string button = Button(action, true);
            return button.Length > 0 && Settings.SpellSwitch.Value == SpellSwitching.UseAndDpad && Settings.Gamepad[action].Value.Contains("/dpad/")
                ? $"{Button("TwoHandModifier", true)} + {button}" : button;
        }

        private static readonly Dictionary<string, Dictionary<string, string>> Glyphs =
            AccessTools.Field(typeof(ZInput), "s_gamepadSpriteMap")?.GetValue(null) as Dictionary<string, Dictionary<string, string>>;

        /// <summary>What an action is bound to, as Valheim's hints show it: a gamepad's button as its picture, a key by its name. Empty: nothing.</summary>
        private static string Button(string action, bool pad)
        {
            string binding = (pad ? Settings.Gamepad : Settings.Keyboard)[action].Value ?? "";
            if (binding.StartsWith("Valheim:", System.StringComparison.Ordinal))
            {
                return Localization.instance.GetBoundKeyString(binding.Substring(8), true);
            }
            int slash = binding.IndexOf('/');
            if (slash < 0)
            {
                return "";
            }
            // The pictures of the gamepad in use (Xbox, PlayStation, Switch): those of Valheim's own buttons, <sprite="xbox" name="button_a">.
            string[] own = pad ? ZInput.instance.GetBoundKeyString("JoyUse", true).Split('"') : null;
            return own != null && own.Length > 1 && Glyphs != null && Glyphs.TryGetValue(binding.Substring(slash + 1).Replace('/', '_'), out var names) && names.TryGetValue(own[1], out string name)
                ? $"<sprite=\"{own[1]}\" name=\"{name}\">"
                : InputControlPath.ToHumanReadableString(binding, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }
    }
}
