using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    /// <summary>
    /// Bows and crossbows: the sim's shots (SimPlayer's Player.Ranged.cs) become Valheim's own projectiles, from the
    /// weapon's own arrows or bolts, hitting with what Valheim's shot would, scaled by how long Elden Ring's shot takes.
    /// </summary>
    public partial class Combat
    {
        /// <summary>A kind of bow: how fast an arrow leaves it and falls (of the weapon's own), and what a shot costs (ESTIMATES, to play).</summary>
        private struct BowKind
        {
            /// <summary>Seconds from one shot to the next in Elden Ring's clips.</summary>
            public float Cycle;
            public float Speed, Gravity, Stamina;
            public int Style;
        }

        private static BowKind KindOf(int weapon)
        {
            switch (ErData.Weapons[weapon].Category)
            {
                case 51: return new BowKind { Cycle = 1.2f, Speed = 0.95f, Gravity = 1.25f, Stamina = 0.8f, Style = ArrowLight };
                case 45: return new BowKind { Cycle = 3.7f, Speed = 1.3f, Gravity = 0.6f, Stamina = 1.25f, Style = ArrowHeavy };
                default: return new BowKind { Cycle = 1.7f, Speed = 1f, Gravity = 1f, Stamina = 1f };
            }
        }

        /// <summary>
        /// A bow's shot against Valheim's: the same damage over time. Valheim's skill shortens its draw (the Bows skill,
        /// to a fifth); Elden Ring's draw is always as long, so here the skill is in the damage.
        /// </summary>
        public static float ShotShare(ItemDrop.ItemData bow, int weapon, float skill)
        {
            float valheim = DrawSeconds(bow, skill) + 0.6f;
            float share = KindOf(weapon).Cycle / valheim;
            // The greatbow's long shot would grow to 3.4 times: kept between.
            return ErData.Weapons[weapon].Category == 45 ? 1.2f + 0.65f * (share - 1.2f) : share;
        }

        private static int _plainBow = -1;
        private static int PlainBow => _plainBow >= 0 ? _plainBow : _plainBow = System.Array.FindIndex(ErData.Weapons, w => w.Name == "Bow");

        private static float DrawSeconds(ItemDrop.ItemData bow, float skill) =>
            bow.m_shared.m_attack.m_drawDurationMin * Mathf.Lerp(1f, 0.2f, skill);

        /// <summary>A bow shot's stamina: what Valheim's draw drains over its length, for as much as the shot does of it.</summary>
        public static float ShotStamina(VPlayer vp, ItemDrop.ItemData bow, int weapon)
        {
            float skill = vp.GetSkillFactor(bow.m_shared.m_skillType);
            float drain = bow.GetDrawStaminaDrain();
            drain += drain * vp.GetEquipmentAttackStaminaModifier();
            vp.GetSEMan().ModifyAttackStaminaUsage(drain, ref drain);
            return drain * DrawSeconds(bow, skill) * Mathf.Min(ShotShare(bow, weapon, skill), 1.6f) * KindOf(weapon).Stamina;
        }

        // --- Ammunition -------------------------------------------------------------

        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> AmmoItem = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_ammoItem");

        /// <summary>Everything the player could shoot: what a quiver of Warfare's holds (its patches make the rest of the inventory's methods see that), then the inventory.</summary>
        private static List<ItemDrop.ItemData> Carried(VPlayer vp)
        {
            IEnumerable<ItemDrop.ItemData> InOrder(Inventory inv) => inv?.GetAllItems().OrderBy(i => i.m_gridPos.y * inv.GetWidth() + i.m_gridPos.x) ?? Enumerable.Empty<ItemDrop.ItemData>();
            return InOrder(Echo.Quiver(vp)).Concat(InOrder(vp.GetInventory())).ToList();
        }

        /// <summary>The heavy button's arrows are the next kind: not with a bow whose heavy is a shot of its own (Warfare's), but for a skill's.</summary>
        public static bool NextAmmo(SimPlayer p, ItemDrop.ItemData weapon) =>
            p != null && p.AltAmmo && (p.State == StateKind.Act && p.Act.Id.Skill >= 0 || !Echo.Charges(weapon));

        /// <summary>The arrows (bolts) the weapon shoots now: the chosen ones, else the inventory's first. next: the kind after those, in the inventory's order.</summary>
        public static ItemDrop.ItemData AmmoFor(VPlayer vp, ItemDrop.ItemData weapon, bool next)
        {
            string type = weapon?.m_shared.m_ammoType;
            if (string.IsNullOrEmpty(type))
            {
                return null;
            }
            Inventory inv = vp.GetInventory();
            ItemDrop.ItemData chosen = AmmoItem(vp);
            if (chosen == null || !inv.ContainsItem(chosen) || chosen.m_shared.m_ammoType != type)
            {
                chosen = inv.GetAmmoItem(type);
            }
            if (!next || chosen == null)
            {
                return chosen;
            }
            List<ItemDrop.ItemData> carried = Carried(vp);
            List<string> kinds = carried.Where(i => i.m_shared.m_ammoType == type && i.m_shared.m_itemType == chosen.m_shared.m_itemType)
                .Select(i => i.m_shared.m_name).Distinct().ToList();
            string want = kinds[(kinds.IndexOf(chosen.m_shared.m_name) + 1) % kinds.Count];
            return carried.First(i => i.m_shared.m_name == want);
        }

        /// <summary>Takes up to count of that ammunition from the quiver or the inventory, each its own Attack.UseAmmo; returns how many there were.</summary>
        private static int TakeAmmo(VPlayer vp, Attack attack, ItemDrop.ItemData ammo, int count)
        {
            Inventory inv = vp.GetInventory();
            int taken = 0;
            while (taken < count)
            {
                ItemDrop.ItemData stack = inv.ContainsItem(ammo) ? ammo : Carried(vp).FirstOrDefault(i => i.m_shared.m_name == ammo.m_shared.m_name);
                if (stack == null)
                {
                    break;
                }
                Echo.UseAmmo(attack, stack, () => inv.RemoveItem(stack, 1));
                taken++;
            }
            return taken;
        }

        // --- Shooting -----------------------------------------------------------------

        /// <summary>Where a shot aims: the lock-on target's centre, else what the camera's middle is on.</summary>
        public static Vector3 ShotAim(VPlayer vp)
        {
            if (AimAt.HasValue)
            {
                return AimAt.Value;
            }
            Transform cam = GameCamera.instance != null ? GameCamera.instance.transform : null;
            Vector3 look = cam != null ? cam.forward : vp.GetLookDir();
            Vector3 from = cam != null ? cam.position : vp.GetEyePoint();
            // From beside the player on, so nothing between the camera and the player counts.
            from += look * Mathf.Max(0f, Vector3.Dot(vp.GetEyePoint() - from, look) + 1f);
            RaycastHit[] hits = Physics.RaycastAll(from, look, 200f, AttackMask | GroundMask, QueryTriggerInteraction.Ignore);
            float near = hits.Where(h => h.collider.GetComponentInParent<VPlayer>() != vp).Select(h => h.distance).DefaultIfEmpty(120f).Min();
            return from + look * near;
        }

        /// <summary>Where an arrow leaves from: the weapon in the hand, unless something solid is between it and the body.</summary>
        public static Vector3 ShotOrigin(VPlayer vp, Transform weapon)
        {
            Vector3 chest = vp.transform.position + Vector3.up * (vp.IsCrouching() ? 0.8f : 1.3f);
            Vector3 from = weapon != null ? weapon.position : chest + vp.transform.forward * 0.5f;
            return Physics.Linecast(chest, from, GroundMask, QueryTriggerInteraction.Ignore) ? chest : from;
        }

        /// <summary>The way a shot leaves from there to its aim; with something right beside it there, the way the player looks.</summary>
        public static Vector3 ShotWay(VPlayer vp, Vector3 from, Vector3 aim)
        {
            Vector3 dir = (aim - from).normalized;
            return AimAt.HasValue || Vector3.Dot(dir, vp.transform.forward) >= 0.1f ? dir : vp.GetLookDir();
        }

        // The Pulley Crossbow's other two bolts of a shot in the air, landed by then or not (Elden Ring's frames: five apart).
        private const float PulleyEvery = 5f / Consts.ANIM_FPS;
        private int _airBolts, _airBow;
        private float _airBoltAt;
        /// <summary>The last shot's attack, for the Pulley Crossbow's second and third bolts.</summary>
        private Attack _shotAttack;
        private float _shotBoost = 1f;

        /// <summary>The shots of a bow or crossbow due this tick; true while one is what acts (nothing of it strikes by itself).</summary>
        private bool Shots(VPlayer vp, SimPlayer p, List<string> log)
        {
            if (_airBolts > 0 && Time.time >= _airBoltAt)
            {
                _airBoltAt += PulleyEvery;
                _airBolts--;
                Shoot(vp, p, p.Grip == Grip.TwoHandLeft, _airBow, null, 2 - _airBolts, log);
            }
            if (p.AirAttackState is AirAttack air)
            {
                if (!SimPlayer.IsRanged(air.Moveset.Weapon))
                {
                    return false;
                }
                if (!air.HitDone && air.F >= air.Def.From)
                {
                    p.MarkHit();
                    Shoot(vp, p, p.Grip == Grip.TwoHandLeft, air.Moveset.Weapon, null, 0, log);
                    if (ErData.Weapons[air.Moveset.Weapon].Name == "Pulley Crossbow")
                    {
                        _airBow = air.Moveset.Weapon;
                        _airBolts = 2;
                        _airBoltAt = Time.time + PulleyEvery;
                    }
                }
                return true;
            }
            if (p.State != StateKind.Act || !SimPlayer.IsRangedAct(p.Act.Id))
            {
                return false;
            }
            ActionId id = p.Act.Id;
            Hit[] hits = id.Def().Hits;
            for (int i = 0; i < hits.Length; i++)
            {
                if ((p.Act.Landed & (1u << i)) == 0 && p.Act.F >= hits[i].From)
                {
                    p.Act.Landed |= 1u << i;
                    Shoot(vp, p, p.LeftShoots(id), id.A, SimPlayer.FullSkill(id) ? SkillName(p) : null, i, log);
                }
            }
            return true;
        }

        private void Shoot(VPlayer vp, SimPlayer p, bool left, int weaponClass, string skill, int index, List<string> log)
        {
            Controller c = Controller.Local;
            ItemDrop.ItemData weapon = left ? c?.Left : c?.Right;
            if (weapon == null)
            {
                return;
            }
            bool crossbow = SimPlayer.IsCrossbow(weaponClass);
            // A skill's bolts are the same from any crossbow.
            float bolt = crossbow && SkillName(p) == null ? BoltShare(weaponClass) : 1f;
            bool spread = bolt == SpreadBolt;
            if (crossbow)
            {
                p.SetLoaded(left, false);
            }
            ItemDrop.ItemData ammo = AmmoFor(vp, weapon, NextAmmo(p, weapon));
            ShotSkill s = SkillShot(skill);
            // (Warfare's bows' heavy: an arrow it makes a fan of, or a greatbow's, up, and a rain of them where it aimed.)
            Attack rain = SkillName(p) == null && p.State == StateKind.Act && SimPlayer.IsShot(p.Act.Id.Kind) ? c.TakeRain() : null;
            Attack attack = rain ?? Borne(vp, weapon, weapon.m_shared.m_attack);
            if (index == 0 && ammo != null)
            {
                StartEcho(vp, weapon, attack, rain != null);
            }
            int arrows = ammo != null ? TakeAmmo(vp, attack, ammo, spread ? SpreadAmmo : s.Ammo) : 0;
            if (arrows == 0)
            {
                if (index == 0)
                {
                    vp.Message(MessageHud.MessageType.Center, "$msg_outof " + weapon.m_shared.m_ammoType);
                }
                return;
            }
            float skillFactor = vp.GetSkillFactor(weapon.m_shared.m_skillType);
            BowKind kind = crossbow ? new BowKind { Speed = 1f, Gravity = 1f, Stamina = 1f, Style = 0 } : KindOf(weaponClass);
            // A skill's arrows do Valheim's own shot's damage whatever the bow's class; unpaid, no more than a plain shot of the Bow class.
            float damage = (crossbow ? bolt : SkillName(p) == null ? ShotShare(weapon, weaponClass, skillFactor)
                            : skill != null ? 1f : Mathf.Min(1f, ShotShare(weapon, PlainBow, skillFactor))) * s.Damage;
            float stagger = s.Stagger * bolt;
            if (skill == null && SimPlayer.StanceDraws(p.State == StateKind.Act ? p.Act.Id.Skill : -1))
            {
                // Not paid for: less than a plain shot, and through nothing.
                damage *= UnpaidStance;
                stagger = UnpaidStance;
            }
            else if (skill == null && (SkillName(p) == "Barrage" || SkillName(p) == "Rancor Shot"))
            {
                // Not paid for, it still shoots as quickly: for no more than it would have done.
                damage *= SkillShot(SkillName(p)).Damage;
                stagger = SkillShot(SkillName(p)).Stagger;
            }
            // Rains and Sky Shot shoot upward, paid for or not.
            bool upward = IsRain(SkillName(p)) || SkillName(p) == "Sky Shot";
            if (skill == null && upward)
            {
                damage *= IsRain(SkillName(p)) ? UnpaidRain : UnpaidSky;
                stagger = IsRain(SkillName(p)) ? UnpaidRain : UnpaidSky;
            }
            if (index == 0)
            {
                // Determination's and Royal Knight's Resolve's one blow is this whole shot.
                _shotBoost = Boosting > 0f && _boostItem == weapon ? _boost : 1f;
                if (_shotBoost > 1f)
                {
                    _boost = 1f;
                    _boostItem = null;
                }
            }
            damage *= _shotBoost * RoarDamage(weapon);
            // Flare, O Serpent: the next plain shot's arrow explodes. (Not from a Pulley or Spread Crossbow, its class changed since.)
            bool flare = skill == null && bolt == 1f && Time.time < _flareUntil && _flareItem == weapon;
            if (flare)
            {
                ClearBuffs(weapon);
            }
            Vector3 from = ShotOrigin(vp, c.ShotFrom(left)), aim = ShotAim(vp), dir = ShotWay(vp, from, aim);
            if (attack.m_launchAngle != 0f && !AimAt.HasValue && crossbow)
            {
                dir = Quaternion.AngleAxis(attack.m_launchAngle, Vector3.Cross(Vector3.up, dir)) * dir;
            }
            Quaternion facing = Quaternion.LookRotation(upward ? dir + Vector3.up * 1.4f : dir);
            if (skill == "Repeating Fire" && index % 4 != 0)
            {
                // Twelve bolts' smoke hid the shooter: only every fourth's, the sound for the rest.
                SkillFx.Fx(from, "sfx_arbalest_fire");
            }
            else
            {
                weapon.m_shared.m_triggerEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
                attack.m_triggerEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
                attack.m_burstEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
            }
            vp.AddNoise(attack.m_attackStartNoise);
            Game.instance.IncrementPlayerStat(PlayerStatType.ArrowsShot);
            if (weapon.m_shared.m_useDurability && index == 0)
            {
                Echo.Run(attack, "DoNonAttack", () => weapon.m_durability -= weapon.m_shared.m_useDurabilityDrain * Game.m_durabilityRate);
            }
            if (attack.m_recoilPushback != 0f)
            {
                vp.ApplyPushback(-vp.transform.forward, attack.m_recoilPushback * s.Recoil);
            }
            if (index == 0)
            {
                c.PayShot(weapon, crossbow ? -1 : weaponClass, rain?.m_attackStamina);
            }
            var shot = new Arrow
            {
                Weapon = weapon, Ammo = ammo, Attack = attack, Damage = damage, Stagger = stagger, Push = s.Push, Speed = kind.Speed * s.Speed, Gravity = kind.Gravity * s.Gravity,
                Style = flare ? ArrowFlare : s.Style != 0 ? s.Style : kind.Style, Skill = skill != null || flare, Stock = new[] { arrows },
                // (As much over time from any bow: the Bow class's is Valheim's own, 2 a shot.)
                Adrenaline = crossbow ? 1f : kind.Cycle / KindOf(PlainBow).Cycle, Great = SimPlayer.IsGreatbow(weaponClass), Scale = SkillBlow(p) ? Settings.SkillDamageScale.Value : 1f,
            };
            if (flare)
            {
                // (Of Valheim's own shot, as the bows' skills.)
                var blast = new Arrow { Weapon = weapon, Ammo = ammo, Damage = _shotBoost * RoarDamage(weapon), Scale = Settings.SkillDamageScale.Value };
                shot.Lands = (_, at) =>
                {
                    SkillFx.FlareBurst(at);
                    Blast(vp, blast, null, at, FlareRadius, FlareShare, Element.Fire);
                };
            }
            if (rain != null)
            {
                Vector3 ahead = Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
                shot.Speed = shot.Gravity = 1f;
                if (Echo.Fans(weapon))
                {
                    // (Warfare adds the others as this one leaves, plain ones: so is this.)
                    shot.Style = flare ? ArrowFlare : 0;
                    shot.Great = false;
                    Fire(vp, shot, from, dir);
                    log.Add($"shot: {weapon.m_shared.m_name} {ammo.m_shared.m_name} fan x{damage * rain.m_damageMultiplier:0.00}");
                    return;
                }
                Fire(vp, shot, from, Quaternion.AngleAxis(rain.m_launchAngle, Vector3.Cross(Vector3.up, ahead)) * ahead);
                log.Add($"shot: {weapon.m_shared.m_name} {ammo.m_shared.m_name} rain");
                return;
            }
            if (skill != null && SkillShoots(vp, p, skill, shot, from, dir, arrows, log))
            {
                return;
            }
            if (spread)
            {
                // (Short of bolts, only those there are.)
                int bolts = arrows < SpreadAmmo ? arrows : SpreadBolts;
                FireSpread(vp, shot, from, dir, bolts);
                log.Add($"shot: {weapon.m_shared.m_name} {ammo.m_shared.m_name} spread, {bolts} x{damage:0.00}");
                return;
            }
            if (crossbow && index > 0 && skill == null && _shotAttack != null)
            {
                (shot.Attack, shot.Burst) = (null, _shotAttack);
            }
            Projectile flies = Fire(vp, shot, from, dir, s.Spread);
            _shotAttack = shot.Burst;
            if (upward)
            {
                Lob(flies, from, aim);
            }
            log.Add($"shot: {weapon.m_shared.m_name} {ammo.m_shared.m_name}{(skill != null ? " " + skill : "")} x{damage:0.00} → {(AimAt.HasValue ? "target" : "look")} {Vector3.Distance(from, aim):0} m");
        }

        /// <summary>One arrow or bolt to fire.</summary>
        private class Arrow
        {
            public ItemDrop.ItemData Weapon, Ammo;
            /// <summary>The Valheim attack it is shot by, for other mods; null: one only seen, or another of the same shot (Burst).</summary>
            public Attack Attack;
            /// <summary>The shot's attack as other mods left it for its first bolt (the damage of one of Warfare's locked shots), for the rest.</summary>
            public Attack Burst;
            public float Damage = 1f, Stagger = 1f, Push = 1f, Speed = 1f, Gravity = 1f, Adrenaline = 1f, Scale = 1f;
            // Scale: SkillDamageScale, on a skill's.
            public int Style;
            public bool Blockable = true, Skill, Great;
            /// <summary>The arrows paid for this shot that can still stick in an archery target (which gives them back), for all of its projectiles.</summary>
            public int[] Stock;
            /// <summary>What happens where it lands (Flare, O Serpent's explosion).</summary>
            public System.Action<Collider, Vector3> Lands;
        }

        /// <summary>As Attack.FireProjectileBurst, fully drawn.</summary>
        private static Projectile Fire(VPlayer vp, Arrow s, Vector3 from, Vector3 dir, float spread = 0f)
        {
            if (s.Attack == null)
            {
                return Fire(vp, s, s.Burst ?? s.Weapon.m_shared.m_attack, from, dir, spread);
            }
            // (Its own copy: Warfare's steadied, perfect and locked shots change it for the one arrow.)
            Attack attack = s.Attack.Clone();
            AttackAmmo(attack) = LastUsedAmmo(attack) = s.Ammo;
            AttackDrawn(attack) = 1f;
            Projectile flies = null;
            AsCurrent(vp, attack, !attack.m_bowDraw && s.Weapon.m_shared.m_attack.m_bowDraw, () => Echo.Run(attack, "FireProjectileBurst", () => flies = Fire(vp, s, attack, from, dir, spread)));
            s.Burst = attack;
            return flies;
        }

        private static Projectile Fire(VPlayer vp, Arrow s, Attack attack, Vector3 from, Vector3 dir, float spread)
        {
            ItemDrop.ItemData weapon = s.Weapon, ammo = s.Ammo;
            Attack its = ammo.m_shared.m_attack;
            GameObject prefab = its.m_attackProjectile != null ? its.m_attackProjectile : attack.m_attackProjectile;
            if (prefab == null)
            {
                return null;
            }
            float speed = (attack.m_projectileVel + its.m_projectileVel) * s.Speed;
            float off = attack.m_projectileAccuracy + its.m_projectileAccuracy + spread;
            dir = Quaternion.AngleAxis(Random.Range(-off, off), Vector3.up) * Quaternion.AngleAxis(Random.Range(-off, off), Vector3.Cross(dir, Vector3.up)) * dir;
            GameObject go = Object.Instantiate(prefab, from, Quaternion.LookRotation(dir));
            weapon.m_lastProjectile = go;
            if (s.Style != 0)
            {
                go.GetComponent<ZNetView>()?.GetZDO()?.Set(ArrowKey, s.Style);
            }
            if (s.Great)
            {
                go.GetComponent<ZNetView>()?.GetZDO()?.Set(GreatArrowKey, true);
            }
            float factor = vp.GetRandomSkillFactor(weapon.m_shared.m_skillType) * s.Damage * Settings.DamageScale.Value;
            // The push another mod gave this shot (Warfare's locked bolts) is not scaled down with the weapon's own.
            float scale = Settings.WeaponKnockbackScale.Value;
            float extra = Mathf.Max(0f, attack.m_forceMultiplier - (s.Attack ?? weapon.m_shared.m_attack).m_forceMultiplier) * Mathf.Max(0f, 1f - scale);
            HitData data = new HitData
            {
                m_toolTier = (short)weapon.m_shared.m_toolTier,
                m_pushForce = ((weapon.m_shared.m_attackForce * attack.m_forceMultiplier + ammo.m_shared.m_attackForce) * scale + weapon.m_shared.m_attackForce * extra) * factor * s.Push,
                m_backstabBonus = weapon.m_shared.m_backstabBonus,
                m_staggerMultiplier = attack.m_staggerMultiplier * s.Stagger * Settings.PoiseScale.Value,
                m_damage = weapon.GetDamage(),
                m_skillLevel = vp.GetSkillLevel(weapon.m_shared.m_skillType),
                m_itemLevel = (short)weapon.m_quality,
                m_itemWorldLevel = (byte)weapon.m_worldLevel,
                m_blockable = s.Blockable && weapon.m_shared.m_blockable && ammo.m_shared.m_blockable,
                m_dodgeable = weapon.m_shared.m_dodgeable && ammo.m_shared.m_dodgeable,
                m_skill = weapon.m_shared.m_skillType,
                m_skillRaiseAmount = attack.m_raiseSkillAmount,
                m_hitType = HitData.HitType.PlayerHit,
                m_healthReturn = attack.m_attackHealthReturnHit,
                m_eitrAdd = attack.m_attackEitrAdd,
                m_variant = weapon.m_shared.m_hitVariant >= 0 ? weapon.m_shared.m_hitVariant : (short)0,
            };
            StatusEffect Rolled(ItemDrop.ItemData.SharedData from2) =>
                from2.m_attackStatusEffect != null && (from2.m_attackStatusEffectChance >= 1f || Random.value < from2.m_attackStatusEffectChance) ? from2.m_attackStatusEffect : null;
            if (Rolled(weapon.m_shared) is StatusEffect own)
            {
                data.m_statusEffectHash = own.NameHash();
            }
            if (Rolled(ammo.m_shared) is StatusEffect tip)
            {
                data.m_statusEffectHash = tip.NameHash();
                data.m_variant = ammo.m_shared.m_hitVariant >= 0 ? ammo.m_shared.m_hitVariant : (short)0;
            }
            data.m_damage.Add(ammo.GetDamage());
            data.SetAttacker(vp);
            if (attack.m_damageMultiplier != 1f)
            {
                data.m_damage.Modify(attack.m_damageMultiplier);
            }
            data.m_damage.Modify(factor * s.Scale);
            if (attack.m_damageMultiplierPerMissingHP > 0f)
            {
                data.m_damage.Modify(1f + (vp.GetMaxHealth() - vp.GetHealth()) * attack.m_damageMultiplierPerMissingHP);
            }
            if (attack.m_damageMultiplierByTotalHealthMissing > 0f)
            {
                data.m_damage.Modify(1f + (1f - vp.GetHealthPercentage()) * attack.m_damageMultiplierByTotalHealthMissing);
            }
            SpellStatus.Strengthen(vp, weapon, weapon.m_shared.m_skillType, ref data);
            Projectile projectile = go.GetComponent<Projectile>();
            if (projectile != null)
            {
                projectile.m_gravity *= s.Gravity;
                projectile.m_adrenaline *= s.Adrenaline;
                if (s.Stock != null)
                {
                    Stocks.Add(projectile, s.Stock);
                }
                if (s.Lands != null)
                {
                    PendingSlams[projectile] = s.Lands;
                }
                if (s.Skill)
                {
                    projectile.m_adrenaline = 0f;
                    SkillArrows.Add(projectile, projectile);
                }
            }
            go.GetComponent<IProjectile>()?.Setup(vp, dir * speed, attack.m_attackHitNoise + its.m_attackHitNoise, data, weapon, ammo);
            // Now, not at its first Update: it was drawn once without.
            ShowArrow(projectile);
            if (projectile != null && attack.m_spawnOnHit != null && attack.m_spawnOnHitChance > 0f)
            {
                projectile.m_spawnOnHit = attack.m_spawnOnHit;
                projectile.m_spawnOnHitChance = attack.m_spawnOnHitChance;
            }
            CombatLog.Dealt($"{weapon.m_shared.m_name} → {ammo.m_shared.m_name} (x{factor:0.00}, on impact)", data.GetTotalDamage());
            return projectile;
        }
    }
}
