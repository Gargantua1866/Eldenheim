using System.Collections.Generic;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;
using Eldenheim.Sim;

namespace Eldenheim
{
    /// <summary>
    /// Round 33's skills' strikes: their blasts' shapes, elements and coats, the roars' buffs, poison bursting, Flower
    /// Dragonbolt's mark, Flare, O Serpent's explosion and Moonlight Greatsword's waves off the heavies. ESTIMATED sizes and
    /// shares throughout (from the skills' looks and their wiki pages).
    /// </summary>
    public partial class Combat
    {
        /// <summary>Where a round-33 skill's bullet strikes (see BulletShape): round the player (length 0) or a line ahead.</summary>
        private static bool BulletShape33(string skill, out float radius, out float length)
        {
            length = 0f;
            switch (skill)
            {
                case "War Cry":
                case "Barbaric Roar":
                case "Braggart's Roar": radius = BuffRoar; break;
                case "Troll's Roar": radius = 4f; break;
                case "Hoarah Loux's Earthshaker": radius = 6f; break;
                case "Divine Beast Frost Stomp": radius = 1.8f; length = 7f; break;
                case "The Poison Flower Blooms Twice": radius = 2.2f; break;
                case "Carian Sovereignty": radius = 2.5f; length = 8f; break;
                case "Devonia's Vortex": radius = 4f; break;
                case "White Light Charge": radius = 3.5f; break;
                // (Red Bear Hunt's wind round the fists, just ahead.)
                case "Red Bear Hunt": radius = 1.2f; length = 1.1f; break;
                case "Smithing Art Spears": radius = SpearsRadius; break;
                case "Flower Dragonbolt": radius = 1.5f; break;
                case "Horn Calling": radius = HornsRadius; break;
                case "Eruption": radius = 2f; break;
                case "Prelate's Charge": radius = 2f; length = 2f; break;
                case "Wolf's Assault": radius = 3f; break;
                case "Thunderstorm": radius = 2.5f; break;
                case "Storm Kick": radius = KickRadius; break;
                case "Surge of Faith": radius = SurgeRadius; break;
                case "Zamor Ice Storm": radius = 3.5f; break;
                case "Onyx Lords' Repulsion": radius = 6f; break;
                case "I Command Thee, Kneel!": radius = CommandRadius; break;
                case "Night-and-Flame Stance": radius = 1f; length = BeamLength; break;
                case "Moon-and-Fire Stance": radius = 3.5f; break;
                case "Ice Lightning Sword": radius = 2f; break;
                default: radius = 0f; return false;
            }
            return true;
        }

        /// <summary>Their bullets' damage and stagger, of the part's last blow's.</summary>
        private static bool BulletScale33(string skill, out float damage, out float stagger)
        {
            damage = 1f;
            stagger = 1f;
            switch (skill)
            {
                // The roar's shove: little hurt, a great deal of stagger.
                case "Troll's Roar": damage = 0.5f; stagger = 6f; break;
                case "Hoarah Loux's Earthshaker": damage = 0.8f; stagger = 8f; break;
                case "Onyx Lords' Repulsion": damage = 0.6f; stagger = 3f; break;
                case "Prelate's Charge": damage = 1.25f; break;
                case "Storm Kick": stagger = 1.5f; break;
                case "Thunderstorm": damage = 0.8f; stagger = 1.5f; break;
                case "Zamor Ice Storm": damage = 0.6f; break;
                default: return false;
            }
            return true;
        }

        private static Element Element33(string skill)
        {
            switch (skill)
            {
                case "Divine Beast Frost Stomp":
                case "Wolf's Assault":
                case "Zamor Ice Storm":
                case "Moonlight Greatsword": return Element.Frost;
                case "The Poison Flower Blooms Twice":
                case "Poison Moth Flight": return Element.Poison;
                case "Flower Dragonbolt":
                case "Thunderstorm":
                case "Ancient Lightning Spear": return Element.Lightning;
                case "Eruption":
                case "Prelate's Charge":
                case "Surge of Faith":
                case "Flare, O Serpent": return Element.Fire;
                case "Ruinous Ghostflame":
                case "Ice Lightning Sword": return Element.IceLightning;
                default: return Element.None;
            }
        }

        /// <summary>Of their element alone (bullets): Flower Dragonbolt's and Ancient Lightning Spear's bolts, the ice and frost storms.</summary>
        private static bool AllElement33(string skill, bool bullet) =>
            bullet && (skill == "Flower Dragonbolt" || skill == "Ancient Lightning Spear" || skill == "Divine Beast Frost Stomp" || skill == "Zamor Ice Storm");

        /// <summary>
        /// The buffs' coats (eldenring.wiki.gg): Flare, O Serpent 30 s, Moonlight Greatsword and Ruinous Ghostflame 60 s,
        /// Thunderstorm 40 s, Ice Lightning Sword 45 s.
        /// </summary>
        private static float CoatSeconds33(string skill)
        {
            switch (skill)
            {
                case "Flare, O Serpent": return 30f;
                case "Moonlight Greatsword":
                case "Ruinous Ghostflame": return 60f;
                case "Thunderstorm": return 40f;
                case "Ice Lightning Sword": return 45f;
                default: return 0f;
            }
        }

