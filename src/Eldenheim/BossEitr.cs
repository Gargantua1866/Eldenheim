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
        private int _due, _tried;
        /// <summary>As far as the boss's health bar is seen.</summary>
        private const float Near = 100f;

        public static void Apply(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Method(typeof(PlayerProfile), "IncrementStatEnemy"), postfix: new HarmonyMethod(typeof(BossEitr), nameof(Killed)));
                h.Patch(AccessTools.Method(typeof(Character), "OnDeath"), new HarmonyMethod(typeof(BossEitr), nameof(Falls)));
            }
            catch (Exception e)
            {
                Plugin.Report("patch: the Eitr for bosses failed: " + e.Message);
            }
        }

        /// <summary>What the bosses this character has beaten give, but for those about to be shown.</summary>
        public static float Gained => Game.instance?.GetPlayerProfile() is PlayerProfile p
            ? Mathf.Max(0, Bosses.Count(b => Kills(p, b) > 0f) + (_here != null ? _here._tried - _here._due : 0)) * Settings.EitrPerBoss.Value : 0f;

        private static float Kills(PlayerProfile p, string enemy) => p.m_playerStats[0].m_enemyStats[0].TryGetValue(enemy, out float n) ? n : 0f;

        /// <summary>Whoever is near a boss as it dies has fought it, whatever ended it. (Valheim credits only those with a blow of their own landed on it. Its owner tells the others.)</summary>
        private static void Falls(Character __instance, ZNetView ___m_nview)
        {
            if (!Settings.On || Array.IndexOf(Bosses, __instance.m_name) < 0 || ___m_nview == null || !___m_nview.IsOwner())
            {
                return;
            }
            ZDO boss = ___m_nview.GetZDO();
            foreach (Player p in Player.GetAllPlayers())
            {
                string fought = ZDOVars.s_attackers + p.GetPlayerName();
                if (Vector3.Distance(p.transform.position, __instance.transform.position) < Near && !boss.GetBool(fought))
                {
                    boss.Set(fought, true);
                    boss.Set(ZDOVars.s_attackers, boss.GetInt(ZDOVars.s_attackers) + 1);
                }
            }
        }

        private static void Killed(PlayerProfile __instance, string name, float amount)
        {
            if (!Settings.On || Settings.EitrPerBoss.Value <= 0f || Array.IndexOf(Bosses, name) < 0 || Kills(__instance, name) > amount || Game.instance == null || __instance != Game.instance.GetPlayerProfile())
            {
                return;
            }
            Reward();
        }

        /// <summary>As if a boss were beaten the first time (Settings.BossRewardKey); this Eitr is kept nowhere.</summary>
        public static void Try()
        {
            if (Settings.On && Game.instance != null && Player.m_localPlayer != null)
            {
                Reward();
                _here._tried++;
            }
        }

        private static void Reward()
        {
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
                Show(p, Raised, 2.1f, Until, 60f, 2.5f);
                yield return new WaitForSeconds(Until);
                if (p != null)
                {
                    ErSounds.PlayEffect(p, BurstSound, keep: 4f);
                    ErSounds.PlayEffect(p, FlowSound, keep: 4f);
                    Show(p, Burst, 2.1f, 6f, 6f, 1.5f);
                    Show(p, Flows, 1.1f, 6f, 22f, 2.5f);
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

        // (How bright and thick: by eye in the viewer, by day and by night.)
        private static void Show(Player p, int effect, float up, float lasts, float blue, float thick) =>
            Controller.SpellLook.Make(effect, p.transform.position + Vector3.up * up, p.transform.rotation, lasts, blue, thick)?.transform.SetParent(p.transform);
    }
}
