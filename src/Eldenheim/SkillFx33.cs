using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// Round 33's skills' looks: the roars' waves and the buff's red lines, the wind and frost shots, the moonlight
    /// crescents, the Valkyrie's wings, Krom's ghost, Rosus's skeletons, the phalanxes, the pool of lava, the beams and
    /// tornadoes. ESTIMATED sizes, colours and times throughout (from the skills' GIFs and wiki pages).
    /// </summary>
    public partial class SkillFx
    {
        /// <summary>The moonlight's blue (Moonlight Greatsword's waves) and frost's pale trail; glintstone's cyan.</summary>
        public static readonly Color MoonBlue = new Color(0.9f, 1.8f, 3.2f, 1f), FrostTrail = new Color(1.6f, 2.2f, 2.8f, 1f),
                                     Glintstone = new Color(0.35f, 1.6f, 3.2f, 1f), Pink = new Color(2.8f, 0.6f, 1.2f, 0.95f),
                                     RedGlow = new Color(2.8f, 0.25f, 0.15f, 0.95f),
                                     RedLightning = new Color(1f, 0.12f, 0.08f, 1f), PaleLightning = new Color(0.85f, 0.94f, 1f, 1f);

        /// <summary>The flying slashes, each after its GIF.</summary>
        private static readonly Slash
            // A tall curtain of wind, its streaks upright with it.
            VacuumCut = new Slash { Size = 2.3f, Deep = 1.5f, Spread = 0.3f, Roll = 90f, Edge = new Color(1.9f, 1.95f, 2.1f, 0.9f), EdgeWidth = 0.07f, Sheet = new Color(1.2f, 1.22f, 1.3f, 0.6f) },
            // A jagged blade of light, narrow, low.
            SolitaryCut = new Slash { Size = 2f, Deep = 0.7f, Spread = 0.3f, Roll = 90f, Edge = new Color(2.4f, 2.5f, 2.7f, 1f), EdgeWidth = 0.13f, Sheet = new Color(1.5f, 1.55f, 1.7f, 0.75f), Feather = true, Jagged = 0.22f },
            // A thin line of light, very wide; upright, a thin edge with a blue mist behind it.
            TransientLight = new Slash { Size = 4.4f, Deep = 0.7f, Spread = 0.2f, Roll = 0f, Edge = new Color(1.1f, 2.1f, 3.4f, 1f), EdgeWidth = 0.06f, Sheet = new Color(0.5f, 1f, 1.9f, 0.4f), Feather = true },
            TransientHeavy = new Slash { Size = 3.5f, Deep = 1.5f, Spread = 0.3f, Roll = 90f, Edge = new Color(1.1f, 2.1f, 3.4f, 1f), EdgeWidth = 0.07f, Sheet = new Color(0.45f, 0.9f, 1.7f, 0.5f) },
            // Bright arcs, feathered back.
            MoonfireCut = new Slash { Size = 2.2f, Deep = 1.2f, Spread = 0.25f, Edge = new Color(1.5f, 2.3f, 3.4f, 1f), EdgeWidth = 0.1f, Sheet = new Color(0.8f, 1.4f, 2.3f, 0.65f), Feather = true },
            DragonCut = new Slash { Size = 2.1f, Deep = 1f, Spread = 0.28f, Roll = 90f, Edge = new Color(2.9f, 0.8f, 1.2f, 1f), EdgeWidth = 0.07f, Sheet = new Color(1.9f, 0.4f, 0.7f, 0.55f), Feather = true },
            ClawCut = new Slash { Size = 1.9f, Deep = 0.45f, Spread = 0.3f, Roll = 90f, Edge = new Color(1.9f, 1.9f, 1.95f, 0.9f), EdgeWidth = 0.08f, Sheet = new Color(1.3f, 1.28f, 1.22f, 0.6f) };

        /// <summary>Moonlight Greatsword's wave: a wide, pale sheet, see-through.</summary>
        public static readonly Slash MoonlightCut = new Slash { Size = 2.2f, Deep = 1.6f, Spread = 0.3f, Edge = new Color(1.3f, 2f, 3f, 0.9f), EdgeWidth = 0.05f, Sheet = new Color(0.7f, 1.2f, 1.9f, 0.55f) };

        /// <summary>A round-33 skill's swing trail colour (HDR), null for its element's or the weapon's.</summary>
        public static Color? Tint33(string skill)
        {
            switch (skill)
            {
                case "Wolf's Assault": return new Color(1.4f, 2.5f, 3.6f, 1f);
                case "Prelate's Charge": return Combat.ElementColour(Combat.Element.Fire);
                case "Ruinous Ghostflame": return Combat.ElementColour(Combat.Element.BlackFire);
                case "Carian Sovereignty":
                case Settings.StaffSkill:
                case "Transient Moonlight":
                case "Moon-and-Fire Stance":
                case "Moonlight Greatsword": return MoonBlue;
                case "Dragonwound Slash": return Pink;
                case "Devonia's Vortex": return new Color(2.6f, 2.1f, 1f, 1f);
                case "Eochaid's Dancing Blade": return RedGlow;
                case "Troll's Roar": return new Color(2.2f, 2.15f, 2f, 1f);
                case "Aspects of the Crucible: Wings": return new Color(2.4f, 1.8f, 0.7f, 1f);
                case "Spinning Gravity Thrust": return PurpleGlow;
                default: return null;
            }
        }

        /// <summary>A glow on the blade while the skill plays (Dragonwound's aura, Eochaid's red, the gravity's violet).</summary>
        private static Color? GlowTint33(string skill)
        {
            switch (skill)
            {
                case "Spinning Gravity Thrust":
                case "Onyx Lords' Repulsion": return PurpleGlow;
                case "White Light Charge": return WhiteGlow;
                default: return null;
            }
        }

        /// <summary>The weapon's coat while the skill plays (Storm Kick's follow-up, the Prelate's fire).</summary>
        private static Combat.Element Coat33(string skill, AttackKind kind, float f)
        {
            AttackKind part = SimPlayer.AsFirst(kind);
            switch (skill)
            {
                // (As the bolt strikes the raised blade; Combat's own coat carries on from the ground's strike.)
                case "Lightning Slash": return kind == AttackKind.Skill1 && f >= RaiseBolt ? Combat.Element.Lightning : Combat.Element.None;
                case "Storm Kick": return part != AttackKind.Skill1 ? Combat.Element.Lightning : Combat.Element.None;
                case "Prelate's Charge": return Combat.Element.Fire;
                // Till it comes up out of the ground, the lava with it.
                case "Eruption": return f < EruptionUp ? Combat.Element.Fire : Combat.Element.None;
                // (From just after its sound.)
                case "Poison Moth Flight": return f >= MothFrom ? Combat.Element.Poison : Combat.Element.None;
                // Red lightning on the raised weapon through the wind-up, gone before the bolt comes down.
                case "Flower Dragonbolt":
                    return (part == AttackKind.Skill1 ? f >= 9f && f < 46f : part == AttackKind.SkillRelease && f < 10f) ? Combat.Element.RedLightning : Combat.Element.None;
                case "Ancient Lightning Spear": return Combat.Element.RedLightning;
                // Its pink fire while it winds up.
                case "Dragonwound Slash": return f < (part == AttackKind.Skill1 ? 45f : 12f) ? Combat.Element.PinkFire : Combat.Element.None;
                // Hot from the forge till it comes up out of the ground.
                case "Smithing Art Spears": return f < SpearsUp ? Combat.Element.Forge : Combat.Element.None;
                // Alight, as Dyrnwyn, from its thrust into the ground on.
                case "Surge of Faith": return part != AttackKind.Skill1 || f >= 24f ? Combat.Element.Fire : Combat.Element.None;
                case "Wolf's Assault": return Combat.Element.Rime;
                // The stance and the beam's charge glintstone's; the flame's, fire.
                case "Night-and-Flame Stance": return kind == AttackKind.SkillHeavy ? (f < 50f ? Combat.Element.Fire : Combat.Element.None) : f < 80f ? Combat.Element.Glint : Combat.Element.None;
                default: return Combat.Element.None;
            }
        }

        private const float MothFrom = 20f;

        /// <summary>Eruption's weapon is in the ground by its first blow's end, and comes up out of it with its second.</summary>
        private const float EruptionLands = 37f, EruptionUp = 64f;
        /// <summary>Its explosion there, of Flare's size.</summary>
        private const float EruptionBurst = 0.45f;

        /// <summary>Smithing Art's spears come up as the weapon is pulled out of the ground; Horn Calling's horns as it is pushed in the second time.</summary>
        public const float SpearsUp = 60f, HornsUp = 51f;

        /// <summary>The buff roars' roar (their FFX's frame), with no blow: War Cry, Braggart's Roar, Barbaric Roar.</summary>
        private static float RoarFrame(string skill) =>
            skill == "War Cry" || skill == "Barbaric Roar" ? 17f : skill == "Braggart's Roar" ? 44f : -1f;

        private void Started33(ActionId id, string skill)
        {
            switch (skill)
            {
                case "Moon-and-Fire Stance" when id.Kind == AttackKind.SkillHeavy:
                    // Red and orange flame whirling round the player as it spins.
                    Tornado.Make(Combat.GroundAt(_body.position + Vector3.up), _body, Tornado.Fire, 3.2f, 1.9f);
                    break;
                case "Rosus's Summons":
                    StartSkeletons();
                    break;
            }
        }

        /// <summary>A round-33 skill's hit window opening (or its frame bullet's), paid in full: its shots and blasts.</summary>
        private void Window33(SimPlayer p, string skill, Hit[] hits, int i, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot,
                              Combat.Blade right, Vector3? aim)
        {
            Hit h = hits[i];
            bool bullet = h.Throw == 3;
            AttackKind part = SimPlayer.AsFirst(p.Act.Id.Kind);
            Vector3 chest = _body.position + Vector3.up * 1.2f;
            Vector3 dir = AimFrom(chest, aim);
            Vector3 tip = Tip(right) + Vector3.up * RingLift;
            System.Func<Collider, Vector3, bool> strike = shoot?.Invoke(h, 1f);
            bool first = System.Array.FindIndex(hits, o => o.Throw == 3) == i;
            switch (skill)
            {
                case "Beast's Roar" when bullet:
                    RoarWave(chest + _body.forward * 0.5f, 1.1f);
                    Shot.Howl(chest + _body.forward * 1f - Vector3.up * 0.2f, dir, strike, 30f, 22f, 1.4f);
                    break;
                case "Troll's Roar" when bullet:
                    RoarWave(chest, 4f);
                    break;
                case "Hoarah Loux's Earthshaker" when bullet:
                    if (part == AttackKind.Skill1 && h.From < 60f)
                    {
                        RoarWave(chest + Vector3.up * 0.4f, 3f);
                    }
                    else
                    {
                        EarthBurst(Combat.UnderTorso(_body) + Vector3.up * RingLift, part == AttackKind.Skill2 ? 4f : Combat.QuakeRadius);
                    }
                    break;
                case "Divine Beast Frost Stomp" when bullet:
                    FrostFan(FrostRows(p.Act.Id.Kind));
                    break;
                case "The Poison Flower Blooms Twice" when bullet:
                    // Round the feet as they land.
                    Bloom(_body.position, 2.2f);
                    Sound(_body.position, 2f, "sfx_blob_attack");
                    break;
                case "Carian Sovereignty" when bullet:
                    MagicWave();
                    break;
                case "Dragonwound Slash" when bullet:
                    Shot.Cut(chest, dir, strike, 30f, 14f, DragonCut, true, Pink);
                    PinkTrail(_body.position + Vector3.up, dir, 13f);
                    break;
                case "Moon-and-Fire Stance" when part != AttackKind.SkillHeavy && h.Throw == 0:
                    // Glintstone waves off each swing, short, stopping at the first they strike: the first two rolled to the left, the next
                    // two flat, the last upright.
                {
                    Slash wave = MoonfireCut;
                    wave.Roll = part == AttackKind.SkillLight ? 30f : part == AttackKind.Skill2 ? 0f : 90f;
                    Shot.Cut(chest - Vector3.up * 0.1f, dir, strike, 26f, 8f, wave, false, Glintstone);
                    SoftFlash.Make(chest + _body.forward * 0.8f, new Vector2(3.2f, 0.2f), new Color(1.2f, 1.9f, 3f, 0.7f), 0.2f);
                    break;
                }
                case "Devonia's Vortex" when bullet:
                {
                    GoldBurst(_body.position + _body.forward * 1.5f, part == AttackKind.Skill1 ? 4.5f : 3.5f);
                    break;
                }
                case "White Light Charge" when bullet:
                {
                    Vector3 at = Combat.GroundAt(_body.position + _body.forward * 1.5f + Vector3.up) + Vector3.up * 0.6f;
                    Explosion(at, 3.5f, new Color(2.8f, 2.6f, 2.2f, 1f), new Color(1f, 0.95f, 0.85f, 0.35f));
                    GameObject burst = Copy("fx_himminafl_aoe", at, false, null, "sfx_shockwave (1)");
                    TintAll(burst, Color.white);
                    OneBolt(burst);
                    break;
                }
                case "Smithing Art Spears":
                    if (bullet)
                    {
                        Spears(tip);
                    }
                    break;
                case "Horn Calling" when bullet:
                    HornThicket.Make(Combat.GroundAt(Target != null && !Target.IsDead() ? Target.GetCenterPoint() : _body.position + _body.forward * Combat.HornsAhead + Vector3.up), _body.forward);
                    break;
                case "Flower Dragonbolt" when bullet:
                {
                    Vector3 onto = Combat.GroundAt(Target != null && !Target.IsDead() ? Target.GetCenterPoint()
                                                   : _body.position + _body.forward * Combat.ThunderboltAhead + Vector3.up);
                    RedBolts(onto, part == AttackKind.Skill1 ? 5 : 3);
                    Shared(onto, "fx_redlightning_burst");
                    break;
                }
                case "Solitary Moon Slash" when bullet:
                    Shot.Cut(chest - Vector3.up * 0.2f, dir, strike, 32f, 9f, SolitaryCut, true, null);
                    StarBurst(right != null && right.Valid ? Vector3.Lerp(right.A, right.B, 0.6f) : chest + _body.forward, 1.3f, new Color(1.7f, 1.75f, 1.9f));
                    break;
                case "Glintstone Dart" when bullet:
                {
                    // Charged: a larger dart, stopping at the first it strikes; quick, through them.
                    bool charged = part == AttackKind.Skill1;
                    Vector3 from = chest + _body.forward * 0.7f;
                    Shot.Prefab("staff_iceshard_projectile", from, AimFrom(from, aim), 30f, charged ? 28f : 20f, charged ? 0.5f : 0.35f,
                                charged ? 1.5f : 1f, !charged, strike, Glintstone);
                    break;
                }
                case "Glintblade Phalanx" when bullet && first:
                    Phalanx.Make(_body, 4, 1f, () => shoot?.Invoke(h, 1f));
                    break;
                case "Tremendous Phalanx" when bullet && first:
                    Phalanx.Make(_body, 3, 2f, () => shoot?.Invoke(h, 2.5f));
                    break;
                case "Eruption":
                    if (bullet)
                    {
                        LavaPool(Combat.GroundAt(tip));
                    }
                    break;
                case "Prelate's Charge" when bullet:
                    FlameBurst(_body.position + Vector3.up * 0.6f + _body.forward * 0.8f, _body.forward, 0.35f);
                    break;
                case "Surge of Faith" when bullet:
                {
                    // Out of the top of the weapon: a great blast (Combat strikes all round the player with it), then fire thrown up that rains down.
                    Vector3 from = right != null && right.Valid ? (right.B.y > right.A.y ? right.B : right.A) : chest + Vector3.up;
                    if (first)
                    {
                        SurgeBlast(from);
                        break;
                    }
                    if (hits[i - 1].From < h.From || hits[i - 1].Throw == 3 && System.Array.FindIndex(hits, o => o.Throw == 3) == i - 1)
                    {
                        // (Each enemy burnt by one of a throw's fireballs: Elden Ring's share one hit list, and a large body met them all.)
                        _rained = new HashSet<GameObject>();
                    }
                    if (hits[i - 1].From < h.From)
                    {
                        FlameBurst(from, Vector3.up, 0.15f);
                        Sound(from, 1.5f, "sfx_firestaff_launch");
                    }
                    // (Two for each of Elden Ring's, its blow shared between them, anywhere round.)
                    var half = new Hit { From = h.From, To = h.To, Mv = h.Mv * 0.5f, GuardDamage = h.GuardDamage * 0.5f, Stop = h.Stop, Radius = h.Radius, Throw = h.Throw };
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 down = _body.position + Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward * Random.Range(1.2f, Combat.SurgeRadius);
                        // So as to come down there this long after.
                        float fall = Random.Range(0.9f, 1.25f);
                        Vector3 way = (down - from) / fall + Vector3.up * (4.9f * fall);
                        bool rock = Random.value < 0.4f;
                        Shot.Lobbed(rock ? "projectile_lavaRock" : "staff_fireball_projectile", from, way, rock ? 0.35f : 0.7f, Once(shoot?.Invoke(half, 1f), _rained));
                    }
                    break;
                }
                case "Poison Moth Flight" when !hits.Skip(i + 1).Any(o => o.Throw != 3):
                {
                    // Out ahead off the weapon.
                    // (Not at its tip: the window opens with the blade still behind.)
                    float out1 = right != null && right.Valid ? (right.B - right.A).magnitude : 1f;
                    Vector3 ahead = _body.position + Vector3.up * 0.9f + _body.forward * (1f + out1);
                    Shared(ahead, "vfx_blob_attack");
                    Moths(ahead);
                    break;
                }
                case "Wolf's Assault" when bullet:
                    // (With the frost Valheim's own blob and dragon's ice burst in.)
                    Shared(Combat.GroundAt(tip), "vfx_blob_frost_attack");
                    Shared(Combat.GroundAt(tip), "vfx_dragon_ice_hit");
                    RimSphere.Make(tip, 3f, new Color(1.6f, 2.2f, 2.8f, 0.8f));
                    FrostBurst(Combat.GroundAt(tip) + Vector3.up * 0.8f, 3f, 1f);
                    break;
                case "Storm Kick" when bullet && part != AttackKind.Skill1:
                {
                    GameObject burst = Copy("fx_himminafl_aoe", Combat.LightningAt(_body, right), false, null);
                    OneBolt(burst);
                    break;
                }
                case "Thunderstorm" when bullet:
                    // Stormcaller's strokes of wind, lightning in them.
                    StormWind(_body.position, Combat.BulletShape(skill, out float storm, out _) ? storm : 2.5f);
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 at = Combat.GroundAt(_body.position + Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward * Random.Range(1.2f, 2.4f) + Vector3.up);
                        GameObject burst = Copy("fx_himminafl_aoe", at, false, null, k > 0 ? new[] { "sfx_shockwave (1)" } : new string[0]);
                        OneBolt(burst);
                    }
                    break;
                case "Transient Moonlight" when bullet:
                {
                    // Light: a wide, flat arc; heavy: an upright one, further.
                    bool heavy = part == AttackKind.SkillHeavy;
                    Shot.Cut(chest + Vector3.up * (heavy ? 0.35f : -0.15f), dir, strike, 30f, heavy ? 13f : 7f, heavy ? TransientHeavy : TransientLight, true, Glintstone);
                    SoftFlash.Make(chest + _body.forward * 0.8f, new Vector2(heavy ? 2.5f : 4.5f, 0.2f), new Color(1.2f, 1.9f, 3f, 0.7f), 0.2f);
                    break;
                }
                case "Zamor Ice Storm" when bullet:
                    Tornado.Make(Combat.GroundAt(_body.position + Vector3.up), null, Tornado.Frost, 3.5f, 1.4f);
                    FrostBurst(Combat.GroundAt(_body.position + Vector3.up) + Vector3.up * 0.5f, 3.5f, 0.45f);
                    break;
                case "Ancient Lightning Spear" when bullet:
                {
                    Vector3 from = chest + _body.forward * 0.8f + Vector3.up * 0.2f;
                    Shot.Bolt(from, AimFrom(from, aim), part == AttackKind.Skill1 ? 60f : 40f, strike, part == AttackKind.Skill1 ? 2.2f : 1.5f);
                    StarBurst(from, part == AttackKind.Skill1 ? 1.4f : 1f, new Color(2.6f, 0.5f, 0.35f));
                    break;
                }
                case "Regal Beastclaw" when bullet:
                    // Five claw marks in a wide fan, tall and curved, tearing the ground up.
                    // (As Elden Ring's, whose bullets share one hit list: each enemy is struck by one of them.)
                    var clawed = new HashSet<GameObject>();
                    for (int k = -2; k <= 2; k++)
                    {
                        Vector3 way = Quaternion.AngleAxis(k * 12f, Vector3.up) * Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
                        Slash mark = ClawCut;
                        mark.Size *= Random.Range(0.85f, 1.15f);
                        mark.Roll = 90f + k * 6f;
                        Shot.Cut(Combat.GroundAt(_body.position + way * 0.8f + Vector3.up) + Vector3.up * 0.8f, way, Once(shoot?.Invoke(h, 1f), clawed), 18f, 10f, mark, true, null).TearsGround();
                    }
                    break;
                case "Onyx Lords' Repulsion" when bullet && first:
                    DarkWave(tip, 6f);
                    break;
                case "I Command Thee, Kneel!" when bullet:
                    Crumble(tip, Combat.CommandRadius, part == AttackKind.Skill2);
                    break;
                case "Night-and-Flame Stance":
                    if (part == AttackKind.SkillLight)
                    {
                        // Out of the weapon, wherever it points.
                        Transform body = _body, hand = _rightAttach;
                        Vector3 blade = _heldB;
                        bool held = _held;
                        System.Func<Vector3> from = () => held && hand != null ? hand.TransformPoint(blade) : body.position + Vector3.up * 1.3f;
                        // Up or down as aimed (at the locked target, else the way the owner looks), as Combat strikes it.
                        float pitch = Mathf.Asin(Mathf.Clamp(AimFrom(from(), aim).y, -1f, 1f)) * Mathf.Rad2Deg;
                        Comet(from, pitch);
                        Beam(from, _body, pitch, Combat.BeamLength, 1.1f);
                    }
                    else
                    {
                        FlameWave();
                    }
                    break;
                case "Ice Lightning Sword" when bullet:
                {
                    // As Lightning Slash's burst where the blade meets the ground: nearly white.
                    GameObject burst = Copy("fx_himminafl_aoe", Combat.LightningAt(_body, right), false, null);
                    TintAll(burst, PaleLightning);
                    OneBolt(burst);
                    break;
                }
            }
        }

        private HashSet<GameObject> _rained = new HashSet<GameObject>();

        /// <summary>A strike that leaves alone whoever is already in the list several shots share.</summary>
        private static System.Func<Collider, Vector3, bool> Once(System.Func<Collider, Vector3, bool> strike, HashSet<GameObject> struck)
        {
            if (strike == null)
            {
                return null;
            }
            return (c, at) =>
            {
                GameObject go = Projectile.FindHitObject(c);
                if (struck.Contains(go) || !strike(c, at))
                {
                    return false;
                }
                struck.Add(go);
                return true;
            };
        }

        /// <summary>Each frame: the buffs' and the skills' continuing looks.</summary>
        private void Update33(SimPlayer p, string skill, bool full, float f, float from, Combat.Blade right,
                              System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot)
        {
            RoarLines(p != null && p.RoarLeft > 0f && p.RoarDamage > 1f);
            AttackKind part = full ? SimPlayer.AsFirst(p.Act.Id.Kind) : AttackKind.Light1;
            float roar = full ? RoarFrame(skill) : -1f;
            if (roar >= 0f && part == AttackKind.Skill1 && from < roar && f >= roar)
            {
                RoarWave(_body.position + Vector3.up * 1.4f + _body.forward * 0.3f, Combat.BuffRoar);
            }
            if (full)
            {
                Voice(skill, part, from, f);
            }
            ShoutHaze(full && skill == "Hoarah Loux's Earthshaker" && part == AttackKind.Skill1 && f >= 8f && f < 40f);
            WingsOn(full && skill == "Aspects of the Crucible: Wings" && f < WingsTo);
            _wingsF = f;
            bool gravity = full && skill == "Spinning Gravity Thrust";
            // (From its lift to the end of its follow-up.)
            GravityLift(gravity && f < (part == AttackKind.Skill1 ? 112f : 60f));
            _swirling = gravity && f < (part == AttackKind.Skill1 ? 80f : 42f);
            // (The blade is last frame's here: kept against the hand, for the looks placed after the pose.)
            _held = right != null && right.Valid && _rightAttach != null;
            _arcsOn = full && skill == "Flower Dragonbolt" && Coat33(skill, p.Act.Id.Kind, f) == Combat.Element.RedLightning;
            if (_held)
            {
                // (Its ends are last frame's, the hand already this one's: measured against each other they came out beside the blade.)
                bool rigid = right.Attach == _rightAttach;
                _heldA = rigid ? right.HeldA : _rightAttach.InverseTransformPoint(right.A);
                _heldB = rigid ? right.HeldB : _rightAttach.InverseTransformPoint(right.B);
                Combat.Blade edge = Edged(right, _edgeRight);
                _edgeA = edge == right ? _heldA : _rightAttach.InverseTransformPoint(edge.A);
                _edgeB = edge == right ? _heldB : _rightAttach.InverseTransformPoint(edge.B);
            }
            string acted = p != null && p.State == StateKind.Act ? Combat.SkillName(p) : null;
            _float = acted != null ? Floats(p) : Floating.None;
            _floatItem = right?.Item;
            RedBear(p, skill, full, f);
            HornCoat(full && skill == "Horn Calling" && f >= 4f && f < 92f, right);
            float flare = part == AttackKind.Skill1 ? 40f : 3f;
            if (full && skill == "Flower Dragonbolt" && from < flare && f >= flare && right != null && right.Valid)
            {
                // The lightning on the weapon flares up as it is thrust skyward.
                Copy("fx_redlightning_burst", Vector3.Lerp(right.A, right.B, 0.7f), false, null, "smoke", "sfx");
            }
            if (full && skill == "Ancient Lightning Spear")
            {
                LightningSpear(part, from, f);
            }
            Hit thrown = full && skill == "Ancient Lightning Spear" ? p.Act.Id.Def().Hits.FirstOrDefault(h => h.Throw == 3) : null;
            _spearOn = thrown != null && f >= (part == AttackKind.Skill1 ? SpearStorm : 2f) && f < thrown.From;
            _pinkOn = full && skill == "Dragonwound Slash" && Coat33(skill, p.Act.Id.Kind, f) == Combat.Element.PinkFire;
            _needleOn = full && skill == "The Poison Flower Blooms Twice" && f >= NeedleFrom && f < NeedleTo;
            _kromOf = full && skill == "Carian Sovereignty" ? p : null;
            _kromF = f;
            if (full && skill == "Eruption" && from < EruptionLands && f >= EruptionLands && right != null && right.Valid)
            {
                // The weapon into the ground: Flare, O Serpent's explosion, smaller.
                FlareBurst(Combat.GroundAt(right.B + Vector3.up), EruptionBurst);
            }
            if (full && skill == "Moon-and-Fire Stance" && p.Act.Id.Kind == AttackKind.SkillHeavy)
            {
                FirePillars(from, f);
            }
            PalmBlastGathers(full && skill == "Palm Blast" ? p : null, f);
            NightAndFlame(full && skill == "Night-and-Flame Stance" ? p.Act.Id.Kind : AttackKind.Light1, from, f, right);
            if (full && skill == "Horn Calling" && from < HornMarks && f >= HornMarks)
            {
                HornLights();
            }
            PrelateTrail(full && skill == "Prelate's Charge" && part != AttackKind.Skill1);
            Skeletons(p, full && skill == "Rosus's Summons", f, from, right, shoot);
            // Ice Lightning Sword: as Lightning Slash's, a bolt onto the raised blade (nearly white) between its blows.
            if (full && skill == "Ice Lightning Sword" && part == AttackKind.Skill1 && from < IceBoltFrame && f >= IceBoltFrame && right != null && right.Valid)
            {
                GameObject bolt = Visual("fx_himminafl_aoe", right.B, "lightning", "Point light (1)", "sfx_shockwave (1)");
                TintAll(bolt, PaleLightning);
                OneBolt(bolt);
            }
        }

        /// <summary>(As Lightning Slash's.)</summary>
        private const float IceBoltFrame = RaiseBolt;

        public void LateUpdate33()
        {
            PoseSkeletons();
            FlapWings();
            Swirl();
            Needle();
            KromGhost(_kromOf, _kromF);
            // (After Krom's ghost: its blade is this one's too.)
            SpinWeapon(_float, _floatItem, Combat.SkillName(_sim));
            if (_sim != null)
            {
                NockArrow(_sim);
            }
            PoseBear();
            PoseOnBlade();
        }

        // --- The roars --------------------------------------------------------------------------

        public static void Dust(Vector3 at, float radius, int count)
        {
            var go = new GameObject("EldenheimDust");
            go.transform.position = at;
            ParticleSystem ps = Particles(go.transform, "Dust", new Color(0.62f, 0.55f, 0.45f, 0.55f), 0.7f, 1.1f, 0f);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.5f, radius * 3f);
            main.gravityModifier = -0.05f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            // Outward along the ground, a little up.
            shape.angle = 82f;
            shape.radius = 0.3f;
            ps.transform.localRotation = Quaternion.LookRotation(Vector3.up);
            ParticleSystem.LimitVelocityOverLifetimeModule drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 3f;
            ParticleSystem.EmissionModule e = ps.emission;
            e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));
            ps.Play();
            Object.Destroy(go, 2f);
        }

        private ParticleSystem _roarLines;

        /// <summary>While a roar's buff lasts: thin red lines rising off the torso.</summary>
        private void RoarLines(bool on)
        {
            if (_roarLines == null)
            {
                if (!on)
                {
                    return;
                }
                Transform spine = PosedBone("Spine1");
                _roarLines = Particles(spine ?? _body, "EldenheimRoarLines", new Color(3f, 0.15f, 0.1f, 1f), 0.05f, 0.5f, 0f);
                ParticleSystem.MainModule main = _roarLines.main;
                main.startSpeed = 0f;
                main.gravityModifier = -0.12f;
                ParticleSystem.ShapeModule shape = _roarLines.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.4f, 0.45f, 0.3f);
                ParticleSystem.VelocityOverLifetimeModule v = _roarLines.velocityOverLifetime;
                v.enabled = true;
                v.space = ParticleSystemSimulationSpace.World;
                v.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                v.y = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
                v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var r = _roarLines.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.25f;
                r.lengthScale = 3f;
            }
            ParticleSystem.EmissionModule e = _roarLines.emission;
            e.rateOverTime = on ? 45f : 0f;
        }

        // --- Explosions, flames, lava --------------------------------------------------------------

        /// <summary>An explosion: a sphere of the fire's colour, a burst of flame and one of smoke.</summary>
        public static void Explosion(Vector3 at, float radius, Color fire, Color smoke, bool loud = true)
        {
            RimSphere.Make(at, radius, new Color(fire.r, fire.g, fire.b, 0.5f));
            var go = new GameObject("EldenheimExplosion");
            go.transform.position = at;
            foreach ((string name, Color c, float size, float speed) in new[] { ("Smoke", smoke, 1.1f, radius * 1.4f), ("Fire", fire, 0.7f, radius * 2.2f) })
            {
                ParticleSystem ps = Particles(go.transform, name, c, size, name == "Smoke" ? 1.3f : 0.5f, 0f);
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = ps.main;
                main.loop = false;
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
                main.gravityModifier = name == "Smoke" ? -0.15f : 0f;
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.3f;
                ParticleSystem.LimitVelocityOverLifetimeModule drag = ps.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.drag = 4f;
                ParticleSystem.EmissionModule e = ps.emission;
                e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(name == "Smoke" ? 40 : 70)) });
                ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
                grow.enabled = true;
                grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2.2f));
                ps.Play();
            }
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.type = LightType.Point;
            light.color = new Color(fire.r, fire.g, fire.b) / Mathf.Max(fire.r, fire.g, fire.b);
            light.range = radius * 3f;
            light.intensity = 4f;
            Flare.Make(go.transform.GetChild(1).GetComponent<ParticleSystem>(), light, 0.1f, 2f);
            if (loud)
            {
                Sound(at, 3f, "fx_fireball_staff_explosion");
            }
        }

        /// <summary>A short burst of flame (the Prelate's surge), its light. black: the black flame's.</summary>
        public static void FlameBurst(Vector3 at, Vector3 forward, float emit, bool black = false)
        {
            ParticleSystem fire = TorchFire("EldenheimFlameBurst");
            if (fire == null)
            {
                return;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSizeMultiplier *= 2f;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.angle = 50f;
            shape.radius = 0.5f;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 900f;
            if (black)
            {
                Whiten(fire.gameObject);
                HalfBlack(fire);
            }
            fire.transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward + Vector3.up * 0.4f));
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(fire.transform, false);
            light.type = LightType.Point;
            light.color = black ? Color.white : new Color(1f, 0.55f, 0.15f);
            light.range = 6f;
            light.intensity = 3f;
            fire.Play(true);
            Flare.Make(fire, light, emit, 1f);
        }

        /// <summary>
        /// Moon-and-Fire's finish: pillars of fire standing up round the player one after another, each its own height, the first just before
        /// they strike. (Which way, how far, frames after the first, height.)
        /// </summary>
        private static readonly (float Round, float Far, float After, float Tall)[] Pillars =
        {
            (-70f, 3.1f, 0f, 1.25f), (80f, 2.9f, 2f, 0.9f), (170f, 3.2f, 5f, 1.5f), (20f, 3.3f, 7f, 0.65f), (-130f, 2.7f, 10f, 1.05f), (125f, 3.4f, 13f, 1.35f), (-25f, 3f, 16f, 0.8f),
            (55f, 2.3f, 20f, 1.15f),
        };
        private const float PillarsFrom = Combat.PillarsUp - 4f;

        private void FirePillars(float from, float f)
        {
            foreach (var p in Pillars)
            {
                if (from < PillarsFrom + p.After && f >= PillarsFrom + p.After)
                {
                    FirePillar(Combat.GroundAt(_body.position + Quaternion.AngleAxis(p.Round, Vector3.up) * _body.forward * p.Far + Vector3.up), p.Tall * Random.Range(0.9f, 1.1f));
                }
            }
        }

        private static void FirePillar(Vector3 at, float tall)
        {
            ParticleSystem fire = TorchFire("EldenheimFirePillar");
            if (fire == null)
            {
                return;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f * tall, 8.5f * tall);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
            main.startSizeMultiplier *= 1.25f;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.angle = 4f;
            shape.radius = 0.35f;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 260f + 90f * tall;
            fire.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up));
            Light light = Glimmer(fire.transform, new Color(1f, 0.5f, 0.12f), 6f, 2f);
            light.transform.localPosition = Vector3.forward * (1.5f * tall);
            fire.Play(true);
            Flare.Make(fire, light, 0.5f + 0.35f * tall, 1.7f);
        }

        /// <summary>The Comet Azur beam: a long shaft of blue-white light out of the chest, with a softer glow round it.</summary>
        private static void Beam(System.Func<Vector3> at, Transform body, float pitch, float length, float life)
        {
            Vector3 from = at();
            var go = new GameObject("EldenheimBeam");
            go.transform.SetPositionAndRotation(from, BeamPulse.Way(body, pitch));
            var shafts = new List<Transform>();
            foreach ((float width, Color c) in new[] { (0.35f, new Color(2.2f, 2.6f, 3.2f, 0.9f)), (0.9f, new Color(0.25f, 0.6f, 1.3f, 0.2f)) })
            {
                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(shaft.GetComponent<Collider>());
                shaft.transform.SetParent(go.transform, false);
                // A cylinder runs along its y, 2 long: laid along z.
                shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shaft.transform.localPosition = Vector3.forward * (length * 0.5f);
                shaft.transform.localScale = new Vector3(width, length * 0.5f, width);
                shafts.Add(shaft.transform);
                MeshRenderer r = shaft.GetComponent<MeshRenderer>();
                r.sharedMaterial = shaft.AddComponent<OwnedMaterial>().Material = Unlit(c, false);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (width > 0.5f)
                {
                    continue;
                }
                // Its near end rounded off in a ball of light.
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(ball.GetComponent<Collider>());
                ball.transform.SetParent(go.transform, false);
                ball.transform.localScale = Vector3.one * (width * 1.35f);
                shafts.Add(ball.transform);
                MeshRenderer br = ball.GetComponent<MeshRenderer>();
                br.sharedMaterial = r.sharedMaterial;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            go.AddComponent<BeamPulse>().Set(at, body, pitch, shafts.ToArray());
            ParticleSystem motes = Particles(go.transform, "Motes", new Color(0.35f, 0.65f, 1f, 1f), 0.14f, 0.7f, 2.2f);
            ParticleSystem.MainModule mm = motes.main;
            mm.maxParticles = 1500;
            ParticleSystem.ShapeModule shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.8f, 0.8f, length);
            shape.position = Vector3.forward * (length * 0.5f);
            ParticleSystem.EmissionModule e = motes.emission;
            e.rateOverTime = 900f;
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = Vector3.forward * 2f;
            light.type = LightType.Point;
            light.color = new Color(0.6f, 0.8f, 1f);
            light.range = 10f;
            light.intensity = 3f;
            go.AddComponent<Fade>().Set(life);
            Sound(from, 2f, "sfx_dragon_coldball_launch");
        }

        /// <summary>Eruption's pool of lava: a splash of it, then a glowing pool smoking and spitting embers a few seconds.</summary>
        private static void LavaPool(Vector3 at)
        {
            // A small spout of it (Valheim's lava bomb burst was a house high): flame and embers thrown up.
            FlameBurst(at + Vector3.up * 0.2f, Vector3.up, 0.25f);
            Sound(at, 2f, "fx_fireball_staff_explosion");
            Magma(at, Combat.PoolRadius33, Combat.PoolLast, false);
        }

        /// <summary>The pool of it. Small: one of the many a sorcery throws about, plainer, and a light for each third alone.</summary>
        internal static void Magma(Vector3 at, float radius, float lasts, bool small)
        {
            var go = new GameObject("EldenheimLavaPool");
            go.transform.position = at + Vector3.up * 0.04f;
            // Valheim's own lava, a thick puddle of it over the ground's shape.
            GameObject puddle = new GameObject("Lava");
            puddle.transform.position = at;
            puddle.AddComponent<MeshFilter>().sharedMesh = Puddle(at, radius, lasts, small);
            MeshRenderer r = puddle.AddComponent<MeshRenderer>();
            r.sharedMaterial = Lava();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            puddle.AddComponent<Puddled>().Set(lasts);
            ParticleSystem embers = Particles(go.transform, "Embers", new Color(3f, 1.2f, 0.3f, 1f), 0.08f, 1f, 2f);
            ParticleSystem.ShapeModule shape = embers.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            shape.radius = radius * 0.8f;
            ParticleSystem.MainModule main = embers.main;
            main.gravityModifier = 0.6f;
            ParticleSystem.EmissionModule e = embers.emission;
            e.rateOverTime = small ? 8f : 40f;
            if (small && ++_pools % 3 != 0)
            {
                go.AddComponent<Fade>().Set(lasts);
                return;
            }
            ParticleSystem smoke = Particles(go.transform, "Smoke", new Color(0.15f, 0.12f, 0.1f, 0.35f), 0.9f, 1.6f, 0.4f);
            ParticleSystem.ShapeModule ss = smoke.shape;
            ss.shapeType = ParticleSystemShapeType.Circle;
            ss.rotation = new Vector3(-90f, 0f, 0f);
            ss.radius = radius * 0.7f;
            ParticleSystem.MainModule sm = smoke.main;
            sm.gravityModifier = -0.15f;
            ParticleSystem.EmissionModule se = smoke.emission;
            se.rateOverTime = 12f;
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = Vector3.up * 1.2f;
            light.type = LightType.Point;
            light.color = new Color(1f, 0.45f, 0.1f);
            light.range = 5f;
            light.intensity = 1.1f;
            go.AddComponent<Fade>().Set(lasts);
        }

        private static int _pools;

        /// <summary>A puddle about this wide: domed, its edge uneven and rounded off into the ground, lying on the ground's own shape.</summary>
        private static Mesh Puddle(Vector3 at, float radius, float lasts, bool small)
        {
            int rings = small ? 4 : 10, around = small ? 18 : 40;
            float thick = small ? 0.09f : 0.16f;
            float seed = Random.Range(0f, 100f);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            for (int ring = 0; ring <= rings; ring++)
            {
                for (int k = 0; k <= around; k++)
                {
                    float angle = k % around * Mathf.PI * 2f / around, x = Mathf.Cos(angle), z = Mathf.Sin(angle), part = ring / (float)rings;
                    // Lobes, wide and narrow.
                    float wide = radius * (0.4f + 0.8f * Mathf.PerlinNoise(seed + x * 1.1f, seed + z * 1.1f) + 0.4f * Mathf.PerlinNoise(seed + 50f + x * 2.6f, seed + z * 2.6f));
                    Vector3 flat = new Vector3(x, 0f, z) * (wide * part);
                    float ground = Mathf.Clamp(Combat.GroundAt(at + flat + Vector3.up).y - at.y, -1f, 1f);
                    float bumps = 0.05f * Mathf.PerlinNoise(seed + flat.x * 2.5f, seed + flat.z * 2.5f);
                    v.Add(flat + Vector3.up * (ground - 0.05f + (thick + bumps) * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(part, 5f)))));
                    uv.Add(new Vector2(flat.x, flat.z) * 0.35f + Vector2.one * seed);
                    if (ring < rings && k < around)
                    {
                        int i = ring * (around + 1) + k, o = i + around + 1;
                        tri.AddRange(new[] { i, i + 1, o, o, i + 1, o + 1 });
                    }
                }
            }
            var m = new Mesh { name = "EldenheimLava", vertices = v.ToArray(), uv = uv.ToArray(), colors = Enumerable.Repeat(Color.white, v.Count).ToArray(), triangles = tri.ToArray() };
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            // (A Unity mesh isn't collected with its object.)
            Object.Destroy(m, lasts + 2f);
            return m;
        }

        private static Material _lava;

        /// <summary>Valheim's lava (the lava blob's, the Ashlands' own), flowing.</summary>
        private static Material Lava()
        {
            if (_lava == null)
            {
                _lava = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name == LavaName);
                if (_lava == null)
                {
                    Plugin.Report("skill fx: no lava material");
                    _lava = Unlit(new Color(2.6f, 0.75f, 0.12f, 1f), false);
                }
            }
            return _lava;
        }

        /// <summary>(Settable by the test commands.)</summary>
        public static string LavaName = "LavaBlob_mat";

        /// <summary>Poison Moth Flight: a flutter of pale violet moths off the blow.</summary>
        private static void Moths(Vector3 at)
        {
            var go = new GameObject("EldenheimMoths");
            go.transform.position = at + Vector3.up * 0.5f;
            ParticleSystem ps = Particles(go.transform, "Moths", new Color(1.4f, 0.9f, 1.8f, 0.9f), 0.12f, 1.4f, 1.5f);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.gravityModifier = -0.1f;
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 1.2f;
            noise.frequency = 1.5f;
            ParticleSystem.EmissionModule e = ps.emission;
            e.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
            ps.Play();
            Object.Destroy(go, 2.5f);
        }

        // --- Bolts and marks --------------------------------------------------------------------

        /// <summary>Every particle system's and light's colour under it (keeping alpha).</summary>
        public static void TintAll(GameObject root, Color c)
        {
            if (root == null)
            {
                return;
            }
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule m = ps.main;
                float alpha = Mathf.Max(m.startColor.color.a, m.startColor.colorMax.a);
                var r = ps.GetComponent<ParticleSystemRenderer>();
                Material mat = r != null ? r.sharedMaterial : null;
                // (The arcs' own material is six times as bright as their colour: a red with any green or blue in it came out pink.)
                bool arcs = mat != null && mat.shader != null && mat.shader.name == "Unlit/Lighting";
                float top = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), least = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                Color tint = arcs && least < top * 0.5f ? new Color(c.r * c.r * c.r, c.g * c.g * c.g, c.b * c.b * c.b) : c;
                m.startColor = new Color(tint.r, tint.g, tint.b, alpha > 0f ? alpha : 1f);
                if (mat != null && mat.HasProperty("_EmissionColor") && mat.GetColor("_EmissionColor").maxColorComponent > 0.1f)
                {
                    r.sharedMaterial = Lit(mat, c);
                }
                ParticleSystem.ColorOverLifetimeModule over = ps.colorOverLifetime;
                if (over.enabled && over.color.gradient != null)
                {
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, over.color.gradient.alphaKeys);
                    over.color = g;
                }
            }
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                l.color = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b));
            }
        }

        private static readonly Dictionary<(Material, Color), Material> Lits = new Dictionary<(Material, Color), Material>();

        /// <summary>A material that glows in a colour of its own (Himminafl's sparks), as bright in this one; kept.</summary>
        private static Material Lit(Material m, Color c)
        {
            if (Lits.ContainsValue(m))
            {
                return m;
            }
            if (!Lits.TryGetValue((m, c), out Material lit) || lit == null)
            {
                lit = new Material(m);
                float bright = m.GetColor("_EmissionColor").maxColorComponent;
                lit.SetColor("_EmissionColor", new Color(c.r * bright, c.g * bright, c.b * bright, 1f));
                Lits[(m, c)] = lit;
            }
            return lit;
        }

        /// <summary>Flower Dragonbolt: bolts of red lightning one after another onto where it strikes.</summary>
        private static void RedBolts(Vector3 at, int count)
        {
            Repeat.Make(where =>
            {
                Vector3 off = Random.insideUnitSphere * 0.6f;
                off.y = 0f;
                GameObject burst = Copy("fx_himminafl_aoe", where + off, false, null, "sfx_shockwave (1)");
                TintAll(burst, RedLightning);
                OneBolt(burst);
            }, at, 0.07f, count);
        }

        /// <summary>Flower Dragonbolt's mark: the Thunderblood's red lightning crackling on the target while it lasts.</summary>
        public static void MarkRed(Character target, float seconds)
        {
            Transform old = target.transform.Find("EldenheimRedMark");
            if (old != null)
            {
                Object.Destroy(old.gameObject);
            }
            Transform vfx = ZNetScene.instance?.GetPrefab("AtgeirGold_BloodLightning")?.transform.Find("attach/spear/VFX");
            if (vfx == null)
            {
                Plugin.Report("skill fx: no Thunderblood lightning");
                return;
            }
            GameObject mark = Object.Instantiate(vfx.gameObject, target.transform, false);
            mark.name = "EldenheimRedMark";
            foreach (Component c in mark.GetComponentsInChildren<Component>(true))
            {
                // (Its light too: it washed the whole scene red for the mark's 20 s.)
                if (!(c is Transform || c is ParticleSystem || c is ParticleSystemRenderer))
                {
                    Object.Destroy(c);
                }
            }
            mark.transform.position = target.GetCenterPoint();
            mark.transform.localRotation = Quaternion.identity;
            float height = Mathf.Max(1f, target.GetHeight());
            foreach (ParticleSystem ps in mark.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.gameObject.SetActive(true);
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.scale = Vector3.Scale(shape.scale, new Vector3(1f, 1f, 1f)) * (height / 2f);
                ps.Play();
            }
            Object.Destroy(mark, seconds);
        }

        /// <summary>The black flames' burn on what they strike: black fire with white in it, a few seconds.</summary>
        public static void BlackBurn(Character target, float seconds)
        {
            Transform old = target.transform.Find("EldenheimBlackBurn");
            if (old != null)
            {
                Object.Destroy(old.gameObject);
            }
            var go = new GameObject("EldenheimBlackBurn");
            go.transform.SetParent(target.transform, false);
            go.transform.position = target.GetCenterPoint();
            float h = Mathf.Max(0.8f, target.GetHeight() * 0.5f);
            foreach ((string name, Color c, float size) in new[] { ("Black", new Color(0.02f, 0.008f, 0.008f, 0.95f), 0.4f), ("White", new Color(2f, 2f, 2f, 0.7f), 0.15f) })
            {
                ParticleSystem ps = Particles(go.transform, name, c, size, 0.6f, 0.3f);
                ParticleSystem.MainModule main = ps.main;
                main.gravityModifier = -0.5f;
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(h * 0.6f, h, h * 0.6f);
                ParticleSystem.EmissionModule e = ps.emission;
                e.rateOverTime = name == "Black" ? 90f : 25f;
            }
            go.AddComponent<Fade>().Set(seconds);
            BlackBurning.On(go, target);
        }

        // --- Spears out of the ground -------------------------------------------------------------

        /// <summary>The spears, of the bronze spear's own length.</summary>
        private const float SpearTall = 0.8f;

        /// <summary>Smithing Art's spears (bronze, points up) round where the weapon struck, leaning out from the middle.</summary>
        private void Spears(Vector3 struck)
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized, centre = Combat.GroundAt(struck);
            GameObject spear = ZNetScene.instance?.GetPrefab("SpearBronze");
            // (Rings from the middle out: how many.)
            int[] counts = { 1, 5, 9 };
            for (int ring = 0; ring < counts.Length; ring++)
            {
                for (int k = 0; k < counts[ring]; k++)
                {
                    Vector3 way = Quaternion.AngleAxis((k + ring * 0.4f) * 360f / counts[ring] + Random.Range(-10f, 10f), Vector3.up) * ahead;
                    float far = Combat.SpearsRadius * ring / counts.Length + Random.Range(-0.12f, 0.12f);
                    Vector3 at = Combat.TerrainAt(centre + way * far + Vector3.up);
                    var pivot = new GameObject("EldenheimSpear").transform;
                    // Leaning out the more, the further from the middle.
                    Vector3 up = Vector3.up + way * (0.1f + ring * 0.16f) + Random.insideUnitSphere * 0.08f;
                    pivot.SetPositionAndRotation(at, Quaternion.LookRotation(up, Random.onUnitSphere));
                    // (The stand's model is held near its point: the far end TipForward takes for the tip is the butt. Turned over, the butt in the ground.)
                    GameObject model = Combat.TipForward(spear, pivot, out _, out Vector3 a, out Vector3 z);
                    if (model != null)
                    {
                        Vector3 butt = a.sqrMagnitude >= z.sqrMagnitude ? a : z, point = butt == a ? z : a;
                        model.transform.localRotation = Quaternion.FromToRotation(point - butt, Vector3.forward);
                        model.transform.localPosition = -(model.transform.localRotation * butt) + Vector3.back * 0.3f;
                    }
                    pivot.localScale = Vector3.one * SpearTall;
                    Riser.Make(pivot.gameObject, 1.8f * SpearTall, ring * 0.05f, Combat.SpearsLast - 0.4f);
                }
            }
            Dust(centre + Vector3.up * 0.05f, Combat.SpearsRadius, 45);
            ForgeSparks(centre + Vector3.up * 0.3f);
        }

        // --- Divine Beast Frost Stomp: Hoarfrost's ice, growing as it goes ------------------------------

        /// <summary>The stomp's rows (charged, let go), each this long after the last, and half the fan's width at a row. ESTIMATED.</summary>
        public const float FrostRowEvery = 0.2f;
        public static int FrostRows(AttackKind kind) => SimPlayer.AsFirst(kind) == AttackKind.Skill1 ? 7 : 5;
        public static float FrostHalf(float row) => 0.5f + Mathf.Max(0f, row) * 0.65f;

        private void FrostFan(int rows)
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, ahead);
            for (int row = 0; row < rows; row++)
            {
                float half = FrostHalf(row);
                int count = 1 + row;
                for (int k = 0; k < count; k++)
                {
                    float x = count == 1 ? 0f : Mathf.Lerp(-half, half, k / (count - 1f)) + Random.Range(-0.15f, 0.15f);
                    // (Bowed: the fan's ends no further out than its middle.)
                    float out1 = IceFirst + row * IceRow - x * x * 0.06f;
                    Vector3 at = Combat.TerrainAt(_body.position + ahead * (out1 + Random.Range(-0.2f, 0.2f)) + side * x + Vector3.up);
                    if (Physics.CheckSphere(at + Vector3.up * 0.5f, 0.5f, Creatures, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }
                    IceCrystal.Make(at, row * FrostRowEvery, Random.Range(0.28f, 0.4f) * (1f + row * 0.3f), k == count / 2);
                }
            }
        }

        // --- Aspects of the Crucible: Wings: the Valkyrie's wings on the back -------------------------

        private GameObject _wings;
        private Transform _wingL, _wingR;
        private Quaternion _wingLRest, _wingRRest;
        private Vector3 _flapAxis, _liftAxis;
        private float _wingsAt;
        /// <summary>The wings: this wide wrist to wrist, this far behind the back, flapping this far and this fast. ESTIMATED.</summary>
        private const float WingSpan = 1.9f, WingBack = 0.18f, WingUp = 0.14f, FlapDegrees = 24f, FlapSpeed = 9f, WingLift = 65f;
        /// <summary>Two great beats as the player rises (these frames), the wings swung this far; gone at the last.</summary>
        private const float BeatFrom = 8f, BeatTo = 34f, BeatDegrees = 48f, WingsTo = 92f;
        private float _wingsF;
        private const float FoldBack = 22f, FoldDown = -38f;

        private void WingsOn(bool on)
        {
            if (!on)
            {
                if (_wings != null)
                {
                    WingBurst(_wings.transform.parent.position, _body.rotation);
                    Object.Destroy(_wings);
                    _wings = null;
                }
                return;
            }
            if (_wings != null)
            {
                return;
            }
            Transform source = ZNetScene.instance?.GetPrefab("Valkyrie")?.transform.Find("valkyrie2");
            Transform spine = PosedBone("Spine2");
            if (source == null || spine == null)
            {
                Plugin.Report("skill fx: no Valkyrie wings");
                return;
            }
            var holder = new GameObject("EldenheimWingsHolder");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(source.gameObject, holder.transform, false);
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (!(c is Transform || c is SkinnedMeshRenderer || c is MeshRenderer || c is MeshFilter))
                {
                    Object.DestroyImmediate(c);
                }
            }
            Transform[] all = copy.GetComponentsInChildren<Transform>(true);
            Transform Bone(string n) => all.FirstOrDefault(t => t.name == n);
            Transform pelvis = Bone("pelvis"), spine2 = Bone("spine2"), head = Bone("head");
            _wingL = Bone("l_shoulder");
            _wingR = Bone("r_shoulder");
            Transform wristL = Bone("l_arm2"), wristR = Bone("r_arm2");
            if (pelvis == null || spine2 == null || head == null || _wingL == null || _wingR == null || wristL == null || wristR == null)
            {
                Plugin.Report("skill fx: the Valkyrie's bones not found");
                Object.Destroy(holder);
                return;
            }
            copy.transform.SetParent(null, false);
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            Transform root = copy.transform;
            // Its axes (in its rest pose): wing to wing, and along the body to the head; its back is up from those.
            Vector3 right = root.InverseTransformPoint(_wingR.position) - root.InverseTransformPoint(_wingL.position);
            Vector3 headward = Vector3.ProjectOnPlane(root.InverseTransformPoint(head.position) - root.InverseTransformPoint(spine2.position), right).normalized;
            right.Normalize();
            Vector3 back = Vector3.Cross(headward, right);
            float span = Vector3.Distance(wristL.position, wristR.position);
            _flapAxis = headward;
            _liftAxis = back;
            // Everything but the wings drawn to nothing: the body from its pelvis down to a point, the wings back to their size.
            float shrink = 0.001f;
            pelvis.localScale = Vector3.one * shrink;
            _wingL.localScale = _wingR.localScale = Vector3.one / shrink;
            _wingLRest = _wingL.localRotation;
            _wingRRest = _wingR.localRotation;
            foreach (SkinnedMeshRenderer smr in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // Head to the player's up, its back to the player's back: on the player's upper back, following the torso.
            root.localScale = Vector3.one * (span > 1e-3f ? WingSpan / span : 1f);
            Quaternion valk = Quaternion.LookRotation(headward, back);
            root.rotation = Quaternion.LookRotation(_body.up, -_body.forward) * Quaternion.Inverse(valk);
            root.position += spine.position - _body.forward * WingBack + _body.up * WingUp - pelvis.position;
            root.SetParent(spine, true);
            Object.Destroy(holder);
            copy.name = "EldenheimWings";
            copy.SetActive(true);
            _wings = copy;
            _wingsAt = Time.time;
            // Burst out in gold and feathers, and shedding them as they go.
            WingBurst(spine.position, _body.rotation);
            _shed = Feathers(spine, 26f);
            _shedGold = Particles(spine, "EldenheimWingGold", new Color(1f, 0.7f, 0.18f, 1f), 0.11f, 1.3f, 0.5f);
            ParticleSystem.MainModule gm = _shedGold.main;
            gm.maxParticles = 1200;
            gm.gravityModifier = 0.05f;
            ParticleSystem.ShapeModule gs = _shedGold.shape;
            gs.shapeType = ParticleSystemShapeType.Box;
            gs.scale = new Vector3(2f, 0.8f, 0.3f);
            ParticleSystem.EmissionModule ge = _shedGold.emission;
            ge.rateOverTime = 320f;
            ge.rateOverDistance = 45f;
            if (_shed != null)
            {
                ParticleSystem.ShapeModule wide = _shed.shape;
                wide.shapeType = ParticleSystemShapeType.Box;
                wide.position = Vector3.zero;
                wide.scale = new Vector3(1.8f, 0.6f, 0.3f);
            }
            Plugin.Trace($"skill fx: wings on (span {span:0.00} at scale 1)");
        }

        private ParticleSystem _shed, _shedGold;
        /// <summary>The dive: the wings swept back along the body from here to here (folding in and out over this many frames).</summary>
        private const float FoldFrom = 38f, FoldTo = 66f, FoldOver = 7f;

        private void FlapWings()
        {
            if (_wings == null && _shedGold != null)
            {
                LetGo(_shedGold, 2f);
                _shedGold = null;
            }
            if (_wings == null && _shed != null)
            {
                LetGo(_shed, 3f);
                _shed = null;
            }
            if (_wings == null || _wingL == null || _wingR == null)
            {
                return;
            }
            // About the wings' own body axis (the player's up): back and forth a little.
            float a = Mathf.Sin((Time.time - _wingsAt) * FlapSpeed) * FlapDegrees;
            // Rising: two full beats, up and down as much as back and forth.
            float beat = _wingsF >= BeatFrom && _wingsF <= BeatTo ? Mathf.Sin((_wingsF - BeatFrom) / (BeatTo - BeatFrom) * Mathf.PI * 4f) * BeatDegrees : 0f;
            float raise = WingLift + beat + (beat == 0f ? Mathf.Sin((Time.time - _wingsAt) * FlapSpeed * 0.7f) * 9f : 0f);
            a += beat * 0.5f;
            // Folded for the dive, as a stooping bird's: back against the body, their tips trailing.
            float fold = Mathf.Min(Mathf.Clamp01((_wingsF - FoldFrom) / FoldOver), Mathf.Clamp01((FoldTo + FoldOver - _wingsF) / FoldOver));
            fold = fold * fold * (3f - 2f * fold);
            a = Mathf.Lerp(a, FoldBack, fold);
            raise = Mathf.Lerp(raise, FoldDown, fold);
            _wingL.localRotation = _wingLRest;
            _wingR.localRotation = _wingRRest;
            // (As made they hang down and out: raised up and out from the shoulders, about the back's axis.)
            Vector3 axis = _wings.transform.TransformDirection(_flapAxis), lift = _wings.transform.TransformDirection(_liftAxis);
            _wingL.rotation = Quaternion.AngleAxis(a, axis) * Quaternion.AngleAxis(raise, lift) * _wingL.rotation;
            _wingR.rotation = Quaternion.AngleAxis(-a, axis) * Quaternion.AngleAxis(-raise, lift) * _wingR.rotation;
        }

        // --- Carian Sovereignty: Krom, blown up huge, blue and see-through, over the weapon --------------

        private Transform _krom;
        private Material _kromMat;
        private Ribbon _kromTrail;
        private ParticleSystem _kromMotes;
        private float _kromTip, _kromRoll, _kromWas;
        /// <summary>Krom's ghost at its full size and as it first forms (of the sword's): its hilt in the hands, its blade this thick to strike with. ESTIMATED.</summary>
        private const float KromSize = 3.2f, KromFirst = 2.2f, KromThick = 0.3f;
        /// <summary>It forms with one sound and springs to its full size with another (frames), each over this many.</summary>
        private const float KromForms = 9f, KromFull = 50f, KromOver = 5f;
        private static readonly Color KromBlue = new Color(0.4f, 0.75f, 1.45f, 0.3f);

        /// <summary>The ghost's blade, hilt to tip (world), as drawn: struck with (Combat.GhostBlade).</summary>
        public readonly Combat.Blade GhostBlade = new Combat.Blade { Radius = KromThick };

        private SimPlayer _kromOf;
        private float _kromF;

        private void KromGhost(SimPlayer p, float f)
        {
            if (p == null || !_held)
            {
                GhostBlade.Clear();
                if (_krom != null)
                {
                    _kromMotes.transform.SetParent(null, true);
                    _kromMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    Object.Destroy(_kromMotes.gameObject, 1.5f);
                    Object.Destroy(_krom.gameObject);
                    Object.Destroy(_kromMat);
                    _krom = null;
                    _kromWas = 0f;
                    _kromTrail?.DieAfter(_kromTrail.Life);
                    _kromTrail = null;
                }
                return;
            }
            AttackKind part = SimPlayer.AsFirst(p.Act.Id.Kind);
            // The slams come down edge first, the sweep across edge first: a quarter turn between them.
            float roll = part == AttackKind.Skill2 ? 0f : 90f;
            if (_krom == null)
            {
                GameObject prefab = ZNetScene.instance?.GetPrefab("THSwordKrom");
                _krom = new GameObject("EldenheimKromGhost").transform;
                GameObject model = Combat.TipForward(prefab, _krom, out _, out Vector3 a, out Vector3 z);
                _kromMat = Unlit(KromBlue, false);
                foreach (Renderer r in model != null ? model.GetComponentsInChildren<Renderer>(true) : new Renderer[0])
                {
                    r.sharedMaterials = Enumerable.Repeat(_kromMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (Component lit in model != null ? model.GetComponentsInChildren<Light>(true) : new Light[0])
                {
                    // (The sword's own: at this size it turned everything round blue.)
                    Plugin.Trace("skill fx: Krom light " + lit.name);
                    Object.Destroy(lit.gameObject);
                }
                foreach (ParticleSystem own in model != null ? model.GetComponentsInChildren<ParticleSystem>(true) : new ParticleSystem[0])
                {
                    Plugin.Trace("skill fx: Krom particles " + own.name);
                    Object.Destroy(own.gameObject);
                }
                // (The model's own origin is its grip: that sits in the hands, the pommel below them, the blade above.)
                Quaternion rot = model != null ? model.transform.localRotation : Quaternion.identity;
                _kromTip = model != null ? Mathf.Max((rot * a).z, (rot * z).z) : 1.2f;
                _kromTrail = new GameObject("EldenheimKromTrail").AddComponent<Ribbon>();
                _kromTrail.Life = 0.3f;
                _kromTrail.Alpha = 0.25f;
                _kromTrail.Tint(new Color(0.45f, 0.7f, 1f, 1f));
                // Sparkles all along the blade, left hanging where it swept (as Vacuum Slice's).
                _kromMotes = Particles(_krom, "Sparkles", new Color(0.75f, 1.2f, 2f, 0.95f), 0.08f, 0.9f, 0.3f);
                ParticleSystem.MainModule main = _kromMotes.main;
                main.maxParticles = 2500;
                main.scalingMode = ParticleSystemScalingMode.Shape;
                ParticleSystem.ShapeModule shape = _kromMotes.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.position = new Vector3(0f, 0f, _kromTip * 0.55f);
                shape.scale = new Vector3(0.2f, 0.2f, _kromTip * 0.9f);
                _kromRoll = roll;
                // Blue light off it, to see by at night.
                for (int i = 0; i < 2; i++)
                {
                    Light light = Glimmer(_krom, new Color(0.35f, 0.62f, 1f), 9f, 1.7f);
                    light.transform.localPosition = Vector3.forward * (_kromTip * (0.35f + 0.5f * i));
                }
            }
            // It forms in a small burst, and charged springs to its full size in a greater one; let go before that, it strikes as it first
            // formed. The follow-up's forms anew, at its full size.
            Hit[] hits = p.Act.Id.Def().Hits;
            bool let = part == AttackKind.SkillRelease;
            float Spring(float at) => Mathf.SmoothStep(0f, 1f, (f - at) / KromOver);
            float forms = let ? 1f : Spring(KromForms);
            float size = part == AttackKind.Skill2 ? KromSize * forms : Mathf.Lerp(KromFirst * forms, KromSize, let ? 0f : Spring(KromFull));
            _krom.gameObject.SetActive(size > 0.05f);
            if (size <= 0.05f)
            {
                GhostBlade.Clear();
                _kromWas = 0f;
                return;
            }
            _kromRoll = Mathf.MoveTowards(_kromRoll, roll, 500f * Time.deltaTime);
            Vector3 along = (_rightAttach.TransformPoint(_heldB) - _rightAttach.TransformPoint(_heldA)).normalized;
            Vector3 hands = _rightAttach.position;
            _krom.SetPositionAndRotation(hands, Quaternion.LookRotation(along, _body.up) * Quaternion.Euler(0f, 0f, _kromRoll));
            _krom.localScale = Vector3.one * size;
            Vector3 hilt = hands + along * (_kromTip * size * 0.2f), tip = hands + along * (_kromTip * size);
            GhostBlade.Move(hilt, tip);
            if (_kromWas <= 0f && !let)
            {
                MagicBurst(hands + along * (_kromTip * KromFirst * 0.4f), part == AttackKind.Skill2 ? 1.8f : 1.2f);
            }
            else if (part == AttackKind.Skill1 && _kromWas <= KromFirst + 0.01f && size > KromFirst + 0.01f)
            {
                MagicBurst(hands + along * (_kromTip * KromSize * 0.45f), 2.2f);
            }
            _kromWas = size;
            // (The follow-up's sweep hangs in the air a while.)
            _kromTrail.Life = part == AttackKind.Skill2 ? 1.3f : 0.3f;
            ParticleSystem.EmissionModule motes = _kromMotes.emission;
            bool swinging = hits.Any(h => h.Throw == 0 && f >= h.From - 5f && f <= h.To + 4f);
            motes.rateOverTime = swinging ? 1500f : 350f;
            if (swinging)
            {
                _kromTrail?.Add(Vector3.Lerp(hilt, tip, 0.2f), tip);
            }
        }

        // --- Rosus's Summons: three skeletons, ghostly white, swinging with the player --------------------

        private readonly List<(GameObject Root, Transform[] Bones, Transform Hips, Material Mat, Transform Hand, Ribbon Trail, ParticleSystem Fire)> _skeletons =
            new List<(GameObject, Transform[], Transform, Material, Transform, Ribbon, ParticleSystem)>();
        // The player's pose lately, each bone's, for the skeletons to follow a moment behind.
        private Transform[] _posed;
        private readonly List<(float At, Quaternion[] Pose, Vector3 Hips)> _poses = new List<(float, Quaternion[], Vector3)>();
        private Ribbon _summonTrail;
        private float _swingFrom = float.MaxValue, _swingTo;
        /// <summary>The skeletons show one after another from this long after the weapon's burst (s), each SkeletonLag after the last.</summary>
        private const float SkeletonsAfter = 0.1f;
        private float _skeletonsFrom;
        /// <summary>The skill's first sound (the ghost fire's burst on the weapon), and how long before a blow its swing is under way (frames).</summary>
        private const float SkeletonCue = 12f, SwingLead = 12f;
        // Their blows to come: whose, when, and with what.
        private readonly List<(int Who, float At, System.Func<Collider, Vector3, bool> Strike)> _skeletonBlows = new List<(int, float, System.Func<Collider, Vector3, bool>)>();
        /// <summary>
        /// The skeletons stand round the locked enemy (else a spot this far ahead), a third of a circle apart, facing in from this far off
        /// its body, each this much (s) behind the one before, each blow this share of the player's; this much taller than Valheim's. ESTIMATED.
        /// </summary>
        private const float SkeletonAhead = 2.4f, SkeletonOff = 1.7f, SkeletonLag = 0.12f, SkeletonShare = 0.55f, SkeletonTall = 1.15f;

        private void StartSkeletons()
        {
            EndSkeletons();
            Transform source = ZNetScene.instance?.GetPrefab("Skeleton")?.transform.Find("Visual");
            if (source == null || _visual == null)
            {
                Plugin.Report("skill fx: no skeleton");
                return;
            }
            Transform[] mine = _visual.GetComponentsInChildren<Transform>(true);
            Transform myAttach = mine.FirstOrDefault(t => t.name == "RightHand_Attach");
            GameObject held = myAttach != null && myAttach.childCount > 0 ? myAttach.GetChild(0).gameObject : null;
            _posed = _poseBones.Where(t => t != null).Concat(new[] { _rightAttach }).Where(t => t != null).ToArray();
            bool locked = Target != null && !Target.IsDead();
            Vector3 centre = locked ? Target.transform.position : _body.position + _body.forward * SkeletonAhead;
            Vector3 ahead = Vector3.ProjectOnPlane(centre - _body.position, Vector3.up).normalized;
            float off = SkeletonOff + (locked ? Target.GetRadius() : 0.4f);
            // (The last beyond it: the two nearer stand either side of the player.)
            foreach (float turn in new[] { -120f, 120f, 0f })
            {
                var holder = new GameObject("EldenheimSkeletonHolder");
                holder.SetActive(false);
                GameObject copy = Object.Instantiate(source.gameObject, holder.transform, false);
                foreach (Component c in copy.GetComponentsInChildren<Component>(true))
                {
                    if (!(c is Transform || c is SkinnedMeshRenderer || c is MeshRenderer || c is MeshFilter))
                    {
                        Object.DestroyImmediate(c);
                    }
                }
                Transform[] theirs = copy.GetComponentsInChildren<Transform>(true);
                Transform[] bones = _posed.Select(t => theirs.FirstOrDefault(o => o.name == t.name && o != copy.transform)).ToArray();
                Transform hand = theirs.FirstOrDefault(t => t.name == "RightHand_Attach");
                // Its own weapons and shield gone: the player's weapon in its hand instead.
                foreach (Transform t in theirs)
                {
                    if (t != null && t.parent != null && (t.parent.name == "RightHand_Attach" || t.parent.name == "LeftHand_Attach"))
                    {
                        Object.DestroyImmediate(t.gameObject);
                    }
                }
                if (held != null && hand != null)
                {
                    GameObject weapon = Object.Instantiate(held, hand, false);
                    foreach (Component c in weapon.GetComponentsInChildren<Component>(true))
                    {
                        if (!(c is Transform || c is MeshRenderer || c is MeshFilter || c is SkinnedMeshRenderer))
                        {
                            Object.DestroyImmediate(c);
                        }
                    }
                    // (The skeleton's armature is drawn at 100x: the weapon kept at the player's size, where the player holds it.)
                    float ratio = myAttach.lossyScale.x / Mathf.Max(1e-4f, hand.lossyScale.x);
                    weapon.transform.localPosition = held.transform.localPosition * ratio;
                    weapon.transform.localRotation = held.transform.localRotation;
                    weapon.transform.localScale = held.transform.localScale * ratio;
                }
                Material mat = Ghostly(true);
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        smr.updateWhenOffscreen = true;
                    }
                }
                copy.transform.SetParent(null, false);
                copy.transform.localScale = source.lossyScale * SkeletonTall;
                Object.Destroy(holder);
                copy.name = "EldenheimSkeleton";
                // (Shown in its turn: Skeletons.)
                copy.SetActive(false);
                Vector3 way = Quaternion.AngleAxis(turn, Vector3.up) * ahead;
                Vector3 at = Combat.TerrainAt(centre + way * off + Vector3.up);
                copy.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-way));
                // Burning faintly with white ghost fire, lighting what is round it.
                ParticleSystem fire = WhiteFire(at + Vector3.up, new Vector3(0.45f, 1.5f, 0.45f), 6f, 0.5f);
                if (fire != null)
                {
                    fire.gameObject.SetActive(false);
                }
                Glimmer(copy.transform, new Color(0.85f, 0.92f, 1f), 5f, 0f).transform.position = at + Vector3.up * 1.2f + way * 0.5f;
                Ribbon trail = new GameObject("EldenheimSkeletonTrail").AddComponent<Ribbon>();
                trail.Life = 0.4f;
                trail.Smooth = true;
                trail.Alpha = 0.14f;
                trail.Tint(new Color(1.3f, 1.35f, 1.45f, 1f));
                _skeletons.Add((copy, bones, theirs.FirstOrDefault(t => t != null && t.name == "Hips"), mat, hand, trail, fire));
            }
            // (The player's own: the swing is under way well before its blow's window, where the weapon's trail starts.)
            _summonTrail = new GameObject("EldenheimSummonTrail").AddComponent<Ribbon>();
            _summonTrail.Life = 0.3f;
            _summonTrail.Alpha = 0.1f;
            _summonTrail.Smooth = true;
            _skeletonsFrom = float.MaxValue;
            _swingFrom = float.MaxValue;
        }

        private void EndSkeletons()
        {
            foreach (var s in _skeletons)
            {
                if (s.Root != null)
                {
                    if (s.Root.activeSelf)
                    {
                        GhostFlare(s.Root.transform.position, 0.1f);
                    }
                    Object.Destroy(s.Root);
                }
                Object.Destroy(s.Mat);
                s.Trail.DieAfter(s.Trail.Life);
                LetGo(s.Fire, 1f);
            }
            _summonTrail?.DieAfter(_summonTrail.Life);
            _summonTrail = null;
            _skeletons.Clear();
            _skeletonBlows.Clear();
            _poses.Clear();
        }

        /// <summary>Each frame of the skill: their fade, and their blows, one after another behind the player's.</summary>
        private void Skeletons(SimPlayer p, bool on, float f, float from, Combat.Blade right, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot)
        {
            if (_skeletons.Count == 0)
            {
                return;
            }
            if (!on)
            {
                EndSkeletons();
                return;
            }
            ActionDef def = p.Act.Id.Def();
            if (from < SkeletonCue && f >= SkeletonCue)
            {
                _skeletonsFrom = Time.time + SkeletonsAfter;
                if (right != null && right.Valid)
                {
                    GhostRing(Vector3.Lerp(right.A, right.B, 0.5f));
                }
            }
            float left = Mathf.Clamp01((def.Total - 6f - f) / 10f);
            for (int i = 0; i < _skeletons.Count; i++)
            {
                // One after another, as they strike.
                var s = _skeletons[i];
                float shown = Time.time - _skeletonsFrom - SkeletonLag * i;
                if (shown >= 0f && !s.Root.activeSelf)
                {
                    s.Root.SetActive(true);
                    if (s.Fire != null)
                    {
                        s.Fire.gameObject.SetActive(true);
                    }
                    GhostFlare(s.Root.transform.position, 0.12f);
                }
                float alpha = Mathf.Clamp01(shown / 0.12f) * left;
                s.Mat.color = GhostColour(alpha);
                s.Mat.SetColor("_EmissionColor", GhostGlow * alpha);
                foreach (Light light in s.Root.GetComponentsInChildren<Light>(true))
                {
                    light.intensity = 1.6f * alpha;
                }
            }
            foreach (Hit h in def.Hits)
            {
                if (h.Throw != 0)
                {
                    continue;
                }
                if (from < h.From - SwingLead && f >= h.From - SwingLead)
                {
                    _swingFrom = Time.time;
                    _swingTo = float.MaxValue;
                }
                if (from < h.To + 3f && f >= h.To + 3f)
                {
                    _swingTo = Time.time;
                }
                if (from < h.From && f >= h.From)
                {
                    var own = new Hit { From = h.From, To = h.To, Mv = h.Mv * SkeletonShare, GuardDamage = h.GuardDamage, Stamina = h.Stamina, Stop = 0f, Radius = h.Radius, Blade = h.Blade };
                    for (int i = 0; i < _skeletons.Count; i++)
                    {
                        // (As the blade comes down on it, some way into the player's own window.)
                        _skeletonBlows.Add((i, Time.time + 0.05f + SkeletonLag * (i + 1), shoot?.Invoke(own, SkeletonShare)));
                    }
                }
            }
            for (int i = _skeletonBlows.Count - 1; i >= 0; i--)
            {
                var blow = _skeletonBlows[i];
                if (Time.time < blow.At)
                {
                    continue;
                }
                _skeletonBlows.RemoveAt(i);
                Transform root = _skeletons[blow.Who].Root.transform;
                // (The player's own swing's sounds, off each.)
                foreach (int sound in new[] { -103061000, -103060000 })
                {
                    ErSounds.PlayEffect(_body.GetComponent<Character>(), sound, 0f, 2f, root.position + Vector3.up);
                }
                Vector3 a = root.position + root.forward * 0.7f + Vector3.up * 1.1f, b = root.position + root.forward * (SkeletonOff + 0.9f) + Vector3.up * 0.6f;
                var struck = new HashSet<GameObject>();
                int n = blow.Strike != null ? Physics.OverlapCapsuleNonAlloc(a, b, 0.45f, Overlap, Targets, QueryTriggerInteraction.Ignore) : 0;
                // (The blow may overlap again itself: the shared buffer copied.)
                foreach (Collider c in Overlap.Take(n).ToArray())
                {
                    GameObject go = c != null ? Projectile.FindHitObject(c) : null;
                    if (go != null && go != _body.gameObject && go.GetComponent<Character>() != null && struck.Add(go))
                    {
                        blow.Strike(c, c.ClosestPoint(b));
                    }
                }
            }
        }

        /// <summary>After the pose is written: each skeleton takes the player's pose of a moment ago, where it stands.</summary>
        private void PoseSkeletons()
        {
            if (_skeletons.Count == 0)
            {
                return;
            }
            _poses.Add((Time.time, _posed.Select(t => t != null ? t.localRotation : Quaternion.identity).ToArray(), _hips != null ? _body.InverseTransformPoint(_hips.position) : Vector3.up));
            while (_poses.Count > 2 && _poses[1].At < Time.time - SkeletonLag * (_skeletons.Count + 1))
            {
                _poses.RemoveAt(0);
            }
            if (_held && Time.time >= _swingFrom && Time.time <= _swingTo)
            {
                _summonTrail.Add(_rightAttach.TransformPoint(_heldA), _rightAttach.TransformPoint(_heldB));
            }
            for (int i = 0; i < _skeletons.Count; i++)
            {
                float then = Time.time - SkeletonLag * (i + 1);
                var was = _poses.FindLast(q => q.At <= then);
                was = was.Pose != null ? was : _poses[0];
                Quaternion[] pose = was.Pose;
                Transform[] bones = _skeletons[i].Bones;
                if (_skeletons[i].Hips != null)
                {
                    Transform root = _skeletons[i].Root.transform;
                    _skeletons[i].Hips.position = root.position + root.rotation * was.Hips * SkeletonTall;
                }
                for (int k = 0; k < bones.Length; k++)
                {
                    if (bones[k] != null)
                    {
                        bones[k].localRotation = pose[k];
                    }
                }
                if (_skeletons[i].Fire != null && _skeletons[i].Hips != null)
                {
                    _skeletons[i].Fire.transform.position = _skeletons[i].Hips.position;
                }
                Transform grip = _skeletons[i].Hand;
                if (_held && grip != null && then >= _swingFrom && then <= _swingTo)
                {
                    // (Its weapon is the player's, at the player's size, where the armature's own scale is 100x.)
                    float scale = _rightAttach.lossyScale.x;
                    _skeletons[i].Trail.Add(grip.position + grip.rotation * (_heldA * scale), grip.position + grip.rotation * (_heldB * scale));
                }
            }
        }
    }

    /// <summary>
    /// A shockwave's bubble: a sphere swelling out fast, bright only at its rim (each vertex as see-through as it faces the
    /// camera: a soap bubble's edge, not a solid ball), fading as it goes.
    /// </summary>
    public class RimSphere : MonoBehaviour
    {
        private const int Rings = 20, Segments = 32;
        private const float Life = 0.55f;
        private Mesh _mesh;
        private Vector3[] _normals;
        private Color[] _colours;
        private Color _colour;
        private float _start, _radius;
        private Material _mat;

        public static void Make(Vector3 at, float radius, Color colour)
        {
            var go = new GameObject("EldenheimRimSphere");
            go.transform.position = at;
            RimSphere r = go.AddComponent<RimSphere>();
            r._radius = radius;
            r._colour = colour;
            r._start = Time.time;
            var v = new List<Vector3>();
            var tri = new List<int>();
            for (int i = 0; i <= Rings; i++)
            {
                float lat = Mathf.PI * i / Rings;
                for (int j = 0; j <= Segments; j++)
                {
                    float lon = 2f * Mathf.PI * j / Segments;
                    v.Add(new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon)) * 0.5f);
                    if (i > 0 && j > 0)
                    {
                        int a = i * (Segments + 1) + j, b = a - 1, c = a - (Segments + 1), d = c - 1;
                        tri.AddRange(new[] { a, b, c, b, d, c });
                    }
                }
            }
            r._mesh = new Mesh { name = "EldenheimRimSphere" };
            r._mesh.MarkDynamic();
            r._mesh.SetVertices(v);
            r._mesh.SetTriangles(tri, 0);
            r._mesh.RecalculateBounds();
            r._normals = v.Select(x => x.normalized).ToArray();
            r._colours = new Color[v.Count];
            go.AddComponent<MeshFilter>().sharedMesh = r._mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = r._mat = SkillFx.Unlit(new Color(colour.r, colour.g, colour.b, 1f), false);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = Vector3.zero;
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.type = LightType.Point;
            light.color = new Color(colour.r, colour.g, colour.b) / Mathf.Max(0.01f, Mathf.Max(colour.r, colour.g, colour.b));
            light.range = radius * 2.5f;
            light.intensity = 1.5f;
            Destroy(light.gameObject, Life);
        }

        private void LateUpdate()
        {
            float t = (Time.time - _start) / Life;
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mesh);
                Destroy(_mat);
                return;
            }
            float u = 1f - Mathf.Min(t / 0.7f, 1f);
            transform.localScale = Vector3.one * (_radius * 2f * (1f - u * u * u));
            float fade = (1f - t) * (1f - t);
            Camera cam = Camera.main;
            Vector3 view = cam != null ? (cam.transform.position - transform.position).normalized : Vector3.up;
            for (int i = 0; i < _normals.Length; i++)
            {
                float rim = 1f - Mathf.Abs(Vector3.Dot(_normals[i], view));
                _colours[i] = new Color(1f, 1f, 1f, _colour.a * fade * (0.06f + 0.94f * rim * rim * rim));
            }
            _mesh.colors = _colours;
        }
    }

    /// <summary>A puddle welling out of the ground, then sinking back into it.</summary>
    public class Puddled : MonoBehaviour
    {
        private float _from, _end;
        private Vector3 _at;

        public void Set(float life)
        {
            _at = transform.position;
            _from = Time.time;
            _end = Time.time + life;
            Update();
        }

        private void Update()
        {
            float wide = Mathf.Sqrt(Mathf.Clamp01(0.15f + (Time.time - _from) / 0.35f)), sink = Mathf.Clamp01(1f - (_end - Time.time) / 0.9f);
            transform.localScale = new Vector3(wide, 1f, wide);
            transform.position = _at + Vector3.down * (0.3f * sink * sink);
            if (Time.time > _end)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>A look that lasts a while, then stops emitting, fades its lights and meshes (or shrinks: a pool), and goes.</summary>
    public class Fade : MonoBehaviour
    {
        private float _end;
        private bool _shrink, _ending;
        private Light[] _lights;
        private float[] _bright;
        private Renderer[] _meshes;

        public void Set(float life, bool shrink = false)
        {
            _end = Time.time + life;
            _shrink = shrink;
            _lights = GetComponentsInChildren<Light>(true);
            _bright = _lights.Select(l => l.intensity).ToArray();
            _meshes = GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
        }

        private void Update()
        {
            float left = _end - Time.time;
            if (left <= 0.4f && !_ending)
            {
                _ending = true;
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                Destroy(gameObject, 1.6f);
            }
            float k = Mathf.Clamp01(left / 0.4f);
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lights[i] != null)
                {
                    _lights[i].intensity = _bright[i] * k;
                }
            }
            foreach (Renderer r in _meshes)
            {
                if (r == null)
                {
                    continue;
                }
                if (_shrink)
                {
                    r.transform.localScale = new Vector3(r.transform.localScale.x, r.transform.localScale.y, r.transform.localScale.z) * (k > 0f ? 1f : 0f);
                    r.enabled = k > 0f;
                }
                else
                {
                    Color c = r.sharedMaterial.color;
                    r.material.color = new Color(c.r, c.g, c.b, c.a * (k < 1f ? k : 1f));
                    r.enabled = k > 0f;
                }
            }
        }
    }

    /// <summary>Something out of the ground: rising fast, standing a moment, sinking back (Smithing Art's spears).</summary>
    public class Riser : MonoBehaviour
    {
        private float _start, _depth, _stay;
        private Vector3 _at;
        private const float Rise = 0.12f, Sink = 0.4f;

        public static void Make(GameObject go, float depth, float delay, float stay)
        {
            Riser r = go.AddComponent<Riser>();
            r._at = go.transform.position;
            r._depth = depth;
            r._start = Time.time + delay;
            r._stay = stay;
            go.transform.position = r._at - Vector3.up * depth;
            Object.Destroy(go, delay + Rise + stay + Sink + 0.1f);
        }

        private void Update()
        {
            float t = Time.time - _start;
            float up = t < 0f ? 0f : t < Rise ? t / Rise : t < Rise + _stay ? 1f : 1f - (t - Rise - _stay) / Sink;
            transform.position = _at - Vector3.up * (_depth * (1f - Mathf.Clamp01(up)));
        }
    }

    /// <summary>
    /// The Glintblade Phalanx: glintstone blades (as the spells' of that name) in an arch over the player's head, the outer ones lower. Each
    /// watches for itself: once an enemy ahead of the player is near it, it flies; met by a wall or a lintel, it shatters.
    /// </summary>
    public class Phalanx : MonoBehaviour
    {
        private Transform _owner;
        private readonly List<(Transform Look, Vector3 Place, System.Func<Collider, Vector3, bool> Strike)> _blades =
            new List<(Transform, Vector3, System.Func<Collider, Vector3, bool>)>();
        private float _end, _armed, _scale;
        /// <summary>Whose sounds the blades make: a spell's (a skill has its own); null: none.</summary>
        private Character _heard;
        /// <summary>They last this long, each looking this far from itself. ESTIMATED.</summary>
        private const float Life = 60f, Reach = 7f;
        private static readonly int Walls = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "Default_small");
        private static readonly Collider[] Met = new Collider[8];

        public static void End(Transform owner)
        {
            foreach (Phalanx old in FindObjectsByType<Phalanx>(FindObjectsSortMode.None).Where(o => o._owner == owner))
            {
                Destroy(old.gameObject);
            }
        }

        /// <summary>Cast again, the new blades take the old ones' place, a spell's too: never more than one arch.</summary>
        public static void Make(Transform owner, int count, float scale, System.Func<System.Func<Collider, Vector3, bool>> strike, Character heard = null)
        {
            End(owner);
            owner.GetComponent<Controller>()?.PutAwayBlades();
            var go = new GameObject("EldenheimPhalanx");
            Phalanx p = go.AddComponent<Phalanx>();
            p._owner = owner;
            p._scale = scale;
            p._heard = heard;
            p._end = Time.time + Life;
            p._armed = Time.time + 0.5f;
            for (int i = 0; i < count; i++)
            {
                GameObject look = Controller.SpellLook.Make(scale > 1.5f ? 523052 : 523042, owner.position + Vector3.up * 2f, owner.rotation);
                if (look == null)
                {
                    break;
                }
                look.transform.SetParent(go.transform, false);
                float x = i - (count - 1) * 0.5f, outer = Mathf.Abs(x) < 1f ? 0f : 1f;
                // (Its blow made as it is cast: by the time it flies the skill is long over, perhaps its weapon put away.)
                p._blades.Add((look.transform, new Vector3(x * 0.6f * scale, -0.45f * scale * outer, 0f), strike()));
            }
            Shot.Heard(heard, 523042, owner.position + Vector3.up * 2f);
            p.Update();
        }

        private void Update()
        {
            if (_owner == null || Time.time > _end || _blades.Count == 0)
            {
                Destroy(gameObject);
                return;
            }
            transform.SetPositionAndRotation(_owner.position + Vector3.up * (2.35f + 0.25f * _scale), _owner.rotation);
            for (int i = _blades.Count - 1; i >= 0; i--)
            {
                var b = _blades[i];
                b.Look.localPosition = b.Place + Vector3.up * (Mathf.Sin(Time.time * 2f + i) * 0.04f);
                b.Look.localRotation = Quaternion.identity;  // (their effect points them down by itself)
                Vector3 at = b.Look.position;
                if (Blocked(at))
                {
                    Controller.SpellLook.Make(_scale > 1.5f ? 523055 : 523045, at, b.Look.rotation, 1f);
                    Shot.Heard(_heard, 522003, at);
                    Destroy(b.Look.gameObject);
                    _blades.RemoveAt(i);
                    continue;
                }
                Character target = Time.time >= _armed ? Nearest(at) : null;
                if (target != null)
                {
                    _blades.RemoveAt(i);
                    Destroy(b.Look.gameObject);
                    Shot.Glintblade(at, (target.GetCenterPoint() - at).normalized, _scale > 1.5f, Reach + 5f, b.Strike, _heard);
                }
            }
        }

        /// <summary>Something solid where the blade is (not a creature: a training dummy is on the pieces' layer).</summary>
        private bool Blocked(Vector3 at)
        {
            int n = Physics.OverlapSphereNonAlloc(at, 0.1f * _scale, Met, Walls, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (Met[i].GetComponentInParent<Character>() == null)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The nearest enemy of the owner's within reach of the blade, ahead of the owner (its front half).</summary>
        private Character Nearest(Vector3 from)
        {
            Controller me = _owner.GetComponent<Controller>();
            Character best = null;
            float bestD = Reach * Reach;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (me == null || !me.Hunts(c))
                {
                    continue;
                }
                Vector3 to = c.GetCenterPoint() - _owner.position;
                float d = (c.GetCenterPoint() - from).sqrMagnitude;
                if (d < bestD && Vector3.Dot(Vector3.ProjectOnPlane(to, Vector3.up), _owner.forward) > 0f)
                {
                    bestD = d;
                    best = c;
                }
            }
            return best;
        }
    }

    public partial class Shot
    {
        /// <summary>The trail across the flight, this way (up: an upright crescent's; sideways for a flat one).</summary>
        private Vector3 _ribbonAxis = Vector3.up;

        /// <summary>
        /// A flying slash (TornSheet's look), this fast and far, through what it meets or not, motes left along its way (null: a few pale ones).
        /// Struck as tall (or, flat, as wide) as it is drawn and little more across.
        /// </summary>
        public static Shot Cut(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike, float speed, float range, Slash look, bool pierce, Color? sparkle)
        {
            bool upright = Mathf.Abs(Mathf.DeltaAngle(look.Roll, 90f)) < 45f;
            Shot s = Make("EldenheimSlashShot", at, dir, speed, range, upright ? 0.45f : look.Size * 0.5f, strike);
            s._pierce = pierce;
            s._tall = upright ? look.Size * 0.5f : 0.45f;
            TornSheet.Make(s.transform, look, range / speed);
            var turn = new GameObject("Roll").transform;
            turn.SetParent(s.transform, false);
            turn.localRotation = Quaternion.Euler(0f, 0f, look.Roll);
            Color mote = sparkle ?? Color.white;
            float most = Mathf.Max(1f, mote.r, mote.g, mote.b);
            s._wake = SkillFx.Particles(turn, "Wake", new Color(mote.r / most, mote.g / most, mote.b / most, 0.9f), 0.06f, sparkle.HasValue ? 0.7f : 0.35f, 0.3f);
            ParticleSystem.ShapeModule shape = s._wake.shape;
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
            shape.radius = look.Size * 0.45f;
            ParticleSystem.EmissionModule emission = s._wake.emission;
            emission.rateOverDistance = sparkle.HasValue ? 22f : 8f;
            Light glow = new GameObject("Light").AddComponent<Light>();
            glow.transform.SetParent(s.transform, false);
            glow.type = LightType.Point;
            glow.color = new Color(look.Edge.r, look.Edge.g, look.Edge.b) / Mathf.Max(look.Edge.r, look.Edge.g, look.Edge.b);
            glow.range = sparkle.HasValue ? 6f : 3.5f;
            glow.intensity = sparkle.HasValue ? 2.5f : 1.2f;
            return s;
        }

        /// <summary>Beast's Roar: rings of wind strokes whirling about its way, through what they meet, this wide (half).</summary>
        public static void Howl(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike, float speed, float range, float radius)
        {
            Shot s = Make("EldenheimHowlShot", at, dir, speed, range, radius, strike);
            s.Strokes(radius, range / speed);
            // Storm Blade's whirl of wind in it, wider.
            Whirl(s.transform, WindRadius * 1.74f);
        }

        /// <summary>Wind strokes whirling about a shot's way, three rings of them, each the smaller, soft wisps left behind.</summary>
        private void Strokes(float radius, float life)
        {
            for (int k = 0; k < 3; k++)
            {
                WindShell.Ring(transform, Vector3.back * (k * 0.4f * radius), radius * (1f - 0.2f * k), new Color(1.2f, 1.22f, 1.3f, 0.85f - 0.2f * k), 12, life + 0.1f, 1100f - k * 250f);
            }
            _wake = SkillFx.Particles(transform, "Wake", new Color(0.95f, 0.96f, 1f, 0.2f), 0.4f * radius, 0.35f, 0.5f);
            ParticleSystem.ShapeModule shape = _wake.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius * 0.8f;
            shape.radiusThickness = 0.2f;
            ParticleSystem.EmissionModule e = _wake.emission;
            e.rateOverDistance = 5f;
        }

        /// <summary>Regal Beastclaw's claws: along the ground, up and down with it, tearing it up as they go (dust, and bits of rock thrown up).</summary>
        public void TearsGround()
        {
            _hugs = 0.8f;
            ParticleSystem dust = SkillFx.Particles(transform, "Dust", new Color(0.42f, 0.36f, 0.28f, 0.5f), 0.5f, 1f, 0.6f);
            dust.transform.localPosition = Vector3.down * 0.75f;
            ParticleSystem.EmissionModule de = dust.emission;
            de.rateOverDistance = 22f;
            ParticleSystem.MainModule dm = dust.main;
            dm.gravityModifier = -0.05f;
            foreach (bool stones in new[] { true, false })
            {
                // Pebbles (Valheim's stones, small) and clods of earth thrown up off the furrow, tumbling down.
                ParticleSystem rocks = SkillFx.Particles(transform, stones ? "Pebbles" : "Clods", stones ? Color.white : new Color(0.16f, 0.12f, 0.08f, 1f), 0.1f, 1.2f, 5.5f);
                rocks.transform.localPosition = Vector3.down * 0.75f;
                rocks.transform.localRotation = Quaternion.LookRotation(Vector3.up);
                ParticleSystem.ShapeModule rs = rocks.shape;
                rs.shapeType = ParticleSystemShapeType.Cone;
                rs.angle = 32f;
                rs.radius = 0.2f;
                ParticleSystem.EmissionModule re = rocks.emission;
                re.rateOverDistance = stones ? 9f : 18f;
                ParticleSystem.MainModule rm = rocks.main;
                rm.gravityModifier = 1.6f;
                ParticleSystem.ColorOverLifetimeModule fade = rocks.colorOverLifetime;
                fade.enabled = false;
                if (stones)
                {
                    SkillFx.Pebbles(rocks, 0.07f, 0.2f);
                }
            }
        }

        /// <summary>
        /// A prefab's look (the staves' shards and fireballs, the lava rocks) flying straight, this big, with a thin sparkling line
        /// behind it in a colour (null: none).
        /// </summary>
        public static Shot Prefab(string prefab, Vector3 at, Vector3 dir, float speed, float range, float radius, float scale, bool pierce,
                                  System.Func<Collider, Vector3, bool> strike, Color? trail)
        {
            GameObject look = SkillFx.Kept(prefab);
            return look != null ? Launch(look, at, dir, speed, range, radius, pierce, strike, trail, scale) : null;
        }

        /// <summary>
        /// A burning rock or fireball thrown up (its velocity, m/s), falling back as Valheim's own do; a small burst where it lands, striking
        /// what is round it.
        /// </summary>
        public static void Lobbed(string prefab, Vector3 at, Vector3 velocity, float scale, System.Func<Collider, Vector3, bool> strike)
        {
            GameObject look = SkillFx.Kept(prefab);
            if (look == null)
            {
                return;
            }
            Shot s = Launch(look, at, velocity.normalized, velocity.magnitude, 5f, 0.4f, false, strike, null, scale);
            s._gravity = 9.8f;
            s._onEnd = end =>
            {
                SkillFx.FlameBurst(end, Vector3.up, 0.07f);
                SkillFx.Sound(end, 1.5f, "sfx_imp_fireball_explode");
                int n = strike != null ? Physics.OverlapSphereNonAlloc(end, 1.1f, Overlap, Targets, QueryTriggerInteraction.Ignore) : 0;
                for (int i = 0; i < n; i++)
                {
                    GameObject go = Projectile.FindHitObject(Overlap[i]);
                    if (go != null && go != VPlayer.m_localPlayer?.gameObject && go.GetComponent<Character>() != null && s._struck.Add(go))
                    {
                        strike(Overlap[i], end);
                    }
                }
            };
        }

        /// <summary>A phalanx's blade off its place, as the spells' look (great: Greatblade Phalanx's), fast and straight.</summary>
        public static void Glintblade(Vector3 at, Vector3 way, bool great, float range, System.Func<Collider, Vector3, bool> strike, Character heard = null)
        {
            GameObject look = Controller.SpellLook.Make(great ? 523053 : 523043, at, Quaternion.LookRotation(way));
            if (look == null)
            {
                return;
            }
            Heard(heard, 523043, at);
            Shot s = Launch(look, at, way, 28f, range, great ? 0.8f : 0.4f, false, strike, null);
            s._onEnd = end =>
            {
                Object.Destroy(look);
                Controller.SpellLook.Make(great ? 523054 : 523044, end, Quaternion.LookRotation(way), 1f);
                Heard(heard, 522003, end);
            };
        }

        /// <summary>A sound of the effects', which their looks made here (SpellLook) don't play by themselves.</summary>
        internal static void Heard(Character who, int id, Vector3 at) => ErSounds.PlayEffect(who, id, 0f, 8f, at);

        /// <summary>A look made elsewhere, launched as a shot.</summary>
        public static Shot Launch(GameObject look, Vector3 at, Vector3 dir, float speed, float range, float radius, bool pierce,
                                  System.Func<Collider, Vector3, bool> strike, Color? trail, float scale = -1f)
        {
            Shot s = Make("EldenheimPrefabShot", at, dir, speed, range, radius, strike);
            s._pierce = pierce;
            look.transform.SetParent(s.transform, false);
            look.transform.localPosition = Vector3.zero;
            look.transform.localRotation = Quaternion.identity;
            if (scale > 0f)
            {
                look.transform.localScale = Vector3.one * scale;
            }
            if (trail.HasValue)
            {
                s._ribbon = new GameObject("EldenheimShotTrail").AddComponent<Ribbon>();
                s._ribbon.Even = true;
                s._ribbon.Life = 0.3f;
                s._ribbon.Alpha = 0.9f;
                s._ribbon.Tint(trail.Value);
                s._ribbonHalf = 0.03f;
                s._ribbonAxis = Vector3.Cross(Vector3.up, dir).normalized;
                s._wake = SkillFx.Particles(s.transform, "Sparkle", new Color(trail.Value.r, trail.Value.g, trail.Value.b, 0.9f), 0.05f, 0.5f, 0.15f);
                ParticleSystem.EmissionModule e = s._wake.emission;
                e.rateOverDistance = 30f;
            }
            return s;
        }

        /// <summary>Ancient Lightning Spear: a great jagged bolt of red lightning, crackling, flying fast and straight.</summary>
        public static void Bolt(Vector3 at, Vector3 dir, float range, System.Func<Collider, Vector3, bool> strike, float size)
        {
            Shot s = Make("EldenheimLightningSpearShot", at, dir, 45f, range, 0.4f + 0.2f * size, strike);
            Color red = Combat.ElementColour(Combat.Element.RedLightning);
            JaggedBolt.Make(s.transform, 1.5f * size, SkillFx.BoltRed);
            s._wake = SkillFx.Particles(s.transform, "Sparks", red, 0.07f * size, 0.45f, 2.5f);
            ParticleSystem.EmissionModule e = s._wake.emission;
            e.rateOverDistance = 45f;
            s._ribbon = new GameObject("EldenheimBoltTrail").AddComponent<Ribbon>();
            s._ribbon.Even = true;
            s._ribbon.Life = 0.15f;
            s._ribbon.Alpha = 0.6f;
            s._ribbon.Tint(red);
            s._ribbonHalf = 0.1f * size;
            s._ribbonAxis = Vector3.Cross(Vector3.up, dir).normalized;
            s._onEnd = end =>
            {
                GameObject burst = SkillFx.Copy("fx_himminafl_aoe", Combat.GroundAt(end + Vector3.up), false, null);
                SkillFx.TintAll(burst, SkillFx.RedLightning);
                SkillFx.BoltAt(burst);
                SkillFx.Fx(end, "fx_redlightning_burst");
            };
        }
    }
}