        /// <summary>How long a roar's buff lasts (Elden Ring's, as the sim's Start sets it; without its FP 6 s); 0 for any other skill.</summary>
        public static float RoarSeconds(string skill, bool full = true) =>
            skill != "War Cry" && skill != "Barbaric Roar" && skill != "Braggart's Roar" ? 0f : !full ? 6f : skill == "Braggart's Roar" ? 60f : 40f;

        /// <summary>The coat a round-33 buff puts on the weapon as it starts (None: none).</summary>
        public static Element StartCoat33(string skill) =>
            skill == "Flare, O Serpent" ? Element.DarkFire : skill == "Moonlight Greatsword" ? Element.Moon
            : skill == "Ruinous Ghostflame" ? Element.BlackFire : skill == "Thunderstorm" ? Element.Lightning
            : skill == "Ice Lightning Sword" ? Element.IceLightning : Element.None;

        /// <summary>The Comet Azur beam's and the lava pool's pulses, and the frost storm's.</summary>
        private const int BeamPulses = 4, PoolPulses = 18, StormPulses = 3;
        private const float BeamEvery = 0.25f, PoolEvery = 0.8f, StormEvery = 0.5f;
        /// <summary>Eruption's pool: each pulse this share of the blow (Valheim's own lava burns for far too much), this wide.</summary>
        private const float PoolShare = 0.138f, PoolRadius = 2f;
        public const float PoolRadius33 = PoolRadius, PoolLast = 15f;
        /// <summary>The least fire a blow of Eruption's and a burn of its lava carry: enough to set alight (Valheim's burning ignores less).</summary>
        private const float EruptionFire = 8f, LavaFire = 3f;

        /// <summary>A burn of Eruption's lava (it always sets alight).</summary>
        private sealed class LavaHit : ActiveHit
        {
        }
        /// <summary>Flower Dragonbolt's mark: lightning taken this much more (charged, uncharged) for this long (eldenring.wiki.gg).</summary>
        public const float DragonboltCharged = 1.17f, DragonboltQuick = 1.12f, DragonboltFor = 20f;
        /// <summary>Poison Flower and Poison Moth Flight on a poisoned target: the poison spent at once, this much more of the blow.</summary>
        private const float PoisonBurst = 2.5f;

