using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Valheim's part in the spells' looks, over Elden Ring's own effects: where one bursts or strikes, the explosions, bolts, frost, dust and
    /// strokes the skills are drawn with. Drawn by each client for itself (looks alone, silent: the spell's own sounds play).
    /// ESTIMATED colours and sizes.
    /// </summary>
    public partial class SkillFx
    {
        public enum SpellKind { Magic, Fire, Lightning, Holy, Blow, Frost, Crystal, Gravity, Night, Death, Blood, Rot, BlackFlame, Frenzy, RedLightning, IceLightning, Roar }

        private static readonly Color GlintBlue = new Color(0.5f, 1.6f, 2.9f, 1f), HolyGold = new Color(2.6f, 1.9f, 0.8f, 1f), BoltGold = new Color(1f, 0.72f, 0.24f, 1f),
            FrenzyYellow = new Color(3f, 2f, 0.3f, 1f), GhostPale = new Color(1.1f, 1.35f, 1.7f, 1f), NightViolet = new Color(0.8f, 0.55f, 1.9f, 1f);

        /// <summary>What a spell bursts as: its attack's strongest kind (physical, magic, fire, lightning, holy), but for those with a look of their own.</summary>
        public static SpellKind KindOf(int spell, int kind)
        {
            switch (spell)
            {
                case 4361: case 4400: case 4410: case 4420: case 4490: case 7020: case 7021: return SpellKind.Frost;
                case 4060: case 4090: case 4500: case 4510: case 4520: return SpellKind.Crystal;
                case 4700: case 4701: case 4710: case 4720: case 4721: case 2004700: case 2004710: return SpellKind.Gravity;
                case 4600: case 4610: case 4620: case 4660: return SpellKind.Night;
                case 5000: case 5001: case 5010: case 5030: case 5040: case 2006200: case 2006210: case 2007020: case 2007410: return SpellKind.Death;
                case 4900: case 4910: case 2004900: case 2004910: case 6300: case 6310: case 6320: case 2006300: case 7210: return SpellKind.Blood;
                case 7030: case 7031: case 7200: case 7240: case 2007200: case 2007210: return SpellKind.Rot;
                case 6210: case 6220: case 6230: case 6240: case 6250: case 6270: case 7530: return spell == 6220 ? SpellKind.Fire : SpellKind.BlackFlame;
                case 7310: case 7311: case 7320: case 7330: case 2007300: return SpellKind.Frenzy;
                case 6941: case 6970: case 2006910: case 2007010: case 7050: return kind == 2 && spell != 2007010 ? SpellKind.Fire : SpellKind.RedLightning;
                case 6921: return SpellKind.IceLightning;
                case 4110: case 2007420: return SpellKind.Blow;
                case 7090: case 2006800: return SpellKind.Roar;
            }
            return kind == 1 ? SpellKind.Magic : kind == 2 ? SpellKind.Fire : kind == 3 ? SpellKind.Lightning : kind == 4 ? SpellKind.Holy : SpellKind.Blow;
        }

        /// <summary>A small shot striking.</summary>
        public static void SpellStrikes(SpellKind of, Vector3 at)
        {
            void Strike(Color colour)
            {
                GameObject hit = Visual("fx_himminafl_hit", at);
                TintAll(hit, colour);
                foreach (ParticleSystem ps in hit != null ? hit.GetComponentsInChildren<ParticleSystem>() : new ParticleSystem[0])
                {
                    // (Its sparks lie there alight for four seconds: five spears' worth lit the ground.)
                    ParticleSystem.MainModule main = ps.main;
                    main.startLifetimeMultiplier = Mathf.Min(main.startLifetimeMultiplier, 0.5f);
                }
            }
            switch (of)
            {
                case SpellKind.Fire: FlameBurst(at, Vector3.up, 0.07f); break;
                case SpellKind.BlackFlame: FlameBurst(at, Vector3.up, 0.09f, true); break;
                case SpellKind.Blood: Visual(Combat.BloodMist, at); break;
                case SpellKind.Lightning: Strike(BoltGold); break;
                case SpellKind.RedLightning: Strike(RedLightning); break;
                case SpellKind.IceLightning: Strike(PaleLightning); break;
                case SpellKind.Frost:
                case SpellKind.Crystal: Copy("fx_iceshard_hit", at, false, null, "smoke", "sfx"); break;
                case SpellKind.Blow:
                case SpellKind.Roar: Dust(at, 0.5f, 10); break;
                default: StarBurst(at, 0.35f, ColourOf(of)); break;
            }
        }

        private static Color ColourOf(SpellKind of) =>
            of == SpellKind.Holy ? HolyGold : of == SpellKind.Gravity ? Gravity : of == SpellKind.Night ? NightViolet : of == SpellKind.Death ? GhostPale : of == SpellKind.Frenzy ? FrenzyYellow
            : of == SpellKind.Rot ? new Color(2.4f, 0.7f, 0.5f, 1f) : GlintBlue;

        /// <summary>A spell going off over this far. sphere: how much is seen of the sphere of light round it, 0 none.</summary>
        public static void SpellBursts(SpellKind of, Vector3 at, float radius, float sphere = 1f)
        {
            Vector3 ground = Combat.GroundAt(at + Vector3.up) + Vector3.up * 0.05f;
            bool low = at.y - ground.y < 1.2f;
            void Bolt(Color colour)
            {
                GameObject bolt = Copy("fx_himminafl_aoe", low ? ground : at, false, null, "sfx_shockwave (1)", low ? "" : "poff_ring");
                TintAll(bolt, colour);
                OneBolt(bolt);
                Object.Destroy(bolt, 3f);
            }
            switch (of)
            {
                case SpellKind.Fire:
                    Explosion(at, radius, new Color(2.8f, 1.2f, 0.3f, 1f), new Color(0.14f, 0.11f, 0.1f, 0.4f), false, sphere);
                    FlameBurst(at, Vector3.up, 0.12f);
                    break;
                case SpellKind.BlackFlame:
                    Explosion(at, radius, new Color(2.2f, 2.15f, 2.1f, 1f), new Color(0.015f, 0.01f, 0.012f, 0.75f), false, 0f);
                    FlameBurst(at, Vector3.up, 0.16f, true);
                    break;
                case SpellKind.Frenzy:
                    Explosion(at, radius, FrenzyYellow, new Color(0.5f, 0.32f, 0.05f, 0.35f), false, 0f);
                    break;
                case SpellKind.Magic:
                    if (radius >= 2f)
                    {
                        Explosion(at, radius, GlintBlue, new Color(0.2f, 0.3f, 0.55f, 0.3f), false, sphere);
                    }
                    MagicBurst(at, Mathf.Min(radius * 0.6f, 2.5f), sphere);
                    break;
                case SpellKind.Death:
                    Explosion(at, radius, GhostPale, new Color(0.1f, 0.12f, 0.16f, 0.45f), false, sphere);
                    break;
                case SpellKind.Night:
                    WindShell.Make(at, radius, NightViolet, 22, 0.4f);
                    StarBurst(at, radius * 0.4f, NightViolet);
                    break;
                case SpellKind.Gravity:
                    if (low)
                    {
                        GroundRing.Make(ground + Vector3.up * RingLift, radius, Purple, 0f, 0.8f, true, motes: true);
                    }
                    Explosion(at, radius * 0.8f, Gravity, new Color(0.12f, 0.08f, 0.18f, 0.35f), false, sphere);
                    Dust(low ? ground : at, radius, 30);
                    if (low)
                    {
                        Visual("vfx_RockDestroyed", ground);
                    }
                    break;
                case SpellKind.Frost:
                    FrostBurst(at, radius * 0.75f, 0.55f);
                    break;
                case SpellKind.Crystal:
                    Copy("fx_iceshard_hit", at, false, null, "smoke", "sfx");
                    MagicBurst(at, radius * 0.5f);
                    break;
                case SpellKind.Holy:
                    if (radius >= 2.5f && low)
                    {
                        GoldBurst(at, radius, false);
                    }
                    else
                    {
                        WindShell.Make(at, radius, HolyGold, 18, 0.4f);
                        StarBurst(at, radius * 0.5f, HolyGold);
                    }
                    break;
                case SpellKind.Lightning: Bolt(BoltGold); break;
                case SpellKind.RedLightning: Bolt(RedLightning); break;
                case SpellKind.IceLightning:
                    Bolt(PaleLightning);
                    FrostBurst(at, radius * 0.75f, 0.5f);
                    break;
                case SpellKind.Blood:
                    Explosion(at, radius, new Color(2.4f, 0.25f, 0.12f, 1f), new Color(0.2f, 0.01f, 0.01f, 0.5f), false, sphere);
                    Visual(Combat.BloodMist, at);
                    break;
                case SpellKind.Rot:
                    Bloom(at, radius);
                    break;
                case SpellKind.Roar:
                    RoarWave(at, Mathf.Min(radius, 6f));
                    break;
                case SpellKind.Blow:
                    if (sphere > 0f)
                    {
                        WindShell.Make(at, radius, new Color(1.25f, 1.2f, 1.1f, 0.7f), 18, 0.35f);
                    }
                    Dust(low ? ground : at, radius, 40);
                    if (low)
                    {
                        Visual("vfx_RockDestroyed", ground);
                    }
                    break;
            }
        }

        /// <summary>A flat crescent of glintstone's blue, this fast and for so long, as wide on its way as what it strikes with (by its rows 1.2 m, then 2.5, then 3.2).</summary>
        public static void SpellArc(Vector3 at, Vector3 way, float speed, float lasts)
        {
            Slash arc = MoonlightCut;
            (arc.Size, arc.Grows, arc.Deep, arc.EdgeWidth, arc.Roll) = (1.2f, 2.6f, 0.9f, 0.08f, 0f);
            Shot.Cut(at, way, (_, __) => false, speed, speed * lasts, arc, true, new Color(0.6f, 1.2f, 2f));
        }

        /// <summary>One claw mark of Beast Claw's, or of Gurranq's: Regal Beastclaw's, tearing up the ground this far.</summary>
        public static void SpellClaw(Vector3 at, Vector3 way, float roll, float size, float far)
        {
            Slash mark = ClawCut;
            mark.Size *= size * Random.Range(0.85f, 1.15f);
            mark.Roll = 90f + roll;
            Shot.Cut(Combat.GroundAt(at + Vector3.up) + Vector3.up * 0.8f, way, (_, __) => false, 22f, far, mark, true, null).TearsGround();
        }

        /// <summary>A cloud that stays: Blobs' fog through it, the poison ones' or the frost ones', as Poisonous Mist's and Chilling Mist's.</summary>
        public static void SpellMist(bool poison, Vector3 at, float seconds, Color? tint, float size)
        {
            GameObject fog = Fog(poison ? "vfx_blob_attack" : "vfx_blob_frost_attack", Combat.GroundAt(at + Vector3.up), seconds);
            if (fog != null && tint.HasValue)
            {
                fog.transform.localScale *= size;
                Whiten(fog);
                TintAll(fog, tint.Value);
            }
        }
    }
}
