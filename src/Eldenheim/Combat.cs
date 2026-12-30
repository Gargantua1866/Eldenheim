using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// Outgoing hits: the sim's blade, swept each tick, against Valheim's
    /// colliders. A hit is built the way Attack.DoMeleeAttack builds one
    /// (item damage, skill factor, tool tier, push, stagger, effects, skill
    /// raise, durability), scaled by the ER motion value relative to the
    /// moveset's first light attack. Also the swing's sound and trail, on the
    /// hit's own active frames.
    /// </summary>
    public partial class Combat
    {
        private static readonly int AttackMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid",
            "character", "character_net", "character_ghost", "hitbox", "character_noenv", "vehicle");
        private static readonly int GroundMask = LayerMask.GetMask("terrain", "static_solid", "piece", "Default");
        private readonly Collider[] _overlap = new Collider[256];
        private readonly HashSet<GameObject> _hitThisWindow = new HashSet<GameObject>();
        private int _actSerial;
        private ActionId _lastAct;
        private float _lastF = -1f;
        private bool _lastAir;
        // The trail runs to this frame of the swing that started it (-1: off).
        private float _trailUntil = -1f;
        private int _trailSerial;
        private bool _terrainEffectDone;

        public string LastHit = "";
        public string SwingLog;

        /// <summary>
        /// What one hand holds, and where its striking part is in the world
        /// now and was a tick ago (the held item's own length, from its mesh).
        /// </summary>
        public class Blade
        {
            public ItemDrop.ItemData Item;
            public GameObject Instance;
            public Vector3 A, B, PrevA, PrevB;
            public bool Valid, PrevValid;
            /// <summary>What it is held by, and its ends against that (null for a fist's: along the forearm).</summary>
            public Transform Attach;
            public Vector3 HeldA, HeldB;
            /// <summary>The capsule's radius: just over the half-width of the item's head (0 for a fist: the hit's own).</summary>
            public float Radius;
            /// <summary>A pair's half, one item for both hands: its hand ("RightHand", "LeftHand"); null for any other.</summary>
            public string Half;

            public void Move(Vector3 a, Vector3 b)
            {
                PrevA = A;
                PrevB = B;
                PrevValid = Valid;
                A = a;
                B = b;
                Valid = true;
            }

            public void Clear() => Valid = PrevValid = false;
        }

        /// <summary>Which hand swings in this act: right, left, or both (paired).</summary>
        public enum Swinging { Right, Left, Both }

        public static Swinging WhichHand(SimPlayer p)
        {
            if (p.Grip == Grip.TwoHandLeft)
            {
                // The left armament is held in both hands, on the right side.
                return Swinging.Right;
            }
            if (p.AirAttackState is AirAttack air)
            {
                return air.Paired ? Swinging.Both : Swinging.Right;
            }
            return p.State == StateKind.Act ? HandFor(p, p.Act.Id) : Swinging.Right;
        }

        /// <summary>Which hand an attack swings: left-hand chains the left, power-stance attacks both.</summary>
        public static Swinging HandFor(SimPlayer p, ActionId id)
        {
            if (p.Grip == Grip.TwoHandLeft || !id.IsAttack)
            {
                return Swinging.Right;
            }
            AttackKind k = id.Kind;
            if (k >= AttackKind.LeftLight1 && k <= AttackKind.LeftLight6)
            {
                return Swinging.Left;
            }
            if (k >= AttackKind.PairedLight1 && k <= AttackKind.PairedJumpLandShort)
            {
                return Swinging.Both;
            }
            return Swinging.Right;
        }

        // Fists and claws strike with both hands. The other paired items (Skoll and Hati, dual axes) as two weapons in power stance do
        // (a heavy is the right hand's alone), but for their skills, which may use either.
        private static Swinging Hand(SimPlayer p, Blade right) =>
            right.Item == null || Hands.IsPair(right.Item) && (right.Item.m_shared.m_skillType == Skills.SkillType.Unarmed || SkillBlow(p)) ? Swinging.Both : WhichHand(p);

        /// <summary>
        /// Another player's swing trails, from its synced state, and only the
        /// swing sounds the owner plays locally (the charged heavy's deeper
        /// copies); its plain ones are networked effects already.
        /// </summary>
        public void RemoteTrails(VPlayer vp, SimPlayer p, Blade right, Blade left)
        {
            Swinging hand = Hand(p, right);
            Swings(vp, p, hand == Swinging.Left ? left : right, hand == Swinging.Both ? left : null, remote: true);
        }

        /// <summary>
        /// Call after each sim tick: effects for windows that opened, then
        /// hits. right/left are the blades at each hand's attach point (with
        /// the left armament two-handed, it is the right one).
        /// </summary>
        public void AfterTick(VPlayer vp, SimPlayer p, Blade right, Blade left, List<string> log)
        {
            Live = false;
            _kicking = Kicking(p);
            Pending(vp, p, log);
            Beams(vp, p, log);
            Tornadoes(vp, p, log);
            Reaching(vp, p, log);
            Clouds(vp);
            Bleeding(vp);
            Rains(vp);
            if (Shots(vp, p, log))
            {
                return;
            }
            FrameBulletsDue(vp, p, right, log);
            ShoulderBash(vp, p, right, log);
            ErCapsules.Clear();
            Swinging hand = Hand(p, right);
            Swings(vp, p, hand == Swinging.Left ? left : right, hand == Swinging.Both ? left : null);
            FistCharges(vp, p, right, log);
            Enchants(vp, p, hand == Swinging.Left ? left : right);
            if (_actSerial != _hitsSerial)
            {
                _hitsSerial = _actSerial;
                var carried = new HashSet<GameObject>();
                foreach (int key in new[] { 15, 16 })
                {
                    if (_airCarried && _struck.TryGetValue(key, out HashSet<GameObject> set))
                    {
                        carried.UnionWith(set);
                    }
                }
                _airCarried = false;
                _struck.Clear();
                if (carried.Count > 0 && p.State == StateKind.Act)
                {
                    // Whom the air swing struck, its landing strike doesn't strike again (others it may).
                    for (int i = 0; i < p.Act.Id.Def().Hits.Length; i++)
                    {
                        _struck[i] = new HashSet<GameObject>(carried);
                    }
                }
                _owners.Clear();
                _terrainEffectDone = false;
                _impacts.Clear();
                _slammed.Clear();
            }
            // Every open window sweeps for its whole length: one contact (a bush,
            // the first of a group) must not use the swing up, as it does the
            // sandbox's single dummy. Each window strikes each target once.
            if (_resumedSwing)
            {
                // Whatever the landing struck (or threw), the air swing's windows have struck already.
                _resumedSwing = false;
                var done = new HashSet<GameObject>();
                foreach (HashSet<GameObject> set in _struck.Values)
                {
                    done.UnionWith(set);
                }
                foreach (int key in new[] { 15, 16 })
                {
                    if (done.Count > 0 && !_struck.ContainsKey(key))
                    {
                        _struck[key] = new HashSet<GameObject>(done);
                    }
                }
            }
            if (p.AirAttackState.HasValue)
            {
                // A multi-hit jump attack's later blows, as their frames come in the air (keys 20 on).
                int after = SimPlayer.LaterBlow(p.AirAttackState.Value, out ActionDef later);
                _share = 1f / ((after >= 0 ? later.Hits.Length - after : 0) + (hand == Swinging.Both ? 2 : 1));
                for (int i = after; after >= 0 && i < later.Hits.Length; i++)
                {
                    ActiveHit blow = p.AirBlowHit(i);
                    if (blow != null)
                    {
                        Window(vp, p, blow, 20 + i, hand, right, left, log);
                    }
                }
                ActiveHit air = p.ActiveHitNow();
                if (air == null)
                {
                    return;
                }
                // Both hands striking at once (power stance, two-handed fists):
                // each blade its own blow, as the landing's simultaneous hits are.
                ActionDef landing = p.AirAttackState.Value.Moveset.Attack(SimPlayer.LandingOf(p.AirAttackState.Value));
                uint blows = landing != null ? SimPlayer.SwingHits(landing) : 0u;
                bool twoBlows = hand == Swinging.Both && right.Valid && left.Valid && (blows & (blows - 1)) != 0;
                bool struck = twoBlows
                    ? Window(vp, p, air, 15, Swinging.Right, right, left, log) | Window(vp, p, air, 16, Swinging.Left, right, left, log)
                    : Window(vp, p, air, 15, hand, right, left, log);
                if (struck)
                {
                    p.MarkHit();
                }
                return;
            }
            if (p.State != StateKind.Act || !p.Act.Id.IsAttack)
            {
                return;
            }
            Hit[] hits = p.Act.Id.Def().Hits;
            int count = hits.Length;
            _share = 1f / Mathf.Max(count, 1);
            for (int i = 0; i < count; i++)
            {
                if ((p.Act.Landed & (1u << i)) != 0)
                {
                    // A jump attack's landing whose swing already struck in the air.
                    continue;
                }
                ActiveHit hit = p.WindowHit(i);
                if (hit != null && Quake(p, hits, i))
                {
                    QuakeAt(vp, p, hit, i, hand == Swinging.Left ? left : right, log);
                }
                else if (hit != null && hits[i].Throw == 3)
                {
                    SkillBullet(vp, p, hit, i, hand == Swinging.Left ? left : right, log);
                }
                else if (hit != null)
                {
                    if (SkillName(p) == "Blinkbolt: Twinaxe" && SimPlayer.AsFirst(p.Act.Id.Kind) == AttackKind.Skill2)
                    {
                        // Its spinning follow-up 10% under its data's.
                        hit = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * TwinaxeSpin, GuardDamage = hit.GuardDamage, Stop = hit.Stop, Radius = hit.Radius,
                                              SweepA = hit.SweepA, SweepB = hit.SweepB };
                    }
                    _windowStrike = true;
                    try
                    {
                        Window(vp, p, hit, i, hand, right, left, log);
                    }
                    finally
                    {
                        _windowStrike = false;
                    }
                }
            }
            SpecialStart(vp, p, hand == Swinging.Left ? left : right, log);
            GroundSlam(vp, p, hits, hand == Swinging.Left ? left : right, log);
            FlareGround(vp, p, hits, hand == Swinging.Left ? left : right, log);
        }

        /// <summary>
        /// A sledge's heavy that struck nothing slams where its head meets the
        /// ground: from its first window to a few frames past its last (the
        /// head often comes down after the window closes).
        /// </summary>
        private void GroundSlam(VPlayer vp, SimPlayer p, Hit[] hits, Blade blade, List<string> log)
        {
            ItemDrop.ItemData weapon = Item(vp, blade);
            // (Not an attack that throws the sledge: it slams where it lands.)
            if (hits.Length == 0 || _slammed.Count > 0 || blade == null || !blade.Valid || !Slams(weapon) || !Slamming(p) || Throws(p))
            {
                return;
            }
            Hit last = hits[hits.Length - 1];
            if (p.Act.F < hits[0].From)
            {
                return;
            }
            float r = Mathf.Max(blade.Radius, 0.05f) + 0.05f;
            // As Valheim's area attack, which always goes off: a swing that met neither a target nor the
            // ground in its windows (a guard counter passing over a short enemy) slams under the head after.
            if (p.Act.F <= last.To + 6f && !Physics.CheckCapsule(blade.A, blade.B, r, GroundMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }
            Vector3 at = blade.B;
            _slammed.Add(-1);
            var hit = new ActiveHit { Attack = p.Act.Id.Moveset.Info.Attack, Mv = last.Mv, GuardDamage = last.GuardDamage, Stop = last.Stop, Radius = last.Radius };
            _hitThisWindow.Clear();
            Slam(vp, p, weapon, hit, at, hit.Stop * Consts.HIT_STOP_SCALE, log);
        }

        /// <summary>A thrown hit's damage and poise scales, taken as it leaves the hand (the attack may be over when it lands).</summary>
        public sealed class Thrown
        {
            public float Motion, Guard;
            /// <summary>A skill's (by the time it lands, the player may be doing anything else).</summary>
            public bool Skill;
            /// <summary>The Valheim attack it stands for (EchoOf); null: the weapon's last.</summary>
            public Attack Attack;
        }

        /// <summary>What the player does now is a skill's own move: SkillDamageScale is on its blows. (Not a jump attack out of Raptor of the Mists.)</summary>
        private static bool SkillBlow(SimPlayer p) => p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id) && !p.AirAttackState.HasValue;

        /// <summary>Thrown sledges still in flight, and the slam each makes where it lands.</summary>
        private static readonly Dictionary<Projectile, System.Action<Collider, Vector3>> PendingSlams =
            new Dictionary<Projectile, System.Action<Collider, Vector3>>();

        /// <summary>Thrown tamed-only weapons (the butcher knife) still in flight: they strike only tamed creatures.</summary>
        private static readonly HashSet<Projectile> TamedOnlyThrows = new HashSet<Projectile>();

        /// <summary>Projectile.IsValidTarget (on the thrower's client), for a thrown tamed-only weapon; null for any other projectile.</summary>
        public static bool? ThrownTarget(Projectile projectile, IDestructible target) =>
            TamedOnlyThrows.Contains(projectile) ? target is Character c && c.IsTamed() : (bool?)null;

        /// <summary>Projectile.OnHit (on the thrower's client): a thrown sledge slams where it struck.</summary>
        public static void ThrownImpact(Projectile projectile, Collider collider, Vector3 point)
        {
            if (projectile != null && PendingSlams.TryGetValue(projectile, out System.Action<Collider, Vector3> slam))
            {
                PendingSlams.Remove(projectile);
                slam(collider, point);
            }
        }

        /// <summary>A bow's or crossbow's act: its shots are marked as throws in the data, but the weapon stays in the hand.</summary>
        public static bool RangedNow(SimPlayer p) =>
            p.AirAttackState is AirAttack air ? SimPlayer.IsRanged(air.Moveset.Weapon) : p.State == StateKind.Act && SimPlayer.IsRangedAct(p.Act.Id);

        /// <summary>The Smithscript weapons' throws: hit windows the data flags as throws (tools/extract.py THROWS).</summary>
        private static bool IsThrow(SimPlayer p, int index)
        {
            if (RangedNow(p))
            {
                return false;
            }
            if (p.AirAttackState is AirAttack air)
            {
                // The air swing's own window (0 in the swings, 15 and 16 in the hits), not its later blows.
                return (index == 0 || index == 15 || index == 16) && air.Def.Throw != 0;
            }
            Hit[] hits = p.State == StateKind.Act && p.Act.Id.IsAttack ? p.Act.Id.Def().Hits : null;
            return hits != null && index < hits.Length && (hits[index].Throw == 1 || hits[index].Throw == 2);
        }

        /// <summary>An attack that ends in a throw: a sledge's slam waits for it to land.</summary>
        private static bool Throws(SimPlayer p)
        {
            if (RangedNow(p))
            {
                return false;
            }
            if (p.AirAttackState is AirAttack air)
            {
                return air.Def.Throw != 0;
            }
            return p.State == StateKind.Act && p.Act.Id.IsAttack && p.Act.Id.Def().Hits.Any(h => h.Throw == 1 || h.Throw == 2);
        }

        /// <summary>
        /// Frames a thrown Smithscript weapon is gone from the hand before it
        /// reforms there, as ER's do (a spear thrown away for good, ThrowSpears,
        /// leaves the inventory instead). ESTIMATE, by eye from ER.
        /// </summary>
        public const float ThrowReturnFrames = 20f;

        /// <summary>Whether a throw has emptied the right / left hand at this frame (every client works it out from the sim).</summary>
        public static (bool Right, bool Left) ThrownHands(SimPlayer p)
        {
            if (RangedNow(p))
            {
                return (false, false);
            }
            if (p.AirAttackState is AirAttack air)
            {
                bool away = air.Def.Throw != 0 && air.F >= air.Def.From && air.F < air.Def.From + ThrowReturnFrames;
                return (away && air.Def.Throw == 1, away && air.Def.Throw == 2);
            }
            if (p.State != StateKind.Act || !p.Act.Id.IsAttack)
            {
                return (false, false);
            }
            bool right = false, left = false;
            // Piercing and Scattershot Throw throw (copies of) the weapon: it is gone from the hand as they fly, as a Smithscript's.
            string skill = SkillName(p);
            bool throwing = SimPlayer.FullSkill(p.Act.Id) && (skill == "Piercing Throw" || skill == "Scattershot Throw");
            foreach (Hit h in p.Act.Id.Def().Hits)
            {
                if ((h.Throw == 1 || h.Throw == 2 || h.Throw == 3 && throwing) && p.Act.F >= h.From && p.Act.F < h.From + ThrowReturnFrames)
                {
                    // (A skill's throw, 3, is the right hand's; Scattershot's from both.)
                    right |= h.Throw == 1 || h.Throw == 3;
                    left |= h.Throw == 2 || h.Throw == 3 && skill == "Scattershot Throw";
                }
            }
            // Spinning Weapon's, Devonia's and Eochaid's turn in the air (SkillFx draws them there).
            right |= SkillFx.Floats(p) != SkillFx.Floating.None;
            return (right, left);
        }

        /// <summary>The lock-on target's centre: throws go that way instead of the way the player looks (locked on, the look is tipped down for the camera).</summary>
        public static Vector3? AimAt;

        /// <summary>Degrees more upward the Smithscript Axe leaves when aimed by hand. ESTIMATE, to tune by eye.</summary>
        private const float AxeLift = 6f;

        /// <summary>Thrown from the middle of the body, at chest height, a little ahead.</summary>
        private static Vector3 ThrowOrigin(VPlayer vp, Vector3 toward)
        {
            Vector3 chest = vp.transform.position + Vector3.up * 1.3f;
            toward.y = 0f;
            Vector3 from = chest + (toward.sqrMagnitude > 1e-4f ? toward.normalized : vp.transform.forward) * 0.5f;
            return Physics.Linecast(chest, from, GroundMask, QueryTriggerInteraction.Ignore) ? chest : from;
        }

        /// <summary>The projectile ZDO's spin: 1 end over end (an axe), 2 flat (a hammer), 0 none.</summary>
        public const string ThrownSpin = "eldenheim.thrownspin";

        /// <summary>
        /// Valheim's own spear throw (the weapon's secondary attack: its
        /// projectile, speed, sounds and trail), hitting with this hit's
        /// share of the weapon's damage at any range. The spear stays in the
        /// hand (ER's Smithscript weapons come back): no item rides along.
        /// </summary>
        private bool Throw(VPlayer vp, SimPlayer p, ActiveHit hit, ItemDrop.ItemData weapon, List<string> log)
        {
            Attack throwing = weapon?.m_shared.m_secondaryAttack != null && weapon.m_shared.m_secondaryAttack.m_attackProjectile != null
                ? weapon.m_shared.m_secondaryAttack : weapon?.m_shared.m_attack;
            // Any other weapon on the Smithscript Spear's moveset flies as a flint spear (its trail), carrying its own model.
            bool borrowed = weapon != null && throwing?.m_attackProjectile == null;
            if (borrowed)
            {
                GameObject flint = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("SpearFlint") : null;
                throwing = flint != null ? flint.GetComponent<ItemDrop>().m_itemData.m_shared.m_secondaryAttack : null;
            }
            if (throwing?.m_attackProjectile == null)
            {
                return false;
            }
            string cls = ErData.Weapons[SwingMoveset(p).Weapon].Name;
            Vector3 from, dir;
            if (AimAt.HasValue)
            {
                from = ThrowOrigin(vp, AimAt.Value - vp.transform.position);
                dir = (AimAt.Value - from).normalized;
            }
            else
            {
                // As Valheim's spear (Attack.GetProjectileSpawnPoint, FireProjectileBurst): the way the
                // player looks, tipped by the attack's launch angle, always at the same speed.
                Vector3 aim = vp.GetAimDir(vp.transform.position);
                from = ThrowOrigin(vp, aim);
                // A negative angle about this axis tips the throw up.
                float angle = throwing.m_launchAngle - (cls == "Smithscript Axe" ? AxeLift : 0f);
                dir = angle != 0f ? Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, aim)) * aim : aim;
            }
            GameObject go = Object.Instantiate(throwing.m_attackProjectile, from, Quaternion.LookRotation(dir));
            if (borrowed && weapon.m_dropPrefab != null)
            {
                // Every client (this one too) shows it from the projectile's ZDO (Patches: Projectile.UpdateVisual).
                ZDO zdo = go.GetComponent<ZNetView>()?.GetZDO();
                zdo?.Set(ThrownModel, weapon.m_dropPrefab.name);
                zdo?.Set(ThrownSpin, cls == "Smithscript Axe" ? 1 : cls == "Smithscript Hammer" ? 2 : 0);
                ShowThrownModel(go.GetComponent<Projectile>());
            }
            // The throw as other mods see it, their gems and essences set up on it.
            Attack primary = weapon.m_shared.m_attack, plain = throwing;
            throwing = Borne(vp, weapon, plain);
            float bonus = StartEcho(vp, weapon, throwing, true);
            float factor = vp.GetRandomSkillFactor(weapon.m_shared.m_skillType) * MotionScale(p, hit) * Settings.DamageScale.Value * bonus;
            var data = new HitData
            {
                m_toolTier = (short)weapon.m_shared.m_toolTier,
                m_pushForce = weapon.m_shared.m_attackForce * throwing.m_forceMultiplier * factor * Settings.WeaponKnockbackScale.Value,
                m_backstabBonus = weapon.m_shared.m_backstabBonus,
                m_staggerMultiplier = throwing.m_staggerMultiplier * GuardScale(p, hit) * Settings.PoiseScale.Value,
                m_skillLevel = vp.GetSkillLevel(weapon.m_shared.m_skillType),
                m_itemLevel = (short)weapon.m_quality,
                m_itemWorldLevel = (byte)weapon.m_worldLevel,
                m_blockable = weapon.m_shared.m_blockable,
                m_dodgeable = weapon.m_shared.m_dodgeable,
                m_skill = weapon.m_shared.m_skillType,
                m_skillRaiseAmount = throwing.m_raiseSkillAmount,
                m_hitType = HitData.HitType.PlayerHit,
                m_damage = weapon.GetDamage(),
                // As Attack.FireProjectileBurst; Projectile.Setup takes the hit's effect over its own (0 would drop the harpoon's).
                m_statusEffectHash = weapon.m_shared.m_attackStatusEffect != null && (weapon.m_shared.m_attackStatusEffectChance >= 1f
                    || UnityEngine.Random.Range(0f, 1f) < weapon.m_shared.m_attackStatusEffectChance) ? weapon.m_shared.m_attackStatusEffect.NameHash() : 0,
            };
            data.SetAttacker(vp);
            data.m_damage.Modify(SkillBlow(p) ? factor * Settings.SkillDamageScale.Value : factor);
            // (As FireProjectileBurst: the attack's health and eitr back, its damage for health missing.)
            data.m_healthReturn = throwing.m_attackHealthReturnHit;
            data.m_eitrAdd = throwing.m_attackEitrAdd;
            // (Only a variant the weapon names: its -1, "none", made a burn show all three of Burning's fires, red, blue and green.)
            data.m_variant = weapon.m_shared.m_hitVariant >= 0 ? weapon.m_shared.m_hitVariant : (short)0;
            if (throwing.m_damageMultiplierPerMissingHP > 0f)
            {
                data.m_damage.Modify(1f + (vp.GetMaxHealth() - vp.GetHealth()) * throwing.m_damageMultiplierPerMissingHP);
            }
            if (throwing.m_damageMultiplierByTotalHealthMissing > 0f)
            {
                data.m_damage.Modify(1f + (1f - vp.GetHealthPercentage()) * throwing.m_damageMultiplierByTotalHealthMissing);
            }
            SpellStatus.Strengthen(vp, weapon, weapon.m_shared.m_skillType, ref data);
            // ThrowSpears: the spear itself flies (the projectile drops it where
            // it lands) and leaves the inventory, as vanilla's throw does. Never
            // the harpoon: its line stays in the hand.
            // A stack of throwing weapons (Warfare's throwing axes) uses one up each throw, whatever ThrowSpears says.
            bool consume = (Settings.ThrowSpears.Value || weapon.m_shared.m_maxStackSize > 1) && throwing.m_consumeItem && !IsHarpoon(weapon) && !borrowed;
            ItemDrop.ItemData flying = weapon;
            if (consume && weapon.m_stack > 1)
            {
                // The projectile carries (and may drop where it lands) one of them, not the stack.
                flying = weapon.Clone();
                flying.m_stack = 1;
            }
            Projectile projectile = go.GetComponent<Projectile>();
            Vector3 velocity = dir * throwing.m_projectileVel;
            if (AimAt.HasValue && projectile != null && throwing.m_projectileVel > 0f)
            {
                // Locked on: lift it by what it falls on the way, so it arrives at the target.
                velocity.y += 0.5f * projectile.m_gravity * Mathf.Min(Vector3.Distance(AimAt.Value, from) / throwing.m_projectileVel, 2f);
            }
            if (borrowed && projectile != null && (cls == "Smithscript Axe" || cls == "Smithscript Hammer"))
            {
                // The flint spear's thin ray under a sledge's model: the weapon spinning end over end
                // strikes about as far out as its head reaches from the middle. A spear or a knife
                // flies point first, on the flint spear's own ray.
                projectile.m_rayRadius = Mathf.Max(projectile.m_rayRadius, ThrownReach(weapon));
            }
            weapon.m_lastProjectile = go;
            if (Charged(p))
            {
                Echo.FullThrow();
            }
            EchoShot(vp, throwing, true, data, speed =>
                go.GetComponent<IProjectile>()?.Setup(vp, velocity * speed, throwing.m_attackHitNoise, data, consume ? flying : null, null));
            if ((int)weapon.m_shared.m_skillType == Controller.ThrowingSkill && weapon.m_shared.m_useDurability)
            {
                // Warfare's throwing weapons stay in the hand and wear with each throw, less with a belt on.
                Echo.Run(throwing, "ProjectileAttackTriggered", () => weapon.m_durability -= weapon.m_shared.m_useDurabilityDrain * Game.m_durabilityRate);
            }
            if (projectile != null && throwing.m_spawnOnHit != null && throwing.m_spawnOnHitChance > 0f)
            {
                projectile.m_spawnOnHit = throwing.m_spawnOnHit;
                projectile.m_spawnOnHitChance = throwing.m_spawnOnHitChance;
            }
            TamedOnlyThrows.RemoveWhere(k => k == null);
            if (weapon.m_shared.m_tamedOnly && projectile != null)
            {
                TamedOnlyThrows.Add(projectile);
            }
            if (Slams(weapon) && projectile != null && (!Settings.SledgeAoeChargedOnly.Value || Charged(p)))
            {
                // A thrown sledge (the Smithscript Hammer's throws) slams where it
                // lands: its shockwave and area blow, scaled as this hit's are.
                var thrown = new Thrown { Motion = MotionScale(p, hit), Guard = GuardScale(p, hit), Skill = SkillBlow(p) };
                foreach (Projectile gone in PendingSlams.Keys.Where(k => k == null).ToList())
                {
                    PendingSlams.Remove(gone);
                }
                PendingSlams[projectile] = (collider, at) =>
                {
                    // The struck target already took the projectile's own blow; the
                    // slam's state (a swing's first contact) is left as it was.
                    Vector3? slamAt = _slamAt;
                    _hitThisWindow.Clear();
                    GameObject direct = collider != null ? Projectile.FindHitObject(collider) : null;
                    if (direct != null)
                    {
                        _hitThisWindow.Add(direct);
                    }
                    var lines = new List<string>();
                    Slam(vp, p, weapon, hit, at, hit.Stop * Consts.HIT_STOP_SCALE, lines, thrown);
                    _slamAt = slamAt;
                    lines.ForEach(Plugin.Trace);
                };
            }
            Quaternion facing = Quaternion.LookRotation(dir);
            throwing.m_triggerEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
            throwing.m_trailStartEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
            throwing.m_startEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
            if (!borrowed && plain != primary && !(throwing.m_startEffect.m_effectPrefabs?.Length > 0))
            {
                // Warfare's javelins and throwing axes: only their primary's throw has the sound (their secondary's is its charge's).
                if (primary?.m_attackProjectile != null)
                {
                    primary.m_startEffect.Create(from, facing, null, 1f, -1, vp.GetZDOID());
                }
                else if (weapon.m_dropPrefab?.name.StartsWith("Trident") == true && ZNetScene.instance.GetPrefab("sfx_axe_throwTW") is GameObject thrownSound)
                {
                    // (Its tridents' release clip has it: theirs is the axes' too.)
                    Object.Instantiate(thrownSound, from, facing);
                }
            }
            if (consume)
            {
                Controller.Local?.SyncInstantly();
                if (weapon.m_shared.m_maxStackSize > 1 && weapon.m_stack > 1)
                {
                    weapon.m_stack--;
                }
                else
                {
                    vp.UnequipItem(weapon, false);
                    vp.GetInventory().RemoveItem(weapon);
                }
            }
            log.Add($"throw: {throwing.m_attackProjectile.name} at {throwing.m_projectileVel:0} m/s, radius {projectile?.m_rayRadius:0.00} m, x{factor:0.00} ({data.GetTotalDamage():0}){(consume ? ", spear thrown away" : "")}");
            CombatLog.Dealt($"{p.Act.Id} → thrown {weapon.m_shared.m_name} (x{factor:0.00}, on impact)", data.GetTotalDamage());
            return true;
        }

        private readonly Dictionary<int, HashSet<GameObject>> _struck = new Dictionary<int, HashSet<GameObject>>();
        private readonly Dictionary<int, Blade> _owners = new Dictionary<int, Blade>();
        private int _hitsSerial = -1;
        private bool _resumedSwing, _airCarried;

        /// <summary>One hit window's sweeps this tick. True if it struck something new.</summary>
        private bool Window(VPlayer vp, SimPlayer p, ActiveHit hit, int index, Swinging hand, Blade right, Blade left, List<string> log)
        {
            if (!_owners.TryGetValue(index, out Blade main))
            {
                // Keys: ground windows by index, the air swing 15 (16 its second blade), its later blows 20 on.
                bool air = p.AirAttackState.HasValue;
                int window = index >= 20 ? index - 20 : index >= 15 ? 0 : index;
                _owners[index] = main = hand == Swinging.Both ? EarlyOwner(p, air, p.Act.Id, window, right, left) : hand == Swinging.Left ? left : right;
            }
            if (!_struck.TryGetValue(index, out HashSet<GameObject> struck))
            {
                _struck[index] = struck = new HashSet<GameObject>();
                if (index == 0)
                {
                    LetGo(vp, p, Item(vp, main));
                    SpecialTrigger(vp, p, hit, Item(vp, main), log);
                }
                Window33(vp, p, hit, main, log);
                EchoWindow(vp, p, Item(vp, main));
                if (IsThrow(p, index) && Throw(vp, p, hit, Item(vp, main), log))
                {
                    struck.Add(vp.gameObject);
                    if (p.AirAttackState.HasValue)
                    {
                        // Thrown in the air: the landing doesn't throw again.
                        p.MarkHit();
                    }
                }
            }
            if (struck.Contains(vp.gameObject))
            {
                // A thrown weapon: the projectile does the hitting.
                return false;
            }
            _window = index;
            if (SpinsAgain(p, ref hit))
            {
                struck.Clear();
            }
            _hitThisWindow.Clear();
            _hitThisWindow.UnionWith(struck);
            _adrenalineMult = 0f;
            bool landed = false;
            float stop = hit.Stop * Consts.HIT_STOP_SCALE;
            if (_area is Vector4 area)
            {
                // The special's own area blow, whatever the weapon meets.
                _area = null;
                Vector3 centre = area;
                void Blows()
                {
                    int n = Physics.OverlapSphereNonAlloc(centre, area.w, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                    for (int c = 0; c < n; c++)
                    {
                        landed |= Strike(vp, p, Item(vp, main), hit, _overlap[c], centre, stop, log, slam: true);
                    }
                }
                if (Echo.IsScythe(Item(vp, main)))
                {
                    // Warfare counts whom a spin will hit before its blows, and what its gems do with them comes after.
                    Attack spin = EchoOf(vp, p, Item(vp, main)).Attack;
                    _spun = true;
                    EchoArea(vp, spin, null, () =>
                    {
                        spin.m_triggerEffect.Create(centre, vp.transform.rotation, null, 1f, -1, vp.GetZDOID());
                        Blows();
                    });
                }
                else
                {
                    Blows();
                }
                AoeShown = (centre, area.w, Time.time);
            }
            float radius = Mathf.Max(hit.Radius, 0.05f, main != null ? main.Radius : 0f);
            Live = true;
            Radius = radius;
            ErCapsules.Add((Space.ToUnity(hit.SweepA[SimPlayer.SWEEP_STEPS - 1]), Space.ToUnity(hit.SweepB[SimPlayer.SWEEP_STEPS - 1])));

            // Spinning Weapon: the disc the weapon spins in, not the hand's blade.
            bool disc = SkillFx.Spins(SkillName(p)) && !p.AirAttackState.HasValue;
            if (disc)
            {
                bool staff = SkillName(p) == Settings.StaffSkill, full = SimPlayer.FullSkill(p.Act.Id);
                SpinDisc(vp.transform, Item(vp, main), full, out Vector3 centre, out float half);
                int n = staff && full
                    ? Physics.OverlapCapsuleNonAlloc(centre - vp.transform.forward * (SpinAhead - SpinNear), centre, SpinWide, _overlap, AttackMask, QueryTriggerInteraction.Ignore)
                    : Physics.OverlapBoxNonAlloc(centre, new Vector3(half, half, staff ? SpinThickWeak : SpinThick), _overlap, vp.transform.rotation, AttackMask, QueryTriggerInteraction.Ignore);
                for (int c = 0; c < n; c++)
                {
                    if (staff && Walled(vp, _overlap[c]))
                    {
                        continue;
                    }
                    landed |= Strike(vp, p, Item(vp, main), hit, _overlap[c], centre, 0f, log, swing: true);
                }
            }
            // The sim's capsule (ER's weapon, on ER's skeleton)...
            // (Not Eochaid's charged blade: Elden Ring's floats further out than it is drawn here; the drawn one strikes, GhostBlade.)
            bool drawn = SkillFx.Floats(p) == SkillFx.Floating.Drill && p.Act.Id.Kind == AttackKind.Skill1 && GhostBlade != null && GhostBlade.Valid;
            for (int i = 0; i < SimPlayer.SWEEP_STEPS && !disc && !drawn; i++)
            {
                Vector3 a = Space.ToUnity(hit.SweepA[i]), b = Space.ToUnity(hit.SweepB[i]);
                Vector3 mid = (a + b) * 0.5f;
                // A kick: a ball round the leg's capsule, a little larger (KickReach): the thin shin missed what it seemed to touch.
                int n = _kicking
                    ? Physics.OverlapSphereNonAlloc(mid, ((b - a).magnitude * 0.5f + radius) * KickReach, _overlap, AttackMask, QueryTriggerInteraction.Ignore)
                    : Physics.OverlapCapsuleNonAlloc(a, b, radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                for (int c = 0; c < n; c++)
                {
                    landed |= Strike(vp, p, Item(vp, main), hit, _overlap[c], mid, stop, log, swing: true);
                }
            }
            // ...and the window's Valheim item itself, swept from where it was
            // a tick ago: a longer Valheim weapon reaches as far as it is drawn.
            // One item in both hands (claws, fists): either hand may land it.
            bool sameItem = hand == Swinging.Both && Item(vp, right) == Item(vp, left);
            // (Not a kick: the foot, the sim's capsule, strikes; the held item doesn't.)
            foreach (Blade b in _kicking || disc ? new Blade[0] : sameItem ? new[] { right, left } : GhostBlade != null && GhostBlade.Valid ? new[] { main, GhostBlade } : new[] { main })
            {
                if (b == null || !b.Valid)
                {
                    continue;
                }
                float r = Mathf.Max(hit.Radius, 0.05f, b.Radius);
                float beyond = Beyond(p);
                for (int i = 0; i < SimPlayer.SWEEP_STEPS; i++)
                {
                    float t = b.PrevValid ? (float)i / (SimPlayer.SWEEP_STEPS - 1) : 1f;
                    Vector3 a = Vector3.Lerp(b.PrevA, b.A, t), e = Vector3.Lerp(b.PrevB, b.B, t);
                    e += (e - a).normalized * beyond;
                    int n = Physics.OverlapCapsuleNonAlloc(a, e, r, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                    for (int c = 0; c < n; c++)
                    {
                        landed |= Strike(vp, p, Item(vp, b == GhostBlade ? main : b), hit, _overlap[c], (a + e) * 0.5f, stop, log, swing: true);
                    }
                }
            }
            ItemDrop.ItemData mainItem = Item(vp, main);
            if (_slamAt.HasValue && _slammed.Count == 0 && Slams(mainItem) && Slamming(p) && !Throws(p) && _slammed.Add(index))
            {
                landed |= Slam(vp, p, mainItem, hit, _slamAt.Value, stop, log);
            }
            _slamAt = null;
            if (_adrenalineMult > 0f)
            {
                Adrenaline(vp, p, mainItem);
            }
            struck.UnionWith(_hitThisWindow);
            if (landed && Settings.HitStop.Value && !disc)
            {
                p.HitStop = stop;
            }
            if (Debug && !landed)
            {
                log.Add($"window {index} f={p.Act.F:0.0}: {Nearest(vp, hit, right, left)}");
            }
            return landed;
        }

        /// <summary>Bloody Slash, paid in full, cuts this far past the blade's tip (its blood blade, SkillFx's).</summary>
        public const float BloodReach = 1.5f;

        private static float Beyond(SimPlayer p) =>
            p.State != StateKind.Act || !SimPlayer.FullSkill(p.Act.Id) ? 0f : SkillName(p) == "Bloody Slash" ? BloodReach
            // (Moon-and-Fire's whirl of fire as wide as it is drawn.)
            : SkillName(p) == "Moon-and-Fire Stance" && p.Act.Id.Kind == AttackKind.SkillHeavy ? 0.7f : 0f;

        /// <summary>A hit window swept this tick, its radius and the sim's own capsules (ER's blade), for the HitboxDebug view.</summary>
        public bool Live;
        public float Radius = 0.05f;
        public readonly List<(Vector3 A, Vector3 B)> ErCapsules = new List<(Vector3, Vector3)>();

        /// <summary>Set by the hitdebug command: log how near each unlanded window's sweeps come to characters around.</summary>
        public static bool Debug;

        private static string Nearest(VPlayer vp, ActiveHit hit, Blade right, Blade left)
        {
            var parts = new List<string>();
            foreach (Character ch in Character.GetAllCharacters())
            {
                if (ch == vp || Vector3.Distance(ch.transform.position, vp.transform.position) > 4f)
                {
                    continue;
                }
                Vector3 c = ch.GetCenterPoint();
                float er = float.MaxValue, item = float.MaxValue;
                for (int i = 0; i < SimPlayer.SWEEP_STEPS; i++)
                {
                    er = Mathf.Min(er, SegmentDistance(Space.ToUnity(hit.SweepA[i]), Space.ToUnity(hit.SweepB[i]), c));
                }
                foreach (Blade b in new[] { right, left })
                {
                    if (b != null && b.Valid)
                    {
                        item = Mathf.Min(item, SegmentDistance(b.A, b.B, c));
                    }
                }
                parts.Add($"{ch.name} centre: ER capsule {er:0.00} m, hands/items {item:0.00} m");
            }
            return parts.Count > 0 ? string.Join("; ", parts) : "nobody near";
        }

        private static float SegmentDistance(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(a + ab * t, p);
        }

        public static Blade Nearer(Blade right, Blade left, Vector3 point)
        {
            // (A bare left fist has no item but is still a hand: Item() makes it Valheim's unarmed weapon.)
            if (left == null || !left.Valid)
            {
                return right;
            }
            if (right == null || !right.Valid)
            {
                return left;
            }
            float dr = Vector3.Distance(point, (right.A + right.B) * 0.5f), dl = Vector3.Distance(point, (left.A + left.B) * 0.5f);
            return dl < dr ? left : right;
        }

        /// <summary>The item a hand strikes with: bare hands are Valheim's unarmed weapon.</summary>
        private static ItemDrop.ItemData Item(VPlayer vp, Blade b) =>
            (_kicking ? null : b?.Item) ?? (vp.m_unarmedWeapon != null ? vp.m_unarmedWeapon.m_itemData : null);

        // A kick strikes with the foot whatever is held: bare-hand damage and sounds (set per swing, AfterTick and Swings).
        private static bool _kicking;

        /// <summary>
        /// The kick's stagger on top of Valheim's kick's own: a Greyling (20 health) staggers at one, a Greydwarf
        /// (40) at two (Valheim staggers at half the health in stagger damage; the kick's damage is about 4.5).
        /// </summary>
        private const float KickStagger = 2.5f;

        /// <summary>The kick's ball, this much wider than the one round its capsule. ESTIMATED.</summary>
        private const float KickReach = 1.15f;

        public static string SkillName(SimPlayer p) =>
            p != null && p.State == StateKind.Act && p.Act.Id.Skill >= 0 && p.Act.Id.Skill < ErData.Skills.Length ? ErData.Skills[p.Act.Id.Skill].Name : null;

        private static bool Kicking(SimPlayer p) => SkillName(p) == "Kick";

        /// <summary>When the local player's last skill blow landed (Patches keeps Valheim's stagger adrenaline from it).</summary>
        public static float LastSkillBlow = -10f;

        /// <summary>How far Gravitas draws every enemy it strikes, against the player's facing. ESTIMATED.</summary>
        private const float GravitasPull = 3f;

        /// <summary>Whether that attack's damage is less the more it strikes (never an area's, in Valheim).</summary>
        private static bool Shared(Attack attack) =>
            attack != null && attack.m_multiHit && attack.m_lowerDamagePerHit && attack.m_attackType != Attack.AttackType.Area;

        /// <summary>Something solid stands between the player's middle and this creature's.</summary>
        private static bool Walled(VPlayer vp, Collider on) =>
            Projectile.FindHitObject(on)?.GetComponent<Character>() is Character who && who != null
            && Physics.Linecast(vp.GetCenterPoint(), who.GetCenterPoint(), out RaycastHit wall, GroundMask, QueryTriggerInteraction.Ignore)
            && wall.collider.GetComponentInParent<Character>() == null;

        private bool Strike(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon, ActiveHit hit, Collider collider, Vector3 bladeMid, float stop, List<string> log,
                            Thrown thrown = null, bool slam = false, Vector3? pull = null, bool swing = false)
        {
            GameObject go = Projectile.FindHitObject(collider);
            if (weapon == null || go == null || go == vp.gameObject || _hitThisWindow.Contains(go))
            {
                return false;
            }
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                bool enemy = BaseAI.IsEnemy(vp, character) || character.GetBaseAI() != null && character.GetBaseAI().IsAggravatable();
                // As Attack.DoMeleeAttack: a tamed-only weapon (the butcher knife) strikes tamed creatures, and nothing else.
                if (weapon.m_shared.m_tamedOnly ? !character.IsTamed() : !enemy && !(character.IsPlayer() && vp.IsPVPEnabled() && character.IsPVPEnabled()))
                {
                    return false;
                }
                if (weapon.m_shared.m_dodgeable && character.IsDodgeInvincible())
                {
                    return false;
                }
                if (enemy && thrown == null)
                {
                    _adrenalineMult = Mathf.Max(_adrenalineMult, character.m_enemyAdrenalineMultiplier);
                }
            }
            // ClosestPoint only measures these (it logs a warning for any other).
            bool measurable = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider || collider is MeshCollider m && m.convex;
            Vector3 point = measurable ? collider.ClosestPoint(bladeMid) : bladeMid;
            if (point == bladeMid && character != null)
            {
                point = collider.bounds.center;
            }
            // Otherwise the blade is inside it, or it's a non-convex mesh ClosestPoint can't
            // measure (an Ancient tree: its bounds' centre is high in the crown): where the blade is.
            // Something solid was struck: a sledge's heavy slams here. Not by a throw or a skill (their strikes
            // don't clear it after: the next heavy slammed where a skill had struck, however far away).
            if (thrown == null && _windowStrike && (!(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id)) || SlamSkill(p)))
            {
                _slamAt = _slamAt ?? point;
            }
            if (character == null && thrown == null && _windowStrike)
            {
                // The ground and whatever else it meets set Flare off too.
                FlareLands(p, weapon, hit, go.GetComponent<Heightmap>() != null ? GroundAt(point, vp.transform) : point, log);
            }
            if (thrown == null && weapon.m_shared.m_attack?.m_attackType == Attack.AttackType.Area
                && (!Slamming(p) || _slammed.Count > 0) && !slam && _impacts.Add(_window))
            {
                // A sledge's hit sound is in its trigger list (its hit list is empty): a blow that doesn't slam still sounds it, once
                // (a combo's later ones too: only its first slams).
                foreach (EffectList list in new[] { weapon.m_shared.m_triggerEffect, AreaAttack(weapon).m_triggerEffect })
                {
                    Impact(list)?.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
                }
            }
            Attack attack = weapon.m_shared.m_attack;
            IDestructible destructible = go.GetComponent<IDestructible>();
            if (destructible == null)
            {
                // A wall or the ground: the weapon's terrain effect, once a swing.
                if (!_terrainEffectDone && go.GetComponent<Heightmap>() != null)
                {
                    _terrainEffectDone = true;
                    weapon.m_shared.m_hitTerrainEffect.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
                    attack?.m_hitTerrainEffect.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
                }
                return false;
            }
            if (character == null && weapon.m_shared.m_tamedOnly)
            {
                return false;
            }
            _hitThisWindow.Add(go);

            weapon.m_shared.m_hitEffect.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
            if (thrown == null && (int)weapon.m_shared.m_skillType == Controller.ThrowingSkill)
            {
                // Warfare's throwing weapons have a hit effect on their projectile alone.
                attack?.m_attackProjectile?.GetComponent<Projectile>()?.m_hitEffects.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
            }
            // The Valheim attack this blow stands for: other mods' patches run on it (Echo.cs).
            (Attack echo, float bonus) = thrown == null ? EchoOf(vp, p, weapon)
                : (thrown.Attack ?? (_echoes.TryGetValue(weapon, out var last) ? last.Attack : Borne(vp, weapon, attack)), 1f);
            // A special heavy hits with its own effects (Warfare's dwarven fists' flash); others with the primary's.
            Attack special = thrown == null ? SpecialOf(p, weapon) : null;
            if (special != null && _hitThisWindow.Count == 1)
            {
                // (Its bone greatclub bursts with the first.)
                AsCurrent(vp, echo, true, () => Echo.Run(echo, "DoMeleeAttack", () => echo.m_hitEffect.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID())));
            }
            else
            {
                (special ?? attack)?.m_hitEffect.Create(point, Quaternion.identity, null, 1f, -1, vp.GetZDOID());
            }

            Skills.SkillType skill = weapon.m_shared.m_skillType;
            // A kick is Valheim's own (the unarmed heavy): its damage, push and stagger, not Elden Ring's motion value.
            Attack kick = _kicking && thrown == null ? weapon.m_shared.m_secondaryAttack : null;
            float motion = kick != null ? kick.m_damageMultiplier : thrown?.Motion ?? MotionScale(p, hit);
            // Struck with, not its skill: its damage is a spell's, and Elden Ring's staffs and seals strike a quarter as hard as its swords do (25 to 110).
            bool struckWith = Catalysts.Of(weapon) != null && !(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id));
            motion *= struckWith ? 0.25f : 1f;
            float factor = vp.GetRandomSkillFactor(skill) * motion * Settings.DamageScale.Value * BoostNow();
            if (swing && _hitThisWindow.Count > 1 && Shared(attack) && Shared(echo))
            {
                // As Attack.DoMeleeAttack, which knows beforehand how many it will strike; these come one after another, so each
                // counts those before it. (Not swords, greatswords, battleaxes or sledges, nor the heavies whose Valheim secondary doesn't.)
                factor /= _hitThisWindow.Count * 0.75f;
            }
            var data = new HitData
            {
                m_toolTier = (short)weapon.m_shared.m_toolTier,
                m_skillLevel = vp.GetSkillLevel(skill),
                m_itemLevel = (short)weapon.m_quality,
                m_itemWorldLevel = (byte)weapon.m_worldLevel,
                m_pushForce = weapon.m_shared.m_attackForce * factor * (kick?.m_forceMultiplier ?? 1f) * PushScale(weapon, slam) * Settings.WeaponKnockbackScale.Value,
                m_backstabBonus = weapon.m_shared.m_backstabBonus,
                m_staggerMultiplier = (kick != null ? kick.m_staggerMultiplier * KickStagger : (attack?.m_staggerMultiplier ?? 1f) * (thrown?.Guard ?? GuardScale(p, hit)))
                                      * Settings.PoiseScale.Value,
                m_dodgeable = weapon.m_shared.m_dodgeable,
                m_blockable = weapon.m_shared.m_blockable && !PiercesGuard(p),
                m_skill = skill,
                m_skillRaiseAmount = attack?.m_raiseSkillAmount ?? 1f,
                m_damage = weapon.GetDamage(),
                m_point = point,
                m_dir = (point - vp.transform.position).normalized,
                m_hitCollider = collider,
                m_hitType = HitData.HitType.PlayerHit,
            };
            data.SetAttacker(vp);
            data.m_damage.Modify(factor * bonus);
            if (swing && SkillName(p) == Settings.StaffSkill && SimPlayer.FullSkill(p.Act.Id))
            {
                // Its magic: as strong as a spell of that many. (A staff's own damage is magic already; SkillDamageScale is below, for all of it.)
                data.m_damage.Modify(1f + (_window == 3 ? SpinMagicLast : SpinMagic) / motion);
            }
            if (skill == Skills.SkillType.Crossbows && CrossbowWeak.Contains(_asSkill ?? SkillName(p)))
            {
                // (Valheim's stagger is the damage times this: as much as before.)
                data.m_damage.Modify(CrossbowBody);
                data.m_staggerMultiplier /= CrossbowBody;
            }
            // The weapon's own on-hit powers, as Attack.DoMeleeAttack gives them (the Berserkir axes' chain lightning, roots and
            // fury, the Thunderblood Atgeir's two): its status (by chance), the attack's damage for health missing, health and
            // eitr back, what it spawns where it hits; the item's own spawn once a swing.
            Attack own = echo;
            if (weapon.m_shared.m_attackStatusEffect != null && (weapon.m_shared.m_attackStatusEffectChance >= 1f
                || UnityEngine.Random.Range(0f, 1f) < weapon.m_shared.m_attackStatusEffectChance))
            {
                data.m_statusEffectHash = weapon.m_shared.m_attackStatusEffect.NameHash();
            }
            // (Only a variant the weapon names: its -1, "none", made a burn show all three of Burning's fires, red, blue and green.)
            data.m_variant = weapon.m_shared.m_hitVariant >= 0 ? weapon.m_shared.m_hitVariant : (short)0;
            if (kick == null)
            {
                data.m_healthReturn = own.m_attackHealthReturnHit;
                data.m_eitrAdd = own.m_attackEitrAdd;
                if (own.m_damageMultiplierPerMissingHP > 0f)
                {
                    data.m_damage.Modify(1f + (vp.GetMaxHealth() - vp.GetHealth()) * own.m_damageMultiplierPerMissingHP);
                }
                if (own.m_damageMultiplierByTotalHealthMissing > 0f)
                {
                    data.m_damage.Modify(1f + (1f - vp.GetHealthPercentage()) * own.m_damageMultiplierByTotalHealthMissing);
                }
                if (own.m_spawnOnHit != null && own.m_spawnOnHitChance > 0f && UnityEngine.Random.Range(0f, 1f) < own.m_spawnOnHitChance)
                {
                    Object.Instantiate(own.m_spawnOnHit, go.transform.position, go.transform.rotation).GetComponentInChildren<IProjectile>()
                        ?.Setup(vp, vp.transform.forward, -1f, null, weapon, null);
                    log.Add($"spawn on hit: {own.m_spawnOnHit.name}");
                }
            }
            if (weapon.m_shared.m_spawnOnHit != null && _hitThisWindow.Count == 1)
            {
                Object.Instantiate(weapon.m_shared.m_spawnOnHit, point, Quaternion.identity).GetComponent<IProjectile>()
                    ?.Setup(vp, Vector3.zero, own.m_attackHitNoise, null, weapon, null);
            }
            SpellStatus.Strengthen(vp, weapon, skill, ref data);
            Elemental(p, weapon, ref data, character);
            Special33(p, weapon, hit, ref data, character);
            if (thrown?.Skill ?? SkillBlow(p))
            {
                data.m_damage.Modify(Settings.SkillDamageScale.Value);
            }
            if (pull.HasValue && character != null)
            {
                // Valheim pushes along the hit's direction (flat) at force / mass x 2.5, losing 100 m/s a second:
                // that covers v^2 / 200, so the push that carries it most of the way in.
                // (pull: how far it draws them, and which way.)
                Vector3 to = pull.Value;
                to.y = 0f;
                float mass = character.GetComponent<Rigidbody>()?.mass ?? 50f;
                float v = Mathf.Min(Mathf.Sqrt(200f * to.magnitude), 30f);
                data.m_dir = to.normalized;
                data.m_pushForce = v * mass / 2.5f;
            }
            // Other mods read the attacker's current attack while it deals damage (Therzie's Warfare:
            // Vampirism, Bleeding, its other on-hit effects, some on secondary attacks only). Eldenheim
            // doesn't run Valheim's attacks: for this blow, the weapon's attack, the secondary for a heavy.
            // Thrown up before the blow lands: one it kills falls as a ragdoll with the body's speed.
            if (!_launching || _thrownUp.Add(character))
            {
                Launch(p, character, _launching, _launching ? TornadoThrow : 3f);
            }
            if (p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id))
            {
                LastSkillBlow = Time.time;
            }
            bool heavy = Heavy(p);
            if (heavy && character != null && _letGoSerial == _actSerial)
            {
                _heldHits.Add(character);
                data.m_damage.Modify(Echo.SpinShare(weapon, Held));
            }
            AsCurrent(vp, echo, heavy, () => EchoBlow(echo, weapon, () => destructible.Damage(data)));
            AfterStrike33(p, character, data);
            if (character != null && thrown == null && _windowStrike)
            {
                FlareLands(p, weapon, hit, point, log);
            }
            if (character != null && data.m_healthReturn > 0f)
            {
                vp.Heal(data.m_healthReturn);
            }
            if (character != null && data.m_eitrAdd > 0f)
            {
                vp.AddEitr(data.m_eitrAdd);
            }
            // Frost on a blow slows for its damage over the target's health x 10 s: a fraction of a second for a coat's share.
            if (data.m_damage.m_frost > 0f && character != null)
            {
                string by = _asSkill ?? SkillName(p);
                // (The ice skills' own time exactly: their frost damage alone made Valheim's run 7-15 s.)
                bool ice = by == "Ice Spear" || by == "Hoarfrost Stomp";
                Controller.Effect(character, SEMan.s_statusEffectFrost, by == "Ice Spear" ? IceSpearFor : by == "Hoarfrost Stomp" ? HoarfrostFor : FrostHitFor, ice);
            }
            // A kick at a raised guard breaks it at once (ER fills its guard meter).
            if (_kicking && character is Humanoid guard && guard.IsBlocking())
            {
                character.Stagger(data.m_dir);
                log.Add("kick: guard broken");
            }

            if (weapon.m_shared.m_useDurability)
            {
                // (Warfare's gems and runes wear a weapon less.)
                void Wear() => Echo.Run(echo, "DoNonAttack", () => weapon.m_durability -= weapon.m_shared.m_useDurabilityDrain * Game.m_durabilityRate);
                if (heavy && skill != Skills.SkillType.Pickaxes || echo.m_attackProjectile != null)
                {
                    Wear();
                }
                else
                {
                    Echo.Run(echo, "OnAttackTrigger", Wear);
                }
            }
            // (Carian Spinning Weapon without its adrenaline teaches nothing.)
            if (!struckWith && !(SkillName(p) == Settings.StaffSkill && !SimPlayer.FullSkill(p.Act.Id)))
            {
                vp.RaiseSkill(skill, (attack?.m_raiseSkillAmount ?? 1f) * (character != null ? 1.5f : 1f));
            }
            vp.AddNoise(attack?.m_attackHitNoise ?? 30f);
            if (character != null && Settings.HitStop.Value)
            {
                character.FreezeFrame(stop);
            }
            LastHit = $"{go.name} x{factor:0.00} ({data.GetTotalDamage():0})";
            CombatLog.Dealt($"{(p.State == StateKind.Act ? p.Act.Id.ToString() : "air attack")} → {go.name.Replace("(Clone)", "")} ({weapon.m_shared.m_name}, x{factor:0.00})", data.GetTotalDamage());
            log.Add("Hit " + LastHit);
            return true;
        }

        // Adrenaline (Attack.DoMeleeAttack): a swing that struck an enemy earns its attack's m_attackAdrenaline,
        // times the most any struck enemy gives. Valheim's swing is one blow; an Eldenheim action's windows
        // (a multi-hit attack, both hands in power stance) share it. Nothing for a miss, nor for a skill
        // (which spends it).
        private float _adrenalineMult, _share = 1f;
        private const float FistAdrenaline = 2f;

        private void Adrenaline(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon)
        {
            if (weapon == null || p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id))
            {
                return;
            }
            // Valheim's larger amount (a one-hander's secondary, a two-hander's primary) for a charged
            // heavy or a guard counter; Eldenheim's lights and heavies come much faster than Valheim's
            // swings, so an uncharged heavy earns 0.7 of it and a light 0.4, to the tenth.
            float most = Mathf.Max(weapon.m_shared.m_attack?.m_attackAdrenaline ?? 1f, weapon.m_shared.m_secondaryAttack?.m_attackAdrenaline ?? 0f);
            AttackKind k = p.AirAttackState.HasValue ? SimPlayer.LandingOf(p.AirAttackState.Value) : p.State == StateKind.Act ? p.Act.Id.Kind : AttackKind.Light1;
            float share = Charged(p) || k == AttackKind.GuardCounter ? 1f : Heavy(p) ? 0.7f : 0.4f;
            CombatLog.AdrenalineReason = $"{(p.State == StateKind.Act ? p.Act.Id.ToString() : "air attack")} hit ({weapon.m_shared.m_name})";
            // Fists (knuckles, claws, bare hands) strike in quick flurries of small windows that split it: twice
            // as much for them (ESTIMATED).
            float fists = weapon.m_shared.m_skillType == Skills.SkillType.Unarmed ? FistAdrenaline : 1f;
            string name = weapon.m_dropPrefab?.name ?? "";
            if (name.EndsWith("_TW") && (weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon || name.StartsWith("Trident")))
            {
                // Warfare's own amounts are 1 for its dual swords and maces, tridents and throwing weapons (a third of the others' a second here)
                // and up to 3 for fists (twice the others'): these all earn as its two-handers do.
                (most, fists) = (2f, 1f);
            }
            if ((Hands.IsPair(weapon) || WhichHand(p) == Swinging.Both) && (weapon.m_shared.m_skillType == Skills.SkillType.Clubs || weapon.m_shared.m_skillType == Skills.SkillType.Axes))
            {
                // Two axes swing as two maces do, frame for frame in Elden Ring: the same for both, twin or one in each hand (whose
                // own attacks, one hand's, earn as a single one's) (ESTIMATED).
                most = 3f;
            }
            vp.AddAdrenaline(Mathf.Round(most * share * fists * SlowBonus(weapon) * 10f) / 10f * _adrenalineMult * _share);
        }

        // The slow movesets land fewer blows: the colossals earn more per hit than a Valheim swing (a light
        // 1.2x, where others' lights earn 0.4x), the other heavy classes (reapers too) 1.3x (ESTIMATED).
        private static float SlowBonus(ItemDrop.ItemData weapon)
        {
            string menu = Settings.MenuName(Controller.MovesetClass(weapon));
            string group = Settings.ErClassGroups.FirstOrDefault(g => g.Skip(1).Contains(menu))?[0];
            switch (group)
            {
                case "Colossal Swords": case "Colossal Weapons": return 3f;
                case "Greataxes": case "Great Hammers": case "Great Spears": case "Halberds": case "Reapers": case "Heavy Thrusting Swords": return 1.3f;
                default: return 1f;
            }
        }

        /// <summary>
        /// Where a skill's bullet strikes (Elden Ring launches a bullet; here it is one strike over an
        /// area, at its frame): round the player (radius, length 0: Storm Stomp's blast, the storms'
        /// winds) or a line ahead (wind blades, the palm's blast). Metres, ESTIMATED from the skills' looks.
        /// </summary>
        /// Storm Blade's and Vacuum Slice's fly (SkillFx's shots); others (Phantom Slash's: its phantom strikes) nothing.
        public static bool BulletShape(string skill, out float radius, out float length)
        {
            switch (skill)
            {
                case "Palm Blast": radius = 1.5f; length = 5f; break;
                case "Stormcaller": radius = 2.5f; length = 0f; break;
                case "Storm Assault": radius = 2.2f; length = 0f; break;
                case "Storm Stomp": radius = 2.4f; length = 0f; break;
                // Gravitas' widest ring (ER's three: 3.2, 5.2, 7 m), struck once; Waves of Darkness' first wave (Pending: 3, 4.25, 5.5).
                case "Gravitas": radius = 7f; length = 0f; break;
                case "Waves of Darkness": radius = 3f; length = 0f; break;
                // Flaming Strike's burst of flame and Lightning Slash's bolt, in front; the mists' clouds, further on.
                // (Flaming Strike: 4 m out, its fire's reach.)
                case "Flaming Strike": radius = 0.8f; length = 3.2f; break;
                case "Lightning Slash": radius = 2f; length = 0f; break;
                case "Poisonous Mist":
                case "Chilling Mist": radius = MistRadius; length = 0f; break;
                // Round 19: the Redmanes' wide burst of flame, Hoarfrost Stomp's fan of ice, Flame Skewer's flames out of the
                // left hand, Thunderbolt's bolt (onto the lock-on target), Black Flame Tornado's tornadoes (Tornadoes).
                case "Flame of the Redmanes": radius = 2.2f; length = 3.5f; break;
                case "Hoarfrost Stomp": radius = 1.8f; length = 6f; break;
                case "Flame Skewer": radius = 1f; length = 3f; break;
                case "Thunderbolt": radius = 1.5f; length = 0f; break;
                case "Black Flame Tornado": radius = 2f; length = 0f; break;
                // Blinkbolt: Long-hafted Axe's leaping slash bursts with lightning where the blade comes down.
                case "Blinkbolt: Long-hafted Axe": radius = 2.5f; length = 0f; break;
                default: return BulletShape33(skill, out radius, out length);
            }
            return true;
        }

        /// <summary>
        /// The storms' stagger: their winds' guard damage times this (Storm Stomp barely hurts, at 0.3 of
        /// its bullet's own 0.5, and staggers most). ESTIMATED.
        /// </summary>
        private static void BulletScale(string skill, out float damage, out float stagger)
        {
            // (Stormcaller 20% under its bullets', at the user's ask: it hit too hard.)
            // (Hoarfrost Stomp's bullet reads 0.4: Elden Ring's flat magic, which hits hard. Black Flame Tornado's: each burn a share.)
            damage = skill == "Storm Stomp" ? 0.3f : skill == "Gravitas" || skill == "Blinkbolt: Long-hafted Axe" ? 0.6f : skill == "Hoarfrost Stomp" ? 2.5f : skill == "Stormcaller" ? 0.8f : 1f;
            // Valheim's stagger is the damage times this: Storm Stomp's, at so little damage, needs a great deal.
            stagger = skill == "Storm Stomp" ? 40f : skill == "Storm Assault" ? 4f : skill == "Stormcaller" ? 1.5f : 1f;
            if (BulletScale33(skill, out float d33, out float s33))
            {
                damage = d33;
                stagger = s33;
            }
        }

        /// <summary>The body's skills that strike do this much of their damage with a crossbow: one bolt's is far more than a bow's or a blade's blow.</summary>
        private const float CrossbowBody = 0.7f;
        private static readonly HashSet<string> CrossbowWeak = new HashSet<string>
        {
            "Ground Slam", "Hoarah Loux's Earthshaker", "Beast's Roar", "Flame of the Redmanes", "Blinkbolt", "Lightning Ram", "Storm Stomp", "Hoarfrost Stomp", "Divine Beast Frost Stomp",
        };

        /// <summary>Blinkbolt: Twinaxe's spinning follow-up's blows, of its data's.</summary>
        private const float TwinaxeSpin = 0.9f;

        /// <summary>Vacuum Slice's (and Beast's Roar's, Dragonwound Slash's, Piercing Throw's) damage after each enemy it passes through, of what it was.</summary>
        private const float VacuumThrough = 0.7f;

        /// <summary>
        /// A strike for a skill's shot (SkillFx): at the hit's values as they are when it flies, through
        /// Strike as a throw's (its motion and stagger fixed then), the shot's own target once.
        /// </summary>
        public System.Func<Collider, Vector3, bool> ShotStrike(VPlayer vp, SimPlayer p, ItemDrop.ItemData item, Hit h, float stagger)
        {
            var hit = new ActiveHit { Attack = p.Act.Id.Moveset.Info.Attack, Mv = h.Mv, GuardDamage = h.GuardDamage * stagger, Stop = h.Stop, Radius = h.Radius };
            // Scattershot Throw is the throwing knives' (Elden Ring's throwing blades): any other weapon's copies hit half as hard.
            if (SkillName(p) == "Scattershot Throw" && item?.m_shared.m_skillType != Skills.SkillType.Knives)
            {
                hit.Mv *= 0.5f;
            }
            var thrown = new Thrown { Motion = MotionScale(p, hit), Guard = GuardScale(p, hit), Skill = true, Attack = item != null ? EchoOf(vp, p, item).Attack : null };
            var log = new List<string>();
            // Vacuum Slice loses some of its bite in each body it cuts through.
            string skill = SkillName(p);
            float through = skill == "Vacuum Slice" || skill == "Beast's Roar" || skill == "Dragonwound Slash" || skill == "Piercing Throw" ? VacuumThrough : 1f;
            return (collider, at) =>
            {
                _hitThisWindow.Clear();
                log.Clear();
                bool struck;
                // (As the skill's bullet: the act may be over by the time it lands.)
                _asSkill = skill;
                _asBullet = true;
                try
                {
                    struck = item != null && Strike(vp, p, item, hit, collider, at, hit.Stop * Consts.HIT_STOP_SCALE, log, thrown);
                }
                finally
                {
                    _asSkill = null;
                    _asBullet = false;
                }
                if (struck)
                {
                    thrown.Motion *= through;
                }
                Plugin.Report($"shot: {collider.name} ({LayerMask.LayerToName(collider.gameObject.layer)}) {(struck ? "struck" : "not struck")} {string.Join("; ", log)}");
                return struck;
            };
        }

        /// <summary>
        /// The skills' blasts Elden Ring makes with magic bullets of their own (no motion value: the export has no hit
        /// for them), at its frames: Lightning Slash's bolt, the mists' clouds. Struck here as a bullet would be, at the
        /// part's own last blow's values; SkillFx draws them at the same frames.
        /// </summary>
        public static readonly (string Skill, AttackKind Part, float Frame, float Earliest)[] FrameBullets =
        {
            // Lightning Slash's burst where the blade meets the ground (from frame 47, at 59 at the latest); its bolt strikes
            // BoltDelay after.
            ("Lightning Slash", AttackKind.Skill1, 59f, 47f), ("Poisonous Mist", AttackKind.Skill1, 52f, 52f), ("Chilling Mist", AttackKind.Skill1, 52f, 52f),
            // Blinkbolt: Long-hafted Axe's burst of lightning as its leaping slash comes down (its bullet at frame 30).
            ("Blinkbolt: Long-hafted Axe", AttackKind.Skill2, 30f, 30f),
            // Black Flame Tornado's quick finish: a short, low tornado round the player as the weapon ignites.
            ("Black Flame Tornado", AttackKind.SkillRelease, QuickTornadoFrame, QuickTornadoFrame),
            // Round 33's: the roars and slams, the stances' finishes (Combat33).
            ("Troll's Roar", AttackKind.Skill1, 42f, 42f),
            // The buff roars' wave: it shoves, and hurts nothing (SkillFx.RoarFrame).
            ("War Cry", AttackKind.Skill1, 17f, 17f), ("Barbaric Roar", AttackKind.Skill1, 17f, 17f), ("Braggart's Roar", AttackKind.Skill1, 44f, 44f),
            // Hoarah Loux's shout (staggering what is near), then the slam's quake; the follow-up's smaller one.
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 25f, 25f), ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 113f, 113f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 38f, 38f),
            ("Smithing Art Spears", AttackKind.Skill1, SkillFx.SpearsUp, SkillFx.SpearsUp),
            ("Horn Calling", AttackKind.Skill1, SkillFx.HornsUp, SkillFx.HornsUp),
            ("Eruption", AttackKind.Skill1, 61f, 61f),
            ("Storm Kick", AttackKind.Skill1, KickRing, KickRing), ("Storm Kick", AttackKind.Skill2, 47f, 43f), ("Storm Kick", AttackKind.Skill3, 47f, 43f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 44f, 44f), ("Night-and-Flame Stance", AttackKind.SkillHeavy, 44f, 44f),
            // Its whirl of fire, burning again and again as it spins; then the pillars.
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 16f, 16f), ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 22f, 22f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 28f, 28f), ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 34f, 34f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 40f, 40f), ("Moon-and-Fire Stance", AttackKind.SkillHeavy, PillarsUp, PillarsUp),
            ("Ice Lightning Sword", AttackKind.Skill1, 52f, 50f),
        };

        /// <summary>
        /// Black Flame Tornado's quick tornado: from this frame of its quick finish (the weapon ignites as it begins), this tall
        /// (of the others'), this long, its puffs this long, so it is gone before the slam's (its bullet some 31 frames in). ESTIMATED.
        /// </summary>
        public const float QuickTornadoFrame = 2f, QuickTornadoTall = 0.45f, QuickTornadoLast = 0.45f;

        /// <summary>Whether a frame bullet is due this tick: its frame passed, or from its earliest the blade's tip down at the ground.</summary>
        public static bool BulletDue((string Skill, AttackKind Part, float Frame, float Earliest) b, float from, float f, Blade blade) =>
            from < b.Frame && f >= b.Frame
            || b.Earliest < b.Frame && f >= b.Earliest && f < b.Frame && blade != null && blade.Valid && blade.B.y - GroundAt(blade.B).y < 0.35f;

        private ActionId _bulletAct;
        private float _bulletF = -1f;

        private void FrameBulletsDue(VPlayer vp, SimPlayer p, Blade blade, List<string> log)
        {
            bool acting = p.State == StateKind.Act && p.Act.Id.IsAttack;
            float from = acting && p.Act.Id.Equals(_bulletAct) && p.Act.F >= _bulletF ? _bulletF : -1f;
            _bulletAct = acting ? p.Act.Id : default;
            _bulletF = acting ? p.Act.F : -1f;
            string skill = acting ? SkillName(p) : null;
            if (skill == null)
            {
                return;
            }
            for (int i = 0; i < FrameBullets.Length; i++)
            {
                var b = FrameBullets[i];
                if (b.Skill == skill && b.Part == p.Act.Id.Kind && BulletDue(b, from, p.Act.F, blade))
                {
                    Hit[] hits = p.Act.Id.Def().Hits;
                    Hit last = hits.Length > 0 ? hits[hits.Length - 1] : null;
                    var hit = new ActiveHit { Attack = p.Act.Id.Moveset.Info.Attack, Mv = last?.Mv ?? 1f, GuardDamage = last?.GuardDamage ?? 1f,
                                              Stop = last?.Stop ?? 0.08f, Radius = last?.Radius ?? 0.1f };
                    // (Its own index past the part's hits: struck once.)
                    SkillBullet(vp, p, hit, 100 + i, blade, log);
                }
            }
        }

        /// <summary>The mists' cloud: this wide, its centre this far in front, lasting this long, poisoning or chilling this many times a second apart. ESTIMATED.</summary>
        public const float MistRadius = 3f, MistAhead = 3f, MistLast = 3.5f;
        public const int MistPulses = 4;
        /// <summary>Poisonous Mist's lingers 6 s; what it poisons stays poisoned 10 s. Chilled: slowed for this long after each pulse.</summary>
        public const float PoisonFor = 10f, ChillFor = 3f;
        /// <summary>A frost-coated blow slows at least this long.</summary>
        private const float FrostHitFor = 1f;
        /// <summary>Ice Spear's and Hoarfrost Stomp's blows slow this long.</summary>
        private const float IceSpearFor = 3f, HoarfrostFor = 5f;
        public const int PoisonPulses = 6;
        /// <summary>Each of a poison cloud's pulses adds this share of the weapon's damage (times the skill's motion value) as poison.</summary>
        private const float PoisonShare = 0.25f;

        // The mists' clouds: (next pulse, centre, element, poison per pulse, pulses left).
        private readonly List<(float Next, Vector3 At, Element Elem, float Poison, int Left, float Radius)> _clouds =
            new List<(float, Vector3, Element, float, int, float)>();
        private readonly Collider[] _cloudOverlap = new Collider[256];
        private readonly HashSet<Character> _inCloud = new HashSet<Character>();

        /// <summary>Each tick: the clouds due poison (Valheim's poison, no blow) or chill (its Frost status alone) the enemies in them.</summary>
        private void Clouds(VPlayer vp)
        {
            for (int i = _clouds.Count - 1; i >= 0; i--)
            {
                var c = _clouds[i];
                if (Time.time < c.Next)
                {
                    continue;
                }
                _inCloud.Clear();
                int n = Physics.OverlapSphereNonAlloc(c.At, c.Radius, _cloudOverlap, AttackMask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    Character ch = _cloudOverlap[k].GetComponentInParent<Character>();
                    if (ch == null || ch == vp || ch.IsDead() || !BaseAI.IsEnemy(vp, ch) || !_inCloud.Add(ch))
                    {
                        continue;
                    }
                    var hit = new HitData { m_point = ch.GetCenterPoint(), m_dir = (ch.transform.position - c.At).normalized, m_hitType = HitData.HitType.PlayerHit,
                                            m_blockable = false, m_dodgeable = false, m_pushForce = 0f, m_staggerMultiplier = 0f };
                    hit.SetAttacker(vp);
                    if (c.Elem == Element.Poison)
                    {
                        hit.m_damage.m_poison = c.Poison * Settings.SkillDamageScale.Value;
                        ch.Damage(hit);
                        Controller.Effect(ch, SEMan.s_statusEffectPoison, PoisonFor);
                    }
                    else
                    {
                        // (Not HitData's m_statusEffectHash: Valheim's frost then has no time of its own, 0, and never slows.)
                        Controller.Effect(ch, SEMan.s_statusEffectFrost, ChillFor);
                    }
                }
                if (_inCloud.Count > 0)
                {
                    Plugin.Trace($"cloud: {c.Elem} on {_inCloud.Count}");
                }
                c.Next += 1f;
                c.Left--;
                if (c.Left <= 0)
                {
                    _clouds.RemoveAt(i);
                }
                else
                {
                    _clouds[i] = c;
                }
            }
        }

        /// <summary>Controller.Effect's throw (a status effect's hash otherwise).</summary>
        internal const int ThrowUp = 0;

        /// <summary>What Controller.Effect asks of the game that owns the creature: from the local player's own blow, or another's.</summary>
        internal static void OnOwned(Character ch, int effect, float value, bool exactly)
        {
            if (effect == ThrowUp)
            {
                ThrowOwned(ch, Mathf.Min(value, 3f));
            }
            else if (effect == SEMan.s_statusEffectFrost || effect == SEMan.s_statusEffectPoison)
            {
                Linger(ch, effect, value, exactly);
            }
        }

        /// <summary>
        /// A creature's poison (as its poison hit left it) or frost (added: slowest at first, easing back) to last this long from
        /// now. Only where its owner is this client (Controller.Effect).
        /// </summary>
        private static void Linger(Character ch, int hash, float seconds, bool exactly)
        {
            SEMan seman = ch.GetSEMan();
            if (seman == null)
            {
                return;
            }
            if (hash == SEMan.s_statusEffectFrost && ch.GetDamageModifiers().m_frost == HitData.DamageModifier.Immune)
            {
                return;
            }
            StatusEffect se = seman.GetStatusEffect(hash) ?? (hash == SEMan.s_statusEffectFrost ? seman.AddStatusEffect(hash) : null);
            // (Only ever longer: never cuts short what is already there.)
            if (se == null || !exactly && se.m_ttl > 0f && se.GetRemaningTime() >= seconds)
            {
                return;
            }
            se.m_ttl = seconds;
            se.ResetTime();
            if (se is SE_Poison)
            {
                // Its damage left spread over the new time's ticks (each a second).
                var t = Traverse.Create(se);
                float left = t.Field("m_damageLeft").GetValue<float>();
                t.Field("m_damagePerHit").SetValue(left / Mathf.Max(1f, Mathf.Floor(seconds)));
            }
        }

        /// <summary>
        /// Palm Blast's blast: a sphere ahead of the body, the charged one's larger and 1 m further. Both on one line, not the hand's: as they
        /// go off the quick one's hand has crossed to the left, the charged one's is still out to the right (about 0.35 m each way).
        /// </summary>
        public static void PalmBlast(Transform body, AttackKind kind, out Vector3 centre, out float radius)
        {
            bool charged = kind == AttackKind.SkillHeavy || kind == AttackKind.SkillHeavyWeak;
            centre = body.position + Vector3.up * 1.5f + body.forward * (charged ? 2.7f : 1.7f) + body.right * 0.1f;
            radius = charged ? 1.8f : 1f;
        }

        /// <summary>Lightning Slash's ground bolt comes this long after the blade meets the ground (Himminafl's burst's own wait).</summary>
        public const float BoltDelay = 0.5f;

        /// <summary>Lightning Slash's strike: on the ground under the blade's tip (or 1.5 m ahead).</summary>
        public static Vector3 LightningAt(Transform body, Blade blade) =>
            GroundAt(blade != null && blade.Valid ? blade.B : body.position + body.forward * 1.5f);

        public static Vector3 MistCentre(Transform body) => body.position + Vector3.up * 1f + body.forward * MistAhead;

        /// <summary>The pending boost (Determination 1.5, Royal Knight's Resolve 1.8), 0 for none: the weapon glows while it waits.</summary>
        public float Boosting => _boost > 1f && (_boostSerial >= 0 ? _boostSerial == _actSerial : Time.time <= _boostUntil) ? _boost : 0f;

        /// <summary>A skill's bullet window: its area struck once (Storm Stomp: barely any damage, a great deal of stagger).</summary>
        private void SkillBullet(VPlayer vp, SimPlayer p, ActiveHit hit, int index, Blade blade, List<string> log)
        {
            if (_struck.ContainsKey(index) || p.Act.Id.Skill < 0)
            {
                return;
            }
            _struck[index] = new HashSet<GameObject>();
            string skill = ErData.Skills[p.Act.Id.Skill].Name;
            // Without the FP for it, no bullet (as ER's): the weaker part is its swing alone.
            if (!SimPlayer.FullSkill(p.Act.Id) || !BulletShape(skill, out float radius, out float length))
            {
                return;
            }
            Vector3 a = vp.transform.position + Vector3.up * 0.9f, b = a + vp.transform.forward * length;
            BulletScale(skill, out float damage, out float stagger);
            if (skill == "Palm Blast")
            {
                // The blast's sphere as drawn (SkillFx's shockwave), not a line ahead.
                PalmBlast(vp.transform, p.Act.Id.Kind, out a, out radius);
                b = a;
            }
            if (skill == "Lightning Slash")
            {
                // Where the blade's tip meets the ground; the weapon crackles with it after.
                a = b = LightningAt(vp.transform, blade) + Vector3.up * 0.5f;
                CoatWith(Element.Lightning, Item(vp, blade));
            }
            if (skill == "Thunderbolt")
            {
                // Onto the lock-on target (else ahead), as its bolt comes down (SkillFx's burst, BoltDelay before).
                a = b = ThunderboltAt(vp.transform) + Vector3.up * 0.5f;
            }
            if (skill == "Blinkbolt: Long-hafted Axe")
            {
                a = b = LightningAt(vp.transform, blade) + Vector3.up * 0.5f;
            }
            float pullOut = 0f;
            bool one33 = false;
            if (Round33(skill))
            {
                var strike33 = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * damage, GuardDamage = hit.GuardDamage * stagger, Stop = hit.Stop, Radius = hit.Radius };
                if (skill == "Divine Beast Frost Stomp")
                {
                    // Everything as far as the ice goes, then those in its fan (below).
                    radius = SkillFx.IceFirst + SkillFx.IceRow * SkillFx.FrostRows(p.Act.Id.Kind);
                    b = a;
                }
                if (Bullet33(vp, p, skill, strike33, index, blade, ref a, ref b, ref radius, out pullOut, out one33, log))
                {
                    _struck[index].UnionWith(_hitThisWindow);
                    return;
                }
            }
            if (skill == "Flame Skewer" && System.Array.FindIndex(p.Act.Id.Def().Hits, h => h.Throw == 3) != index)
            {
                // Its five bullets one spray of flame.
                return;
            }
            if (skill == "Black Flame Tornado")
            {
                // Held, the first round the player as it spins; the slam's where the weapon goes into the ground. As wide
                // as the weapon is long, burning whatever is in it a few times a second.
                Hit[] all = p.Act.Id.Def().Hits;
                // (The quick finish's short one: a frame bullet, past the part's hits; burning as the held one does, not throwing up.)
                bool quick = index >= 100;
                bool spinning = !quick && Spinning(p, index);
                ItemDrop.ItemData item = Item(vp, blade);
                float wide = TornadoRadius(item);
                Vector3 at = TornadoAt(vp.transform);
                float last = quick ? QuickTornadoLast : spinning ? (all[index].To - all[index].From) / 30f : TornadoLast,
                      share = quick ? QuickShare : spinning ? SpinShare : SlamShare;
                if (quick)
                {
                    _tornadoes.Add((Time.time, Time.time + last, at, wide, true,
                                    new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * share, GuardDamage = hit.GuardDamage * share, Stop = hit.Stop, Radius = hit.Radius },
                                    item, SpinEvery, false));
                    log.Add($"bullet: {skill} quick tornado at {at:F1}, {wide:0.0} m, {last:0.0} s");
                    return;
                }
                if (!spinning)
                {
                    // Each thrown up once by this tornado.
                    _thrownUp.Clear();
                }
                _tornadoes.Add((Time.time, Time.time + last, at, wide, spinning,
                                new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * share, GuardDamage = hit.GuardDamage * share, Stop = hit.Stop, Radius = hit.Radius },
                                item, spinning ? SpinEvery : SlamEvery, !spinning));
                log.Add($"bullet: {skill} tornado {(spinning ? "round the player" : "at " + at.ToString("F1"))}, {wide:0.0} m, {last:0.0} s");
                return;
            }
            if (skill == "Poisonous Mist" || skill == "Chilling Mist")
            {
                // A cloud in front of the weapon, sitting there a while: no blow, but whoever is in it is poisoned (or chilled,
                // slowed by Valheim's frost) each second. The weapon is coated.
                ItemDrop.ItemData item = Item(vp, blade);
                float weapon = item != null ? item.GetDamage().GetTotalDamage() : 20f;
                bool poison = skill == "Poisonous Mist";
                _clouds.Add((Time.time, MistCentre(vp.transform), SkillElement(skill), weapon * hit.Mv * PoisonShare,
                             poison ? PoisonPulses : MistPulses, MistRadius));
                CoatWith(SkillElement(skill), item);
                log.Add($"bullet: {skill} cloud at {MistCentre(vp.transform):F1}");
                return;
            }
            var strike = new ActiveHit { Attack = hit.Attack, Mv = hit.Mv * damage, GuardDamage = hit.GuardDamage * stagger, Stop = hit.Stop, Radius = hit.Radius };
            if (skill == "Lightning Slash")
            {
                // Struck as its bolt comes down (SkillFx: BoltDelay after the burst), as lightning.
                _pending.Add((Time.time + BoltDelay, a, radius, strike, Item(vp, blade), Element.Lightning));
                log.Add($"bullet: {skill} bolt due in {BoltDelay} s");
                return;
            }
            Vector3? pull = null;
            if (skill == "Gravitas" || skill == "Waves of Darkness")
            {
                // Round where the weapon went into the ground (Gravitas' three rings are one strike: its first bullet).
                Hit[] all = p.Act.Id.Def().Hits;
                if (skill == "Gravitas" && System.Array.FindIndex(all, h => h.Throw == 3) != index)
                {
                    return;
                }
                a = b = GroundAt(blade != null && blade.Valid ? blade.B : vp.transform.position + vp.transform.forward * 1.5f) + Vector3.up * 0.5f;
                if (skill == "Gravitas")
                {
                    // Every enemy drawn the same way, back past the player the way they face from (towards the camera), GravitasPull far.
                    pull = -vp.transform.forward * GravitasPull;
                }
                else
                {
                    // The two later waves, wider, at ER's timing (its bullets' lives: 0.7 s, then 1.2 s more).
                    _pending.Add((Time.time + 0.7f, a, 4.25f, strike, Item(vp, blade), Element.None));
                    _pending.Add((Time.time + 1.9f, a, 5.5f, strike, Item(vp, blade), Element.None));
                }
            }
            _hitThisWindow.Clear();
            float stop = hit.Stop * Consts.HIT_STOP_SCALE;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
            if (skill == "Flame of the Redmanes" || skill == "Hoarfrost Stomp" || skill == "Divine Beast Frost Stomp")
            {
                // Each struck as the flames (or the ice) reach it, not all at once (SkillFx: the fire's speed, the crystals' rows).
                var struck = new HashSet<GameObject>();
                for (int c = 0; c < n; c++)
                {
                    Vector3 flat = Vector3.ProjectOnPlane(_overlap[c].bounds.center - vp.transform.position, Vector3.up);
                    float d = Mathf.Max(0f, Vector3.Dot(flat, vp.transform.forward));
                    bool divine = skill == "Divine Beast Frost Stomp";
                    if (divine && (d <= 0f || Mathf.Abs(Vector3.Dot(flat, vp.transform.right)) > SkillFx.FrostHalf((d - SkillFx.IceFirst) / SkillFx.IceRow) + 0.8f))
                    {
                        continue;
                    }
                    float wait = skill != "Flame of the Redmanes" ? Mathf.Max(0f, d - SkillFx.IceFirst) / SkillFx.IceRow * (divine ? SkillFx.FrostRowEvery : SkillFx.IceRowEvery) + SkillFx.IceRise
                                                             : Mathf.Max(0f, d - 0.5f) / SkillFx.RedmaneSpeed;
                    _reaching.Add((Time.time + wait, _overlap[c], strike, Item(vp, blade), skill, struck));
                }
                log.Add($"bullet: {skill} radius {radius:0.0} m, {n} colliders, struck as it reaches them");
                return;
            }
            _asBullet = true;
            try
            {
                // Thunderbolt's bolt strikes one enemy: the nearest to where it comes down.
                bool one = skill == "Thunderbolt" || one33;
                if (one)
                {
                    Vector3 centre = a;
                    System.Array.Sort(_overlap, 0, n, Comparer<Collider>.Create((x, y) =>
                        (x.bounds.center - centre).sqrMagnitude.CompareTo((y.bounds.center - centre).sqrMagnitude)));
                }
                for (int c = 0; c < n && !(one && _hitThisWindow.Count > 0); c++)
                {
                    if (one && _overlap[c].GetComponentInParent<Character>() == null)
                    {
                        continue;
                    }
                    Strike(vp, p, Item(vp, blade), strike, _overlap[c], (a + b) * 0.5f, stop, log, pull: pull ?? PushOut(a, _overlap[c], pullOut));
                }
            }
            finally
            {
                _asBullet = false;
            }
            _struck[index].UnionWith(_hitThisWindow);
            log.Add($"bullet: {skill} radius {radius:0.0} m, {_hitThisWindow.Count} struck");
        }

        // Waves of Darkness' later waves, due at their times: (when, centre, radius, hit, item).
        private readonly List<(float At, Vector3 At3, float Radius, ActiveHit Hit, ItemDrop.ItemData Item, Element Elem)> _pending =
            new List<(float, Vector3, float, ActiveHit, ItemDrop.ItemData, Element)>();

        private void Pending(VPlayer vp, SimPlayer p, List<string> log)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var w = _pending[i];
                if (Time.time < w.At)
                {
                    continue;
                }
                _pending.RemoveAt(i);
                _hitThisWindow.Clear();
                int n = Physics.OverlapSphereNonAlloc(w.At3, w.Radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                // (Its element as it was cast: the skill may be over by now.)
                _pendingElement = w.Elem;
                try
                {
                    for (int c = 0; c < n; c++)
                    {
                        Strike(vp, p, w.Item, w.Hit, _overlap[c], w.At3, w.Hit.Stop * Consts.HIT_STOP_SCALE, log, new Thrown { Motion = MotionScale(p, w.Hit), Guard = GuardScale(p, w.Hit), Skill = true });
                    }
                }
                finally
                {
                    _pendingElement = Element.None;
                }
                log.Add($"wave: radius {w.Radius:0.0} m, {_hitThisWindow.Count} struck");
            }
        }

        /// <summary>
        /// Black Flame Tornado: the slam's tornado lasts a second, burning this often and throwing up what it burns; the held
        /// spin's this often. Each burn this share of its bullet's motion value (the spin's some 2x the weapon in all, the slam's
        /// four burns 4x). ESTIMATED: Elden Ring's hits hard.
        /// </summary>
        // (The slam's stays on the ground 2 s, its four burns spread over it.)
        public const float TornadoLast = 2f, SlamEvery = 0.5f, SpinEvery = 0.3f;
        // (The held spin's and the quick one's burns swapped: the quick one's, off its finish's heavier blow, burned 38 a time to
        // the spin's 14, and the uncharged skill outdid the charged one.)
        private const float SlamShare = 0.36f, SpinShare = 0.81f, QuickShare = 0.11f;
        /// <summary>Both tornadoes stand this far in front of the player.</summary>
        public const float TornadoAhead = 1f;

        /// <summary>Black Flame Tornado's tornadoes: (next burn, until, centre, radius, round the player, hit, item, every, throws up).</summary>
        private readonly List<(float Next, float Until, Vector3 At, float Radius, bool Follows, ActiveHit Hit, ItemDrop.ItemData Item, float Every, bool Launches)> _tornadoes =
            new List<(float, float, Vector3, float, bool, ActiveHit, ItemDrop.ItemData, float, bool)>();

        /// <summary>A tornado as far round as the weapon is long (the first version's), 1.5 m wider.</summary>
        public static float TornadoRadius(ItemDrop.ItemData item) => Mathf.Max(1.2f, item != null ? ThrownReach(item) / ThrownReachShare : 1.5f) + 0.75f;

        /// <summary>The Redmanes' and Hoarfrost's strikes as they reach: (when, collider, hit, item, skill, the cast's struck).</summary>
        private readonly List<(float At, Collider Collider, ActiveHit Hit, ItemDrop.ItemData Item, string Skill, HashSet<GameObject> Struck)> _reaching =
            new List<(float, Collider, ActiveHit, ItemDrop.ItemData, string, HashSet<GameObject>)>();

        private void Reaching(VPlayer vp, SimPlayer p, List<string> log)
        {
            for (int i = _reaching.Count - 1; i >= 0; i--)
            {
                var r = _reaching[i];
                if (Time.time < r.At)
                {
                    continue;
                }
                _reaching.RemoveAt(i);
                if (r.Collider == null)
                {
                    continue;
                }
                _hitThisWindow.Clear();
                _hitThisWindow.UnionWith(r.Struck);
                _asSkill = r.Skill;
                _asBullet = true;
                try
                {
                    Strike(vp, p, r.Item, r.Hit, r.Collider, r.Collider.bounds.center, r.Hit.Stop * Consts.HIT_STOP_SCALE, log,
                           new Thrown { Motion = MotionScale(p, r.Hit), Guard = GuardScale(p, r.Hit), Skill = true });
                }
                finally
                {
                    _asSkill = null;
                    _asBullet = false;
                }
                r.Struck.UnionWith(_hitThisWindow);
            }
        }

        /// <summary>Black Flame Tornado's held part's first bullet: the tornado round the player as it spins (the slam's is the other).</summary>
        public static bool Spinning(SimPlayer p, int index)
        {
            Hit[] all = p.Act.Id.Def().Hits;
            return p.Act.Id.Kind == AttackKind.Skill1 && System.Array.FindIndex(all, h => h.Throw == 3) == index && all.Count(h => h.Throw == 3) > 1;
        }

        /// <summary>The slam's tornado: on the ground TornadoAhead in front of the player.</summary>
        public static Vector3 TornadoAt(Transform body) => GroundAt(body.position + body.forward * TornadoAhead + Vector3.up);

        private void Tornadoes(VPlayer vp, SimPlayer p, List<string> log)
        {
            for (int i = _tornadoes.Count - 1; i >= 0; i--)
            {
                var t = _tornadoes[i];
                if (Time.time < t.Next)
                {
                    continue;
                }
                Vector3 at = (t.Follows ? vp.transform.position + vp.transform.forward * TornadoAhead : t.At) + Vector3.up;
                _hitThisWindow.Clear();
                int n = Physics.OverlapCapsuleNonAlloc(at, at + Vector3.up * 2f, t.Radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
                _asSkill = "Black Flame Tornado";
                _asBullet = true;
                _launching = t.Launches;
                try
                {
                    for (int c = 0; c < n; c++)
                    {
                        Strike(vp, p, t.Item, t.Hit, _overlap[c], at, 0f, log, new Thrown { Motion = MotionScale(p, t.Hit), Guard = GuardScale(p, t.Hit), Skill = true });
                    }
                }
                finally
                {
                    _asSkill = null;
                    _asBullet = false;
                    _launching = false;
                }
                if (_hitThisWindow.Count > 0)
                {
                    log.Add($"tornado: {_hitThisWindow.Count} burnt");
                }
                t.Next += t.Every;
                if (t.Next >= t.Until)
                {
                    _tornadoes.RemoveAt(i);
                }
                else
                {
                    _tornadoes[i] = t;
                }
            }
        }

        /// <summary>Thunderbolt's strike: on the ground under the lock-on target, else this far ahead.</summary>
        public static Vector3 ThunderboltAt(Transform body) => GroundAt(AimAt ?? body.position + body.forward * ThunderboltAhead + Vector3.up);
        public const float ThunderboltAhead = 7f;

        private static readonly int TerrainMask = LayerMask.GetMask("terrain", "static_solid");

        /// <summary>The terrain (or rock) under a point, nothing else (or the point).</summary>
        public static Vector3 TerrainAt(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out RaycastHit ground, 8f, TerrainMask, QueryTriggerInteraction.Ignore) ? ground.point : at;

        /// <summary>The ground under a point (or the point).</summary>
        public static Vector3 GroundAt(Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out RaycastHit ground, 8f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                return at;
            }
            if (ground.collider.GetComponentInParent<Character>() == null)
            {
                return ground.point;
            }
            // (A training dummy is a creature built as a piece: not onto its head.)
            float best = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(at + Vector3.up * 1f, Vector3.down, 8f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance < best && hit.collider.GetComponentInParent<Character>() == null)
                {
                    best = hit.distance;
                    ground = hit;
                }
            }
            return best < float.MaxValue ? ground.point : at;
        }

        /// <summary>The ground where a weapon reaches: looked for from no lower than the feet (a long one's tip can be deep in the ground).</summary>
        public static Vector3 GroundAt(Vector3 at, Transform body) => GroundAt(new Vector3(at.x, Mathf.Max(at.y, body.position.y), at.z));

        /// <summary>Earthshaker paid in full: its slam's last blow (its second; the follow-up has none) shakes the ground; Ground Slam's landing.</summary>
        private static bool Quake(SimPlayer p, Hit[] hits, int i) =>
            i == hits.Length - 1 && SimPlayer.FullSkill(p.Act.Id)
            && (SkillName(p) == "Earthshaker" && SimPlayer.ChainPart(p.Act.Id) == 1 || SkillName(p) == "Ground Slam" && p.Act.Id.Kind == AttackKind.SkillRelease);

        /// <summary>Earthshaker's quake: rock and dust where the head meets the ground, striking all round it (3 m, ESTIMATED).</summary>
        private void QuakeAt(VPlayer vp, SimPlayer p, ActiveHit hit, int index, Blade blade, List<string> log)
        {
            if (_struck.ContainsKey(index))
            {
                return;
            }
            _struck[index] = new HashSet<GameObject>();
            // Ground Slam's under the player (it lands seat first); Earthshaker's where the head meets the ground.
            Vector3 at = SkillName(p) == "Ground Slam" ? vp.transform.position
                : blade != null && blade.Valid ? blade.B : vp.transform.position + vp.transform.forward * 1.5f;
            at = GroundAt(at);
            SkillFx.Fx(at, vp.transform.rotation, "vfx_troll_groundslam", "vfx_sledge_iron_hit");
            SkillFx.Fx(at, "vfx_RockDestroyed_large", "vfx_RockDestroyed");
            SkillFx.Fx(at, "sfx_rock_destroyed", "sfx_sledge_iron_hit");
            const float radius = 3f;
            _hitThisWindow.Clear();
            int n = Physics.OverlapSphereNonAlloc(at + Vector3.up * 0.5f, radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
            for (int c = 0; c < n; c++)
            {
                Strike(vp, p, Item(vp, blade), hit, _overlap[c], at, hit.Stop * Consts.HIT_STOP_SCALE, log);
            }
            _struck[index].UnionWith(_hitThisWindow);
            // A sledge's own area attack goes off with it.
            ItemDrop.ItemData weapon = Item(vp, blade);
            if (Slams(weapon) && !Throws(p) && _slammed.Add(index))
            {
                Slam(vp, p, weapon, hit, at, hit.Stop * Consts.HIT_STOP_SCALE, log);
            }
            AoeShown = (at, radius, Time.time);
            log.Add($"quake: {SkillName(p)} at {at:F1}, {_hitThisWindow.Count} struck");
        }

        private static readonly AccessTools.FieldRef<Character, float> LastGroundTouch = AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");

        /// <summary>The heaviest and tallest a launch throws up. ESTIMATED from Valheim's creatures (a Greydwarf Brute goes, a Troll doesn't).</summary>
        private const float LaunchMaxMass = 120f, LaunchMaxHeight = 3f;

        /// <summary>
        /// Launched creatures: when, and how fast up. Till the top of the throw, Patches skips Valheim's ground
        /// contact (the collision it saw before the lift would count them on the ground again, capping them at
        /// 3 m/s up) and, after each of their physics steps, holds the body to the throw's own upward speed
        /// (Valheim's movement took most of it away: 11 m/s gave 1.1 m).
        /// </summary>
        public static readonly Dictionary<Character, (float Start, float Up)> Launched = new Dictionary<Character, (float, float)>();

        /// <summary>A launched creature's upward speed now, or null once past the top.</summary>
        public static float? LaunchSpeed(Character c)
        {
            if (!Launched.TryGetValue(c, out var l))
            {
                return null;
            }
            float up = l.Up + Physics.gravity.y * (Time.time - l.Start);
            if (up <= 0f)
            {
                Launched.Remove(c);
                return null;
            }
            return up;
        }

        /// <summary>
        /// Giant Hunt and the Stamp's upward cut, paid in full, throw what they strike about 3 m up (the
        /// creatures only, not players). Valheim caps a body on the ground at 3 m/s up, and counts it on
        /// the ground for 0.2 s after it last touched: lifted clear and marked off it, it flies.
        /// </summary>
        /// <summary>
        /// The skills whose text says they go through a guard: Impaling Thrust, Piercing Fang, Square Off's
        /// upward slash (its light). Unblockable, played in full.
        /// </summary>
        private static bool PiercesGuard(SimPlayer p)
        {
            string skill = SkillName(p);
            if (skill == null || !SimPlayer.FullSkill(p.Act.Id))
            {
                return false;
            }
            AttackKind kind = p.Act.Id.Kind;
            return skill == "Impaling Thrust" || skill == "Piercing Fang"
                || skill == "Square Off" && (kind == AttackKind.SkillLight || kind == AttackKind.SkillLightWeak);
        }

        /// <summary>A tornado's burn throws up what it burns (Black Flame Tornado's slam's): once each, this high.</summary>
        private bool _launching;
        private readonly HashSet<Character> _thrownUp = new HashSet<Character>();
        private const float TornadoThrow = 1.5f;

        /// <summary>Bosses, and anything too heavy or tall to be thrown up or shouldered along.</summary>
        private static bool TooBig(Character c) =>
            c.IsBoss() || (c.GetComponent<Rigidbody>()?.mass ?? 50f) > LaunchMaxMass
            || (c.GetComponent<CapsuleCollider>()?.height ?? 0f) * c.transform.lossyScale.y > LaunchMaxHeight;

        private static void Launch(SimPlayer p, Character character, bool force = false, float upTo = 3f)
        {
            string skill = SkillName(p);
            if (character == null || character.IsPlayer()
                || !force && (!SimPlayer.FullSkill(p.Act.Id) || !(skill == "Giant Hunt" || skill == "Stamp" && p.Act.Id.Kind == AttackKind.SkillHeavy
                                                                  || skill == "I Command Thee, Kneel!" && SimPlayer.ChainPart(p.Act.Id) == 2)))
            {
                return;
            }
            Controller.Effect(character, ThrowUp, upTo);
        }

        private static void ThrowOwned(Character character, float upTo)
        {
            Rigidbody body = character.GetComponent<Rigidbody>();
            if (character.IsPlayer() || body == null || body.isKinematic)
            {
                return;
            }
            // Not the big ones: bosses, and anything too heavy or tall (trolls, bears, Morgens, Lox, the great Seekers).
            if (TooBig(character))
            {
                Plugin.Report($"launch: {character.name} too big");
                return;
            }
            LastGroundTouch(character) = 1f;
            foreach (Character gone in Launched.Where(l => l.Key == null || Time.time - l.Value.Start > 3f).Select(l => l.Key).ToList())
            {
                Launched.Remove(gone);
            }
            body.position += Vector3.up * 0.15f;
            Vector3 v = body.linearVelocity;
            // Up so high against gravity: v = sqrt(2 g h).
            float up = Mathf.Sqrt(2f * -Physics.gravity.y * upTo);
            Launched[character] = (Time.time, up);
            body.linearVelocity = new Vector3(v.x, up, v.z);
            Plugin.Report($"launch: {character.name} up at {body.linearVelocity.y:0.0} m/s");
        }

        // Determination, Royal Knight's Resolve: the next attack (every hit of the next action that
        // strikes) hits harder, if it comes within 10 s (their SpEffects' duration).
        private float _boost = 1f, _boostUntil;
        private int _boostSerial = -1;

        // --- The elemental skills -----------------------------------------------------------------
        //
        // Flaming Strike, Lightning Slash, the mists and Bloody Slash, paid in full, trade part of the weapon's own
        // damage for their element (Valheim's fire, lightning, poison, frost; bleeding, which Valheim lacks, is a
        // short damage over time). Flaming Strike's follow-up and the mists leave the weapon coated in theirs for a
        // while: its other blows add some of it. ESTIMATED shares and times throughout.

        /// <summary>(BlackFire: Black Flame Tornado's look alone, its damage fire.)</summary>
        public enum Element
        {
            None, Fire, Lightning, Poison, Frost, Blood, BlackFire, IceLightning, DarkFire,
            // Moonlight Greatsword's (its damage frost); then looks alone, never a blow's: Dragonwound's pink fire, the Ancient Lightning
            // Spear's red lightning, glintstone's blue motes, Smithing Art's forge heat, Wolf's Assault's ice.
            Moon, PinkFire, RedLightning, Glint, Forge, Rime,
            // The spells' coats: Scholar's Armament's, Order's Blade's, Bloodflame Blade's.
            Sorcery, Holy, BloodFire,
        }

        /// <summary>A skill's element, paid in full or not.</summary>
        /// <summary>A skill added in round 33 (Red Bear Hunt on, in Settings.SkillNames' order).</summary>
        public static bool Round33(string skill) =>
            skill != null && System.Array.IndexOf(Settings.SkillNames, skill) >= System.Array.IndexOf(Settings.SkillNames, "Red Bear Hunt");

        public static Element SkillElement(string skill)
        {
            switch (skill)
            {
                case "Flaming Strike": return Element.Fire;
                case "Lightning Slash": return Element.Lightning;
                case "Poisonous Mist": return Element.Poison;
                case "Chilling Mist": return Element.Frost;
                case "Bloody Slash": return Element.Blood;
                case "Flame of the Redmanes":
                case "Black Flame Tornado":
                case "Flame Skewer":
                case "Flame Spear": return Element.Fire;
                // (Elden Ring's magic and frost: Valheim's frost.)
                case "Ice Spear":
                case "Hoarfrost Stomp": return Element.Frost;
                case "Thunderbolt":
                case "Blinkbolt":
                case "Blinkbolt: Twinaxe":
                case "Blinkbolt: Long-hafted Axe":
                case "Lightning Ram": return Element.Lightning;
                default: return Element33(skill);
            }
        }

        /// <summary>
        /// Round 19's skills of their element alone (Elden Ring's: the Redmanes' and Black Flame Tornado's fire, Hoarfrost
        /// Stomp's magic, Thunderbolt's lightning), or only their bullets (Ice Spear's spear, Flame Skewer's and Flame Spear's
        /// flames): all the weapon's physical damage becomes the element. Their other blows: physical, 10% more as the element.
        /// </summary>
        public static bool AllElement(string skill, bool bullet)
        {
            switch (skill)
            {
                case "Hoarfrost Stomp":
                case "Thunderbolt":
                // (Blinkbolt's dash: Elden Ring's "minimal lightning damage".)
                case "Blinkbolt": return true;
                case "Blinkbolt: Long-hafted Axe":
                case "Ice Spear": return bullet;
                default: return AllElement33(skill, bullet);
            }
        }

        /// <summary>How long a skill leaves the weapon coated in its element (0: it doesn't). Flame Skewer's Elden Ring's 15 s.</summary>
        public static float CoatSeconds(string skill)
        {
            switch (skill)
            {
                case "Flaming Strike":
                case "Lightning Slash":
                case "Poisonous Mist":
                case "Chilling Mist":
                case "Flame Spear": return CoatFor;
                case "Flame Skewer": return 15f;
                default: return CoatSeconds33(skill);
            }
        }

        /// <summary>A strike for a skill after its act (a shot, a tornado): that skill's, and as its bullet.</summary>
        private string _asSkill;
        private bool _asBullet;

        /// <summary>Of the weapon's physical damage, a skill (and its coat) keeps this much and adds this much as its element.</summary>
        public const float ElementKeep = 1f, ElementAdd = 0.1f;
        /// <summary>
        /// Fire's: Valheim's fire is all burning, over time (no blow), so the element's share is split: 5% more of the blow
        /// itself and 5% as fire (it burns). Every fire skill's, Black Flame Tornado's and the Redmanes' included (all fire, they
        /// struck nothing at once).
        /// </summary>
        public const float FireKeep = 1.05f, FireAdd = 0.05f;
        /// <summary>Bloody Slash's own: more of its blow as blood.</summary>
        private const float BloodKeep = 0.6f, BloodAdd = 0.6f;
        /// <summary>A coat adds this share of a blow's physical damage as its element, for CoatFor seconds (Elden Ring's 40: eldenring.wiki.gg, Buffs).</summary>
        public const float CoatFor = 40f;
        /// <summary>Bleeding: this share of the target's maximum health each second (a boss's or miniboss's less), for BleedFor seconds; another cut renews it.</summary>
        private const float BleedShare = 0.05f, BossBleedShare = 0.005f, BleedFor = 5f;

        /// <summary>
        /// A boss, or a miniboss. Valheim marks none: Hildir's (Brenna, Geirrhafa, Zil and Thungr), the Bog Witch's Aspects and
        /// Lord Reto by name.
        /// </summary>
        public static bool Boss(Character c)
        {
            string n = c.name;
            return c.IsBoss() || n.Contains("_Hildir") || n.StartsWith("GoblinBruteBros") || n.StartsWith("Aspect_") || n.StartsWith("Charred_Melee_Dyrnwyn");
        }

        private Element _coat, _pendingElement;
        private float _coatUntil;
        private ItemDrop.ItemData _coatItem;

        /// <summary>The held weapon's coat, for its glow (None: none).</summary>
        public Element Coat => _coat != Element.None && Time.time < _coatUntil ? _coat : Element.None;

        /// <summary>The coated weapon.</summary>
        public ItemDrop.ItemData CoatItem => _coatItem;

        /// <summary>Coats the weapon in an element (Flaming Strike's follow-up, the mists), CoatFor seconds unless said.</summary>
        public void CoatWith(Element element, ItemDrop.ItemData item, float seconds = CoatFor)
        {
            ClearBuffs(item);
            _flareUntil = _moonUntil = 0f;
            _coat = element;
            _coatItem = item;
            _coatUntil = Time.time + seconds;
        }

        private void Elemental(SimPlayer p, ItemDrop.ItemData weapon, ref HitData data, Character target)
        {
            float physical = data.m_damage.m_blunt + data.m_damage.m_slash + data.m_damage.m_pierce;
            string name = _asSkill ?? SkillName(p);
            Element element = _pendingElement != Element.None ? _pendingElement : SkillElement(name);
            if (element != Element.None && (_pendingElement != Element.None || _asSkill != null || SimPlayer.FullSkill(p.Act.Id)))
            {
                bool blood = element == Element.Blood, fire = element == Element.Fire || element == Element.BlackFire || element == Element.DarkFire, all = AllElement(name, _asBullet);
                Split(ref data, element, physical, blood ? BloodKeep : fire ? FireKeep : all ? 0f : ElementKeep,
                      blood ? BloodAdd : fire ? FireAdd : all ? 1f : ElementAdd);
                if (element == Element.Blood && target != null && !target.IsDead())
                {
                    _bleeding[target] = (Time.time + BleedFor, _bleeding.TryGetValue(target, out var b) ? b.Next : Time.time + 1f);
                    // The blood weapons' red mist off the cut (and again each time it bleeds).
                    Controller.Show(Controller.Look.Blood, target, target.GetCenterPoint());
                }
            }
            else if (Coat != Element.None && weapon == _coatItem && !(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id)))
            {
                // A coated weapon's blows as the skill's own: all their physical damage, and 10% more as its element (fire: 5% more
                // of the blow, and 5% as fire).
                bool fire = _coat == Element.Fire || _coat == Element.BlackFire || _coat == Element.DarkFire;
                Split(ref data, _coat, physical, fire ? FireKeep : ElementKeep, fire ? FireAdd : ElementAdd);
            }
        }

        private static void Split(ref HitData data, Element element, float physical, float keep, float add)
        {
            data.m_damage.m_blunt *= keep;
            data.m_damage.m_slash *= keep;
            data.m_damage.m_pierce *= keep;
            AddElement(ref data, element, physical * add);
        }

        private static void AddElement(ref HitData data, Element element, float amount)
        {
            switch (element)
            {
                case Element.Fire:
                case Element.BlackFire:
                case Element.DarkFire: data.m_damage.m_fire += amount; break;
                // (Half each: Ice Lightning Sword's 5% frost and 5% lightning.)
                case Element.IceLightning: data.m_damage.m_frost += amount * 0.5f; data.m_damage.m_lightning += amount * 0.5f; break;
                case Element.Lightning: data.m_damage.m_lightning += amount; break;
                case Element.Poison: data.m_damage.m_poison += amount; break;
                case Element.Moon:
                case Element.Frost: data.m_damage.m_frost += amount; break;
            }
        }

        /// <summary>Valheim's blood weapons' hit (the Berserkir's, the blood gold ones'): a burst of red mist.</summary>
        public const string BloodMist = "fx_bloodweapon_hit";

        // Bleeding targets: (until, next tick).
        private readonly Dictionary<Character, (float Until, float Next)> _bleeding = new Dictionary<Character, (float, float)>();
        private readonly List<Character> _bled = new List<Character>();

        /// <summary>Each tick: the bleeding targets lose their share, once a second.</summary>
        private void Bleeding(VPlayer vp)
        {
            if (_bleeding.Count == 0)
            {
                return;
            }
            _bled.Clear();
            _bled.AddRange(_bleeding.Keys);
            foreach (Character c in _bled)
            {
                (float until, float next) = _bleeding[c];
                if (c == null || c.IsDead() || Time.time > until)
                {
                    _bleeding.Remove(c);
                    continue;
                }
                if (Time.time < next)
                {
                    continue;
                }
                _bleeding[c] = (until, next + 1f);
                var bleed = new HitData { m_point = c.GetCenterPoint(), m_dir = Vector3.zero, m_hitType = HitData.HitType.PlayerHit, m_staggerMultiplier = 0f };
                bleed.m_damage.m_damage = c.GetMaxHealth() * (Boss(c) ? BossBleedShare : BleedShare) * Settings.SkillDamageScale.Value;
                bleed.SetAttacker(vp);
                c.Damage(bleed);
                Controller.Show(Controller.Look.Blood, c, c.GetCenterPoint());
            }
        }

        public void Boost(float mult, ItemDrop.ItemData item = null)
        {
            ClearBuffs(item);
            _boost = mult;
            _boostUntil = Time.time + 10f;
            _boostSerial = -1;
            _boostItem = item;
        }

        // The weapon a buff was cast with: another in hand ends it (as ER's goes with its armament).
        private ItemDrop.ItemData _boostItem;

        /// <summary>A weapon carries one buff at a time: its coat (Flare's charge and Moonlight's waves with it) and its boost end.</summary>
        public void ClearBuffs(ItemDrop.ItemData item)
        {
            if (_coatItem == item)
            {
                _coat = Element.None;
                _coatItem = null;
                _flareUntil = _moonUntil = 0f;
            }
            if (_boostItem == item)
            {
                _boost = 1f;
                _boostItem = null;
            }
        }

        /// <summary>The weapon has a coat or a boost on it.</summary>
        public bool Buffed(ItemDrop.ItemData item) => item != null && (Coat != Element.None && _coatItem == item || Boosting > 0f && _boostItem == item);

        /// <summary>Each tick: a buff ends once its weapon is no longer in a hand.</summary>
        public void BoostHeld(System.Func<ItemDrop.ItemData, bool> held)
        {
            if (_boost > 1f && _boostItem != null && !held(_boostItem))
            {
                _boost = 1f;
                _boostItem = null;
            }
            if (_coat != Element.None && !held(_coatItem))
            {
                // (Flare's charge and Moonlight's waves with it: put away and drawn again, the weapon still exploded.)
                ClearBuffs(_coatItem);
            }
        }

        private float BoostNow()
        {
            if (_boost <= 1f)
            {
                return 1f;
            }
            if (_boostSerial >= 0 ? _boostSerial != _actSerial : Time.time > _boostUntil)
            {
                _boost = 1f;
                return 1f;
            }
            _boostSerial = _actSerial;
            return _boost;
        }

        // A window's first contact (anything solid, the ground too), and the windows that slammed this swing.
        private Vector3? _slamAt;
        /// <summary>A hit window's own sweep is striking (not a bullet, a shot or a quake): what it meets is where a slam goes.</summary>
        private bool _windowStrike;
        private readonly HashSet<int> _slammed = new HashSet<int>();

        /// <summary>The projectile ZDO's key naming the item a borrowed spear projectile shows.</summary>
        public const string ThrownModel = "eldenheim.thrown";
        private const string ModelName = "EldenheimThrownModel";

        /// <summary>
        /// A borrowed spear projectile shows the thrown weapon named in its ZDO,
        /// on every client, once: the item's model (its "attach", as an item
        /// stand shows it) with its tip along the flight, as a spear's. The tip
        /// is the far end of the longest mesh's long axis from the grip (the
        /// model's origin).
        /// </summary>
        private static readonly Dictionary<string, float> ThrownReaches = new Dictionary<string, float>();
        /// <summary>Share of a thrown weapon's length its hit sphere's radius is. ESTIMATE, to tune by eye.</summary>
        private const float ThrownReachShare = 0.4f;

        /// <summary>A thrown weapon's hit sphere radius, from its model's longest side.</summary>
        private static float ThrownReach(ItemDrop.ItemData weapon)
        {
            GameObject prefab = weapon.m_dropPrefab;
            if (prefab == null)
            {
                return 0f;
            }
            if (!ThrownReaches.TryGetValue(prefab.name, out float reach))
            {
                float longest = 0f;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh != null)
                    {
                        Vector3 size = Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale);
                        longest = Mathf.Max(longest, size.x, size.y, size.z);
                    }
                }
                ThrownReaches[prefab.name] = reach = longest * ThrownReachShare;
            }
            return reach;
        }

        public static void ShowThrownModel(Projectile projectile)
        {
            ZNetView nview = projectile != null ? projectile.GetComponent<ZNetView>() : null;
            if (nview == null || !nview.IsValid())
            {
                return;
            }
            Transform shown = projectile.transform.Find(ModelName);
            if (shown != null)
            {
                int spin = nview.GetZDO().GetInt(ThrownSpin);
                if (spin != 0)
                {
                    // The axe head over forwards; the hammer counterclockwise seen from above.
                    shown.localRotation = Quaternion.AngleAxis(Time.time * (spin == 1 ? 900f : -720f), spin == 1 ? Vector3.right : Vector3.up);
                }
                return;
            }
            string item = nview.GetZDO().GetString(ThrownModel);
            GameObject prefab = item.Length > 0 && ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item) : null;
            if (prefab == null || ItemStand.GetAttachPrefab(prefab) == null)
            {
                return;
            }
            foreach (MeshRenderer r in projectile.GetComponentsInChildren<MeshRenderer>())
            {
                r.enabled = false;
            }
            // Under a pivot at the flight line, which spins it (see above).
            Transform pivot = new GameObject(ModelName).transform;
            pivot.SetParent(projectile.transform, false);
            GameObject model = TipForward(prefab, pivot, out MeshFilter longest, out Vector3 a, out Vector3 z);
            if (model == null || longest == null)
            {
                return;
            }
            int spinning = nview.GetZDO().GetInt(ThrownSpin);
            if (spinning != 0)
            {
                SpinReady(model, longest, a, z, spinning == 1);
            }
        }

        /// <summary>
        /// A thrown model made to spin about its middle (TipForward's): an axe (end over end) turned to tumble in its blade's
        /// plane, edge leading.
        /// </summary>
        public static void SpinReady(GameObject model, MeshFilter longest, Vector3 a, Vector3 z, bool axe)
        {
            Bounds b = longest.sharedMesh.bounds;
            Vector3 e = b.size;
            Vector3 axis = e.x >= e.y && e.x >= e.z ? new Vector3(e.x, 0f, 0f) : e.y >= e.z ? new Vector3(0f, e.y, 0f) : new Vector3(0f, 0f, e.z);
            // (As TipForward turned it.)
            Vector3 tip = Vector3.Dot(model.transform.localRotation * (a - z), Vector3.forward) >= 0f ? a - z : z - a;
            if (axe)
            {
                // An axe tumbles in its blade's plane, edge leading: the head's second-longest
                // axis, on the side the mesh's middle sits from the haft (the grip, at the origin).
                Vector3 across = axis.x != 0f ? (e.y >= e.z ? new Vector3(0f, e.y, 0f) : new Vector3(0f, 0f, e.z))
                    : axis.y != 0f ? (e.x >= e.z ? new Vector3(e.x, 0f, 0f) : new Vector3(0f, 0f, e.z))
                    : e.x >= e.y ? new Vector3(e.x, 0f, 0f) : new Vector3(0f, e.y, 0f);
                Vector3 edge = Vector3.ProjectOnPlane(model.transform.InverseTransformPoint(longest.transform.TransformPoint(b.center + across * 0.5f))
                    - model.transform.InverseTransformPoint(longest.transform.TransformPoint(b.center - across * 0.5f)), tip);
                if (Vector3.Dot(edge, (a + z) * 0.5f) < 0f)
                {
                    edge = -edge;
                }
                if (edge.sqrMagnitude > 1e-6f)
                {
                    // Head forward, edge down: a quarter turn earlier the head is up and the edge leads.
                    model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(tip, -edge));
                }
            }
            // A spinning item turns about its middle, not its grip.
            model.transform.localPosition = -(model.transform.localRotation * ((a + z) * 0.5f));
        }

        internal static MeshFilter Longest(GameObject model) => model.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh != null)
            .OrderByDescending(m => m.transform.TransformVector(m.sharedMesh.bounds.size).magnitude).FirstOrDefault();

        /// <summary>
        /// An item's model (its "attach", as an item stand shows it) under a pivot, its tip along the pivot's forward (a pair's
        /// stand model: one of its weapons); null without one. a and z: its longest mesh's ends, in the model's space.
        /// </summary>
        public static GameObject TipForward(GameObject prefab, Transform pivot, out MeshFilter longest, out Vector3 a, out Vector3 z)
        {
            longest = null;
            a = z = Vector3.zero;
            GameObject attach = prefab != null ? ItemStand.GetAttachPrefab(prefab) : null;
            if (attach == null)
            {
                return null;
            }
            GameObject flies = prefab.transform.Find("attach_skin") != null ? prefab.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_attack?.m_attackProjectile : null;
            if (flies != null && SkillFx.Kept(flies.name) is GameObject thrown)
            {
                // Warfare's javelins and throwing axes: on a stand, a whole quiver of them, each askew. Their own projectile is one, tip forward.
                thrown.transform.SetParent(pivot, false);
                thrown.transform.localPosition = Vector3.zero;
                thrown.transform.localRotation = Quaternion.identity;
                longest = Longest(thrown);
                if (longest != null)
                {
                    Transform at = longest.transform;
                    Bounds box = longest.sharedMesh.bounds;
                    IEnumerable<Vector3> corners = longest.sharedMesh.isReadable ? longest.sharedMesh.vertices
                        : Enumerable.Range(0, 8).Select(i => box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    float[] along = corners.Select(v => thrown.transform.InverseTransformPoint(at.TransformPoint(v)).z).ToArray();
                    a = Vector3.forward * along.Max();
                    z = Vector3.forward * along.Min();
                }
                return thrown;
            }
            GameObject model = Object.Instantiate(ItemStand.GetAttachGameObject(attach), pivot, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (Collider c in model.GetComponentsInChildren<Collider>())
            {
                Object.Destroy(c);
            }
            // (The forge's upgrade glow, blue, which the held item's own script turns down to the item's level: full on a bare copy.)
            foreach (Transform glow in model.GetComponentsInChildren<Transform>(true).Where(t => t.name == "UpgraderGlow").ToArray())
            {
                Object.DestroyImmediate(glow.gameObject);
            }
            longest = Longest(model);
            if (longest == null)
            {
                return model;
            }
            if (prefab.transform.Find("attach_skin") != null)
            {
                // A pair's stand model holds both weapons (Warfare's paired daggers): one flies.
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                {
                    r.enabled = r.gameObject == longest.gameObject;
                }
            }
            Bounds b = longest.sharedMesh.bounds;
            Vector3 e = b.size;
            Vector3 axis = e.x >= e.y && e.x >= e.z ? new Vector3(e.x, 0f, 0f) : e.y >= e.z ? new Vector3(0f, e.y, 0f) : new Vector3(0f, 0f, e.z);
            a = model.transform.InverseTransformPoint(longest.transform.TransformPoint(b.center + axis * 0.5f));
            z = model.transform.InverseTransformPoint(longest.transform.TransformPoint(b.center - axis * 0.5f));
            // (The far end; a Warfare scythe is held near its head, its butt the farther: there, the end up the shaft.)
            bool first = Controller.IsScythe(prefab.GetComponent<ItemDrop>()?.m_itemData) ? a.z >= z.z : a.sqrMagnitude >= z.sqrMagnitude;
            Vector3 tip = first ? a - z : z - a;
            model.transform.localRotation = Quaternion.FromToRotation(tip, Vector3.forward);
            return model;
        }

        /// <summary>The Abyssal Harpoon: its throw harpoons (SE_Harpooned).</summary>
        private static bool IsHarpoon(ItemDrop.ItemData weapon) => weapon?.m_shared.m_attackStatusEffect is SE_Harpooned;

        /// <summary>Metres below a sledge's contact the slam still finds the ground (deeper: it stays where it struck, a flying target).</summary>
        private const float SlamDrop = 2.5f;

        /// <summary>
        /// The push's multiplier on the weapon's Attack Force. A sledge pushes with its whole
        /// shockwave only in a slam; its other blows with its swing's (Warfare's sledges: their
        /// primary, a quarter of the shockwave's). Vanilla's sledges have no swing, their primary
        /// is the shockwave: the same quarter of it.
        /// </summary>
        private static float PushScale(ItemDrop.ItemData weapon, bool slam)
        {
            Attack primary = weapon.m_shared.m_attack, area = AreaAttack(weapon);
            if (area == null)
            {
                return primary?.m_forceMultiplier ?? 1f;
            }
            return slam ? area.m_forceMultiplier : area == primary ? 0.25f * area.m_forceMultiplier : primary.m_forceMultiplier;
        }

        /// <summary>Valheim's sledges: their primary attack is an area attack (the shockwave).</summary>
        public static bool Slams(ItemDrop.ItemData weapon) => AreaAttack(weapon) != null;

        /// <summary>
        /// A sledge's area attack: vanilla's primary, or the secondary of a club
        /// whose primary is a swing (Therzie's Warfare sledges, its replacements for vanilla's too; not its dual maces).
        /// </summary>
        private static Attack AreaAttack(ItemDrop.ItemData weapon)
        {
            Attack primary = weapon?.m_shared.m_attack, secondary = weapon?.m_shared.m_secondaryAttack;
            return primary?.m_attackType == Attack.AttackType.Area ? primary
                : weapon?.m_shared.m_skillType == Skills.SkillType.Clubs && secondary?.m_attackType == Attack.AttackType.Area && !Hands.IsPair(weapon) ? secondary : null;
        }

        // --- Warfare's special heavies -------------------------------------------
        //
        // Therzie's Warfare gives each weapon's secondary attack its special: a
        // lightning strike, Yagluth's meteor, a fire burst, a roar, a hit flash.
        // Eldenheim's heavies are those attacks: they play its start effects as
        // the heavy is let go and the rest as its first hit window opens.

        /// <summary>A Warfare weapon whose secondary attack carries a special (not a throw, nor a sledge's slam, which Slam plays).</summary>
        private static bool HasSpecial(ItemDrop.ItemData weapon) =>
            weapon?.m_dropPrefab != null && weapon.m_dropPrefab.name.EndsWith("_TW") && weapon.m_shared.m_secondaryAttack != null
            && !weapon.m_shared.m_secondaryAttack.m_consumeItem && !Slams(weapon);

        /// <summary>The big specials (an area strike, a leap's, something spawned, a projectile) wait for a fully charged heavy.</summary>
        private static bool ChargedOnly(Attack special) =>
            special.m_spawnOnTrigger != null || special.m_attackProjectile != null
            || special.m_attackType == Attack.AttackType.Area || special.m_attackAnimation == "BattleaxeSecondaryRunningLeap_TW"
            // (Rootbreaker's roots.)
            || (special.m_triggerEffect?.m_effectPrefabs?.Any(e => e?.m_prefab != null && e.m_prefab.name.Contains("rootstorm")) ?? false)
            || (special.m_startEffect?.m_effectPrefabs?.Any(e => e?.m_prefab != null && e.m_prefab.name.IndexOf("aoe", System.StringComparison.OrdinalIgnoreCase) >= 0) ?? false);

        /// <summary>A sledge's swing that slams: any heavy, or with SledgeAoeChargedOnly only fully charged heavies and guard counters (thrown sledges always slam).</summary>
        /// <summary>
        /// The skills whose weapon blows slam as a sledge's heavy does (not their winds): the Lion's Claws' and Storm
        /// Assault's last blows. Earthshaker's and Ground Slam's go off with their quakes (QuakeAt).
        /// </summary>
        private static bool SlamSkill(SimPlayer p)
        {
            // Paid in full only, and each part's last weapon blow (Savage Lion's Claw: its leap's, then its follow-up's
            // second, the skill's 1st and 3rd).
            string skill = SkillName(p);
            if (!(skill == "Lion's Claw" || skill == "Savage Lion's Claw" || skill == "Storm Assault") || !SimPlayer.FullSkill(p.Act.Id))
            {
                return false;
            }
            Hit[] hits = p.Act.Id.Def().Hits;
            int last = System.Array.FindLastIndex(hits, h => h.Throw == 0);
            return last >= 0 && p.Act.F >= hits[last].From;
        }

        private static bool Slamming(SimPlayer p) =>
            SlamSkill(p) || Heavy(p) && RoarSlams(p) && (!Settings.SledgeAoeChargedOnly.Value || Charged(p) || p.State == StateKind.Act && p.Act.Id.IsAttack && p.Act.Id.Kind == AttackKind.GuardCounter);

        /// <summary>Barbaric Roar's charged combo slams with its last blow, not its first.</summary>
        private static bool RoarSlams(SimPlayer p)
        {
            if (p.State != StateKind.Act || p.Act.Id.Kind != AttackKind.RoarHeavy1Charge || p.AirAttackState.HasValue)
            {
                return true;
            }
            Hit[] hits = p.Act.Id.Def().Hits;
            return hits.Length == 0 || p.Act.F >= hits[hits.Length - 1].From;
        }

        internal static bool Charged(SimPlayer p) =>
            p.State == StateKind.Act && p.Act.Id.IsAttack && (SimPlayer.Unroared(p.Act.Id.Kind) == AttackKind.Heavy1Charge || SimPlayer.Unroared(p.Act.Id.Kind) == AttackKind.Heavy2Charge);

        /// <summary>This heavy plays the weapon's special: null if not.</summary>
        private static Attack SpecialOf(SimPlayer p, ItemDrop.ItemData weapon)
        {
            if (p.AirAttackState.HasValue || p.State != StateKind.Act || !Heavy(p) || Throws(p) || !HasSpecial(weapon))
            {
                return null;
            }
            Attack special = weapon.m_shared.m_secondaryAttack;
            return ChargedOnly(special) && !Charged(p) ? null : special;
        }

        private int _specialStarted = -1;
        /// <summary>A special's area blow due with the window opening now: its middle, and its radius (w).</summary>
        private Vector4? _area;
        private static readonly Dictionary<string, AnimationEvent[]> ClipEffectsOf = new Dictionary<string, AnimationEvent[]>();

        /// <summary>A Warfare clip's (named as its attack, "..._TW") "Effect" events; none for any other.</summary>
        private static AnimationEvent[] ClipEffects(string clip)
        {
            if (string.IsNullOrEmpty(clip) || !clip.EndsWith("_TW"))
            {
                return new AnimationEvent[0];
            }
            if (!ClipEffectsOf.TryGetValue(clip, out AnimationEvent[] events))
            {
                AnimationClip found = Resources.FindObjectsOfTypeAll<AnimationClip>().FirstOrDefault(c => c.name == clip);
                ClipEffectsOf[clip] = events = found != null
                    ? found.events.Where(e => e.functionName == "Effect" && e.objectReferenceParameter is GameObject).ToArray() : new AnimationEvent[0];
            }
            return events;
        }
        internal static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> AttackWeapon = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_weapon");
        private static readonly AccessTools.FieldRef<Humanoid, bool> CurrentSecondary = AccessTools.FieldRefAccess<Humanoid, bool>("m_currentAttackIsSecondary");

        /// <summary>The special's start effects, as the heavy is let go: a charged one at the end of its charge (let go earlier, it becomes the uncharged heavy), any other at once.</summary>
        private void SpecialStart(VPlayer vp, SimPlayer p, Blade blade, List<string> log)
        {
            ItemDrop.ItemData weapon = Item(vp, blade);
            Attack special = SpecialOf(p, weapon);
            ActionDef def = special != null ? p.Act.Id.Def() : null;
            // A projectile's own start effects go with it (Throw).
            if (special == null || special.m_attackProjectile != null || _specialStarted == _actSerial || p.Act.F < (Charged(p) && def.HasCharge ? def.ChargeTo : 0f))
            {
                return;
            }
            _specialStarted = _actSerial;
            Transform t = vp.transform;
            special.m_startEffect.Create(t.position, t.rotation, t, 1f, -1, vp.GetZDOID());
            log.Add($"special: {weapon.m_shared.m_name} start [{string.Join(",", special.m_startEffect.m_effectPrefabs.Where(e => e?.m_prefab != null).Select(e => e.m_prefab.name))}]");
        }

        /// <summary>The special's trigger: its effects, what it spawns and what it shoots, as the heavy's first window opens.</summary>
        private void SpecialTrigger(VPlayer vp, SimPlayer p, ActiveHit hit, ItemDrop.ItemData weapon, List<string> log)
        {
            Attack special = SpecialOf(p, weapon);
            if (special == null)
            {
                return;
            }
            Transform t = vp.transform;
            Attack echo = EchoOf(vp, p, weapon).Attack;
            // (The dual knives' leap, once it is a step through the shadows, has no area.)
            if (special.m_attackType == Attack.AttackType.Area && !Echo.Stabs(weapon))
            {
                // Its effects where the area is (none left if another mod plays its own: Warfare's dual maces).
                Vector3 centre = t.position + Vector3.up * echo.m_attackHeight + t.forward * echo.m_attackRange + t.right * echo.m_attackOffset;
                if (!Echo.IsScythe(weapon))
                {
                    EchoArea(vp, echo, null, () =>
                    {
                        GameObject[] made = echo.m_triggerEffect.Create(centre, t.rotation, null, 1f, -1, vp.GetZDOID());
                        if (Echo.IsBastard(weapon))
                        {
                            log.Add($"special: wind on the ground {Echo.Gust(made, centre, t.rotation)}");
                        }
                    });
                }
                _area = new Vector4(centre.x, centre.y, centre.z, echo.m_attackRayWidth + echo.m_attackRayWidthCharExtra);
                log.Add($"special: {weapon.m_shared.m_name} area at {centre:F1}, radius {_area.Value.w:0.0} m");
            }
            else
            {
                special.m_triggerEffect.Create(t.position, t.rotation, t, 1f, -1, vp.GetZDOID());
                if (Charged(p) && Echo.FullSweep(echo, weapon) is float all && all > 0f)
                {
                    _area = new Vector4(t.position.x, t.position.y + 1f, t.position.z, all);
                }
                if (special.m_attackProjectile == null)
                {
                    AsCurrent(vp, echo, true, () => Echo.Run(echo, "OnAttackTrigger"));
                }
            }
            special.m_trailStartEffect.Create(t.position, t.rotation, t, 1f, -1, vp.GetZDOID());
            // Effects Warfare puts in its own animation instead (the war pikes' dust burst): its
            // "Effect" events, played by the player's AnimationEffect as Valheim plays them.
            // Those only on fully charged heavies and guard counters: the burst is the big finish.
            bool big = Charged(p) || p.Act.Id.Kind == AttackKind.GuardCounter;
            AnimationEffect fx = big ? vp.GetComponentInChildren<AnimationEffect>() : null;
            foreach (AnimationEvent e in fx != null ? ClipEffects(special.m_attackAnimation) : new AnimationEvent[0])
            {
                fx.Effect(e);
                log.Add($"special: {weapon.m_shared.m_name} animation effect {e.objectReferenceParameter?.name}");
            }
            if (special.m_spawnOnTrigger != null)
            {
                // As Attack.SpawnOnTrigger: at the character, facing its way, set up with the weapon.
                GameObject spawned = Object.Instantiate(special.m_spawnOnTrigger, t.position, Quaternion.LookRotation(t.forward));
                spawned.GetComponent<IProjectile>()?.Setup(vp, t.forward, -1f, null, weapon, null);
                log.Add($"special: {weapon.m_shared.m_name} spawns {special.m_spawnOnTrigger.name}");
            }
            if (special.m_attackProjectile != null)
            {
                Throw(vp, p, hit, weapon, log);
            }
        }

        internal static bool Heavy(SimPlayer p)
        {
            AttackKind k = p.AirAttackState.HasValue ? SimPlayer.LandingOf(p.AirAttackState.Value)
                : p.State == StateKind.Act && p.Act.Id.IsAttack ? SimPlayer.Unroared(p.Act.Id.Kind) : AttackKind.Light1;
            return k == AttackKind.Heavy1 || k == AttackKind.Heavy1Charge || k == AttackKind.Heavy2 || k == AttackKind.Heavy2Charge ||
                   k == AttackKind.RunHeavy || k == AttackKind.JumpHeavyLand || k == AttackKind.JumpHeavyLandShort || k == AttackKind.GuardCounter;
        }

        /// <summary>
        /// Attack.DoAreaAttack where the heavy struck: the shockwave (the
        /// weapon's trigger effects) and a blow to everything in its sphere.
        /// </summary>
        private bool Slam(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon, ActiveHit hit, Vector3 at, float stop, List<string> log, Thrown thrown = null)
        {
            Attack attack = AreaAttack(weapon);
            _impacts.Add(_window);
            // On the ground below where the head met something (a guard counter strikes high: its
            // first contact is the target's head, and the sphere around it missed short enemies).
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, SlamDrop + 0.5f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                at = ground.point;
            }
            // (Warfare's Blight leaves its poison there, its bone sledge its splinters.)
            Attack echo = thrown == null ? EchoOf(vp, p, weapon).Attack : null;
            EchoArea(vp, echo?.m_attackType == Attack.AttackType.Area ? echo : Borne(vp, weapon, attack), at, () =>
            {
                foreach (EffectList list in new[] { weapon.m_shared.m_triggerEffect, attack.m_triggerEffect })
                {
                    Shockwave(list)?.Create(at, vp.transform.rotation, null, 1f, -1, vp.GetZDOID());
                }
            });
            float radius = attack.m_attackRayWidth + attack.m_attackRayWidthCharExtra;
            bool landed = false;
            int n = Physics.OverlapSphereNonAlloc(at, radius, _overlap, AttackMask, QueryTriggerInteraction.Ignore);
            for (int c = 0; c < n; c++)
            {
                landed |= Strike(vp, p, weapon, hit, _overlap[c], at, stop, log, thrown, slam: true);
            }
            log.Add($"slam: {weapon.m_shared.m_name} at {at:F1}, radius {radius:0.0} m, {(landed ? "hit" : "nothing")} around");
            AoeShown = (at, radius, Time.time);
            return landed;
        }

        // Sledges keep their swing (sfx_sledge_swing) in the start and trail lists, and their hit sound with the shockwave in the trigger list.
        private static bool IsSwing(EffectList.EffectData e) => e.m_prefab.name.IndexOf("swing", System.StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsShockwave(EffectList list, ItemDrop.ItemData weapon, EffectList.EffectData e) =>
            (list == weapon.m_shared.m_triggerEffect || list == AreaAttack(weapon)?.m_triggerEffect) && !IsSwing(e);

        /// <summary>A trigger list without its swing sound: the shockwave.</summary>
        private static EffectList Shockwave(EffectList list)
        {
            if (list?.m_effectPrefabs == null)
            {
                return null;
            }
            return new EffectList { m_effectPrefabs = list.m_effectPrefabs.Where(e => e != null && e.m_prefab != null && !IsSwing(e)).ToArray() };
        }

        /// <summary>A sledge trigger list's impact sounds alone (sfx_sledge_hit), without the swing or the shockwave's visuals.</summary>
        private static EffectList Impact(EffectList list)
        {
            if (list?.m_effectPrefabs == null)
            {
                return null;
            }
            return new EffectList { m_effectPrefabs = list.m_effectPrefabs.Where(e => e != null && e.m_prefab != null && !IsSwing(e) && e.m_prefab.name.StartsWith("sfx_")).ToArray() };
        }

        /// <summary>The last slam's sphere (HitboxDebug shows it for a moment).</summary>
        public (Vector3 At, float Radius, float Time) AoeShown = (Vector3.zero, 0f, -10f);

        /// <summary>
        /// Motion value against its moveset's whole first light attack: Light1
        /// deals the weapon's own damage in total, so an attack ER lands as two
        /// hits (claws, paired swings) deals about half of it with each.
        /// </summary>
        public static float MotionScale(SimPlayer p, ActiveHit hit)
        {
            ActionDef light = SwingMoveset(p).Attack(AttackKind.Light1);
            float total = light != null ? light.Hits.Sum(h => h.Mv) : 0f;
            // (A bow has no light attack to go by: an Elden Ring one's is about 1.)
            return total > 0f ? hit.Mv / total : hit.Mv;
        }

        private static float GuardScale(SimPlayer p, ActiveHit hit)
        {
            Hit first = SwingMoveset(p).Attack(AttackKind.Light1)?.FirstHit;
            return first != null && first.GuardDamage > 0f ? hit.GuardDamage / first.GuardDamage : hit.GuardDamage;
        }

        /// <summary>The moveset the current attack comes from (the left weapon's, for a left-hand attack).</summary>
        public static Moveset SwingMoveset(SimPlayer p)
        {
            if (p.AirAttackState is AirAttack air)
            {
                return air.Moveset;
            }
            if (p.State == StateKind.Act && p.Act.Id.IsAttack)
            {
                Moveset m = p.Act.Id.Moveset;
                // Paired and left-hand kinds only exist in the one-handed set.
                return m.Has(AttackKind.Light1) ? m : new Moveset(m.Weapon, false);
            }
            return p.Moveset();
        }

        /// <summary>
        /// Valheim plays a swing's sound and starts its trail on the clip's
        /// trigger frame. Here that is each hit's own first active frame.
        /// </summary>
        public void Swings(VPlayer vp, SimPlayer p, Blade swing, Blade second = null, bool remote = false)
        {
            _kicking = Kicking(p);
            bool air = p.AirAttackState.HasValue;
            bool acting = p.State == StateKind.Act;
            ActionId act = acting ? p.Act.Id : default;
            float f = air ? p.AirAttackState.Value.F : acting ? p.Act.F : -1f;
            bool same = air == _lastAir && (air || acting && act == _lastAct) && f >= _lastF;
            // A jump attack's landing carries on its swing: its first window's sound has played.
            bool landing = _lastAir && !air && acting && act.IsAttack && SimPlayer.IsJumpLanding(act.Kind) && !p.Act.NewStrike;
            // That landing gone over an edge mid-swing (ResumeAirAttacks): the same swing, back in the air.
            bool resumed = air && p.AirAttackState.Value.Resumed && !_lastAir && _lastAct.IsAttack && SimPlayer.IsJumpLanding(_lastAct.Kind);
            if (_lastAir && !air && acting && act.IsAttack && SimPlayer.IsJumpLanding(act.Kind) && p.Act.NewStrike && !remote)
            {
                // Landed mid-swing into the landing's own strike: it's still the air swing (AfterTick).
                _airCarried = true;
            }
            if (resumed)
            {
                _resumedSwing = true;
            }
            else if (!same)
            {
                bool trailing = _trailUntil >= 0f && _trailSerial == _actSerial;
                _actSerial++;
                if (!air && acting && LetsGo(_lastAct, act))
                {
                    _echoSerial += _echoSerial == _actSerial - 1 ? 1 : 0;
                    _heldSerial += _heldSerial == _actSerial - 1 ? 1 : 0;
                }
                if (landing && f >= _lastF - 0.5f)
                {
                    // Landing in place carries the air swing on: the windows the air already opened
                    // don't open again (a second trail after the swing) and its trail runs on.
                    if (trailing)
                    {
                        _trailSerial = _actSerial;
                    }
                }
                else
                {
                    _lastF = -1f;
                }
            }
            float from = _lastF;
            _lastAct = act;
            _lastAir = air;
            _lastF = f;

            float[] opens = null, closes = null;
            if (air)
            {
                // The air swing, then its landing's later blows at their own indices.
                AirAttackDef d = p.AirAttackState.Value.Def;
                int after = SimPlayer.LaterBlow(p.AirAttackState.Value, out ActionDef later);
                int n = after >= 0 ? later.Hits.Length : 1;
                opens = new float[n];
                closes = new float[n];
                for (int i = 0; i < n; i++)
                {
                    bool blow = after >= 0 && i >= after && i > 0;
                    opens[i] = i == 0 ? d.From : blow ? later.Hits[i].From : float.MaxValue;
                    closes[i] = i == 0 ? d.To : blow ? later.Hits[i].To : float.MaxValue;
                }
            }
            else if (acting && act.IsAttack)
            {
                Hit[] hits = act.Def().Hits;
                opens = new float[hits.Length];
                closes = new float[hits.Length];
                for (int i = 0; i < hits.Length; i++)
                {
                    opens[i] = hits[i].From;
                    closes[i] = hits[i].To;
                }
            }
            if (!same && !landing && !resumed)
            {
                _sounded.Clear();
            }
            // (A bow's shots have their own sounds and trails; a skill of the body's, with one in hand, isn't a swing of it.)
            if (opens != null && (_kicking || !SimPlayer.IsRanged(air ? p.AirAttackState.Value.Moveset.Weapon : act.A)))
            {
                // A fully charged heavy sounds heavier.
                bool charged = !air && act.IsAttack && (SimPlayer.Unroared(act.Kind) == AttackKind.Heavy1Charge || SimPlayer.Unroared(act.Kind) == AttackKind.Heavy2Charge
                                                        || SimPlayer.FullSkill(act));
                // Not before the charge is kept: let go earlier, it becomes the uncharged heavy, with its own sounds.
                float earliest = charged && act.Def().HasCharge ? act.Def().ChargeTo : 0f;
                Hit[] own = !air && acting && act.IsAttack ? act.Def().Hits : null;
                // No swing of the weapon's own: Storm Stomp's (a gust), Ground Slam's (a quake), Lightning Ram's (a roll).
                string own_skill = own != null && act.Skill >= 0 ? ErData.Skills[act.Skill].Name : null;
                // (Round 33's skills play Elden Ring's own whooshes: SkillFx.ErSkillSounds.)
                bool stomp = own_skill == "Storm Stomp" || own_skill == "Ground Slam" || own_skill == "Lightning Ram"
                             // (Their weapon is a ghost's, or out of the hand: SkillFx draws their trails.)
                             || own_skill == "Carian Sovereignty" || SkillFx.Spins(own_skill)
                             // (Its first part is the roar.)
                             || own_skill == "Troll's Roar" && SimPlayer.ChainPart(act) == 1;
                // Without its FP none of Elden Ring's sounds play (a ghost's or a spun weapon's swing too): the weapon's own do.
                bool unpaid = Round33(own_skill) && !SimPlayer.FullSkill(act);
                for (int i = 0; i < opens.Length; i++)
                {
                    if (own != null && i < own.Length && own[i].Throw == 3
                        // (Out of the hand, Eochaid's blade: no swing of the arm's, nor a trail off the empty hand.)
                        || !air && SkillFx.Floats(own_skill, act.Kind, opens[i]) != SkillFx.Floating.None || stomp && !(unpaid && own_skill != "Troll's Roar"))
                    {
                        continue;
                    }
                    if (f < closes[i] && (!Round33(own_skill) || unpaid || !SkillFx.Whooshes(own_skill, act.Kind, opens[i])))
                    {
                        Blade early = second == null ? swing : EarlyOwner(p, air, act, i, swing, second);
                        SwingSounds(vp, Item(vp, early), i, opens[i], f, earliest, charged, remote, IsThrow(p, i));
                    }
                    if (!stomp && from < opens[i] && f >= opens[i])
                    {
                        // Both hands moving: the trail is the window's own
                        // weapon's (its owner, as for damage).
                        Blade by = swing;
                        if (second != null)
                        {
                            by = EarlyOwner(p, air, act, i, swing, second);
                        }
                        SwingLog = $"swing: {(air ? "air attack" : act.ToString())} at frame {f:0.0}, window {opens[i]:0.#}-{closes[i]:0.#} ({Item(vp, by)?.m_shared.m_name})";
                        // Once a swing: setting a trail's Emit again mid-swing restarts its point pool under its live points.
                        // Not on a throw: the weapon has left the hand, and the trail would draw from the one reforming there.
                        // (Red Bear Hunt's and Rosus's Summons' are SkillFx's.)
                        if (Settings.SwingTrails.Value && by != null && !_trailed.Contains(by) && !IsThrow(p, i) && !Blinking(p) && !((own_skill == "Red Bear Hunt" || own_skill == "Rosus's Summons") && !unpaid))
                        {
                            // A skill's part paid in full draws brighter, its tip sharp.
                            Trails(by, true, !air && SimPlayer.FullSkill(act),
                                   !air && SimPlayer.FullSkill(act) && act.Skill >= 0
                                       ? own_skill == "Moon-and-Fire Stance" && act.Kind == AttackKind.SkillHeavy ? ElementColour(Element.Fire) : SkillTint(ErData.Skills[act.Skill].Name) : (Color?)null,
                                   !air && SimPlayer.FullSkill(act) && (SkillName(p) == "Blinkbolt: Twinaxe" || Round33(own_skill)));
                            _trailed.Add(by);
                        }
                        if (!air && Charged(p) && _wind == null && Echo.IsBastard(Item(vp, by)))
                        {
                            _wind = Echo.BladeWind(vp, by);
                        }
                        // Held a few frames past the window, as the vanilla clips do.
                        _trailUntil = Mathf.Max(_trailSerial == _actSerial ? _trailUntil : -1f, closes[i] + 4f);
                        _trailSerial = _actSerial;
                    }
                }
            }
            if (opens != null && !air && Heavy(p) && Echo.FistCharge(Item(vp, swing)) == 2)
            {
                // Flametal claws: fire along every heavy's swings.
                if (Enumerable.Range(0, opens.Length).Any(i => f >= opens[i] - 1f && f <= closes[i] + 1f))
                {
                    Echo.ClawFire(vp, swing);
                    Echo.ClawFire(vp, second);
                }
            }
            if (_trailUntil >= 0f && (_trailSerial != _actSerial || f >= _trailUntil || Blinking(p)))
            {
                _trailUntil = -1f;
                StopTrails();
            }
        }

        private readonly List<Blade> _trailed = new List<Blade>();

        /// <summary>A Blinkbolt's dash through its i-frames: the body gone from sight (SkillFx), its swing trails with it.</summary>
        private static bool Blinking(SimPlayer p) =>
            SkillName(p)?.StartsWith("Blinkbolt") == true && SimPlayer.ChainPart(p.Act.Id) == 1 && p.Invincible();

        // The trails added here (no trail of the weapon's own), kept on their blade: a skinned pair's instance is the body's,
        // so points left where they were made drew a still line by the feet.
        private static readonly List<(MeleeWeaponTrail Trail, Transform From, Blade Blade, float From01)> Added =
            new List<(MeleeWeaponTrail, Transform, Blade, float)>();

        /// <summary>Each added trail's two points put on its blade as it is now (before the trails sample).</summary>
        public static void FollowAddedTrails()
        {
            for (int i = Added.Count - 1; i >= 0; i--)
            {
                var a = Added[i];
                if (a.Trail == null || a.From == null)
                {
                    Added.RemoveAt(i);
                    continue;
                }
                if (a.Blade.Valid)
                {
                    a.From.position = Vector3.Lerp(a.Blade.A, a.Blade.B, a.From01);
                    a.Trail.transform.position = a.Blade.B;
                }
            }
        }

        public void StopTrails()
        {
            foreach (Blade b in _trailed)
            {
                Trails(b, false);
            }
            _trailed.Clear();
            Echo.EndWind(_wind);
            _wind = null;
        }

        /// <summary>Warfare's wind along a bastard sword's blade, through a fully charged heavy's swing.</summary>
        private GameObject _wind;

        private const string SkillTip = "EldenheimSkillTip";
        private static readonly AccessTools.FieldRef<MeleeWeaponTrail, Color[]> TrailColours = AccessTools.FieldRefAccess<MeleeWeaponTrail, Color[]>("_colors");
        private static readonly AccessTools.FieldRef<MeleeWeaponTrail, float> TrailLife = AccessTools.FieldRefAccess<MeleeWeaponTrail, float>("_lifeTime");
        // Each trail's own colours, kept the first time a swing changes them.
        private static readonly Dictionary<MeleeWeaponTrail, Color[]> OwnColours = new Dictionary<MeleeWeaponTrail, Color[]>();

        /// <summary>A trail's colours in one colour, keeping its fade, more opaque.</summary>
        private static Color[] Tinted(Color[] own, Color tint)
        {
            if (own == null || own.Length == 0)
            {
                return new[] { tint, new Color(tint.r, tint.g, tint.b, 0f) };
            }
            return own.Select(c => new Color(tint.r, tint.g, tint.b, Mathf.Min(1f, c.a * 2f))).ToArray();
        }

        /// <summary>A trail's colours, whiter and more opaque.</summary>
        private static Color[] Whiter(Color[] own)
        {
            if (own == null || own.Length == 0)
            {
                return new[] { Color.white, Color.clear };
            }
            return own.Select(c => new Color(Mathf.Lerp(c.r, 1f, 0.7f), Mathf.Lerp(c.g, 1f, 0.7f), Mathf.Lerp(c.b, 1f, 0.7f), Mathf.Min(1f, c.a * 1.8f))).ToArray();
        }

        /// <summary>
        /// A second, thin trail along the outer 15% of the blade, pure white: a skill's
        /// sharp tip line (made once per held item, on child points so it swings with it).
        /// </summary>
        private static MeleeWeaponTrail TipTrail(Blade b)
        {
            MeleeWeaponTrail found = TrailsOf(b).FirstOrDefault(t => t.name == SkillTip);
            if (found != null)
            {
                return found;
            }
            if (!b.Valid)
            {
                return null;
            }
            MeleeWeaponTrail trail = AddTrail(b, SkillTip, 0.85f);
            if (trail != null)
            {
                TrailColours(trail) = new[] { Color.white, new Color(1f, 1f, 1f, 0.7f), Color.clear };
                TrailLife(trail) *= 1.2f;
            }
            return trail;
        }

        /// <summary>The white swing trail of whatever that hand holds (VisEquipment only does the right item).</summary>
        /// <summary>Loretta's Slash's trail: glowing glintstone blue (HDR, well over 1, for the bloom).</summary>
        private static readonly Color LorettaCyan = new Color(0.3f, 1.1f, 3.2f, 1f);

        /// <summary>A skill's own trail colour (HDR, for the bloom): Loretta's Slash's blue and the elements'; null: the weapon's.</summary>
        private static Color? SkillTint(string skill)
        {
            if (skill == "Loretta's Slash")
            {
                return LorettaCyan;
            }
            if (skill == "Black Flame Tornado")
            {
                return ElementColour(Element.BlackFire);
            }
            if (SkillFx.Tint33(skill) is Color own)
            {
                return own;
            }
            Element e = SkillElement(skill);
            return e == Element.None ? (Color?)null : ElementColour(e);
        }

        /// <summary>An element's glow (HDR).</summary>
        public static Color ElementColour(Element e)
        {
            switch (e)
            {
                case Element.Fire: return new Color(3f, 1.1f, 0.25f, 1f);
                case Element.Lightning: return new Color(0.6f, 1.6f, 3.2f, 1f);
                case Element.Poison: return new Color(0.7f, 2.4f, 0.4f, 1f);
                case Element.Frost: return new Color(1.5f, 2.3f, 3.2f, 1f);
                case Element.Blood: return new Color(2.6f, 0.15f, 0.2f, 1f);
                // Nearly black, a deep red in it (drawn over, not added: see Trails).
                case Element.BlackFire: return new Color(0.06f, 0.01f, 0.01f, 1f);
                // Ice Lightning Sword's nearly white blue; Flare, O Serpent's darker orange than Dyrnwyn's.
                case Element.IceLightning: return new Color(1.7f, 2.2f, 2.9f, 1f);
                case Element.DarkFire: return new Color(2.6f, 0.7f, 0.1f, 1f);
                case Element.Moon: return new Color(0.7f, 1.6f, 3.2f, 1f);
                case Element.PinkFire: return SkillFx.Pink;
                case Element.RedLightning: return new Color(3f, 0.3f, 0.2f, 1f);
                case Element.Glint: return new Color(0.5f, 1.3f, 3.2f, 1f);
                case Element.Forge: return new Color(3f, 0.75f, 0.12f, 1f);
                case Element.Sorcery: return new Color(0.2f, 1.05f, 3.2f, 1f);
                case Element.Holy: return new Color(3f, 2.1f, 0.75f, 1f);
                case Element.BloodFire: return new Color(3f, 0.3f, 0.12f, 1f);
                default: return Color.white;
            }
        }

        /// <summary>A blade's swing trail in a colour, one added if it has none (the left hand's copies: Blinkbolt: Twinaxe's, Moon-and-Fire's).</summary>
        public static void CopyTrails(Blade b, bool on, Color tint) => Trails(b, on, true, tint, true);

        /// <summary>The blade's own trails: a pair's are all in the one item, each tied to its hand's bone (Warfare's) or to the blade it was added for.</summary>
        private static IEnumerable<MeleeWeaponTrail> TrailsOf(Blade b) => b.Instance.GetComponentsInChildren<MeleeWeaponTrail>(true).Where(t => b.Half == null || OnHalf(t, b));

        private static bool OnHalf(MeleeWeaponTrail trail, Blade b)
        {
            int added = Added.FindIndex(a => a.Trail == trail);
            if (added >= 0)
            {
                return Added[added].Blade == b;
            }
            for (Transform t = Controller.TrailTip(trail); t != null; t = t.parent)
            {
                if (t.name.StartsWith("RightHand") || t.name.StartsWith("LeftHand"))
                {
                    return t.name.StartsWith(b.Half);
                }
            }
            return true;
        }

        private static void Trails(Blade b, bool on, bool bright = false, Color? tint = null, bool ensure = false)
        {
            if (b?.Instance == null)
            {
                return;
            }
            // (ensure: a weapon without a trail of its own gets one, along the blade's outer 60%.)
            if (on && ensure && b.Valid && TrailsOf(b).All(t => t.name == SkillTip))
            {
                AddTrail(b, "EldenheimTrailTip", 0.4f);
            }
            if (on && b.Valid && b.Item?.m_shared.m_skillType == Skills.SkillType.Spears
                && b.Instance.GetComponentInChildren<MeleeWeaponTrail>(true) == null && Controller.MovesetClass(b.Item) == "Guardian's Swordspear")
            {
                AddTrail(b, "EldenheimTrailTip", 0.6f);
            }
            MeleeWeaponTrail tip = on && bright ? TipTrail(b) : TrailsOf(b).FirstOrDefault(t => t.name == SkillTip);
            foreach (MeleeWeaponTrail trail in TrailsOf(b).ToList())
            {
                if (trail == tip || trail.name == SkillTip)
                {
                    continue;
                }
                if (on)
                {
                    if (!OwnColours.TryGetValue(trail, out Color[] own))
                    {
                        OwnColours[trail] = own = TrailColours(trail);
                    }
                    TrailColours(trail) = tint.HasValue ? Tinted(own, tint.Value) : bright ? Whiter(own) : own;
                    // A dark tint on an additive trail draws nothing: drawn over the scene instead (its own texture, alpha blended).
                    DarkTrail(trail, tint.HasValue && tint.Value.maxColorComponent < 0.2f);
                }
                // A trail adds a point only once its own object has moved 10 cm, and most (Warfare's
                // all but the scythe's) sit at the grip: ER's swings turn the blade about the hand, so
                // a short window could pass with no point at all. Every centimetre instead.
                TrailStep(trail) = Mathf.Min(TrailStep(trail), 0.01f * 0.01f);
                if (!on && Settings.EventLog.Value)
                {
                    Plugin.Trace($"trail: {b.Item?.m_shared.m_name} {trail.name} drew {((System.Collections.IList)TrailPoints.GetValue(trail)).Count} points");
                }
                if (on)
                {
                    // Emit restarts the trail's point pool from its first point, while the last swing's
                    // points (alive 0.3 s) still use them: a swing chained straight after another (a
                    // heavy's second) drew over its own fading points, garbled or not at all. A fresh start.
                    ((System.Collections.IList)TrailPoints.GetValue(trail)).Clear();
                    ((System.Collections.IList)TrailSmoothed.GetValue(trail)).Clear();
                }
                trail.Emit = on;
            }
            if (tip != null && (bright || !on))
            {
                if (on)
                {
                    // Its own colours, or the skill's (Loretta's Slash: blue, as the rest of the trail).
                    if (!OwnColours.TryGetValue(tip, out Color[] tipOwn))
                    {
                        OwnColours[tip] = tipOwn = TrailColours(tip);
                    }
                    TrailColours(tip) = tint.HasValue ? Tinted(tipOwn, tint.Value) : tipOwn;
                    ((System.Collections.IList)TrailPoints.GetValue(tip)).Clear();
                    ((System.Collections.IList)TrailSmoothed.GetValue(tip)).Clear();
                }
                tip.Emit = on;
            }
        }

        private static readonly AccessTools.FieldRef<MeleeWeaponTrail, GameObject> TrailObject = AccessTools.FieldRefAccess<MeleeWeaponTrail, GameObject>("m_trailObject");
        private static readonly Dictionary<Material, Material> DarkMaterials = new Dictionary<Material, Material>();
        private static readonly Dictionary<MeleeWeaponTrail, Material> OwnMaterials = new Dictionary<MeleeWeaponTrail, Material>();

        private static void DarkTrail(MeleeWeaponTrail trail, bool dark)
        {
            Renderer r = TrailObject(trail)?.GetComponent<Renderer>();
            if (r == null)
            {
                return;
            }
            if (!OwnMaterials.TryGetValue(trail, out Material own))
            {
                OwnMaterials[trail] = own = r.sharedMaterial;
            }
            if (!dark || own == null)
            {
                r.sharedMaterial = own;
                return;
            }
            if (!DarkMaterials.TryGetValue(own, out Material over))
            {
                DarkMaterials[own] = over = new Material(Shader.Find("Sprites/Default")) { mainTexture = own.mainTexture };
            }
            r.sharedMaterial = over;
        }

        private static readonly System.Reflection.FieldInfo TrailPoints = AccessTools.Field(typeof(MeleeWeaponTrail), "m_points");
        private static readonly System.Reflection.FieldInfo TrailSmoothed = AccessTools.Field(typeof(MeleeWeaponTrail), "m_smoothedPoints");
        private static readonly AccessTools.FieldRef<MeleeWeaponTrail, float> TrailStep = AccessTools.FieldRefAccess<MeleeWeaponTrail, float>("m_minVertexDistanceSqr");

        private static readonly string[] TrailLooks = { "_emitTime", "_material", "_lifeTime", "_colors", "_sizes", "_minVertexDistance", "_maxVertexDistance", "_maxAngle", "subdivisions" };

        /// <summary>
        /// Valheim's spears have no swing trail; slashing as a swordspear, one is
        /// added like the iron sword's, along the head's part of the blade (its
        /// outer 40%), on child points of the item so it swings with it.
        /// </summary>
        private static MeleeWeaponTrail AddTrail(Blade b, string name, float from01)
        {
            GameObject donor = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("SwordIron") : null;
            MeleeWeaponTrail look = donor != null ? donor.GetComponentInChildren<MeleeWeaponTrail>(true) : null;
            if (look == null)
            {
                return null;
            }
            Transform item = b.Instance.transform;
            var from = new GameObject(name + "Base").transform;
            var to = new GameObject(name).transform;
            from.SetParent(item, false);
            to.SetParent(item, false);
            from.position = Vector3.Lerp(b.A, b.B, from01);
            to.position = b.B;
            MeleeWeaponTrail trail = to.gameObject.AddComponent<MeleeWeaponTrail>();
            foreach (string f in TrailLooks)
            {
                var field = AccessTools.Field(typeof(MeleeWeaponTrail), f);
                field.SetValue(trail, field.GetValue(look));
            }
            AccessTools.Field(typeof(MeleeWeaponTrail), "_base").SetValue(trail, from);
            AccessTools.Field(typeof(MeleeWeaponTrail), "_tip").SetValue(trail, to);
            trail.Emit = false;
            Added.Add((trail, from, b, from01));
            return trail;
        }

        // --- Swing sounds ------------------------------------------------------
        //
        // Valheim's swing sounds are recordings whose loudest moment comes some
        // way in (the unarmed swing's well after its start: vanilla plays it as
        // the attack begins). Each sound is started early by as much, so its
        // peak lands on the window's first active frame; a sound played slower
        // (a charged heavy's deeper copies) reaches its peak later still and
        // starts earlier again. Effects without sound (camera shake) fire on
        // the frame itself. One that can't start that early (the attack, or its
        // kept charge, begins later) starts part way into its recording instead.

        private readonly HashSet<int> _sounded = new HashSet<int>();
        private static readonly Dictionary<GameObject, float> PeakOf = new Dictionary<GameObject, float>();
        private static readonly Dictionary<AudioClip, float> ClipPeak = new Dictionary<AudioClip, float>();
        private static readonly System.Reflection.MethodInfo GetData = typeof(AudioClip).GetMethod("GetData", new[] { typeof(float[]), typeof(int) });

        /// <summary>One effect of a swing: a single entry of one of the weapon's lists, played at a pitch and volume.</summary>
        private struct SwingPart
        {
            public EffectList.EffectData Effect;
            public float Pitch, Volume;
            public bool Changed => Pitch != 1f || Volume != 1f;
        }

        /// <summary>The swing's effects: the weapon's own lists; charged, louder and lower, plus each sound again an octave down.</summary>
        private static List<SwingPart> PartsOf(ItemDrop.ItemData weapon, bool charged, bool thrown = false)
        {
            var parts = new List<SwingPart>();
            bool harpoon = IsHarpoon(weapon);
            if (harpoon && !thrown)
            {
                // The harpoon has no swing sound of its own: the flint spear's (its throws keep their own throw sound).
                GameObject flint = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("SpearFlint") : null;
                weapon = flint != null ? flint.GetComponent<ItemDrop>().m_itemData : weapon;
            }
            if (harpoon && thrown && weapon.m_shared.m_startEffect?.m_effectPrefabs != null)
            {
                foreach (EffectList.EffectData e in weapon.m_shared.m_startEffect.m_effectPrefabs)
                {
                    if (e != null && e.m_enabled && e.m_prefab != null)
                    {
                        parts.Add(new SwingPart { Effect = e, Pitch = 1f, Volume = 1f });
                    }
                }
                return parts;
            }
            // A sledge's trigger effect is its shockwave: played by Slam, where a heavy lands.
            // A sledge's trigger effect is its swing sound and its shockwave together: the swing plays here, the rest where a heavy slams (Slam).
            bool slams = Slams(weapon);
            var lists = new List<EffectList> { weapon.m_shared.m_triggerEffect, weapon.m_shared.m_trailStartEffect };
            Attack attack = weapon.m_shared.m_attack;
            if (attack != null)
            {
                lists.Add(attack.m_triggerEffect);
                lists.Add(attack.m_trailStartEffect);
                if (!thrown && (int)weapon.m_shared.m_skillType == Controller.ThrowingSkill)
                {
                    // Warfare's throwing weapons swing with their throw's sound: they have no other.
                    lists.Add(attack.m_startEffect);
                }
            }
            // Bare hands: unarmed's swing sound is its start effect.
            if (weapon.m_shared.m_skillType == Skills.SkillType.Unarmed)
            {
                lists.Add(weapon.m_shared.m_startEffect);
            }
            foreach (EffectList list in lists)
            {
                if (list?.m_effectPrefabs == null)
                {
                    continue;
                }
                foreach (EffectList.EffectData e in list.m_effectPrefabs)
                {
                    if (e == null || !e.m_enabled || e.m_prefab == null || slams && IsShockwave(list, weapon, e))
                    {
                        continue;
                    }
                    parts.Add(new SwingPart { Effect = e, Pitch = charged ? 0.8f : 1f, Volume = charged ? 1.6f : 1f });
                    if (charged && Sounding(e.m_prefab))
                    {
                        parts.Add(new SwingPart { Effect = e, Pitch = 0.5f, Volume = 1.6f });
                    }
                }
            }
            // Valheim's sledges have their whoosh in the start list alone (the trail list's is switched off), Warfare's fists in their
            // attack's: without it every swing (but the slam) was silent.
            bool fists = !thrown && weapon.m_shared.m_skillType == Skills.SkillType.Unarmed;
            EffectList start = slams ? weapon.m_shared.m_startEffect : fists ? attack?.m_startEffect : null;
            if (start?.m_effectPrefabs != null && !parts.Any(x => Sounding(x.Effect.m_prefab)))
            {
                foreach (EffectList.EffectData e in start.m_effectPrefabs)
                {
                    if (e != null && e.m_enabled && e.m_prefab != null && (fists || IsSwing(e)) && Sounding(e.m_prefab))
                    {
                        parts.Add(new SwingPart { Effect = e, Pitch = charged ? 0.8f : 1f, Volume = charged ? 1.6f : 1f });
                    }
                }
            }
            return parts;
        }

        /// <summary>Starts each of a window's swing effects when its peak would reach the window's first frame (once each).</summary>
        private void SwingSounds(VPlayer vp, ItemDrop.ItemData weapon, int window, float open, float f, float earliest, bool charged, bool remote, bool thrown)
        {
            if (weapon == null)
            {
                return;
            }
            List<SwingPart> parts = PartsOf(weapon, charged, thrown);
            for (int k = 0; k < parts.Count; k++)
            {
                int key = window * 64 + k;
                float start = open - Peak(parts[k].Effect.m_prefab) / parts[k].Pitch * Consts.ANIM_FPS;
                if (_sounded.Contains(key) || f < Mathf.Max(start, earliest) || remote && !parts[k].Changed)
                {
                    continue;
                }
                _sounded.Add(key);
                if (k == 0 && !remote)
                {
                    Plugin.Trace($"swing sound: window {window} from {weapon.m_shared.m_name} (right {Controller.Local?.Right?.m_shared.m_name ?? "-"}, left {Controller.Local?.Left?.m_shared.m_name ?? "-"})");
                }
                Play(vp, parts[k], (f - start) / Consts.ANIM_FPS);
            }
        }

        private static void Play(VPlayer vp, SwingPart part, float late = 0f)
        {
            Transform origin = vp.transform;
            Quaternion facing = Quaternion.LookRotation(origin.forward);
            Vector3 at = origin.position + Vector3.up * 1.2f;
            var one = new EffectList { m_effectPrefabs = new[] { part.Effect } };
            // A changed copy plays on each client by itself: through the network
            // it would arrive at its prefab's own pitch and volume.
            ZNetView.m_forceDisableInit = part.Changed;
            GameObject[] made;
            try
            {
                made = one.Create(at, facing, origin, 1f, -1, vp.GetZDOID());
            }
            finally
            {
                ZNetView.m_forceDisableInit = false;
            }
            if (made != null && part.Changed)
            {
                foreach (GameObject go in made)
                {
                    Deepen(go, part.Volume, part.Pitch);
                }
            }
            if (made != null && late > 0.03f)
            {
                foreach (GameObject go in made)
                {
                    SkipInto(go, late, part.Pitch);
                }
            }
        }

        /// <summary>Plays an effect's sounds now, from as far into the recording as they are late (in seconds; slower when lower).</summary>
        private static void SkipInto(GameObject go, float late, float pitch)
        {
            if (go == null)
            {
                return;
            }
            foreach (ZSFX z in go.GetComponentsInChildren<ZSFX>())
            {
                float skip = late * pitch - Mathf.Max(z.m_minDelay, 0f);
                if (skip <= 0.03f)
                {
                    continue;
                }
                // Played here rather than in its Start, so it can be moved on.
                Delay(z) = -1f;
                z.Play();
                AudioSource source = z.GetComponent<AudioSource>();
                if (source != null && source.isPlaying && source.clip != null && source.clip.loadState == AudioDataLoadState.Loaded && skip < source.clip.length)
                {
                    source.time = skip;
                }
            }
        }

        /// <summary>The swing's Valheim sounds and effects, all at once (strength above 1: louder and deeper).</summary>
        public static void SwingEffects(VPlayer vp, ItemDrop.ItemData weapon, float strength = 1f)
        {
            if (weapon == null)
            {
                return;
            }
            foreach (SwingPart part in PartsOf(weapon, strength > 1f))
            {
                Play(vp, part);
            }
        }

        /// <summary>The sounds of one of Valheim's effect lists played again, at a volume and pitch (no visuals).</summary>
        public static void Sounds(VPlayer vp, EffectList list, float volume, float pitch)
        {
            if (list?.m_effectPrefabs == null || volume <= 0f)
            {
                return;
            }
            foreach (EffectList.EffectData e in list.m_effectPrefabs)
            {
                if (e != null && e.m_enabled && e.m_prefab != null && Sounding(e.m_prefab))
                {
                    Play(vp, new SwingPart { Effect = e, Pitch = pitch, Volume = volume });
                }
            }
        }

        private static bool Sounding(GameObject prefab) => prefab.GetComponentInChildren<ZSFX>(true) != null;

        /// <summary>
        /// Seconds from an effect's start to its sound's loudest moment (the
        /// mean over its recordings, plus its own start delay); 0 without sound.
        /// </summary>
        private static float Peak(GameObject prefab)
        {
            if (PeakOf.TryGetValue(prefab, out float known))
            {
                return known;
            }
            ZSFX z = prefab.GetComponentInChildren<ZSFX>(true);
            if (z == null || z.m_audioClips == null || z.m_audioClips.Length == 0)
            {
                return PeakOf[prefab] = 0f;
            }
            float sum = 0f;
            int n = 0;
            foreach (AudioClip clip in z.m_audioClips)
            {
                float t = ClipPeakTime(clip);
                if (t < 0f)
                {
                    // Still loading: ask again next time.
                    return 0f;
                }
                sum += t;
                n++;
            }
            float peak = (n > 0 ? sum / n : 0f) + Mathf.Max(z.m_minDelay, 0f);
            Plugin.Trace($"swing sound {prefab.name}: peak {peak * 1000f:0} ms after its start ({n} recordings)");
            return PeakOf[prefab] = peak;
        }

        /// <summary>The middle of a clip's loudest 20 ms within its first second (-1: not loaded yet; 0: unreadable).</summary>
        private static float ClipPeakTime(AudioClip clip)
        {
            if (clip == null)
            {
                return 0f;
            }
            if (ClipPeak.TryGetValue(clip, out float known))
            {
                return known;
            }
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                }
                if (clip.loadState != AudioDataLoadState.Failed)
                {
                    return -1f;
                }
                return ClipPeak[clip] = 0f;
            }
            if (clip.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                // A compressed clip's samples can't be read (Unity logs an error per
                // clip, e.g. the spear thrusts): played at the window, as Valheim does.
                return ClipPeak[clip] = 0f;
            }
            int channels = Mathf.Max(clip.channels, 1), rate = Mathf.Max(clip.frequency, 1);
            int frames = Mathf.Min(clip.samples, rate);
            var data = new float[clip.samples * channels];
            float peak = 0f;
            try
            {
                // net472 can't bind Unity 6's Span overload: the float[] one by reflection.
                if (frames > 0 && GetData?.Invoke(clip, new object[] { data, 0 }) is bool got && got)
                {
                    int window = Mathf.Max(rate / 50, 1);
                    float best = -1f;
                    for (int start = 0; start + window <= frames; start += Mathf.Max(window / 2, 1))
                    {
                        float energy = 0f;
                        for (int s = start * channels; s < (start + window) * channels; s++)
                        {
                            energy += data[s] * data[s];
                        }
                        if (energy > best)
                        {
                            best = energy;
                            peak = (start + window * 0.5f) / rate;
                        }
                    }
                }
            }
            catch (System.Exception)
            {
                peak = 0f;
            }
            return ClipPeak[clip] = peak;
        }

        /// <summary>
        /// Which hand a window will belong to, before it opens (for its sound):
        /// the side of the body ER's own blade is on as the window opens.
        /// </summary>
        private static float OffLine(Vector3 p, Vector3 a, Vector3 b) =>
            (b - a).sqrMagnitude < 1e-8f ? Vector3.Distance(p, a) : Vector3.Cross(b - a, p - a).magnitude / (b - a).magnitude;

        private static readonly Anim.ErPose HiltPose = new Anim.ErPose(64);

        /// <summary>
        /// With both hands moving (power stance), whose weapon a hit window is:
        /// the hand whose weapon, in ER's own animation as the window opens, lies
        /// on the window's line. The same for its sounds, trail and damage, from
        /// before the window opens.
        /// </summary>
        private static Blade EarlyOwner(SimPlayer p, bool air, ActionId act, int window, Blade right, Blade left)
        {
            if (left == null || !left.Valid)
            {
                return right;
            }
            if (right == null || !right.Valid)
            {
                return left;
            }
            float[][] blade;
            string source;
            float from;
            if (!air)
            {
                Hit hit = act.Def().Hits[window];
                (blade, source, from) = (hit.Blade, act.Def().Source, hit.From);
            }
            else if (window == 0)
            {
                AirAttackDef d = p.AirAttackState.Value.Def;
                (blade, source, from) = (d.Blade, d.Source, d.From);
            }
            else if (SimPlayer.LaterBlow(p.AirAttackState.Value, out ActionDef later) >= 0 && window < later.Hits.Length)
            {
                (blade, source, from) = (later.Hits[window].Blade, later.Source, later.Hits[window].From);
            }
            else
            {
                return right;
            }
            if (blade == null || blade.Length == 0)
            {
                return right;
            }
            Vector3 hilt = Space.ToUnity(new Vec3(blade[0][0], blade[0][1], blade[0][2]));
            Vector3 tip = Space.ToUnity(new Vec3(blade[0][3], blade[0][4], blade[0][5]));
            Anim.Clips clips = Controller.Clips;
            Anim.Clip clip = clips?.Get(source);
            int rw = clips?.Bone("R_Weapon") ?? -1, lw = clips?.Bone("L_Weapon") ?? -1;
            if (clip != null && rw >= 0 && lw >= 0 && clips.Bones.Length <= HiltPose.Pos.Length)
            {
                clips.Sample(clip, from, false, HiltPose);
                Vector3 r = HiltPose.Pos[rw], l = HiltPose.Pos[lw];
                // The striking weapon's grip lies on its own line (a long haft's line starts well up it).
                float dr = OffLine(r, hilt, tip), dl = OffLine(l, hilt, tip);
                if (Mathf.Abs(dr - dl) < 0.05f)
                {
                    // Both on it (weapons crossed): the hand nearer the line's start.
                    dr = Vector3.Distance(r, hilt);
                    dl = Vector3.Distance(l, hilt);
                }
                return dl < dr ? left : right;
            }
            // No clip: the side of the body the line starts on (Unity's X runs to the character's right).
            return hilt.x < 0f ? left : right;
        }

        private static readonly AccessTools.FieldRef<ZSFX, float> VolumeModifier = AccessTools.FieldRefAccess<ZSFX, float>("m_volumeModifier");
        private static readonly AccessTools.FieldRef<ZSFX, float> PitchModifier = AccessTools.FieldRefAccess<ZSFX, float>("m_pitchModifier");
        private static readonly AccessTools.FieldRef<ZSFX, float> Delay = AccessTools.FieldRefAccess<ZSFX, float>("m_delay");

        /// <summary>
        /// Louder and at a lower pitch. ZSFX sets its AudioSource's volume and
        /// pitch every frame from its own values, so its modifiers carry it.
        /// </summary>
        private static void Deepen(GameObject go, float volume, float pitch)
        {
            if (go == null)
            {
                return;
            }
            foreach (ZSFX z in go.GetComponentsInChildren<ZSFX>())
            {
                VolumeModifier(z) *= volume;
                PitchModifier(z) *= pitch;
            }
        }

        public static string DescribeEffects(ItemDrop.ItemData weapon)
        {
            if (weapon == null)
            {
                return "no weapon";
            }
            string List(EffectList e) => e == null || e.m_effectPrefabs == null ? "-" :
                string.Join(",", System.Array.ConvertAll(e.m_effectPrefabs, p => p.m_prefab != null ? p.m_prefab.name + (p.m_enabled ? "" : "(off)") : "null"));
            Attack a = weapon.m_shared.m_attack;
            return $"{weapon.m_shared.m_name}: shared trigger[{List(weapon.m_shared.m_triggerEffect)}] trailStart[{List(weapon.m_shared.m_trailStartEffect)}] " +
                   $"start[{List(weapon.m_shared.m_startEffect)}] hit[{List(weapon.m_shared.m_hitEffect)}]; attack '{a?.m_attackAnimation}' trigger[{List(a?.m_triggerEffect)}] " +
                   $"trailStart[{List(a?.m_trailStartEffect)}] start[{List(a?.m_startEffect)}] hit[{List(a?.m_hitEffect)}]";
        }
    }
}