        /// <summary>
        /// A round-33 bullet's place and its own ways (as SkillBullet's for the others): where it strikes, whether it is done here.
        /// pullOut: pushes each struck enemy straight away from its centre (Onyx Lords' Repulsion, Troll's Roar).
        /// </summary>
        private bool Bullet33(VPlayer vp, SimPlayer p, string skill, ActiveHit strike, int index, Blade blade, ref Vector3 a, ref Vector3 b, ref float radius,
                             out float pullOut, out bool one, List<string> log)
        {
            pullOut = 0f;
            one = false;
            Transform t = vp.transform;
            ItemDrop.ItemData item = Item(vp, blade);
            AttackKind part = SimPlayer.AsFirst(p.Act.Id.Kind);
            Vector3 tip = GroundAt(blade != null && blade.Valid ? blade.B : t.position + t.forward * 1.5f, t) + Vector3.up * 0.5f;
            switch (skill)
            {
                case "War Cry":
                case "Barbaric Roar":
                case "Braggart's Roar":
                    Shove(vp, radius, log);
                    return true;
                case "Troll's Roar":
                    pullOut = 4f;
                    break;
                case "Hoarah Loux's Earthshaker":
                {
                    // The shout: near and small, a lighter push; the slam's quake wide, the follow-up's smaller. All under the torso.
                    bool shout = part == AttackKind.Skill1 && p.Act.F < 60f;
                    radius = part == AttackKind.Skill2 ? 4f : shout ? 3f : QuakeRadius;
                    a = b = shout ? t.position + Vector3.up : UnderTorso(t) + Vector3.up * 0.5f;
                    pullOut = shout ? 1.33f : 2f;
                    break;
                }
                case "The Poison Flower Blooms Twice":
                    // Round the feet as they land.
                    a = b = GroundAt(t.position + Vector3.up) + Vector3.up * 0.5f;
                    break;
                case "White Light Charge":
                case "Eruption":
                case "Wolf's Assault":
                case "I Command Thee, Kneel!":
                case "Devonia's Vortex":
                    a = b = skill == "Devonia's Vortex" || skill == "White Light Charge" ? GroundAt(t.position + t.forward * 1.5f + Vector3.up) + Vector3.up * 0.5f : tip;
                    if (skill == "Devonia's Vortex")
                    {
                        // Its whirl of gold strikes again and again as it spreads.
                        radius = part == AttackKind.Skill1 ? 4.5f : 3.5f;
                        for (int k = 1; k < (part == AttackKind.Skill1 ? VortexPulses : VortexPulses - 1); k++)
                        {
                            _pending.Add((Time.time + k * VortexEvery, a, radius, strike, item, Element.None));
                        }
                    }
                    if (skill == "Eruption")
                    {
                        // A pool of lava where the weapon came up, burning a few times (far less than Valheim's own lava).
                        var pool = new LavaHit { Attack = strike.Attack, Mv = strike.Mv * PoolShare, GuardDamage = 0.1f, Stop = 0f, Radius = strike.Radius };
                        for (int k = 1; k <= PoolPulses; k++)
                        {
                            _pending.Add((Time.time + k * PoolEvery, a, PoolRadius, pool, item, Element.Fire));
                        }
                    }
                    break;
                case "Flower Dragonbolt":
                case "Horn Calling":
                    // Onto the lock-on target (else ahead, the horns close by), as Thunderbolt's.
                    a = b = (skill == "Horn Calling" && AimAt == null ? GroundAt(t.position + t.forward * HornsAhead + Vector3.up) : ThunderboltAt(t)) + Vector3.up * 0.5f;
                    one = skill == "Flower Dragonbolt";
                    break;
                case "Surge of Faith":
                    // Its blast over the weapon reaches all round the player (its first bullet; the rest are the fire raining down: SkillFx's).
                    if (System.Array.FindIndex(p.Act.Id.Def().Hits, h => h.Throw == 3) != index)
                    {
                        return true;
                    }
                    break;
                case "Thunderstorm":
                    // The storm round the player, crackling: lightning.
                    _pending.Add((Time.time, t.position + Vector3.up * 0.9f, radius, strike, item, Element.Lightning));
                    log.Add($"bullet: {skill} storm, {radius:0.0} m");
                    return true;
                case "Storm Kick":
                    if (part != AttackKind.Skill1)
                    {
                        // The landing's bolt where the blade comes down.
                        _pending.Add((Time.time, LightningAt(t, blade) + Vector3.up * 0.5f, radius, strike, item, Element.Lightning));
                        log.Add($"bullet: {skill} bolt");
                        return true;
                    }
                    // The first part's gust: round the weapon, as its ring is drawn.
                    a = b = KickAt(t, blade) + Vector3.up * 0.9f;
                    break;
                case "Ice Lightning Sword":
                    // As Lightning Slash's: a burst where the blade meets the ground, nearly white, frost and lightning.
                    _pending.Add((Time.time, LightningAt(t, blade) + Vector3.up * 0.5f, radius, strike, item, Element.IceLightning));
                    log.Add($"bullet: {skill} burst");
                    return true;
                case "Zamor Ice Storm":
                    // The storm round the player, freezing a few times.
                    for (int k = 0; k < StormPulses; k++)
                    {
                        _pending.Add((Time.time + k * StormEvery, t.position + Vector3.up * 0.9f, radius, strike, item, Element.Frost));
                    }
                    log.Add($"bullet: {skill} storm, {radius:0.0} m");
                    return true;
                case "Night-and-Flame Stance":
                    if (part == AttackKind.SkillLight)
                    {
                        // The Comet Azur beam: a long line ahead, burning through a few times while it lasts.
                        // (From the weapon, as it is drawn.)
                        // Up or down as aimed, kept while it lasts (SkillFx draws the same).
                        float pitch = AimPitch(vp, blade != null && blade.Valid ? blade.B : t.position + Vector3.up * 1.3f);
                        var beam = new ActiveHit { Attack = strike.Attack, Mv = strike.Mv * 0.6f, GuardDamage = strike.GuardDamage, Stop = 0f, Radius = strike.Radius };
                        for (int k = 0; k < BeamPulses; k++)
                        {
                            _beams.Add((Time.time + k * BeamEvery, blade, pitch, beam, item));
                        }
                        log.Add($"bullet: {skill} beam");
                        return true;
                    }
                    // The flame sweep: a wide fan of fire ahead.
                    _pending.Add((Time.time + 0.15f, t.position + t.forward * FlameAhead + Vector3.up, FlameRadius, strike, item, Element.Fire));
                    return true;
                case "Moon-and-Fire Stance":
                {
                    // The whirl of fire round the player, then the pillars. (Its data has only the weapon's light blows: shares of its own.)
                    bool pillars = p.Act.F >= PillarsUp;
                    _pending.Add((Time.time, t.position + Vector3.up, pillars ? radius + 0.5f : radius,
                                  new ActiveHit { Attack = strike.Attack, Mv = pillars ? PillarsBlow : WhirlBurn, GuardDamage = pillars ? 3f : 0.5f, Stop = 0f, Radius = strike.Radius }, item, Element.Fire));
                    log.Add($"bullet: {skill} {(pillars ? "pillars" : "whirl")}, {radius:0.0} m");
                    return true;
                }
                case "Onyx Lords' Repulsion":
                    if (System.Array.FindIndex(p.Act.Id.Def().Hits, h => h.Throw == 3) != index)
                    {
                        return true;
                    }
                    a = b = tip;
                    pullOut = 5f;
                    break;
                case "Smithing Art Spears":
                    // Round where the weapon comes up out of the ground: struck as the spears do, and again while they stand there.
                    a = b = tip;
                    for (int k = 0; k < SpearsPulses; k++)
                    {
                        _pending.Add((Time.time + 0.1f + k * SpearsEvery, a, radius,
                                      new ActiveHit { Attack = strike.Attack, Mv = strike.Mv * (k == 0 ? 1f : SpearsShare), GuardDamage = strike.GuardDamage * (k == 0 ? 1f : SpearsShare), Stop = 0f, Radius = strike.Radius },
                                      item, Element.None));
                    }
                    log.Add($"bullet: {skill}, {radius:0.0} m at {a:F1}");
                    return true;
                case "Carian Sovereignty":
                    a = t.position + Vector3.up * 0.9f + t.forward * 1f;
                    b = a + t.forward * (radius > 1.5f ? 7f : 4f);
                    break;
            }
            return false;
        }

