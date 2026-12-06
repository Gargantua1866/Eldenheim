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
                case "Troll's Roar": radius = 4f; break;
                case "Hoarah Loux's Earthshaker": radius = 6f; break;
                case "Divine Beast Frost Stomp": radius = 1.8f; length = 7f; break;
                case "The Poison Flower Blooms Twice": radius = 2.2f; break;
                case "Carian Sovereignty": radius = 1.6f; length = 8f; break;
                case "Devonia's Vortex": radius = 4f; break;
                case "White Light Charge": radius = 3.5f; break;
                case "Smithing Art Spears": radius = 1.4f; length = 5f; break;
                case "Flower Dragonbolt": radius = 1.5f; break;
                case "Horn Calling": radius = 1.6f; break;
                case "Eruption": radius = 2f; break;
                case "Prelate's Charge": radius = 2f; length = 2f; break;
                case "Wolf's Assault": radius = 3f; break;
                case "Thunderstorm": radius = 2.5f; break;
                case "Storm Kick": radius = 2.5f; break;
                case "Zamor Ice Storm": radius = 3.5f; break;
                case "Onyx Lords' Repulsion": radius = 6f; break;
                case "I Command Thee, Kneel!": radius = 3f; break;
                case "Night-and-Flame Stance": radius = 1f; length = 18f; break;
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
                case "Divine Beast Frost Stomp": damage = 2.5f; break;
                case "Onyx Lords' Repulsion": damage = 0.6f; stagger = 3f; break;
                case "Storm Kick": stagger = 1.5f; break;
                case "Thunderstorm": stagger = 1.5f; break;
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
                case "The Queen's Black Flame": return Element.BlackFire;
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

        /// <summary>The coat a round-33 buff puts on the weapon as it starts (None: none).</summary>
        public static Element StartCoat33(string skill) =>
            skill == "Flare, O Serpent" ? Element.DarkFire : skill == "Moonlight Greatsword" ? Element.Frost
            : skill == "Ruinous Ghostflame" ? Element.BlackFire : skill == "Thunderstorm" ? Element.Lightning
            : skill == "Ice Lightning Sword" ? Element.IceLightning : Element.None;

        /// <summary>The Comet Azur beam's and the lava pool's pulses, and the frost storm's.</summary>
        private const int BeamPulses = 4, PoolPulses = 5, StormPulses = 3;
        private const float BeamEvery = 0.25f, PoolEvery = 0.8f, StormEvery = 0.5f;
        /// <summary>Eruption's pool: each pulse this share of the blow (Valheim's own lava burns for far too much), this wide.</summary>
        private const float PoolShare = 0.12f, PoolRadius = 1.6f;
        public const float PoolRadius33 = PoolRadius;
        /// <summary>Flower Dragonbolt's mark: lightning taken this much more (charged, uncharged) for this long (eldenring.wiki.gg).</summary>
        private const float DragonboltCharged = 1.17f, DragonboltQuick = 1.12f, DragonboltFor = 20f;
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
            Vector3 tip = GroundAt(blade != null && blade.Valid ? blade.B : t.position + t.forward * 1.5f) + Vector3.up * 0.5f;
            switch (skill)
            {
                case "Troll's Roar":
                    pullOut = 4f;
                    break;
                case "Hoarah Loux's Earthshaker":
                    // The shout: near and small; the slam's quake wide, the follow-up's smaller.
                    radius = part == AttackKind.Skill2 ? 4f : p.Act.F < 60f ? 3f : 6f;
                    a = b = (part == AttackKind.Skill1 && p.Act.F < 60f ? t.position + Vector3.up : tip);
                    pullOut = 2f;
                    break;
                case "The Poison Flower Blooms Twice":
                case "White Light Charge":
                case "Eruption":
                case "Wolf's Assault":
                case "I Command Thee, Kneel!":
                case "Devonia's Vortex":
                    a = b = skill == "Devonia's Vortex" || skill == "White Light Charge" ? GroundAt(t.position + t.forward * 1.5f + Vector3.up) + Vector3.up * 0.5f : tip;
                    if (skill == "Devonia's Vortex")
                    {
                        radius = part == AttackKind.Skill1 ? 4.5f : 3.5f;
                    }
                    if (skill == "Eruption")
                    {
                        // A pool of lava where the weapon came up, burning a few times (far less than Valheim's own lava).
                        var pool = new ActiveHit { Attack = strike.Attack, Mv = strike.Mv * PoolShare, GuardDamage = 0.1f, Stop = 0f, Radius = strike.Radius };
                        for (int k = 1; k <= PoolPulses; k++)
                        {
                            _pending.Add((Time.time + k * PoolEvery, a, PoolRadius, pool, item, Element.Fire));
                        }
                    }
                    break;
                case "Flower Dragonbolt":
                case "Horn Calling":
                    // Onto the lock-on target (else ahead), as Thunderbolt's.
                    a = b = ThunderboltAt(t) + Vector3.up * 0.5f;
                    one = true;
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
                        Vector3 from = t.position + Vector3.up * 1.3f, to = from + t.forward * length33Beam;
                        var beam = new ActiveHit { Attack = strike.Attack, Mv = strike.Mv * 0.6f, GuardDamage = strike.GuardDamage, Stop = 0f, Radius = strike.Radius };
                        for (int k = 0; k < BeamPulses; k++)
                        {
                            _beams.Add((Time.time + k * BeamEvery, from, to, beam, item));
                        }
                        log.Add($"bullet: {skill} beam");
                        return true;
                    }
                    // The flame sweep: a wide fan of fire ahead.
                    _pending.Add((Time.time + 0.15f, t.position + t.forward * 2.5f + Vector3.up, 3f, strike, item, Element.Fire));
                    return true;
                case "Moon-and-Fire Stance":
                    // The pillars of fire round the player.
                    _pending.Add((Time.time, t.position + Vector3.up, radius, strike, item, Element.Fire));
                    return true;
                case "Onyx Lords' Repulsion":
                    if (System.Array.FindIndex(p.Act.Id.Def().Hits, h => h.Throw == 3) != index)
                    {
                        return true;
                    }
                    a = b = tip;
                    pullOut = 5f;
                    break;
                case "Smithing Art Spears":
                case "Carian Sovereignty":
                    a = t.position + Vector3.up * 0.9f + t.forward * 1f;
                    b = a + t.forward * (radius > 1.5f ? 7f : 4f);
                    break;
            }
            return false;
        }

        private const float length33Beam = 18f;

        // The Comet Azur beam's burns due: (when, from, to, hit, item).
        private readonly List<(float At, Vector3 From, Vector3 To, ActiveHit Hit, ItemDrop.ItemData Item)> _beams =
            new List<(float, Vector3, Vector3, ActiveHit, ItemDrop.ItemData)>();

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
                int n = Physics.OverlapCapsuleNonAlloc(w.From, w.To, 1f, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                for (int c = 0; c < n; c++)
                {
                    Strike(vp, p, w.Item, w.Hit, _overlap[c], (w.From + w.To) * 0.5f, 0f, log, new Thrown { Motion = MotionScale(p, w.Hit), Guard = GuardScale(p, w.Hit) });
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
        private void Special33(SimPlayer p, ref HitData data, Character target)
        {
            if (p.RoarLeft > 0f && p.RoarDamage > 1f)
            {
                data.m_damage.Modify(p.RoarDamage);
            }
            string skill = _asSkill ?? SkillName(p);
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
            switch (skill)
            {
                case "The Poison Flower Blooms Twice":
                case "Poison Moth Flight":
                {
                    // On a poisoned enemy the poison bursts: spent at once, the blow far harder. Else it poisons.
                    SEMan seman = target.GetSEMan();
                    if (seman != null && seman.HaveStatusEffect(SEMan.s_statusEffectPoison))
                    {
                        seman.RemoveStatusEffect(SEMan.s_statusEffectPoison);
                        data.m_damage.m_poison = 0f;
                        data.m_damage.Modify(PoisonBurst);
                        SkillFx.Visual("vfx_blob_attack", target.GetCenterPoint());
                        Plugin.Trace($"skill: {skill} bursts {target.name}'s poison");
                    }
                    break;
                }
                case "Flower Dragonbolt":
                    Marked[target] = (Time.time + DragonboltFor, p.Act.Id.Kind == AttackKind.Skill1 ? DragonboltCharged : DragonboltQuick);
                    SkillFx.MarkRed(target, DragonboltFor);
                    break;
            }
        }

        /// <summary>The black flames' (Ruinous Ghostflame's, the Queen's) burn: their look on what they strike.</summary>
        private void AfterStrike33(SimPlayer p, Character target, HitData data)
        {
            string skill = _asSkill ?? SkillName(p);
            bool black = Element33(skill) == Element.BlackFire || Coat == Element.BlackFire && !(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id));
            if (target != null && !target.IsDead() && black && data.m_damage.m_fire > 0f)
            {
                SkillFx.BlackBurn(target, 3f);
            }
        }

        // --- Flare, O Serpent's charge and Moonlight Greatsword's waves: off the heavies -----------------

        private float _flareUntil;
        private float _moonUntil;
        private ItemDrop.ItemData _flareItem, _moonItem;

        /// <summary>A buff's start (Controller, as the skill begins): Flare's explosion readied, Moonlight's waves.</summary>
        public void Buff33(string skill, ItemDrop.ItemData item)
        {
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
            Element coat = StartCoat33(skill);
            if (coat != Element.None)
            {
                CoatWith(coat, item, CoatSeconds33(skill));
            }
        }

        /// <summary>Flare's explosion: this wide, this much of the blow, as fire.</summary>
        private const float FlareRadius = 2.8f, FlareShare = 1.2f;

        /// <summary>A heavy's (guard counter's, heavy jump attack's) first window opening: Flare explodes (spent), Moonlight flies.</summary>
        private void Window33(VPlayer vp, SimPlayer p, ActiveHit hit, Blade main, List<string> log)
        {
            if (!Heavy(p) || p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id))
            {
                return;
            }
            ItemDrop.ItemData item = Item(vp, main);
            Transform t = vp.transform;
            if (Time.time < _flareUntil && item == _flareItem)
            {
                _flareUntil = 0f;
                Vector3 at = GroundAt(main != null && main.Valid ? main.B : t.position + t.forward * 1.5f) + Vector3.up * 0.5f;
                SkillFx.Explosion(at, FlareRadius, new Color(3f, 0.9f, 0.15f, 1f), new Color(0.04f, 0.03f, 0.03f, 0.85f));
                var blast = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * FlareShare, GuardDamage = hit.GuardDamage, Stop = hit.Stop, Radius = hit.Radius };
                _pending.Add((Time.time, at, FlareRadius, blast, item, Element.Fire));
                log.Add("flare: the serpent's explosion");
            }
            if (Time.time < _moonUntil && item == _moonItem)
            {
                // A wave of moonlight along the swing: flat, frosty.
                Vector3 from = t.position + Vector3.up * 1.1f + t.forward * 0.6f;
                Shot.Crescent(from, t.forward, ShotStrike(vp, p, item, new Hit { Mv = hit.Mv, GuardDamage = hit.GuardDamage, Stop = hit.Stop, Radius = hit.Radius }, 1f),
                              SkillFx.MoonBlue, 26f, 12f, 1.6f, 0f, true, SkillFx.FrostTrail);
                log.Add("moonlight: a wave off the heavy");
            }
        }
    }
}
