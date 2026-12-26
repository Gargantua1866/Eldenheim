using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Each of Valheim's bosses gives Eitr for good the first time a character beats it, with the light and sound of a Rune Arc used, in blue.
    /// (Told by the kills Valheim saves with the character: its achievement for the boss is given at the same moment, but never with mods installed.)
    /// </summary>
    internal sealed class BossEitr : MonoBehaviour
    {
        /// <summary>Those with an achievement, by the names their kills are counted under.</summary>
        private static readonly string[] Bosses =
        {
            "$enemy_eikthyr", "$enemy_gdking", "$enemy_bonemass", "$enemy_dragon", "$enemy_goblinking", "$enemy_seekerqueen", "$enemy_fader", "$enemy_frozenking_p3",
        };

        // The arc in the raised hand, its burst, and the light that flows into the body.
        private const int Raised = 304573, Burst = 304570, Flows = 304571, UseSound = 304570, BurstSound = 806975, FlowSound = 806976;
        /// <summary>Seconds from the boss's death to the arc, and from there to its burst (frames 5 to 69 of the animation).</summary>
        private const float Wait = 3f, Until = 64f / 30f;

        /// <summary>On the Game, gone with it: a character left before its reward was shown has it the next time.</summary>
        private static BossEitr _here;
        private int _due;

        public static void Apply(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Method(typeof(PlayerProfile), "IncrementStatEnemy"), postfix: new HarmonyMethod(typeof(BossEitr), nameof(Killed)));
            }
            catch (Exception e)
            {
                Plugin.Report("patch: the Eitr for bosses failed: " + e.Message);
            }
        }

        /// <summary>What the bosses this character has beaten give, but for those about to be shown.</summary>
        public static float Gained => Game.instance?.GetPlayerProfile() is PlayerProfile p
            ? Mathf.Max(0, Bosses.Count(b => Kills(p, b) > 0f) - (_here != null ? _here._due : 0)) * Settings.EitrPerBoss.Value : 0f;

        private static float Kills(PlayerProfile p, string enemy) => p.m_playerStats[0].m_enemyStats[0].TryGetValue(enemy, out float n) ? n : 0f;

        private static void Killed(PlayerProfile __instance, string name, float amount)
        {
            if (!Settings.On || Settings.EitrPerBoss.Value <= 0f || Array.IndexOf(Bosses, name) < 0 || Kills(__instance, name) > amount || Game.instance == null || __instance != Game.instance.GetPlayerProfile())
            {
                return;
            }
            if (_here == null)
            {
                _here = Game.instance.gameObject.AddComponent<BossEitr>();
            }
            if (_here._due++ == 0)
            {
                _here.StartCoroutine(_here.Give());
            }
        }

        private IEnumerator Give()
        {
            for (; _due > 0; _due--)
            {
                float at = Time.time + Wait;
                foreach (int _ in Controller.SpellLook.Prepare(Raised, Burst, Flows))
                {
                    yield return null;
                }
                while (Time.time < at || Player.m_localPlayer == null || Player.m_localPlayer.IsDead())
                {
                    yield return null;
                }
                Player p = Player.m_localPlayer;
                ErSounds.PlayEffect(p, UseSound);
                Show(p, Raised, 2.1f, Until);
                yield return new WaitForSeconds(Until);
                if (p != null)
                {
                    ErSounds.PlayEffect(p, BurstSound, keep: 4f);
                    ErSounds.PlayEffect(p, FlowSound, keep: 4f);
                    Show(p, Burst, 2.1f, 6f);
                    Show(p, Flows, 1.1f, 6f);
                }
                // Not over the boss's last words, which take four seconds to fade.
                for (float till = Time.time + 6f; Time.time < till && MessageHud.instance?.m_messageCenterText.canvasRenderer.GetAlpha() > 0.02f;)
                {
                    yield return null;
                }
                MessageHud.instance?.ShowMessage(MessageHud.MessageType.Center, $"You gained {Settings.EitrPerBoss.Value:0.#} Eitr");
                yield return new WaitForSeconds(4f);
            }
        }

        private static void Show(Player p, int effect, float up, float lasts) =>
            Controller.SpellLook.Make(effect, p.transform.position + Vector3.up * up, p.transform.rotation, lasts, blue: true)?.transform.SetParent(p.transform);
    }
}
