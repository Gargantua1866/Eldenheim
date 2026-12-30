using System;
using System.Collections.Generic;
using System.Linq;
using Eldenheim.Fx;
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
    /// skill (Intelligence: magic, Faith: holy); a spell that brings frostbite does a quarter of its magic as Valheim's frost.
    /// </summary>
    internal static partial class Magic
    {
        private const float Pebble = 152f;
        /// <summary>How much of a frost spell's magic is Valheim's frost: the rest hurts those immune to it too.</summary>
        private const float Cold = 0.25f;

        /// <summary>A spell as it was cast: whatever comes of it later is as strong as it was then.</summary>
        internal sealed class Cast
        {
            public Spell Spell;
            public float Power, Factor;
            public (Skills.SkillType Skill, float Share)[] Skills;
            public short Tier, Level;
            /// <summary>What its first use to anyone earns: a fireball's 1, or for each further turn of one held on an ice shard's 0.2.</summary>
            public float Earns;
            /// <summary>It brings frostbite: a quarter of its magic damage is Valheim's frost, and whom it hits has Valheim's frost at once.</summary>
            public bool Frost;
            /// <summary>Whom its freezing mist has frozen: once each.</summary>
            public readonly HashSet<Character> Frozen = new HashSet<Character>();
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
            c.Frost = Spells.Brings(spell).Any(b => (b.Value & 1) != 0 && BuildsUp(b.Key, out int kind, out _) > 0f && kind == Frostbite);
            c.Factor = c.Skills.Sum(s => s.Share * by.GetSkillFactor(s.Skill));
            return c;
        }

        /// <summary>What a cast teaches, in equal parts to each skill the spell asks for (its damage goes by how much of each).</summary>
        private static void Earn(VPlayer by, Cast cast)
        {
            foreach ((Skills.SkillType skill, _) in cast.Skills)
            {
                if (cast.Earns > 0f)
                {
                    by.RaiseSkill(skill, cast.Earns / cast.Skills.Length);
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
                // (Freezing Mist has no damage in the game, only a build-up no creature stays in it long enough for: some each second, a guess.)
                float much = Much.TryGetValue(cast.Spell.Id, out float m) ? m : 1f;
                Hit(by, cast, cast.Spell.Id == FreezingMist ? new[] { 0f, 25f, 0f, 0f, 0f } : Does(attack).Select(d => d * much).ToArray(), attack.U8(0x75), attack.F32(0x84), attack.U8(0x72), go, who, on, at, way, attack.F32(0x10));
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

        private const int FreezingMist = 4420, CrucibleHorns = 7510, Flies = 7210;

        /// <summary>
        /// Against Elden Ring's own numbers, by play: Aspects of the Crucible: Bloom, Zamor Ice Storm, Howl of Shabriri (24 touches of all about, 528 to
        /// each, twice Frenzied Burst's one), Pest Threads (all 30 strike, 450 in all to one, where six or seven did).
        /// </summary>
        private static readonly Dictionary<int, float> Much = new Dictionary<int, float> { { 2006660, 1.1f }, { 4410, 0.75f }, { 7330, 0.45f }, { 7200, 0.25f } };

        /// <summary>An attack's damage: physical, magic, fire, lightning, holy.</summary>
        internal static float[] Does(Row attack) => new float[] { attack.U16(0x50), attack.U16(0x52), attack.U16(0x54), attack.U16(0x56), attack.U16(0x188) };

        /// <summary>How hard each of the game's levels of a blow pushes, from none to those that throw (4, 6, 7, 9, 10): against Valheim, a guess.</summary>
        private static readonly float[] Pushes = { 0f, 10f, 20f, 40f, 80f, 60f, 100f, 60f, 5f, 30f, 120f };

        private static void Hit(VPlayer by, Cast cast, float[] does, int kind, float poise, int level, GameObject go, Character who, Collider on, Vector3 at, Vector3 way, float moves = 0f)
        {
            float all = does.Sum();
            if (all <= 0f && (who == null || moves == 0f || level == 0))
            {
                return;
            }
            way.Normalize();
            // The game's own metres where it moves them far, and below 0 towards the caster (a creature as heavy as a greydwarf goes that
            // far: Valheim's push of v ends after v² / 400 m), not past them.
            float push = Pushes[Mathf.Clamp(level, 0, Pushes.Length - 1)];
            if (who != null && (moves < 0f || moves >= 1f || all <= 0f))
            {
                float far = moves < 0f ? Mathf.Clamp(Vector3.Distance(who.transform.position, by.transform.position) - 1.5f, 0f, -moves) : moves;
                push = Mathf.Max(moves < 0f ? 0f : push, 80f * Mathf.Sqrt(far)) * Mathf.Sign(moves);
            }
            if (who != null && Array.IndexOf(Throws, cast.Spell.Id) >= 0)
            {
                // (Valheim pushes at 20 m/s for force x 2.5 / mass hundredths of a second: twice the mass a metre.)
                push = 2f * Mass(who) * Thrown(Mass(who), Combat.Boss(who));
            }
            bool horns = cast.Spell.Id == CrucibleHorns;
            push = horns ? 0f : push;  // (straight up: below)
            float factor = cast.Power / Pebble * cast.Skills.Sum(s => s.Share * by.GetRandomSkillFactor(s.Skill)) * Settings.DamageScale.Value * Settings.SpellDamageScale.Value;
            var hit = new HitData
            {
                m_toolTier = cast.Tier, m_itemLevel = cast.Level, m_skill = does[1] > 0f || does[4] <= 0f && cast.Spell.Sorcery ? Intelligence : Faith,
                m_skillLevel = cast.Skills.Sum(s => s.Share * by.GetSkillLevel(s.Skill)), m_point = at, m_dir = way, m_hitCollider = on,
                m_pushForce = push * Settings.SpellKnockbackScale.Value,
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
                    if (cast.Spell.U8(0x62) == Stonedigger && Rock(go))
                    {
                        hit.m_damage.m_pickaxe = does.Sum() * factor;  // (what it can mine goes by the staff's tier, as a pickaxe's...)
                        if (hit.m_toolTier == 0 && Ore(go))
                        {
                            hit.m_toolTier = -1;  // (...but the first staffs only plain stone, where Valheim's first pickaxe gets copper, tin and iron)
                        }
                    }
                    else
                    {
                        hit.m_damage.m_blunt = does.Sum() * factor;
                    }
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
            float cold = cast.Frost ? does[1] * Cold : 0f;
            hit.m_damage.m_damage = (does[1] - cold + does[4]) * factor;
            hit.m_damage.m_frost = cold * factor;
            hit.m_damage.m_spirit = does[4] * 0.35f * factor;
            hit.m_damage.m_fire = does[2] * factor;
            hit.m_damage.m_lightning = does[3] * factor;
            if (cast.Spell.Id == Litany)
            {
                (hit.m_damage.m_damage, hit.m_damage.m_spirit) = (0f, does[4] * 1.35f * factor);  // (all of it spirit: as much as before to those that hurts)
            }
            else if (cast.Spell.Id == DeathLightning)
            {
                hit.m_damage.m_spirit += hit.m_damage.m_lightning *= 0.5f;
            }
            by.GetSEMan().ModifyAttack(hit.m_skill, ref hit);
            if (cast.Spell.U8(0x62) == Stonedigger && who.GetDamageModifiers().m_pickaxe is HitData.DamageModifier weak
                && (weak == HitData.DamageModifier.SlightlyWeak || weak == HitData.DamageModifier.Weak || weak == HitData.DamageModifier.VeryWeak))
            {
                (hit.m_damage.m_pickaxe, hit.m_damage.m_damage) = (hit.m_damage.m_pickaxe + hit.m_damage.m_damage, 0f);  // (theirs is all magic: no more than its plain self otherwise)
            }
            CombatLog.Dealt($"{cast.Spell.Name} → {go.name.Replace("(Clone)", "")}", hit.GetTotalDamage());
            who.Damage(hit);
            if (hit.m_damage.m_fire > 0f && SkillFx.KindOf(cast.Spell.Id, 2) == SkillFx.SpellKind.BlackFlame)
            {
                Controller.Show(Controller.Look.BlackBurn, who, who.GetCenterPoint());
            }
            if (all <= 0f && !Combat.Boss(who))
            {
                who.Stagger(hit.m_dir);  // (Rejection: no damage, but it throws them back)
            }
            if (level == 9 || horns)
            {
                Controller.Effect(who, Combat.ThrowUp, !horns ? 1.5f : level == 9 ? 3f : 1f);  // (held to the end, the horns throw as high as Giant Hunt)
            }
            Earn(by, cast);
        }

        internal const int Litany = 6750;
        /// <summary>And what the clouds its strikes leave behind bring: death blight, as Fia's Mist's.</summary>
        internal const int DeathLightning = 5040;
        private const int DeathCloud = 1504001;
        /// <summary>Rejection, Wrath of Gold, Wrath from Afar: what they are for is to throw everyone far off.</summary>
        private static readonly int[] Throws = { 6400, 6410, 2006690 };

        private static float Mass(Character who) => who.GetComponent<Rigidbody>()?.mass ?? 50f;

        /// <summary>How far (m): 14 what weighs as a greydwarf or less (10), 10 a draugr (20), 6 a troll (50), a boss 1.</summary>
        internal static float Thrown(float mass, bool boss) => boss ? 1f : 14f * Mathf.Sqrt(10f / Mathf.Max(mass, 10f));

        internal const int Stonedigger = 4;

        private static bool Rock(GameObject go) =>
            go.GetComponent<MineRock5>() != null || go.GetComponent<MineRock>() != null
            || go.GetComponent<Destructible>() is Destructible d && d != null && d.m_damages.m_pickaxe != HitData.DamageModifier.Immune;

        /// <summary>Metal comes of it, at once or of what it breaks into.</summary>
        private static bool Ore(GameObject go)
        {
            GameObject into = go.GetComponent<Destructible>()?.m_spawnWhenDestroyed;
            return new[] { go.GetComponent<MineRock5>()?.m_dropItems, go.GetComponent<MineRock>()?.m_dropItems, go.GetComponent<DropOnDestroyed>()?.m_dropWhenDestroyed }
                .Where(t => t != null).SelectMany(t => t.m_drops).Any(d => d.m_item != null && Array.Exists(Metals, m => d.m_item.name.StartsWith(m))) || into != null && into != go && Ore(into);
        }

        private static readonly string[] Metals = { "Copper", "Tin", "Iron", "Silver", "Bronze", "BlackMetal", "Flametal" };

        /// <summary>Everyone about the caster, once: an aura's turn, a retaliation, a body of thorns.</summary>
        internal static void Around(VPlayer by, Cast cast, float[] does, int kind, float poise, int level, float radius, Func<Character, int, bool> suits, float moves = 0f)
        {
            Vector3 middle = by.GetCenterPoint();
            foreach (Character c in Character.GetAllCharacters().Where(c => c != by && Vector3.Distance(c.GetCenterPoint(), middle) < radius + c.GetRadius() && !c.IsDodgeInvincible() && suits(c, 1)).ToList())
            {
                Hit(by, cast, does, kind, poise, level, c.gameObject, c, c.GetCollider(), c.GetCenterPoint(), c.GetCenterPoint() - middle, moves);
            }
        }

        private static readonly AccessTools.FieldRef<Projectile, Character> ShotOwner = AccessTools.FieldRefAccess<Projectile, Character>("m_owner");

        private static readonly AccessTools.FieldRef<Projectile, Vector3> ShotGoes = AccessTools.FieldRefAccess<Projectile, Vector3>("m_vel");

        /// <summary>All of Valheim's shots there are. (Looked for among all of a world's objects by each moon, rock and barrier at each of its steps, they took 8 ms a time.)</summary>
        internal static readonly List<Projectile> InFlight = new List<Projectile>();

        /// <summary>
        /// Enemies' shots there go out, or turned they bounce off, magic ones alone (Thops's Barrier) or any (Cherishing Fingers). Each game does so with the shots it
        /// runs, as only it knows whose they are, for the barriers of all players (shortcut: Carian Retaliation's blades come only of a
        /// shot its caster's own game runs; for others' it would have to be told).
        /// </summary>
        internal static bool StopShots(VPlayer by, Vector3 at, float radius, bool turned, bool any = false)
        {
            bool stopped = false;
            InFlight.RemoveAll(p => p == null);
            foreach (Projectile p in InFlight)
            {
                Character owner = ShotOwner(p);
                Vector3 apart = p.transform.position - at, goes = ShotGoes(p);
                // One that goes out does so by where it will be in the next eighth of a second: an arrow is past two metres in a frame or two.
                float soon = turned || goes == Vector3.zero ? 0f : Mathf.Clamp(-Vector3.Dot(apart, goes) / goes.sqrMagnitude, 0f, 0.125f);
                if ((apart + goes * soon).magnitude > radius + 0.5f || turned && !any && !IsMagic(p) || !Against(by, owner))
                {
                    continue;
                }
                if (!turned)
                {
                    Plugin.Trace($"spells: {by.GetPlayerName()} caught {p.name} of {owner.name}");
                    ZNetScene.instance.Destroy(p.gameObject);
                    stopped = true;
                }
                else if (Vector3.Dot(goes, apart) < 0f)
                {
                    ShotGoes(p) = Vector3.Reflect(goes, apart.normalized);
                    stopped = true;
                }
            }
            return stopped;
        }

        private static bool Against(VPlayer by, Character owner) =>
            owner != null && owner != by && (owner is VPlayer other ? other.IsPVPEnabled() && by.IsPVPEnabled() : BaseAI.IsEnemy(by, owner));

        /// <summary>Eternal Darkness: enemies' magic near it goes round it, nearer and nearer, till the black takes it. Arrows, bolts and stones fly on, as in the game. (By the game that runs each shot, as StopShots; the others see it go so.)</summary>
        internal static void DrawIn(VPlayer by, Vector3 at)
        {
            InFlight.RemoveAll(p => p == null);
            foreach (Projectile p in InFlight)
            {
                Vector3 apart = p.transform.position - at, goes = ShotGoes(p);
                if (apart.magnitude > Caster.Pulls || goes == Vector3.zero || !IsMagic(p) || !Against(by, ShotOwner(p)))
                {
                    continue;
                }
                if (apart.magnitude <= Caster.Black)
                {
                    Plugin.Trace($"spells: {by.GetPlayerName()}'s darkness took {p.name} of {ShotOwner(p).name}");
                    ZNetScene.instance.Destroy(p.gameObject);
                    continue;
                }
                Vec3 way = Caster.Orbit(new Vec3(apart.x, apart.y, apart.z), new Vec3(goes.x, goes.y, goes.z), Time.deltaTime);
                ShotGoes(p) = new Vector3(way.X, way.Y, way.Z) + Vector3.up * (p.m_gravity * Time.deltaTime);
            }
        }

        /// <summary>
        /// A staff's, a shaman's or a witch's shot, not an arrow (a fire arrow's still is one), a crossbow's bolt or a stone. (Hexen's is a "lightningbolt"; the Charred
        /// Warlock's fireball and the Fallen Valkyrie's harm by what they burst into.)
        /// </summary>
        private static bool IsMagic(Projectile p)
        {
            if (p.m_skill == Skills.SkillType.ElementalMagic || p.m_skill == Skills.SkillType.BloodMagic || p.name.Contains("lightning"))
            {
                return true;
            }
            if (p.m_skill == Skills.SkillType.Bows || p.m_skill == Skills.SkillType.Crossbows || p.name.Contains("arrow"))
            {
                return false;
            }
            HitData.DamageTypes d = p.m_damage;
            if (d.GetTotalDamage() <= 0f && p.m_spawnOnHit != null && p.m_spawnOnHit.GetComponent<Aoe>() is Aoe burst && burst != null)
            {
                d = burst.m_damage;
            }
            float magic = d.m_fire + d.m_frost + d.m_lightning + d.m_poison + d.m_spirit + d.m_damage;
            return magic > 0f && magic >= d.GetTotalPhysicalDamage();
        }

        // ---- effects ----

        /// <summary>The casts the local player's own lasting spells are of.</summary>
        internal static readonly Dictionary<int, Cast> Auras = new Dictionary<int, Cast>();
        /// <summary>What a lasting effect sets off: done once nothing goes through the list of them.</summary>
        internal static readonly Queue<Action> Soon = new Queue<Action>();

        /// <summary>An effect of the game's (SpEffectParam) on someone: at once, for a while, or a little nearer to bleeding, frostbite, madness...</summary>
        internal static void Affect(VPlayer by, Character on, int id, Cast cast, bool direct = true)
        {
            if (id <= 0 || on == null || on.IsDead() || Controller.Local == null || !Spells.Lasting.TryGetValue(id, out Row e))
            {
                return;
            }
            bool foe = on != by && Controller.Local.Suits(on, 1);
            // (A shot that heals or shields reaches everyone near: which of its effects is whose, they say themselves.)
            if (direct && !Spells.IsFor(e, on == by ? 4 : foe ? 1 : 2))
            {
                return;
            }
            id = id == DeathCloud ? SpellStatus.Blight : id;
            if (id == SpellStatus.Blight || id == SpellStatus.Chill)
            {
                // Valheim's spirit damage for a while after the last touch, and its frost at the first, once a cast: no build-up.
                if (foe && (id == SpellStatus.Blight || cast.Frozen.Add(on)))
                {
                    on.GetSEMan().AddStatusEffect(SpellStatus.Hash(id), true, cast.Spell.Id, Strength(cast, foe));
                    Earn(by, cast);
                }
                return;
            }
            float lasts = e.F32(8);
            if (BuildsUp(id, out int kind, out int full) is float builds && builds > 0f)
            {
                if (kind == Frostbite)
                {
                    // No build-up: Valheim's frost at once (none on those immune to it: SpellStatus.Mist).
                    if (foe)
                    {
                        on.GetSEMan().AddStatusEffect(SpellStatus.Hash(SpellStatus.Chill), true, cast.Spell.Id, Strength(cast, foe));
                        Earn(by, cast);
                    }
                    return;
                }
                Fill(by, on, full, kind, builds, foe, cast);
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
                Affect(by, on, then, cast, false);  // (what it brings on is its bearer's own)
            }
        }

        /// <summary>Carried with the effect: above 1.5 an enemy's, the spell's power; else a friend's, how much of a heal the caster's skill gives.</summary>
        internal static float Strength(Cast cast, bool foe) => foe ? Mathf.Max(2f, cast.Power * Mathf.Lerp(0.4f, 1f, cast.Factor) * Settings.DamageScale.Value) : Mathf.Lerp(0.6f, 1f, cast.Factor);

        /// <summary>What a coat of 1 adds to a plain blow: as a spell's own damage, by the catalyst it was cast with and the caster's skill.</summary>
        internal static float Coats(Cast cast) => cast.Power / Pebble * Mathf.Lerp(0.4f, 1f, cast.Factor) * Settings.SpellDamageScale.Value;

        // Poison, rot, bleeding, frostbite, madness. (Death blight kills only players in the game: not here.)
        internal static readonly int[] BuildUps = { 0xCC, 0xD0, 0xD4, 0x1A8, 0x33C };
        internal static readonly string[] BuildUpNames = { "poison", "rot", "bleeding", "frostbite", "madness" };
        internal const int Bleeding = 2;
        private const int Frostbite = 3, Mad = 4;
        /// <summary>How much fills someone's bar the first time, and a boss's.</summary>
        internal const float Bar = 200f, BossBar = 350f;

        private static float Builds(Row e, out int kind)
        {
            kind = Array.FindIndex(BuildUps, at => e.I32(at) > 0);
            return kind < 0 ? 0f : e.I32(BuildUps[kind]);
        }

        /// <summary>How much this effect fills which of the bars, and the effect that comes of a full one; 0: none.</summary>
        internal static float BuildsUp(int id, out int kind, out int full)
        {
            Row e = Spells.Lasting[full = id];
            float much = Builds(e, out kind);
            if (much <= 0f && Spells.Lasting.TryGetValue(e.I32(0x128), out Row child))
            {
                // (Bloodflame's builds up a little each tenth of a second for two: all of it at once.)
                full = e.I32(0x128);
                much = Builds(child, out kind) * Mathf.Max(1f, e.F32(0xC) > 0f ? e.F32(8) / e.F32(0xC) : 1f);
            }
            return much;
        }

        private sealed class Meter
        {
            public float Full, At, Showed;
            public int Times;
        }

        /// <summary>Swarm of Flies: a third less blood than in the game.</summary>
        internal const float FliesFill = 0.67f;
        private static readonly Dictionary<(Character, int), Meter> Meters = new Dictionary<(Character, int), Meter>();

        /// <summary>
        /// Fills someone's bar; full, the effect itself comes, and the bar is longer the next time. (Elden Ring's enemies have bars of
        /// about 150 to 600; here Bar, a boss's BossBar.) Kept by each caster's own game: two casters fill one each.
        /// </summary>
        private static void Fill(VPlayer by, Character on, int id, int kind, float much, bool foe, Cast cast)
        {
            float full = Combat.Boss(on) ? BossBar : Bar;
            much *= cast.Spell.Id == Flies ? FliesFill : 1f;
            if (foe)
            {
                Earn(by, cast);  // (Poison Mist does nothing else to them)
            }
            if (foe && kind < Bleeding)
            {
                // Valheim's poison, at once: as long of it as this is of a full bar (SpellStatus.Poison).
                on.GetSEMan().AddStatusEffect(SpellStatus.Hash(id), true, cast.Spell.Id, Strength(cast, foe), (short)Mathf.Clamp(much / full * SpellStatus.Whole, 1f, short.MaxValue));
                return;
            }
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
            if (kind == Bleeding && Time.time > m.Showed + 1f)
            {
                // (As the Bleeding Berserkir's each blow does.)
                m.Showed = Time.time;
                Controller.Show(Controller.Look.Blood, on, on.GetCenterPoint());
            }
            if (m.Full < full * (1f + 0.35f * m.Times))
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
            Plugin.Trace($"spell build-up: {BuildUpNames[kind]} on {on.name}, time {m.Times}");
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
        private static bool _bySpell;

        private static void Struck(Character __instance, HitData hit) => _struck = (_bySpell = hit != null && IsSpell(hit)) ? __instance : null;

        private static void StruckOver()
        {
            _struck = null;
            _bySpell = false;
        }

        /// <summary>A spell's frost lasts as long as the spell says (SpellStatus.Mist), not by its damage: Valheim's goes up to 50 seconds.</summary>
        private static bool Freezes(Character __instance) => !_bySpell && !SpellStatus.Burns(__instance);

        /// <summary>No cold, freezing, frost or wet for one Fire's Deadly Sin burns on.</summary>
        private static bool Chills(StatusEffect statusEffect, Character ___m_character) => !SpellStatus.IsCold(statusEffect) || !SpellStatus.Burns(___m_character);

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
