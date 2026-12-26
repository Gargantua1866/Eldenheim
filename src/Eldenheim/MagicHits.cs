using System;
using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// What spells do to whom they meet. A spell's strength is Elden Ring's own numbers against Glintstone Pebble's (152), times
    /// what the catalyst does with that one, times the caster's skill as Valheim reckons a weapon's: shared between Intelligence,
    /// Faith and Arcane as the spell asks for them. Magic and holy damage are Valheim's untyped damage, told apart by the hit's
    /// skill (Intelligence: magic, Faith: holy).
    /// </summary>
    internal static partial class Magic
    {
        private const float Pebble = 152f;

        /// <summary>A spell as it was cast: whatever comes of it later is as strong as it was then.</summary>
        internal sealed class Cast
        {
            public Spell Spell;
            public float Power, Factor;
            public (Skills.SkillType Skill, float Share)[] Skills;
            public short Tier, Level;
            /// <summary>What its first use to anyone earns: a fireball's 1, or for each further turn of one held on an ice shard's 0.2.</summary>
            public float Earns;
        }

        internal static Cast Begin(VPlayer by, Spell spell, ItemDrop.ItemData with)
        {
            float mind = spell.U8(0x22), faith = spell.U8(0x23), arcane = spell.U8(0xE), all = mind + faith + arcane;
            if (all <= 0f)
            {
                (mind, faith, all) = spell.Sorcery ? (1f, 0f, 1f) : (0f, 1f, 1f);
            }
            var c = new Cast
            {
                Spell = spell, Power = with != null ? with.GetDamage().m_damage : 16f, Tier = (short)(with?.m_shared.m_toolTier ?? 0), Level = (short)(with?.m_quality ?? 1),
                Skills = new[] { (Intelligence, mind / all), (Faith, faith / all), (Arcane, arcane / all) }.Where(s => s.Item2 > 0f).ToArray(),
            };
            c.Factor = c.Skills.Sum(s => s.Share * by.GetSkillFactor(s.Skill));
            return c;
        }

        private static void Earn(VPlayer by, Cast cast)
        {
            foreach ((Skills.SkillType skill, float share) in cast.Skills)
            {
                if (cast.Earns > 0f)
                {
                    by.RaiseSkill(skill, cast.Earns * share);
                }
            }
            cast.Earns = 0f;
        }

        // ---- a blow ----

        /// <summary>An attack's or a shot's landing on someone (or, who null, on a thing): its damage if they are an enemy, and its effects.</summary>
        internal static void Land(VPlayer by, Cast cast, Row attack, GameObject go, Character who, bool foe, Collider on, Vector3 at, Vector3 way, Row bullet)
        {
            if (attack != null && foe)
            {
                Hit(by, cast, new float[] { attack.U16(0x50), attack.U16(0x52), attack.U16(0x54), attack.U16(0x56), attack.U16(0x188) }, attack.U8(0x75), attack.F32(0x84), attack.U8(0x72),
                    go, who, on, at, way);
            }
            if (who == null)
            {
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                if (attack != null)
                {
                    Affect(by, who, attack.I32(0x18 + 4 * i), cast);
                }
                if (bullet != null)
                {
                    Affect(by, who, bullet.I32(0x6C + 4 * i), cast);
                }
            }
        }

        /// <summary>How hard each of the game's levels of a blow pushes, from none to those that throw (4, 6, 7, 9, 10): against Valheim, a guess.</summary>
        private static readonly float[] Pushes = { 0f, 10f, 20f, 40f, 80f, 60f, 100f, 60f, 5f, 30f, 120f };

        private static void Hit(VPlayer by, Cast cast, float[] does, int kind, float poise, int level, GameObject go, Character who, Collider on, Vector3 at, Vector3 way)
        {
            if (does.Sum() <= 0f)
            {
                return;
            }
            way.Normalize();
            float factor = cast.Power / Pebble * cast.Skills.Sum(s => s.Share * by.GetRandomSkillFactor(s.Skill)) * Settings.DamageScale.Value;
            var hit = new HitData
            {
                m_toolTier = cast.Tier, m_itemLevel = cast.Level, m_skill = does[1] > 0f || does[4] <= 0f && cast.Spell.Sorcery ? Intelligence : Faith,
                m_skillLevel = cast.Skills.Sum(s => s.Share * by.GetSkillLevel(s.Skill)), m_point = at, m_dir = way, m_hitCollider = on,
                m_pushForce = Pushes[Mathf.Clamp(level, 0, Pushes.Length - 1)] * Settings.WeaponKnockbackScale.Value,
                m_staggerMultiplier = Mathf.Clamp(poise / 6f, 0.25f, 4f) * Settings.PoiseScale.Value, m_backstabBonus = 1f,
                m_dodgeable = true, m_blockable = true, m_ranged = true, m_hitType = HitData.HitType.PlayerHit,
            };
            hit.SetAttacker(by);
            if (who == null)
            {
                // Things: once, with all of it as a blunt blow. Not what players built.
                Piece piece = go.GetComponentInParent<Piece>();
                if (piece == null || !piece.IsPlacedByPlayer())
                {
                    hit.m_damage.m_blunt = does.Sum() * factor;
                    go.GetComponent<IDestructible>().Damage(hit);
                }
                return;
            }
            float body = does[0] * factor;
            switch (kind)
            {
                case 0: hit.m_damage.m_slash = body; break;
                case 2: hit.m_damage.m_pierce = body; break;
                default: hit.m_damage.m_blunt = body; break;
            }
            // Holy: a third more against what Valheim's spirit damage hurts (the undead).
            hit.m_damage.m_damage = (does[1] + does[4]) * factor;
            hit.m_damage.m_spirit = does[4] * factor * 0.35f;
            hit.m_damage.m_fire = does[2] * factor;
            hit.m_damage.m_lightning = does[3] * factor;
            by.GetSEMan().ModifyAttack(hit.m_skill, ref hit);
            CombatLog.Dealt($"{cast.Spell.Name} → {go.name.Replace("(Clone)", "")}", hit.GetTotalDamage());
            who.Damage(hit);
            if (level == 9)
            {
                Controller.Effect(who, 0, 1.5f);
            }
            Earn(by, cast);
        }

        /// <summary>Everyone about the caster, once: an aura's turn, a retaliation, a body of thorns.</summary>
        internal static void Around(VPlayer by, Cast cast, float[] does, int kind, float poise, int level, float radius, Func<Character, int, bool> suits)
        {
            Vector3 middle = by.GetCenterPoint();
            foreach (Character c in Character.GetAllCharacters().Where(c => c != by && suits(c, 1) && Vector3.Distance(c.GetCenterPoint(), middle) < radius + c.GetRadius() && !c.IsDodgeInvincible()).ToList())
            {
                Hit(by, cast, does, kind, poise, level, c.gameObject, c, c.GetCollider(), c.GetCenterPoint(), c.GetCenterPoint() - middle);
            }
        }

        private static readonly AccessTools.FieldRef<Projectile, Character> ShotOwner = AccessTools.FieldRefAccess<Projectile, Character>("m_owner");

        /// <summary>Enemies' shots there go out (shortcut: those of creatures this game runs, as only it knows whose they are; for others' creatures the shot would have to carry it).</summary>
        internal static bool StopShots(VPlayer by, Vector3 at, float radius)
        {
            bool any = false;
            foreach (Projectile p in UnityEngine.Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None))
            {
                Character owner = ShotOwner(p);
                if (owner != null && owner != by && BaseAI.IsEnemy(by, owner) && Vector3.Distance(p.transform.position, at) <= radius + 0.5f)
                {
                    ZNetScene.instance.Destroy(p.gameObject);
                    any = true;
                }
            }
            return any;
        }

        // ---- effects ----

        /// <summary>The casts the local player's own lasting spells are of.</summary>
        internal static readonly Dictionary<int, Cast> Auras = new Dictionary<int, Cast>();
        /// <summary>What a lasting effect sets off: done once nothing goes through the list of them.</summary>
        internal static readonly Queue<Action> Soon = new Queue<Action>();

        /// <summary>An effect of the game's (SpEffectParam) on someone: at once, for a while, or a little nearer to bleeding, frostbite, madness...</summary>
        internal static void Affect(VPlayer by, Character on, int id, Cast cast)
        {
            if (id <= 0 || on == null || on.IsDead() || Controller.Local == null || !Spells.Lasting.TryGetValue(id, out Row e))
            {
                return;
            }
            bool foe = on != by && Controller.Local.Suits(on, 1);
            float lasts = e.F32(8), every = e.F32(0xC);
            // (Bloodflame's builds up a little each tenth of a second for two: all of it at once.)
            if (Builds(e, out int kind) is float builds && builds > 0f)
            {
                Fill(by, on, id, kind, builds, foe, cast);
                return;
            }
            if (Spells.Lasting.TryGetValue(e.I32(0x128), out Row child) && Builds(child, out kind) > 0f)
            {
                Fill(by, on, e.I32(0x128), kind, Builds(child, out _) * Mathf.Max(1f, every > 0f ? lasts / every : 1f), foe, cast);
                return;
            }
            bool heals = e.I32(0xA0) < 0;
            // (Healing burns the undead, by effects of its own: 474 and 475.)
            if (foe && heals || (id == 474 || id == 475) && !(foe && on.GetFaction() == Character.Faction.Undead))
            {
                return;
            }
            if (SpellStatus.Of(id)?.Matters == true)
            {
                if (on == by)
                {
                    Auras[id] = cast;
                }
                on.GetSEMan().AddStatusEffect(SpellStatus.Hash(id), true, cast.Spell.Id, Strength(cast, foe));
                if (!foe && (heals || lasts >= 5f))
                {
                    Earn(by, cast);
                }
            }
            int then = e.I32(0x124);
            if (lasts == 0f && then != id)
            {
                Affect(by, on, then, cast);
            }
        }

        /// <summary>Carried with the effect: above 1.5 an enemy's, the spell's power; else a friend's, how much of a heal or a coat the caster's skill gives.</summary>
        private static float Strength(Cast cast, bool foe) => foe ? Mathf.Max(2f, cast.Power * Mathf.Lerp(0.4f, 1f, cast.Factor) * Settings.DamageScale.Value) : Mathf.Lerp(0.6f, 1f, cast.Factor);

        // Poison, rot, bleeding, frostbite, madness. (Death blight kills only players in the game: not here.)
        internal static readonly int[] BuildUps = { 0xCC, 0xD0, 0xD4, 0x1A8, 0x33C };
        private const int Bleeding = 2, Mad = 4;

        private static float Builds(Row e, out int kind)
        {
            kind = Array.FindIndex(BuildUps, at => e.I32(at) > 0);
            return kind < 0 ? 0f : e.I32(BuildUps[kind]);
        }

        private sealed class Meter
        {
            public float Full, At;
            public int Times;
        }

        private static readonly Dictionary<(Character, int), Meter> Meters = new Dictionary<(Character, int), Meter>();

        /// <summary>
        /// Fills someone's bar; full, the effect itself comes, and the bar is longer the next time. (Elden Ring's enemies have bars of
        /// about 150 to 600; here 200, a boss's 350.) Kept by each caster's own game: two casters fill one each.
        /// </summary>
        private static void Fill(VPlayer by, Character on, int id, int kind, float much, bool foe, Cast cast)
        {
            if (Meters.Count > 100)
            {
                Meters.Keys.Where(k => k.Item1 == null).ToList().ForEach(k => Meters.Remove(k));
            }
            if (!Meters.TryGetValue((on, kind), out Meter m))
            {
                Meters[(on, kind)] = m = new Meter { At = Time.time };
            }
            if (Spells.Lasting[id].F32(8) > 1f && on.GetSEMan().HaveStatusEffect(SpellStatus.Hash(id)))
            {
                return;
            }
            m.Full = Mathf.Max(0f, m.Full - 5f * (Time.time - m.At)) + much;
            m.At = Time.time;
            if (m.Full < (Combat.Boss(on) ? 350f : 200f) * (1f + 0.35f * m.Times))
            {
                return;
            }
            m.Full = 0f;
            m.Times++;
            on.GetSEMan().AddStatusEffect(SpellStatus.Hash(id), true, cast.Spell.Id, Strength(cast, foe));
            if (kind == Bleeding)
            {
                Controller.Show(Controller.Look.Blood, on, on.GetCenterPoint());
            }
            else if (kind == Mad && foe)
            {
                on.Stagger((on.transform.position - by.transform.position).normalized);
            }
            Plugin.Trace($"spell build-up: {new[] { "poison", "rot", "bleeding", "frostbite", "madness" }[kind]} on {on.name}, time {m.Times}");
        }

        internal static void Forget(Character on)
        {
            foreach (int kind in Enumerable.Range(0, BuildUps.Length))
            {
                Meters.Remove((on, kind));
            }
        }

        // ---- Valheim's side of a hit ----

        private static bool IsSpell(HitData hit) => hit.m_skill == Intelligence || hit.m_skill == Faith || hit.m_skill == Arcane;

        private static readonly string[] Resisting = { "Shaman", "SeekerQueen", "GoblinBruteBros", "GoblinBrute_Hildir", "Ghost", "Wraith", "Fenring_Cultist", "DvergerMage", "Charred_Mage", "JotunWitch" };

        /// <summary>Those who know magic themselves take half of it.</summary>
        internal static bool Resists(Character c) => c != null && Array.Exists(Resisting, n => c.name.Contains(n));

        private static Character _struck;

        private static void Struck(Character __instance, HitData hit) => _struck = hit != null && IsSpell(hit) ? __instance : null;

        private static void StruckOver() => _struck = null;

        /// <summary>(Valheim leaves untyped damage out of what it scales: difficulty, a staggered enemy's double.)</summary>
        private static void Scaled(HitData __instance, float multiplier)
        {
            if (IsSpell(__instance))
            {
                __instance.m_damage.m_damage *= multiplier;
            }
        }

        private static void Resisted(HitData __instance, ref HitData.DamageModifier significantModifier)
        {
            Character who = _struck;
            if (who == null || !IsSpell(__instance))
            {
                return;
            }
            _struck = null;  // (once a hit)
            if (__instance.m_skill == Intelligence && __instance.m_damage.m_damage > 0f && Resists(who))
            {
                __instance.m_damage.m_damage *= 0.5f;
                significantModifier = HitData.DamageModifier.Resistant;
            }
            // Elden Ring's fire strikes at once; Valheim's only burns: most of it now, the rest as a burn.
            __instance.m_damage.m_damage += __instance.m_damage.m_fire * 0.7f;
            __instance.m_damage.m_fire *= 0.3f;
            if (who is VPlayer)
            {
                // (Nor does armour count against untyped damage.)
                __instance.m_damage.m_damage = HitData.DamageTypes.ApplyArmor(__instance.m_damage.m_damage, who.GetBodyArmor());
            }
        }

        /// <summary>Magic, fire and holy blows stagger too (Valheim counts only physical ones and lightning).</summary>
        private static void Staggers(ref float damage, HitData hit)
        {
            if (hit != null && IsSpell(hit))
            {
                damage = hit.m_damage.GetTotalDamage() * hit.m_staggerMultiplier;
            }
        }
    }
}