        /// <summary>Night-and-Flame Stance's comet, this long; its flame: round a point this far ahead, this wide.</summary>
        public const float BeamLength = 18f, FlameAhead = 3f, FlameRadius = 3.5f;
        /// <summary>Moon-and-Fire Stance's heavy: its pillars' frame, their blow, each of the whirl's five burns. ESTIMATED.</summary>
        public const float PillarsUp = 46f;
        private const float PillarsBlow = 1.4f, WhirlBurn = 0.3f;
        /// <summary>Surge of Faith's blast round the player; I Command Thee, Kneel!'s quake. ESTIMATED.</summary>
        public const float SurgeRadius = 3.5f, CommandRadius = 4f;
        /// <summary>Storm Kick's gust: its frame and size, for the ring and the blow alike.</summary>
        public const float KickRing = 24f, KickRadius = 2.5f;

        /// <summary>Storm Kick's gust's middle: under the blade's, at the player's feet.</summary>
        public static Vector3 KickAt(Transform body, Blade blade)
        {
            Vector3 middle = blade != null && blade.Valid ? (blade.A + blade.B) * 0.5f : body.position;
            return new Vector3(middle.x, body.position.y, middle.z);
        }
        /// <summary>Smithing Art's spears: this wide, standing this long, striking this often, each after the first this share. ESTIMATED.</summary>
        public const float SpearsRadius = 2.2f, SpearsLast = 2.4f, HornsRadius = 1.9f, HornsAhead = 2.4f;
        private const int SpearsPulses = 5, VortexPulses = 5;
        private const float SpearsEvery = 0.45f, SpearsShare = 0.4f, VortexEvery = 0.13f, VortexBlow = 1.8f;
        /// <summary>Dragonwound Slash against dragonkind (Drakes, Moder).</summary>
        private const float DragonBonus = 1.2f;

        private static bool Dragonkind(Character c) => c.name.StartsWith("Hatchling") || c.name.StartsWith("Dragon") || c.name.StartsWith("Aspect_Dragon");

        // Who a poison skill struck this act, and whether it was poisoned as it first did.
        private readonly Dictionary<Character, bool> _burst = new Dictionary<Character, bool>();
        private int _burstSerial = -1;

        /// <summary>The armaments that roared, with their roars' damage, and whether one's is on both hands' (power stance). The controller's.</summary>
        public readonly List<(ItemDrop.ItemData Item, float Damage)> Roars = new List<(ItemDrop.ItemData, float)>();
        public bool RoarBoth;

        private float RoarDamage(ItemDrop.ItemData weapon)
        {
            float most = 1f;
            foreach (var roar in Roars)
            {
                if (roar.Item == weapon)
                {
                    return roar.Damage;
                }
                most = RoarBoth ? Mathf.Max(most, roar.Damage) : most;
            }
            return most;
        }

        /// <summary>Carian Sovereignty's blade while it is out (SkillFx's ghost), struck with beside the weapon.</summary>
        public Blade GhostBlade;

        /// <summary>The buff roars' wave: this wide, shoving this far. Hoarah Loux's slam's quake, this wide. ESTIMATED.</summary>
        public const float BuffRoar = 1.9f, QuakeRadius = 4.8f;
        private const float BuffShove = 2f;

        private int _window;
        private readonly HashSet<int> _impacts = new HashSet<int>();

