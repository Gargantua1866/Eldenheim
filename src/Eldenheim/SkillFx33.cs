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
                                     RedGlow = new Color(2.8f, 0.25f, 0.15f, 0.95f), Gold = new Color(2.8f, 2f, 0.6f, 0.3f),
                                     RedLightning = new Color(1f, 0.12f, 0.08f, 1f), PaleLightning = new Color(0.85f, 0.94f, 1f, 1f);

        /// <summary>A round-33 skill's swing trail colour (HDR), null for its element's or the weapon's.</summary>
        public static Color? Tint33(string skill)
        {
            switch (skill)
            {
                case "Wolf's Assault": return new Color(2.2f, 2.3f, 2.5f, 1f);
                case "Prelate's Charge": return Combat.ElementColour(Combat.Element.Fire);
                case "The Queen's Black Flame":
                case "Ruinous Ghostflame": return Combat.ElementColour(Combat.Element.BlackFire);
                case "Carian Sovereignty":
                case "Transient Moonlight":
                case "Moon-and-Fire Stance":
                case "Moonlight Greatsword": return MoonBlue;
                case "Dragonwound Slash": return Pink;
                case "Eochaid's Dancing Blade": return RedGlow;
                default: return null;
            }
        }

        /// <summary>A glow on the blade while the skill plays (Dragonwound's aura, Eochaid's red, the gravity's violet).</summary>
        private static Color? GlowTint33(string skill)
        {
            switch (skill)
            {
                case "Dragonwound Slash": return Pink;
                case "Eochaid's Dancing Blade": return RedGlow;
                case "Spinning Gravity Thrust":
                case "Onyx Lords' Repulsion": return PurpleGlow;
                case "White Light Charge": return WhiteGlow;
                default: return null;
            }
        }

        /// <summary>The weapon's coat while the skill plays (Storm Kick's follow-up, the Queen's flame, the Prelate's fire).</summary>
        private static Combat.Element Coat33(string skill, AttackKind kind)
        {
            AttackKind part = SimPlayer.AsFirst(kind);
            switch (skill)
            {
                case "Storm Kick": return part != AttackKind.Skill1 ? Combat.Element.Lightning : Combat.Element.None;
                case "The Queen's Black Flame": return Combat.Element.BlackFire;
                case "Prelate's Charge": return Combat.Element.Fire;
                case "Ancient Lightning Spear": return Combat.Element.Lightning;
                default: return Combat.Element.None;
            }
        }

        /// <summary>The buff roars' roar (their FFX's frame), with no blow: War Cry, Braggart's Roar, Barbaric Roar.</summary>
        private static float RoarFrame(string skill) =>
            skill == "War Cry" || skill == "Barbaric Roar" ? 17f : skill == "Braggart's Roar" ? 44f : -1f;

        private void Started33(ActionId id, string skill)
        {
            switch (skill)
            {
                case "Moon-and-Fire Stance" when id.Kind == AttackKind.SkillHeavy:
                    // A tornado of red and orange flame round the player as it spins.
                    Tornado.Make(Combat.GroundAt(_body.position + Vector3.up), _body, 2.2f, 2f, false, 0.8f,
                                 body: new Color(0.9f, 0.18f, 0.03f, 0.75f), glow: new Color(1f, 0.55f, 0.15f, 0.8f));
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
            Vector3 dir = Aimed(aim);
            Vector3 tip = Tip(right) + Vector3.up * RingLift;
            System.Func<Collider, Vector3, bool> strike = shoot?.Invoke(h, 1f);
            bool first = System.Array.FindIndex(hits, o => o.Throw == 3) == i;
            switch (skill)
            {
                case "Red Bear Hunt" when bullet:
                    // The claws' swipes as gusts (Storm Blade's wind), short.
                    Shot.Wind(chest + _body.forward * 0.8f - Vector3.up * 0.3f, dir, strike, 14f, 5f, 1.8f);
                    break;
                case "Beast's Roar" when bullet:
                    RoarWave(chest + _body.forward * 0.5f, 2.2f);
                    Shot.Wind(chest + _body.forward * 1f - Vector3.up * 0.2f, dir, strike, 30f, 22f, 2.6f);
                    break;
                case "Troll's Roar":
                    RoarWave(chest, 4f);
                    break;
                case "Hoarah Loux's Earthshaker":
                    if (part == AttackKind.Skill1 && h.From < 60f)
                    {
                        RoarWave(chest + Vector3.up * 0.4f, 3f);
                    }
                    else
                    {
                        Quake(tip, part == AttackKind.Skill2 ? 4f : 6f, new Color(1.6f, 1.3f, 0.9f, 0.25f));
                    }
                    break;
                case "Divine Beast Frost Stomp" when bullet:
                    IceFan(part == AttackKind.Skill1 ? 7 : 5, grow: true);
                    break;
                case "The Poison Flower Blooms Twice" when bullet:
                    Fx(Combat.GroundAt(tip), "vfx_blob_attack", "sfx_blob_attack");
                    RimSphere.Make(tip, 2.2f, new Color(0.6f, 2f, 0.3f, 0.8f));
                    break;
                case "Carian Sovereignty" when bullet:
                {
                    // The ghost blade's slam: a line of blue bursts ahead.
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 at = Combat.GroundAt(_body.position + _body.forward * (1.5f + k * 1.8f) + Vector3.up) + Vector3.up * RingLift;
                        GroundRing.Make(at, 1.6f, MoonBlue, k * 0.05f, 0.6f, false, motes: true);
                    }
                    RimSphere.Make(tip, 2.2f, new Color(0.5f, 1.2f, 3f, 0.8f));
                    break;
                }
                case "Dragonwound Slash" when bullet:
                    Shot.Crescent(chest, dir, strike, Pink, 30f, 14f, 2f, 90f, true, Pink);
                    break;
                case "Moon-and-Fire Stance" when part == AttackKind.SkillLight && h.Throw == 0:
                    // Glintstone waves off each swing: flat (the second flipped), short, stopping at the first they strike.
                    Shot.Crescent(chest - Vector3.up * 0.1f, dir, strike, MoonBlue, 26f, 8f, 1.8f, h.From < 25f ? 0f : 180f, false, Glintstone);
                    break;
                case "Moon-and-Fire Stance" when part == AttackKind.SkillHeavy && bullet:
                    FirePillars(_body.position, 3f, 7);
                    break;
                case "Devonia's Vortex" when bullet:
                {
                    Vector3 at = Combat.GroundAt(_body.position + _body.forward * 1.5f + Vector3.up) + Vector3.up * RingLift;
                    Quake(at, part == AttackKind.Skill1 ? 4.5f : 3.5f, Gold);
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
                    Risers(true);
                    break;
                case "Horn Calling":
                    Risers(false);
                    break;
                case "Flower Dragonbolt" when bullet:
                    RedBolts(Combat.GroundAt(Target != null && !Target.IsDead() ? Target.GetCenterPoint()
                                             : _body.position + _body.forward * Combat.ThunderboltAhead + Vector3.up), part == AttackKind.Skill1 ? 5 : 3);
                    break;
                case "Solitary Moon Slash" when bullet:
                    Shot.Crescent(chest, dir, strike, new Color(2.6f, 2.7f, 2.9f, 1f), 32f, 9f, 1.8f, 90f, true, null);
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
                    Phalanx.Make(_body, 4, 1f, shoot != null ? (System.Func<System.Func<Collider, Vector3, bool>>)(() => shoot(h, 1f)) : null);
                    break;
                case "Tremendous Phalanx" when bullet && first:
                    Phalanx.Make(_body, 3, 2f, shoot != null ? (System.Func<System.Func<Collider, Vector3, bool>>)(() => shoot(h, 2.5f)) : null);
                    break;
                case "Eruption":
                    if (h.From >= 60f)
                    {
                        LavaPool(Combat.GroundAt(tip));
                    }
                    break;
                case "Prelate's Charge" when bullet:
                    FlameBurst(_body.position + Vector3.up * 0.6f + _body.forward * 0.8f, _body.forward, 0.35f);
                    break;
                case "Surge of Faith" when bullet:
                {
                    // Fireballs and burning rocks out of the weapon every way.
                    Vector3 from = right != null && right.Valid ? right.B : chest + _body.forward;
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 way = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                        way = (way + Vector3.up * Random.Range(0.05f, 0.35f)).normalized;
                        bool rock = Random.value < 0.4f;
                        Shot.Prefab(rock ? "projectile_lavaRock" : "staff_fireball_projectile", from, way, rock ? 16f : 20f, 9f, 0.4f,
                                    rock ? 0.25f : 0.8f, false, strike, null);
                    }
                    break;
                }
                case "Poison Moth Flight" when !hits.Skip(i + 1).Any(o => o.Throw != 3):
                    Fx(Combat.GroundAt(tip), "vfx_blob_attack");
                    Moths(tip);
                    break;
                case "Wolf's Assault" when bullet:
                    Fx(Combat.GroundAt(tip), "vfx_blob_frost_attack");
                    RimSphere.Make(tip, 3f, new Color(1.6f, 2.2f, 2.8f, 0.8f));
                    break;
                case "Storm Kick" when bullet && part != AttackKind.Skill1:
                {
                    GameObject burst = Copy("fx_himminafl_aoe", Combat.LightningAt(_body, right), false, null);
                    OneBolt(burst);
                    break;
                }
                case "Thunderstorm" when bullet:
                    // Lightning in the storm's wind.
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
                    Shot.Crescent(chest - Vector3.up * 0.15f, dir, strike, MoonBlue, 30f, heavy ? 16f : 10f, heavy ? 2.2f : 2.8f, heavy ? 90f : 0f, true, Glintstone);
                    break;
                }
                case "Zamor Ice Storm" when bullet:
                    Tornado.Make(Combat.GroundAt(_body.position + Vector3.up), null, 3.5f, 1.4f, false, 0.9f,
                                 body: new Color(0.45f, 0.7f, 1f, 0.6f), glow: new Color(1.1f, 1.9f, 3f, 0.85f));
                    Fx(Combat.GroundAt(_body.position + Vector3.up), "vfx_blob_frost_attack");
                    break;
                case "Ancient Lightning Spear" when bullet:
                {
                    Vector3 from = chest + _body.forward * 0.8f + Vector3.up * 0.2f;
                    Shot.Bolt(from, AimFrom(from, aim), part == AttackKind.Skill1 ? 30f : 20f, strike);
                    break;
                }
                case "Regal Beastclaw" when bullet:
                    // Five claws in a fan, low along the ground, tearing it up.
                    for (int k = -2; k <= 2; k++)
                    {
                        Vector3 way = Quaternion.AngleAxis(k * 12f, Vector3.up) * Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
                        Shot claw = Shot.Crescent(Combat.GroundAt(_body.position + way * 0.8f + Vector3.up) + Vector3.up * 0.5f, way, shoot?.Invoke(h, 1f),
                                                  new Color(2.4f, 1.9f, 1.4f, 1f), 18f, 10f, 1.2f, 90f, true, new Color(0.6f, 0.5f, 0.4f, 1f));
                        claw.TearsGround();
                    }
                    break;
                case "Onyx Lords' Repulsion" when bullet && first:
                    GroundRing.Make(tip, 6f, Purple, 0f, 1.2f, false, motes: true);
                    RimSphere.Make(tip, 3f, new Color(1.3f, 0.45f, 2.1f, 0.8f));
                    break;
                case "I Command Thee, Kneel!" when bullet:
                    Quake(tip, 3f, new Color(2.8f, 1.2f, 0.4f, 0.3f));
                    break;
                case "Night-and-Flame Stance":
                    if (part == AttackKind.SkillLight)
                    {
                        Beam(_body.position + Vector3.up * 1.3f + _body.forward * 0.6f, _body.forward, 18f, 1.1f);
                    }
                    else
                    {
                        NightFlames();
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

        /// <summary>Each frame: the buffs' and the skills' continuing looks.</summary>
        private void Update33(SimPlayer p, string skill, bool full, float f, float from, Combat.Blade right,
                              System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot)
        {
            RoarLines(p != null && p.RoarLeft > 0f && p.RoarDamage > 1f);
            AttackKind part = full ? SimPlayer.AsFirst(p.Act.Id.Kind) : AttackKind.Light1;
            float roar = full ? RoarFrame(skill) : -1f;
            if (roar >= 0f && part == AttackKind.Skill1 && from < roar && f >= roar)
            {
                RoarWave(_body.position + Vector3.up * 1.4f + _body.forward * 0.3f, 2.5f);
            }
            WingsOn(full && skill == "Aspects of the Crucible: Wings");
            KromGhost(full && skill == "Carian Sovereignty" ? p : null, f, right);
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

        private const float IceBoltFrame = 38f;

        public void LateUpdate33()
        {
            PoseSkeletons();
            FlapWings();
        }

        // --- The roars --------------------------------------------------------------------------

        /// <summary>
        /// A roar's wave: the Fader's roar's own distortion ring, a pale sphere swelling out, a ring of dust racing over the
        /// ground and dust thrown up off it.
        /// </summary>
        public static void RoarWave(Vector3 at, float radius)
        {
            RimSphere.Make(at, radius, new Color(1.5f, 1.45f, 1.35f, 0.6f));
            Vector3 ground = Combat.GroundAt(at) + Vector3.up * 0.05f;
            GroundRing.Make(ground, radius * 1.1f, new Color(0.9f, 0.85f, 0.75f, 0.3f), 0f, 0.6f, false, motes: true);
            Dust(ground, radius, 50);
        }

        /// <summary>A slam's quake: a ring racing out, a low sphere, dust and rock thrown up round it.</summary>
        public static void Quake(Vector3 at, float radius, Color color)
        {
            GroundRing.Make(at, radius, new Color(color.r, color.g, color.b, 0.35f), 0f, 0.7f, false, motes: true);
            RimSphere.Make(at, radius * 0.6f, new Color(color.r, color.g, color.b, 0.9f));
            Dust(Combat.GroundAt(at) + Vector3.up * 0.05f, radius, 80);
            Sound(at, 3f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
        }

        private static void Dust(Vector3 at, float radius, int count)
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
                Transform spine = (_visual != null ? _visual.transform : _body).GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spine1");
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
        public static void Explosion(Vector3 at, float radius, Color fire, Color smoke)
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
            Sound(at, 3f, "sfx_fireball_staff_explosion", "sfx_lavabomb_explode");
        }

        /// <summary>A short burst of flame (the Prelate's surge), its light.</summary>
        private static void FlameBurst(Vector3 at, Vector3 forward, float emit)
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
            fire.transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward + Vector3.up * 0.4f));
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(fire.transform, false);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.range = 6f;
            light.intensity = 3f;
            fire.Play(true);
            Flare.Make(fire, light, emit, 1f);
        }

        /// <summary>Pillars of fire standing up in a ring round the player (Moon-and-Fire's finish).</summary>
        private static void FirePillars(Vector3 centre, float radius, int count)
        {
            for (int k = 0; k < count; k++)
            {
                Vector3 at = Combat.GroundAt(centre + Quaternion.AngleAxis(k * 360f / count, Vector3.up) * Vector3.forward * radius + Vector3.up);
                ParticleSystem fire = TorchFire("EldenheimFirePillar");
                if (fire == null)
                {
                    return;
                }
                ParticleSystem.MainModule main = fire.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 11f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.5f);
                ParticleSystem.ShapeModule shape = fire.shape;
                shape.angle = 4f;
                shape.radius = 0.35f;
                ParticleSystem.EmissionModule e = fire.emission;
                e.rateOverTime = 350f;
                fire.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up));
                Light light = k % 2 == 0 ? new GameObject("Light").AddComponent<Light>() : null;
                if (light != null)
                {
                    light.transform.SetParent(fire.transform, false);
                    light.transform.localPosition = Vector3.forward * 2f;
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.5f, 0.12f);
                    light.range = 6f;
                    light.intensity = 2.5f;
                }
                fire.Play(true);
                Flare.Make(fire, light, 0.8f, 1.5f);
            }
        }

        /// <summary>
        /// Night-and-Flame's flame: the Redmanes' fire out of the chest, its stream twisting round as it goes and the whole
        /// of it sweeping across the front.
        /// </summary>
        private void NightFlames()
        {
            ParticleSystem fire = TorchFire("EldenheimFlameSweep");
            if (fire == null)
            {
                return;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 11f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.6f);
            main.startSizeMultiplier *= 2.2f;
            main.maxParticles = 4000;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.angle = 22f;
            shape.radius = 0.3f;
            ParticleSystem.VelocityOverLifetimeModule v = fire.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = v.y = v.z = 0f;
            v.orbitalX = v.orbitalY = 0f;
            v.orbitalZ = 2.5f;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 1100f;
            var pivot = new GameObject("EldenheimFlameSweepPivot").transform;
            pivot.SetPositionAndRotation(_body.position + Vector3.up * 1.1f + _body.forward * 0.4f, Quaternion.LookRotation(_body.forward));
            fire.transform.SetParent(pivot, false);
            fire.transform.localRotation = Quaternion.identity;
            pivot.gameObject.AddComponent<Sweep>().Set(-45f, 45f, 0.45f);
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(fire.transform, false);
            light.transform.localPosition = Vector3.forward * 3f;
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.range = 9f;
            light.intensity = 4f;
            fire.Play(true);
            Flare.Make(fire, light, 0.45f, 1.2f);
            Object.Destroy(pivot.gameObject, 1.3f);
        }

        /// <summary>The Comet Azur beam: a long shaft of blue-white light out of the chest, with a softer glow round it.</summary>
        private static void Beam(Vector3 from, Vector3 dir, float length, float life)
        {
            var go = new GameObject("EldenheimBeam");
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir));
            foreach ((float width, Color c) in new[] { (0.35f, new Color(2.2f, 2.6f, 3.2f, 0.9f)), (0.9f, new Color(0.4f, 0.9f, 2.6f, 0.3f)) })
            {
                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(shaft.GetComponent<Collider>());
                shaft.transform.SetParent(go.transform, false);
                // A cylinder runs along its y, 2 long: laid along z.
                shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shaft.transform.localPosition = Vector3.forward * (length * 0.5f);
                shaft.transform.localScale = new Vector3(width, length * 0.5f, width);
                MeshRenderer r = shaft.GetComponent<MeshRenderer>();
                r.sharedMaterial = Unlit(c, false);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ParticleSystem motes = Particles(go.transform, "Motes", new Color(1.2f, 1.8f, 3f, 0.8f), 0.12f, 0.5f, 1.5f);
            ParticleSystem.ShapeModule shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.5f, 0.5f, length);
            shape.position = Vector3.forward * (length * 0.5f);
            ParticleSystem.EmissionModule e = motes.emission;
            e.rateOverTime = 300f;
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
            Sound(at, 2f, "sfx_lavabomb_explode", "sfx_fireball_staff_explosion");
            var go = new GameObject("EldenheimLavaPool");
            go.transform.position = at + Vector3.up * 0.04f;
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(go.transform, false);
            disc.transform.localScale = new Vector3(Combat.PoolRadius33 * 2f, 0.01f, Combat.PoolRadius33 * 2f);
            MeshRenderer r = disc.GetComponent<MeshRenderer>();
            r.sharedMaterial = Unlit(new Color(2.6f, 0.75f, 0.12f, 0.85f), true);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ParticleSystem embers = Particles(go.transform, "Embers", new Color(3f, 1.2f, 0.3f, 1f), 0.08f, 1f, 2f);
            ParticleSystem.ShapeModule shape = embers.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            shape.radius = Combat.PoolRadius33 * 0.8f;
            ParticleSystem.MainModule main = embers.main;
            main.gravityModifier = 0.6f;
            ParticleSystem.EmissionModule e = embers.emission;
            e.rateOverTime = 40f;
            ParticleSystem smoke = Particles(go.transform, "Smoke", new Color(0.15f, 0.12f, 0.1f, 0.35f), 0.9f, 1.6f, 0.4f);
            ParticleSystem.ShapeModule ss = smoke.shape;
            ss.shapeType = ParticleSystemShapeType.Circle;
            ss.rotation = new Vector3(-90f, 0f, 0f);
            ss.radius = Combat.PoolRadius33 * 0.7f;
            ParticleSystem.MainModule sm = smoke.main;
            sm.gravityModifier = -0.15f;
            ParticleSystem.EmissionModule se = smoke.emission;
            se.rateOverTime = 12f;
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = Vector3.up * 0.5f;
            light.type = LightType.Point;
            light.color = new Color(1f, 0.45f, 0.1f);
            light.range = 5f;
            light.intensity = 2.5f;
            go.AddComponent<Fade>().Set(4.2f, true);
        }

        /// <summary>Prelate's Charge: fire left on the ground behind as it charges.</summary>
        private ParticleSystem _prelateFire;

        private void PrelateTrail(bool on)
        {
            if (_prelateFire == null)
            {
                if (!on)
                {
                    return;
                }
                _prelateFire = TorchFire("EldenheimPrelateTrail");
                if (_prelateFire == null)
                {
                    return;
                }
                _prelateFire.transform.SetParent(_body, false);
                _prelateFire.transform.localPosition = new Vector3(0f, 0.1f, -0.4f);
                _prelateFire.transform.localRotation = Quaternion.LookRotation(Vector3.up);
                ParticleSystem.MainModule main = _prelateFire.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                ParticleSystem.ShapeModule shape = _prelateFire.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.8f, 0.2f, 0.1f);
                _prelateFire.Play(true);
            }
            ParticleSystem.EmissionModule e = _prelateFire.emission;
            e.rateOverTime = 0f;
            e.rateOverDistance = on ? 60f : 0f;
        }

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
                m.startColor = new Color(c.r, c.g, c.b, alpha > 0f ? alpha : 1f);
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
            Fx(at, "fx_redlightning_burst");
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
            foreach ((string name, Color c, float size) in new[] { ("Black", new Color(0.03f, 0.01f, 0.01f, 0.85f), 0.35f), ("White", new Color(2f, 2f, 2f, 0.7f), 0.15f) })
            {
                ParticleSystem ps = Particles(go.transform, name, c, size, 0.6f, 0.3f);
                ParticleSystem.MainModule main = ps.main;
                main.gravityModifier = -0.5f;
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(h * 0.6f, h, h * 0.6f);
                ParticleSystem.EmissionModule e = ps.emission;
                e.rateOverTime = name == "Black" ? 45f : 20f;
            }
            go.AddComponent<Fade>().Set(seconds);
        }

        // --- Spears and horns out of the ground ---------------------------------------------------

        /// <summary>
        /// Smithing Art's spears rising in a line ahead (bronze spears, points up), Horn Calling's horns (antlers) round the
        /// target (else ahead).
        /// </summary>
        private void Risers(bool spears)
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized;
            if (spears)
            {
                GameObject spear = ZNetScene.instance?.GetPrefab("SpearBronze");
                for (int k = 0; k < 7; k++)
                {
                    float far = 1.4f + k * 0.65f;
                    Vector3 side = Vector3.Cross(Vector3.up, ahead) * Random.Range(-0.5f, 0.5f);
                    Vector3 at = Combat.TerrainAt(_body.position + ahead * far + side + Vector3.up);
                    var pivot = new GameObject("EldenheimSpear").transform;
                    pivot.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up + ahead * 0.35f + Random.insideUnitSphere * 0.15f));
                    Combat.TipForward(spear, pivot, out _, out _, out _);
                    Riser.Make(pivot.gameObject, 1.6f, k * 0.04f, 1.2f);
                }
                return;
            }
            Vector3 centre = Combat.GroundAt(Target != null && !Target.IsDead() ? Target.GetCenterPoint() : _body.position + ahead * Combat.ThunderboltAhead + Vector3.up);
            for (int k = 0; k < 5; k++)
            {
                Vector3 at = Combat.TerrainAt(centre + Quaternion.AngleAxis(k * 72f + Random.Range(-15f, 15f), Vector3.up) * Vector3.forward * Random.Range(0.3f, 0.9f) + Vector3.up);
                GameObject horn = Solid("HardAntler", at);
                if (horn == null)
                {
                    return;
                }
                horn.transform.rotation = Quaternion.LookRotation(Random.insideUnitSphere * 0.3f + Vector3.up, Random.onUnitSphere) * Quaternion.Euler(-90f, 0f, 0f);
                horn.transform.localScale = Vector3.one * Random.Range(2.2f, 3f);
                Riser.Make(horn, 1.2f, k * 0.05f, 1f);
            }
            Dust(centre + Vector3.up * 0.05f, 1.6f, 30);
        }

        // --- Divine Beast Frost Stomp: Hoarfrost's ice, growing as it goes ------------------------------

        private void IceFan(int rows, bool grow)
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, ahead);
            for (int row = 0; row < rows; row++)
            {
                float out1 = IceFirst + row * IceRow, half = 0.3f + row * 0.25f;
                int count = 1 + row / 2;
                for (int k = 0; k < count; k++)
                {
                    float x = count == 1 ? 0f : Mathf.Lerp(-half, half, k / (count - 1f)) + Random.Range(-0.15f, 0.15f);
                    Vector3 at = Combat.TerrainAt(_body.position + ahead * (out1 + Random.Range(-0.2f, 0.2f)) + side * x + Vector3.up);
                    if (Physics.CheckSphere(at + Vector3.up * 0.5f, 0.5f, Creatures, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }
                    float size = Random.Range(0.28f, 0.4f) * (grow ? 1f + row * 0.3f : 1f);
                    IceCrystal.Make(at, row * IceRowEvery, size, k == count / 2);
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
        private const float WingSpan = 1.9f, WingBack = 0.18f, FlapDegrees = 14f, FlapSpeed = 7f, WingLift = 65f;

        private void WingsOn(bool on)
        {
            if (!on)
            {
                if (_wings != null)
                {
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
            Transform spine = (_visual != null ? _visual.transform : _body).GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spine2");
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
            root.position += spine.position - _body.forward * WingBack - pelvis.position;
            root.SetParent(spine, true);
            Object.Destroy(holder);
            copy.name = "EldenheimWings";
            copy.SetActive(true);
            _wings = copy;
            _wingsAt = Time.time;
            Plugin.Trace($"skill fx: wings on (span {span:0.00} at scale 1)");
        }

        private void FlapWings()
        {
            if (_wings == null || _wingL == null || _wingR == null)
            {
                return;
            }
            // About the wings' own body axis (the player's up): back and forth a little.
            float a = Mathf.Sin((Time.time - _wingsAt) * FlapSpeed) * FlapDegrees;
            _wingL.localRotation = _wingLRest;
            _wingR.localRotation = _wingRRest;
            // (As made they hang down and out: raised up and out from the shoulders, about the back's axis.)
            Vector3 axis = _wings.transform.TransformDirection(_flapAxis), lift = _wings.transform.TransformDirection(_liftAxis);
            _wingL.rotation = Quaternion.AngleAxis(a, axis) * Quaternion.AngleAxis(WingLift, lift) * _wingL.rotation;
            _wingR.rotation = Quaternion.AngleAxis(-a, axis) * Quaternion.AngleAxis(-WingLift, lift) * _wingR.rotation;
        }

        // --- Carian Sovereignty: Krom, blown up huge, blue and see-through, over the weapon --------------

        private Transform _krom;
        private Material _kromMat;
        private Ribbon _kromTrail;
        private float _kromRear;
        /// <summary>Krom's ghost grows to this size (of the sword's), its rear this far above the hands. ESTIMATED.</summary>
        private const float KromSize = 3.2f, KromLift = 0.15f;

        private void KromGhost(SimPlayer p, float f, Combat.Blade right)
        {
            bool on = p != null && right != null && right.Valid;
            if (!on)
            {
                if (_krom != null)
                {
                    Object.Destroy(_krom.gameObject);
                    Object.Destroy(_kromMat);
                    _krom = null;
                    _kromTrail?.DieAfter(_kromTrail.Life);
                    _kromTrail = null;
                }
                return;
            }
            if (_krom == null)
            {
                GameObject prefab = ZNetScene.instance?.GetPrefab("THSwordKrom");
                _krom = new GameObject("EldenheimKromGhost").transform;
                GameObject model = Combat.TipForward(prefab, _krom, out _, out Vector3 a, out Vector3 z);
                if (model == null)
                {
                    Plugin.Report("skill fx: no Krom");
                    return;
                }
                _kromMat = Unlit(new Color(0.45f, 1.1f, 2.8f, 0.35f), false);
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterials = Enumerable.Repeat(_kromMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                // Its rear end (the pommel) a little above the hands, the blade on up from there.
                Quaternion rot = model.transform.localRotation;
                float rear = Mathf.Min((rot * a).z, (rot * z).z);
                model.transform.localPosition = Vector3.forward * (-rear);
                _kromRear = KromLift;
                _kromTrail = new GameObject("EldenheimKromTrail").AddComponent<Ribbon>();
                _kromTrail.Life = 0.35f;
                _kromTrail.Alpha = 0.6f;
                _kromTrail.Tint(new Color(0.4f, 1.1f, 3f, 1f));
                _kromLength = Mathf.Abs((rot * a).z - (rot * z).z);
            }
            // Growing through the first part's charge, full size through its slam and the rest.
            AttackKind part = SimPlayer.AsFirst(p.Act.Id.Kind);
            Hit[] hits = p.Act.Id.Def().Hits;
            float full = hits.Length > 0 ? hits[0].From : 60f;
            float grow = part == AttackKind.Skill1 ? Mathf.Clamp01(f / Mathf.Max(1f, full - 6f)) : 1f;
            float size = Mathf.Lerp(1f, KromSize, grow * grow * (3f - 2f * grow));
            Vector3 along = (right.B - right.A).normalized;
            _krom.SetPositionAndRotation(right.A + along * _kromRear, Quaternion.LookRotation(along, _body.up));
            _krom.localScale = Vector3.one * size;
            _kromMat.color = new Color(0.45f, 1.1f, 2.8f, 0.2f + 0.2f * grow);
            Vector3 start = right.A + along * (_kromRear + _kromLength * size * 0.3f), end = right.A + along * (_kromRear + _kromLength * size);
            _kromTrail?.Add(start, end);
        }

        private float _kromLength = 1.5f;

        // --- Rosus's Summons: three skeletons, ghostly white, swinging with the player --------------------

        private readonly List<(GameObject Root, Dictionary<Transform, Transform> Map, Transform Hand, Vector3 Offset, Material Mat)> _skeletons =
            new List<(GameObject, Dictionary<Transform, Transform>, Transform, Vector3, Material)>();
        private float _skeletonsAt;
        private readonly HashSet<GameObject> _skeletonStruck = new HashSet<GameObject>();
        private System.Func<Collider, Vector3, bool> _skeletonStrike;
        /// <summary>The skeletons stand here round the player (right, up, ahead), this much taller than Valheim's. ESTIMATED.</summary>
        private static readonly Vector3[] SkeletonAt = { new Vector3(-1.8f, 0f, 1.4f), new Vector3(1.8f, 0f, 1.4f), new Vector3(0f, 0f, 2.6f) };
        private const float SkeletonTall = 1.15f;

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
            foreach (Vector3 offset in SkeletonAt)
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
                var map = new Dictionary<Transform, Transform>();
                foreach (Transform t in mine)
                {
                    Transform other = theirs.FirstOrDefault(o => o.name == t.name);
                    if (other != null && t != _visual.transform && other != copy.transform)
                    {
                        map[t] = other;
                    }
                }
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
                Material mat = Unlit(new Color(1.05f, 1.1f, 1.2f, 0f), false);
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
                copy.SetActive(true);
                Vector3 at = _body.position + _body.rotation * offset;
                Dust(Combat.GroundAt(at + Vector3.up) + Vector3.up * 0.05f, 1.2f, 25);
                _skeletons.Add((copy, map, hand, offset, mat));
            }
            _skeletonsAt = Time.time;
        }

        private void EndSkeletons()
        {
            foreach (var s in _skeletons)
            {
                if (s.Root != null)
                {
                    Object.Destroy(s.Root);
                }
                Object.Destroy(s.Mat);
            }
            _skeletons.Clear();
        }

        /// <summary>Each frame of the skill: their fade, and their blows with the player's (along their own copies of its weapon).</summary>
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
            float alpha = Mathf.Clamp01((Time.time - _skeletonsAt) / 0.3f) * Mathf.Clamp01((def.Total - 6f - f) / 10f);
            foreach (var s in _skeletons)
            {
                s.Mat.color = new Color(1.05f, 1.1f, 1.2f, 0.35f * alpha);
            }
            foreach (Hit h in def.Hits)
            {
                if (h.Throw != 0)
                {
                    continue;
                }
                if (from < h.From && f >= h.From)
                {
                    _skeletonStruck.Clear();
                    _skeletonStrike = shoot?.Invoke(h, 1f);
                }
                if (f < h.From || f > h.To || _skeletonStrike == null || right == null || !right.Valid)
                {
                    continue;
                }
                foreach (var s in _skeletons)
                {
                    // The player's blade carried over to the skeleton's place.
                    Vector3 shift = s.Root.transform.position - _body.position;
                    int n = Physics.OverlapCapsuleNonAlloc(right.A + shift, right.B + shift, 0.35f, Overlap, Targets, QueryTriggerInteraction.Ignore);
                    for (int c = 0; c < n; c++)
                    {
                        GameObject go = Projectile.FindHitObject(Overlap[c]);
                        if (go != null && go != _body.gameObject && !_skeletonStruck.Contains(go) && go.GetComponent<Character>() != null && _skeletonStrike(Overlap[c], right.B + shift))
                        {
                            _skeletonStruck.Add(go);
                        }
                    }
                }
            }
        }

        /// <summary>After the pose is written: each skeleton takes the player's pose, where it stands.</summary>
        private void PoseSkeletons()
        {
            foreach (var s in _skeletons)
            {
                if (s.Root == null)
                {
                    continue;
                }
                s.Root.transform.SetPositionAndRotation(_visual.transform.position + _body.rotation * s.Offset, _visual.transform.rotation);
                foreach (KeyValuePair<Transform, Transform> pair in s.Map)
                {
                    if (pair.Key != null && pair.Value != null)
                    {
                        pair.Value.localRotation = pair.Key.localRotation;
                    }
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

    /// <summary>A transform turning about its up from one yaw to another over a time (Night-and-Flame's flame sweeping across).</summary>
    public class Sweep : MonoBehaviour
    {
        private float _from, _to, _over, _start;
        private Quaternion _base;

        public void Set(float from, float to, float over)
        {
            _from = from;
            _to = to;
            _over = over;
            _start = Time.time;
            _base = transform.rotation;
            Update();
        }

        private void Update() =>
            transform.rotation = Quaternion.AngleAxis(Mathf.Lerp(_from, _to, Mathf.Clamp01((Time.time - _start) / _over)), Vector3.up) * _base;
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

    /// <summary>Something out of the ground: rising fast, standing a moment, sinking back (Smithing Art's spears, Horn Calling's horns).</summary>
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
    /// The Glintblade Phalanx: glintstone blades (the frost staff's shards) floating over the player's head, rolling slowly in
    /// place; one at a time they fly at an enemy in front of the player (its front half) once one is near.
    /// </summary>
    public class Phalanx : MonoBehaviour
    {
        private Transform _owner;
        private readonly List<Transform> _blades = new List<Transform>();
        private System.Func<System.Func<Collider, Vector3, bool>> _strike;
        private float _end, _next, _scale;
        /// <summary>They last this long, look this far for an enemy, fire this often. ESTIMATED.</summary>
        private const float Life = 12f, Reach = 14f, Every = 0.35f;

        public static void Make(Transform owner, int count, float scale, System.Func<System.Func<Collider, Vector3, bool>> strike)
        {
            var go = new GameObject("EldenheimPhalanx");
            Phalanx p = go.AddComponent<Phalanx>();
            p._owner = owner;
            p._strike = strike;
            p._scale = scale;
            p._end = Time.time + Life;
            p._next = Time.time + 0.5f;
            for (int i = 0; i < count; i++)
            {
                GameObject look = SkillFx.Kept("staff_iceshard_projectile");
                if (look == null)
                {
                    break;
                }
                look.transform.SetParent(go.transform, false);
                look.transform.localScale = Vector3.one * scale;
                p._blades.Add(look.transform);
            }
            p.Update();
        }

        private void Update()
        {
            if (_owner == null || Time.time > _end)
            {
                Destroy(gameObject);
                return;
            }
            // Over the head in a row across, rolling in place.
            transform.SetPositionAndRotation(_owner.position + Vector3.up * (2.2f + 0.25f * _scale), _owner.rotation);
            float gap = 0.55f * _scale;
            for (int i = 0; i < _blades.Count; i++)
            {
                float x = (i - (_blades.Count - 1) * 0.5f) * gap;
                _blades[i].localPosition = new Vector3(x, Mathf.Sin(Time.time * 2f + i) * 0.05f, 0f);
                _blades[i].localRotation = Quaternion.AngleAxis(Time.time * 60f + i * 40f, Vector3.forward);
            }
            if (_blades.Count == 0)
            {
                Destroy(gameObject);
                return;
            }
            if (Time.time < _next || _strike == null)
            {
                return;
            }
            Character target = Nearest();
            if (target == null)
            {
                return;
            }
            _next = Time.time + Every;
            Transform blade = _blades[_blades.Count - 1];
            _blades.RemoveAt(_blades.Count - 1);
            Vector3 from = blade.position;
            Shot.Launch(blade.gameObject, from, (target.GetCenterPoint() - from).normalized, 28f, Reach + 4f, 0.4f * _scale, false, _strike(), SkillFx.Glintstone);
        }

        /// <summary>The nearest enemy of the owner's within reach in front of it (its front half).</summary>
        private Character Nearest()
        {
            Character me = _owner.GetComponent<Character>();
            Character best = null;
            float bestD = Reach * Reach;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c == me || c.IsDead() || me != null && !BaseAI.IsEnemy(me, c))
                {
                    continue;
                }
                Vector3 to = c.GetCenterPoint() - _owner.position;
                float d = to.sqrMagnitude;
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
        /// A crescent as Vacuum Slice's, in a colour, this fast, far and big, rolled (90: upright, 0: flat; 180 flat, flipped),
        /// through what it meets or not, its sparkling trail in a colour (null: white, faint).
        /// </summary>
        public static Shot Crescent(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike, Color colour, float speed, float range,
                                    float size, float roll, bool pierce, Color? sparkle)
        {
            bool upright = Mathf.Abs(Mathf.DeltaAngle(roll, 90f)) < 45f || Mathf.Abs(Mathf.DeltaAngle(roll, -90f)) < 45f;
            Shot s = Make("EldenheimCrescentShot", at, dir, speed, range, upright ? 0.45f : size * 0.55f, strike);
            s._pierce = pierce;
            s._tall = upright ? size * 0.55f : 0.45f;
            var turn = new GameObject("Roll").transform;
            turn.SetParent(s.transform, false);
            turn.localRotation = Quaternion.Euler(0f, 0f, roll);
            turn.localScale = Vector3.one * size;
            var blade = new GameObject("Crescent");
            blade.transform.SetParent(turn, false);
            blade.AddComponent<MeshFilter>().sharedMesh = CrescentMesh();
            MeshRenderer r = blade.AddComponent<MeshRenderer>();
            r.sharedMaterial = SkillFx.Unlit(colour, false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._ribbon = new GameObject("EldenheimCrescentTrail").AddComponent<Ribbon>();
            s._ribbon.Even = true;
            s._ribbon.Life = 0.22f;
            s._ribbon.Alpha = sparkle.HasValue ? 0.18f : 0.15f;
            if (sparkle.HasValue)
            {
                // (Its colour at no more than 1: in HDR the faint trail drew as a solid sheet.)
                Color c = sparkle.Value;
                s._ribbon.Tint(new Color(c.r, c.g, c.b) / Mathf.Max(1f, Mathf.Max(c.r, c.g, c.b)));
            }
            // (A flat one's across its middle only: as wide as the crescent, it trailed a sheet.)
            s._ribbonHalf = upright ? size * 0.5f : size * 0.12f;
            s._ribbonAxis = upright ? Vector3.up : Vector3.Cross(Vector3.up, dir).normalized;
            Color mote = sparkle ?? new Color(1f, 1f, 1f, 0.8f);
            s._wake = SkillFx.Particles(turn, "Wake", new Color(mote.r, mote.g, mote.b, 0.9f), 0.06f, sparkle.HasValue ? 0.6f : 0.3f, 0.1f);
            ParticleSystem.ShapeModule shape = s._wake.shape;
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
            shape.radius = 0.5f;
            ParticleSystem.EmissionModule emission = s._wake.emission;
            emission.rateOverDistance = sparkle.HasValue ? 40f : 18f;
            Light glow = new GameObject("Light").AddComponent<Light>();
            glow.transform.SetParent(s.transform, false);
            glow.type = LightType.Point;
            glow.color = new Color(colour.r, colour.g, colour.b) / Mathf.Max(colour.r, colour.g, colour.b);
            glow.range = 3f;
            glow.intensity = 1.5f;
            return s;
        }

        /// <summary>Regal Beastclaw's claws: tearing the ground up as they go (dust, and bits of rock thrown up).</summary>
        public void TearsGround()
        {
            ParticleSystem dust = SkillFx.Particles(transform, "Dust", new Color(0.42f, 0.36f, 0.28f, 0.5f), 0.5f, 1f, 0.6f);
            dust.transform.localPosition = Vector3.down * 0.45f;
            ParticleSystem.EmissionModule de = dust.emission;
            de.rateOverDistance = 14f;
            ParticleSystem.MainModule dm = dust.main;
            dm.gravityModifier = -0.05f;
            ParticleSystem rocks = SkillFx.Particles(transform, "Rocks", new Color(0.1f, 0.09f, 0.08f, 1f), 0.08f, 0.9f, 4f);
            rocks.transform.localPosition = Vector3.down * 0.45f;
            rocks.transform.localRotation = Quaternion.LookRotation(Vector3.up);
            ParticleSystem.ShapeModule rs = rocks.shape;
            rs.shapeType = ParticleSystemShapeType.Cone;
            rs.angle = 35f;
            ParticleSystem.EmissionModule re = rocks.emission;
            re.rateOverDistance = 10f;
            ParticleSystem.MainModule rm = rocks.main;
            rm.gravityModifier = 1.5f;
            ParticleSystem.ColorOverLifetimeModule fade = rocks.colorOverLifetime;
            fade.enabled = false;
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

        /// <summary>A look made elsewhere, launched as a shot (a phalanx's blade off its place).</summary>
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

        /// <summary>Ancient Lightning Spear: a spear of lightning (a bright blue shaft, crackling sparks) flying fast and straight.</summary>
        public static void Bolt(Vector3 at, Vector3 dir, float range, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimLightningSpearShot", at, dir, 45f, range, 0.5f, strike);
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.Destroy(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(s.transform, false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.12f, 0.9f, 0.12f);
            MeshRenderer r = shaft.GetComponent<MeshRenderer>();
            r.sharedMaterial = SkillFx.Unlit(new Color(1.2f, 2.2f, 3.4f, 1f), false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._wake = SkillFx.Particles(s.transform, "Sparks", Combat.ElementColour(Combat.Element.Lightning), 0.06f, 0.35f, 2f);
            ParticleSystem.EmissionModule e = s._wake.emission;
            e.rateOverDistance = 25f;
            s._ribbon = new GameObject("EldenheimBoltTrail").AddComponent<Ribbon>();
            s._ribbon.Even = true;
            s._ribbon.Life = 0.15f;
            s._ribbon.Alpha = 0.6f;
            s._ribbon.Tint(Combat.ElementColour(Combat.Element.Lightning));
            s._ribbonHalf = 0.08f;
            s._ribbonAxis = Vector3.Cross(Vector3.up, dir).normalized;
            Light glow = new GameObject("Light").AddComponent<Light>();
            glow.transform.SetParent(s.transform, false);
            glow.type = LightType.Point;
            glow.color = new Color(0.5f, 0.75f, 1f);
            glow.range = 5f;
            glow.intensity = 3f;
            s._onEnd = end =>
            {
                GameObject burst = SkillFx.Copy("fx_himminafl_aoe", Combat.GroundAt(end + Vector3.up), false, null);
                SkillFx.BoltAt(burst);
            };
        }
    }
}