        /// <summary>A roar's wave with no blow in it: every enemy in it pushed straight away (a hit of no damage: its owner pushes it).</summary>
        private void Shove(VPlayer vp, float radius, List<string> log)
        {
            int shoved = 0;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c == vp || c.IsDead() || !BaseAI.IsEnemy(vp, c))
                {
                    continue;
                }
                Vector3 away = Vector3.ProjectOnPlane(c.transform.position - vp.transform.position, Vector3.up);
                if (away.magnitude - c.GetRadius() > radius || Mathf.Abs(c.GetCenterPoint().y - vp.GetCenterPoint().y) > radius + 1f)
                {
                    continue;
                }
                // (As Strike's pull: the push that carries it that far.)
                float mass = c.GetComponent<Rigidbody>()?.mass ?? 50f;
                var push = new HitData { m_point = c.GetCenterPoint(), m_dir = away.sqrMagnitude > 1e-4f ? away.normalized : vp.transform.forward,
                                         m_pushForce = Mathf.Sqrt(200f * BuffShove) * mass / 2.5f, m_staggerMultiplier = 0f, m_blockable = false, m_dodgeable = false,
                                         m_hitType = HitData.HitType.PlayerHit };
                push.SetAttacker(vp);
                c.Damage(push);
                shoved++;
            }
            log.Add($"roar: {shoved} shoved");
        }

        /// <summary>The shoulder's push: again this often (s), this much of the weapon's damage as stagger each time. ESTIMATED.</summary>
        private const float BashEvery = 0.1f, BashStagger = 0.1f;
        /// <summary>Solitary Moon Slash's, gentler: whoever it pushes stays within a short weapon's reach of the slash after. ESTIMATED.</summary>
        private const float SolitaryBash = 0.45f;
        private float _bashNext;

        /// <summary>
        /// The run up to a charged heavy of War Cry's and Braggart's Roar's, and to Solitary Moon Slash's follow-up: the shoulder pushes along
        /// whoever is in the way, with no damage but some stagger (Patches: its owner adds it).
        /// </summary>
        private void ShoulderBash(VPlayer vp, SimPlayer p, Blade right, List<string> log)
        {
            if (p.State != StateKind.Act || Time.time < _bashNext || p.AirAttackState.HasValue)
            {
                return;
            }
            AttackKind kind = p.Act.Id.Kind;
            bool charge = p.Act.Id.IsAttack && (kind == AttackKind.BarbHeavy1Charge || kind == AttackKind.BarbHeavy2Charge);
            if (!charge && !(SkillName(p) == "Solitary Moon Slash" && SimPlayer.ChainPart(p.Act.Id) == 2))
            {
                return;
            }
            ActionDef def = p.Act.Id.Def();
            if (def.Hits.Length == 0 || p.Act.F >= def.Hits[0].To || charge && def.HasCharge && p.Act.F < def.ChargeTo)
            {
                return;
            }
            def.MotionAt(p.Act.F, out _, out _, out float now);
            def.MotionAt(p.Act.F + 2f, out _, out _, out float then);
            float speed = (then - now) * 15f;
            if (speed < 2f)
            {
                return;
            }
            Vector3 ahead = vp.transform.forward, at = vp.transform.position + ahead * 0.5f;
            float stagger = (Item(vp, right)?.GetDamage().GetTotalDamage() ?? 20f) * BashStagger;
            foreach (Character c in Character.GetAllCharacters())
            {
                Vector3 to = c != null ? Vector3.ProjectOnPlane(c.transform.position - at, Vector3.up) : Vector3.zero;
                if (c == null || c == vp || c.IsDead() || !BaseAI.IsEnemy(vp, c) || to.magnitude - c.GetRadius() > 0.7f || Vector3.Dot(to, ahead) < -0.2f
                    || Mathf.Abs(c.transform.position.y - at.y) > 1.5f)
                {
                    continue;
                }
                // (Valheim's push dies off at 100 m/s each second: enough more to keep ahead of the run till the next.)
                float mass = c.GetComponent<Rigidbody>()?.mass ?? 50f;
                if (!charge)
                {
                    // (A skill's: no adrenaline for staggering with it.)
                    LastSkillBlow = Time.time;
                }
                // (One already staggering isn't staggered again and again: each paid Valheim's adrenaline.)
                var push = new HitData { m_point = c.GetCenterPoint(), m_dir = ahead, m_pushForce = TooBig(c) ? 0f : (speed + 100f * BashEvery * 0.5f) * (charge ? 1f : SolitaryBash) * mass / 2.5f,
                                         m_staggerMultiplier = c.IsStaggering() ? 0f : Mathf.Clamp(stagger, 1f, 99f), m_blockable = false, m_dodgeable = false, m_hitType = HitData.HitType.PlayerHit };
                push.SetAttacker(vp);
                c.Damage(push);
                log.Add($"shoulder: {c.name} pushed at {speed:0.0} m/s, force {push.m_pushForce:0}, stagger {stagger:0.0} ({c.GetStaggerPercentage():P0})");
                _bashNext = Time.time + BashEvery;
            }
        }

        /// <summary>The ground under the torso (bent far forward over a slam, it is not over the feet).</summary>
        public static Vector3 UnderTorso(Transform body)
        {
            Animator animator = body.GetComponentInChildren<Animator>();
            Transform spine = animator != null ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
            return GroundAt(new Vector3(spine != null ? spine.position.x : body.position.x, body.position.y + 1f, spine != null ? spine.position.z : body.position.z));
        }

        // --- Spinning Weapon: the weapon spinning in the air ahead, striking again and again ------------------

        /// <summary>The spin strikes what it touches again this often (frames), each blow this share of the data's; its disc this thick (half). ESTIMATED.</summary>
        private const float SpinEvery33 = 6f, SpinBlow = 0.4f, SpinThick = 0.6f;
        private int _spinTurn = -1, _spinAct = -1;

        /// <summary>Spinning Weapon: its one long window struck anew every few frames; true as another turn of it begins.</summary>
        private bool SpinsAgain(SimPlayer p, ref ActiveHit hit)
        {
            if (p.AirAttackState.HasValue || SkillName(p) != "Spinning Weapon")
            {
                return false;
            }
            hit = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * SpinBlow, GuardDamage = hit.GuardDamage * SpinBlow, Stop = 0f, Radius = hit.Radius, SweepA = hit.SweepA, SweepB = hit.SweepB };
            int turn = (int)(p.Act.F / SpinEvery33);
            bool again = turn != _spinTurn || _spinAct != _actSerial;
            _spinTurn = turn;
            _spinAct = _actSerial;
            return again;
        }

        /// <summary>
        /// Carian Spinning Weapon as Elden Ring has it (its rows 303309900 to 303309907, a799_040000's and 040005's scepter): how far ahead the staff spins with its FP and
        /// without; with it, all within 0.8 m of a line from 0.77 m ahead to the staff is struck, with this much magic more, against a Glintstone Pebble's; without, 0.35 m about it.
        /// </summary>
        public const float SpinAhead = 1.7f, SpinAheadWeak = 0.7f, SpinWide = 0.8f, SpinNear = 0.77f, SpinThickWeak = 0.35f, SpinMagic = 30f / 152f, SpinMagicLast = 35f / 152f;

        /// <summary>Where the weapon spins (its middle), upright across the player's front, and half its length.</summary>
        public static void SpinDisc(Transform body, ItemDrop.ItemData item, bool full, out Vector3 centre, out float half)
        {
            half = Mathf.Max(0.5f, item != null ? ThrownReach(item) / ThrownReachShare * 0.5f : 0.5f);
            centre = body.position + Vector3.up * 1.25f + body.forward * (Catalysts.Of(item) == null ? 0.95f : full ? SpinAhead : SpinAheadWeak);
        }

        /// <summary>
        /// Troll's Roar without its FP costs no more stamina than with it (its data's 75 and 80 left none for the slam), and its slam is the
        /// skill button's too, from the heavy's frame.
        /// </summary>
        public static void Tune33()
        {
            int troll = ErData.SkillIndex("Troll's Roar");
            for (int w = 0; troll >= 0 && w < ErData.Weapons.Length; w++)
            {
                foreach (AttackKind first in new[] { AttackKind.Skill1, AttackKind.Skill1Weak })
                {
                    if (ErData.Action(ActionId.SkillAction(w, troll, first)) is ActionDef roar)
                    {
                        roar.CancelSkill = Mathf.Min(roar.CancelSkill, roar.CancelHeavy);
                    }
                }
                foreach ((AttackKind full, AttackKind weak) in new[] { (AttackKind.Skill1, AttackKind.Skill1Weak), (AttackKind.Skill2, AttackKind.Skill2Weak) })
                {
                    Hit[] paid = ErData.Action(ActionId.SkillAction(w, troll, full))?.Hits, free = ErData.Action(ActionId.SkillAction(w, troll, weak))?.Hits;
                    for (int i = 0; paid != null && free != null && i < paid.Length && i < free.Length; i++)
                    {
                        free[i].Stamina = Mathf.Min(free[i].Stamina, paid[i].Stamina);
                    }
                }
            }
        }

        // The Comet Azur beam's burns due: (when, off which blade, hit, item).
        private readonly List<(float At, Blade Off, float Pitch, ActiveHit Hit, ItemDrop.ItemData Item)> _beams = new List<(float, Blade, float, ActiveHit, ItemDrop.ItemData)>();

        /// <summary>A skill's shot's pitch from here (degrees, up positive): at the locked target, else the way the player looks, within 45°.</summary>
        private static float AimPitch(VPlayer vp, Vector3 from)
        {
            Vector3 way = AimAt.HasValue ? (AimAt.Value - from).normalized : vp.GetLookDir();
            return AimAt.HasValue ? Mathf.Asin(Mathf.Clamp(way.y, -1f, 1f)) * Mathf.Rad2Deg : Mathf.Clamp(Mathf.Asin(Mathf.Clamp(way.y, -1f, 1f)) * Mathf.Rad2Deg, -45f, 45f);
        }

        private void Beams(VPlayer vp, SimPlayer p, List<string> log)
        {
            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                var w = _beams[i];
                if (Time.time < w.At)
                {
                    continue;
                }
                _beams.RemoveAt(i);
                _hitThisWindow.Clear();
                // Where it is drawn by now: off the weapon's tip, the way the player faces.
                Vector3 tip = w.Off != null && w.Off.Valid ? w.Off.B : vp.transform.position + Vector3.up * 1.3f, to = tip + AzurBeam.Way(vp.transform, w.Pitch) * Vector3.forward * BeamLength;
                int n = Physics.OverlapCapsuleNonAlloc(tip, to, 1f, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                for (int c = 0; c < n; c++)
                {
                    Strike(vp, p, w.Item, w.Hit, _overlap[c], (tip + to) * 0.5f, 0f, log, new Thrown { Motion = MotionScale(p, w.Hit), Guard = GuardScale(p, w.Hit), Skill = true });
                }
            }
        }

        /// <summary>Away from the blast's centre, this far (flat), for each enemy it struck.</summary>
        private static Vector3? PushOut(Vector3 centre, Collider c, float far) =>
            far > 0f ? Vector3.ProjectOnPlane(c.bounds.center - centre, Vector3.up).normalized * far : (Vector3?)null;

        // Flower Dragonbolt's marked enemies: lightning taken this much more till then.
        private static readonly Dictionary<Character, (float Until, float Mult)> Marked = new Dictionary<Character, (float, float)>();

        /// <summary>Flower Dragonbolt's mark on an enemy (its red lightning while it lasts).</summary>
        public static bool IsMarked(Character c) => c != null && Marked.TryGetValue(c, out var m) && Time.time < m.Until;

        /// <summary>
        /// A blow's round-33 ways, its damage set: the roars' buff, poison burst (or poisoning), Flower Dragonbolt's mark and the
        /// marked's lightning, the black flame's burn.
        /// </summary>
        private void Special33(SimPlayer p, ItemDrop.ItemData weapon, ActiveHit hit, ref HitData data, Character target)
        {
            float roared = RoarDamage(weapon);
            if (roared > 1f)
            {
                data.m_damage.Modify(roared);
            }
            string skill = _asSkill ?? SkillName(p);
            if (hit is LavaHit)
            {
                data.m_damage.m_fire = Mathf.Max(data.m_damage.m_fire, LavaFire);
            }
            else if (skill == "Eruption" && _pendingElement == Element.None && (_asSkill != null || SimPlayer.FullSkill(p.Act.Id)))
            {
                data.m_damage.m_fire = Mathf.Max(data.m_damage.m_fire, EruptionFire);
            }
            if (target == null || target.IsDead())
            {
                return;
            }
            if (IsMarked(target) && data.m_damage.m_lightning > 0f)
            {
                data.m_damage.m_lightning *= Marked[target].Mult;
            }
            bool full = _asSkill != null || p.State == StateKind.Act && SimPlayer.FullSkill(p.Act.Id);
            if (!full)
            {
                return;
            }
            if (skill == "Dragonwound Slash" && Dragonkind(target))
            {
                data.m_damage.Modify(DragonBonus);
            }
            // (Its weapon's blow: its data's 0.65 alone was lighter than a light attack.)
            if (skill == "Devonia's Vortex" && _windowStrike)
            {
                data.m_damage.Modify(VortexBlow);
            }
            switch (skill)
            {
                case "The Poison Flower Blooms Twice":
                case "Poison Moth Flight":
                {
                    // On an enemy already poisoned as the skill first strikes it, the poison bursts: spent, that blow far harder,
                    // and nothing of this skill poisons it again. Else every blow of it poisons, and none bursts (its second
                    // blow burst the poison its first had just put there, or put back what the first had burst).
                    SEMan seman = target.GetSEMan();
                    if (_burstSerial != _actSerial)
                    {
                        _burstSerial = _actSerial;
                        _burst.Clear();
                    }
                    bool first = !_burst.TryGetValue(target, out bool poisoned);
                    if (first)
                    {
                        _burst[target] = poisoned = seman != null && seman.HaveStatusEffect(SEMan.s_statusEffectPoison);
                    }
                    if (poisoned)
                    {
                        seman.RemoveStatusEffect(SEMan.s_statusEffectPoison);
                        data.m_damage.m_poison = 0f;
                    }
                    if (poisoned && first)
                    {
                        data.m_damage.Modify(PoisonBurst);
                        if (skill == "The Poison Flower Blooms Twice")
                        {
                            // Its second bloom, far the greater.
                            Controller.Show(Controller.Look.Bloom, target, target.transform.position);
                        }
                        else
                        {
                            Controller.Show(Controller.Look.PoisonBurst, target, target.GetCenterPoint());
                        }
                        Plugin.Trace($"skill: {skill} bursts {target.name}'s poison");
                    }
                    break;
                }
                case "Flower Dragonbolt":
                    Marked[target] = (Time.time + DragonboltFor, p.Act.Id.Kind == AttackKind.Skill1 ? DragonboltCharged : DragonboltQuick);
                    Controller.Show(Controller.Look.RedMark, target, target.GetCenterPoint());
                    break;
            }
        }

        /// <summary>The black flame's (Ruinous Ghostflame's) burn: their look on what they strike.</summary>
        private void AfterStrike33(SimPlayer p, Character target, HitData data)
        {
            string skill = _asSkill ?? SkillName(p);
            bool black = Element33(skill) == Element.BlackFire || Coat == Element.BlackFire && !(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id));
            if (target != null && !target.IsDead() && black && data.m_damage.m_fire > 0f)
            {
                Controller.Show(Controller.Look.BlackBurn, target, target.GetCenterPoint());
            }
        }

        // --- Flare, O Serpent's charge and Moonlight Greatsword's waves: off the heavies -----------------

        private float _flareUntil;
        private float _moonUntil;
        private ItemDrop.ItemData _flareItem, _moonItem;

        /// <summary>A buff's start (Controller, as the skill begins): Flare's explosion readied, Moonlight's waves.</summary>
        public void Buff33(string skill, ItemDrop.ItemData item)
        {
            Element coat = StartCoat33(skill);
            if (coat != Element.None)
            {
                CoatWith(coat, item, CoatSeconds33(skill));
            }
            if (skill == "Flare, O Serpent")
            {
                _flareUntil = Time.time + CoatSeconds33(skill);
                _flareItem = item;
            }
            if (skill == "Moonlight Greatsword")
            {
                _moonUntil = Time.time + CoatSeconds33(skill);
                _moonItem = item;
            }
        }

        /// <summary>Flare's explosion: this wide, this much of the blow, as fire.</summary>
        public const float FlareRadius = 2.8f, FlareShare = 1.2f;

        /// <summary>Moonlight's wave, this much of the blow.</summary>
        private const float MoonShare = 0.6f;
        private float _moonShot;

        /// <summary>
        /// A charged heavy's, feint's or guard counter's window opening: Moonlight flies, off every swing of it. Flare explodes where the blow
        /// lands (FlareLands).
        /// </summary>
        private void Window33(VPlayer vp, SimPlayer p, ActiveHit hit, Blade main, List<string> log)
        {
            if (p.AirAttackState.HasValue || !Charged(p) && !Feint(p) && !(p.State == StateKind.Act && p.Act.Id.IsAttack && p.Act.Id.Kind == AttackKind.GuardCounter))
            {
                return;
            }
            ItemDrop.ItemData item = Item(vp, main);
            Transform t = vp.transform;
            // (Both hands' blades in one swing: one wave.)
            if (Time.time < _moonUntil && item == _moonItem && Time.time > _moonShot + 0.1f)
            {
                _moonShot = Time.time;
                // A wave of moonlight along the swing: flat, frosty.
                // (From close in, stopping at the first it meets: one right in front isn't passed over.)
                // (Locked on, at the target.)
                Vector3 from = t.position + Vector3.up * 1.1f + t.forward * 0.3f;
                // Up or down as aimed.
                Controller.Show(Controller.Look.Moonlight, null, from, AzurBeam.Way(t, AimPitch(vp, from)) * Vector3.forward, ShotStrike(vp, p, item, new Hit { Mv = hit.Mv * MoonShare, GuardDamage = hit.GuardDamage * MoonShare, Stop = hit.Stop, Radius = hit.Radius }, 1f));
                log.Add($"moonlight: a wave off {p.Act.Id} at frame {p.Act.F:0}");
            }
        }

        private static bool HeavyOrFeint(SimPlayer p) =>
            Heavy(p) || Feint(p);

        private static bool Feint(SimPlayer p) =>
            p.State == StateKind.Act && p.Act.Id.IsAttack && (p.Act.Id.Kind == AttackKind.Feint1 || p.Act.Id.Kind == AttackKind.Feint2);

        /// <summary>A heavy that met nothing in its windows comes down on the ground just after them (as GroundSlam): Flare goes off there.</summary>
        private void FlareGround(VPlayer vp, SimPlayer p, Hit[] hits, Blade blade, List<string> log)
        {
            if (Time.time >= _flareUntil || hits.Length == 0 || blade == null || !blade.Valid || Throws(p) || p.Act.F < hits[0].From || p.Act.F > hits[hits.Length - 1].To + 8f
                || !Physics.CheckCapsule(Vector3.Lerp(blade.A, blade.B, 0.5f), blade.B, Mathf.Max(blade.Radius, 0.05f) + 0.05f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }
            Hit last = hits[hits.Length - 1];
            FlareLands(p, Item(vp, blade), new ActiveHit { Attack = p.Act.Id.Moveset.Info.Attack, Mv = last.Mv, GuardDamage = last.GuardDamage, Radius = last.Radius }, GroundAt(blade.B, vp.transform), log);
        }

        /// <summary>A heavy's blow landing (an enemy, the ground, an object): Flare's charge goes off there, and the buff with it.</summary>
        private void FlareLands(SimPlayer p, ItemDrop.ItemData item, ActiveHit hit, Vector3 at, List<string> log)
        {
            if (Time.time >= _flareUntil || item != _flareItem || !HeavyOrFeint(p) || p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id))
            {
                return;
            }
            ClearBuffs(item);
            _flareUntil = 0f;
            SkillFx.FlareBurst(at);
            var blast = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * FlareShare, GuardDamage = hit.GuardDamage, Stop = 0f, Radius = hit.Radius };
            _pending.Add((Time.time, at, FlareRadius, blast, item, Element.Fire));
            log.Add($"flare: the serpent's explosion at {at:F1}");
        }
    }
}
