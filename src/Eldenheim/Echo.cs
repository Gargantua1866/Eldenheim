using System.Collections.Generic;
using System.Reflection;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    /// <summary>
    /// Therzie's Warfare (2.0) hangs its weapons' powers on patches of Valheim's own attack (Attack.Start, OnAttackTrigger,
    /// DoAreaAttack, FireProjectileBurst...), which Eldenheim never runs. Here such a method is called on an attack of
    /// Eldenheim's with Eldenheim's own blow or shot standing in for Valheim's code: the other mods' patches run around it.
    /// </summary>
    internal static partial class Echo
    {
        private static bool? _on;
        private static object _target;
        private static string _method;
        private static System.Action _body;
        private static ItemDrop.ItemData _ammo;

        /// <summary>Warfare is there. (Asked for in the world, when every mod has loaded: these patches then come after the others'.)</summary>
        public static bool On => _on ?? (_on = Install()).Value;

        private static readonly Dictionary<string, MethodInfo> Methods = new Dictionary<string, MethodInfo>();

        private static bool Install()
        {
            if (Plugin.TypeNamed("Warfare.WarfarePlugin") == null)
            {
                return false;
            }
            var h = new Harmony("eldenheim.echo");
            foreach ((System.Type type, string name, string prefix) in new[]
            {
                (typeof(Attack), "Start", nameof(StandTrue)), (typeof(Humanoid), "StartAttack", nameof(StandTrue)), (typeof(Attack), "UseAmmo", nameof(StandAmmo)),
                (typeof(Attack), "OnAttackTrigger", nameof(Stand)), (typeof(Attack), "DoAreaAttack", nameof(Stand)), (typeof(Attack), "DoMeleeAttack", nameof(Stand)),
                (typeof(Attack), "DoNonAttack", nameof(Stand)), (typeof(Attack), "FireProjectileBurst", nameof(Stand)),
                (typeof(VPlayer), "UpdateAttackBowDraw", nameof(Stand)), (typeof(VPlayer), "Dodge", nameof(Stand)), (typeof(Attack), "ProjectileAttackTriggered", nameof(Stand)),
            })
            {
                try
                {
                    MethodInfo m = AccessTools.Method(type, name);
                    h.Patch(m, prefix: new HarmonyMethod(typeof(Echo), prefix) { priority = Priority.Last });
                    Methods[name] = m;
                }
                catch (System.Exception e)
                {
                    Plugin.Report($"Warfare: {type.Name}.{name} not patched: {e.Message}");
                }
            }
            foreach ((System.Type type, string name, string prefix, string postfix) in new[]
            {
                (typeof(Projectile), "Setup", nameof(AreaShot), (string)null), (typeof(StatusEffect), "TriggerStartEffects", (string)null, nameof(ColouredBurns)),
                (Plugin.TypeNamed("TherzieLibrary.BowBendTW"), "UpdateArrow", nameof(OwnArrow), null),
                (Plugin.TypeNamed("TherzieLibrary.Scythes.GripKeys"), "Pose", nameof(OwnGrip), null),
                (Plugin.TypeNamed("Warfare.BowGripShiftTW"), "Pose", nameof(OwnHold), null),
                (Plugin.TypeNamed("Warfare.BowMultishotAim+Player_Update_MultishotAim"), "Postfix", nameof(FanAims), nameof(FanAimed)),
                (typeof(ZSyncAnimation), "SetTrigger", nameof(FanStarts), null),
            })
            {
                if (type == null)
                {
                    continue;  // an older Warfare or TherzieLibrary
                }
                try
                {
                    h.Patch(AccessTools.Method(type, name), prefix != null ? new HarmonyMethod(typeof(Echo), prefix) : null,
                        postfix != null ? new HarmonyMethod(typeof(Echo), postfix) { priority = Priority.Last } : null);
                }
                catch (System.Exception e)
                {
                    Plugin.Report($"Warfare: {type.Name}.{name} not patched: {e.Message}");
                }
            }
            try
            {
                h.Patch(AccessTools.Method(typeof(Character), "RPC_Damage"), new HarmonyMethod(typeof(Echo), nameof(Struck)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(Echo), nameof(StruckDone)));
            }
            catch (System.Exception e)
            {
                Plugin.Report($"Warfare: Character.RPC_Damage not patched: {e.Message}");
            }
            Plugin.Report("Warfare: its weapons' own effects run on Eldenheim's attacks");
            return true;
        }

        private static bool Posed(VPlayer vp) => vp != null && vp.GetComponent<Controller>() is Controller c && c.Active;

        /// <summary>Warfare nocks an arrow of its own on the bow; Eldenheim's is there already.</summary>
        private static void OwnArrow(MonoBehaviour __instance, ref bool show) => show = show && !Posed(__instance.GetComponentInParent<VPlayer>());

        /// <summary>
        /// Warfare shifts and turns a scythe in the hand, and moves the left hand, to fit its own clips on Valheim's animator. Its block
        /// clip still runs there under Eldenheim's pose.
        /// </summary>
        private static bool OwnGrip(VPlayer p) => !Posed(p);

        /// <summary>For its Multi-Shot, Warfare shifts the bow in the hand and bends the body to the aim, over its own clips.</summary>
        private static bool OwnHold(MonoBehaviour __instance) => !Posed(__instance.GetComponentInParent<VPlayer>());

        /// <summary>Its clip of drawing a Multi-Shot stands still: the legs are Valheim's own walk (Steps), which it would stop.</summary>
        private static bool FanStarts(string name) => !(name == "BowMultishotStart_TW" && Controller.Local != null && Controller.Local.Fanning);

        private static readonly AccessTools.FieldRef<Character, Vector3> LookDir = AccessTools.FieldRefAccess<Character, Vector3>("m_lookDir");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> AmmoItem = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_ammoItem");

        /// <summary>The lines Warfare draws for a Multi-Shot go where Eldenheim shoots it (the crosshair's or the lock-on's point), with the arrows it takes.</summary>
        private static void FanAims(VPlayer __0, out (Vector3 Look, ItemDrop.ItemData Ammo)? __state)
        {
            __state = null;
            if (__0 == VPlayer.m_localPlayer && Controller.Local is Controller c && c.Fanning)
            {
                __state = (LookDir(__0), AmmoItem(__0));
                AmmoItem(__0) = Combat.AmmoFor(__0, __0.GetCurrentWeapon(), false);
                LookDir(__0) = Combat.ShotWay(__0, Combat.ShotOrigin(__0, c.ShotFrom(true)), Combat.ShotAim(__0));
            }
        }

        private static void FanAimed(VPlayer __0, (Vector3 Look, ItemDrop.ItemData Ammo)? __state)
        {
            if (__state.HasValue)
            {
                (LookDir(__0), AmmoItem(__0)) = __state.Value;
            }
        }

        /// <summary>The weapon whose area special is going off.</summary>
        public static ItemDrop.ItemData AreaOf;

        /// <summary>What an area special shoots (Ruin's meteor) burns in the weapon's own colour.</summary>
        private static void AreaShot(HitData hitData)
        {
            if (AreaOf != null && hitData != null && hitData.m_variant == 0 && AreaOf.m_shared.m_hitVariant > 0)
            {
                hitData.m_variant = AreaOf.m_shared.m_hitVariant;
            }
        }

        /// <summary>Burns of another colour than red stay seen (Ruin's pink, Ashfall's green): ElementalOverhaul hides every one and paints its own orange fire.</summary>
        private static void ColouredBurns(GameObject[] ___m_startEffectInstances)
        {
            foreach (GameObject burn in ___m_startEffectInstances ?? new GameObject[0])
            {
                if (burn == null || !burn.name.StartsWith("vfx_Burning_"))
                {
                    continue;
                }
                foreach (ParticleSystemRenderer r in burn.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    r.enabled = true;
                }
                foreach (Light l in burn.GetComponentsInChildren<Light>(true))
                {
                    l.enabled = true;
                }
            }
        }

        /// <summary>Calls the method on the attack (StartAttack: on the player) for the other mods' patches, body in place of Valheim's code.</summary>
        public static void Run(object on, string method, System.Action body = null, params object[] args)
        {
            if (on == null || !On || !Methods.TryGetValue(method, out MethodInfo m))
            {
                body?.Invoke();
                return;
            }
            (object, string, System.Action) outer = (_target, _method, _body);
            bool ran = false;
            (_target, _method, _body) = (on, method, () =>
            {
                ran = true;
                body?.Invoke();
            });
            try
            {
                m.Invoke(on, args);
            }
            catch (TargetInvocationException e)
            {
                Plugin.Report($"Warfare: {method}: {e.InnerException}");
                if (!ran)
                {
                    // Another mod's patch failed before the blow: it still lands.
                    body?.Invoke();
                }
            }
            finally
            {
                (_target, _method, _body) = outer;
            }
        }

        private static bool Taken(object on, MethodBase method)
        {
            if (_target == null || !ReferenceEquals(on, _target) || method.Name != _method)
            {
                return false;
            }
            System.Action body = _body;
            (_target, _method, _body) = (null, null, null);
            body();
            return true;
        }

        private static bool Stand(object __instance, MethodBase __originalMethod) => !Taken(__instance, __originalMethod);

        private static bool StandTrue(object __instance, MethodBase __originalMethod, ref bool __result)
        {
            // A charge of Warfare's let go (ChargeThrow), its attack handed to the sim's shot under way.
            if (Released != null && __instance is VPlayer && __originalMethod.Name == "StartAttack")
            {
                Released();
                __result = true;
                return false;
            }
            if (!Taken(__instance, __originalMethod))
            {
                return true;
            }
            __result = true;
            return false;
        }

        private static bool StandAmmo(object __instance, MethodBase __originalMethod, ref ItemDrop.ItemData ammoItem, ref bool __result)
        {
            if (!Taken(__instance, __originalMethod))
            {
                return true;
            }
            ammoItem = _ammo;
            __result = _ammo != null;
            return false;
        }

        /// <summary>Set while Warfare's own input code runs for a held bow (Controller.AimFed): what its StartAttack does instead.</summary>
        public static System.Action Released;

        /// <summary>One arrow taken as Attack.UseAmmo does (Warfare's quivers may give it back).</summary>
        public static void UseAmmo(Attack attack, ItemDrop.ItemData ammo, System.Action take)
        {
            _ammo = ammo;
            Run(attack, "UseAmmo", take, new object[] { null });
        }

        // --- Warfare's own classes -----------------------------------------------------

        private static readonly Dictionary<string, MethodInfo> Found = new Dictionary<string, MethodInfo>();

        private static object Ask(string type, string method, System.Type of, object about)
        {
            if (about == null || !On)
            {
                return null;
            }
            if (!Found.TryGetValue(type, out MethodInfo m))
            {
                // (By type: one method of each is asked.)
                Found[type] = m = AccessTools.Method(Plugin.TypeNamed(type), method, new[] { of });
                if (m == null)
                {
                    Plugin.Report($"Warfare: {type}.{method} not found");
                }
            }
            return m?.Invoke(null, new[] { about });
        }

        /// <summary>The worn quiver's arrows, or null.</summary>
        public static Inventory Quiver(Humanoid h) => Ask("Warfare.QuiverPouch", "QuiverOf", typeof(Humanoid), h) as Inventory;

        /// <summary>A bow whose heavy charges a shot of Warfare's own: a fan of arrows (Fans), or a greatbow's rain of them.</summary>
        public static bool Charges(ItemDrop.ItemData bow) =>
            Settings.WarfareBowHeavies.Value && Controller.IsBow(bow) && Ask("TherzieLibrary.ChargeThrow", "Get", typeof(ItemDrop.ItemData), bow) != null;

        /// <summary>That shot is a fan of arrows (its Multi-Shot).</summary>
        public static bool Fans(ItemDrop.ItemData bow) => Ask("Warfare.BowMultishot", "Get", typeof(ItemDrop.ItemData), bow) != null;

        /// <summary>A greatbow whose light, let go as its long draw ends, is a perfect shot.</summary>
        public static bool SweetSpot(ItemDrop.ItemData bow) => Ask("Warfare.GreatbowSweetSpot", "Get", typeof(ItemDrop.ItemData), bow) != null;

        private static FieldInfo _charging;

        /// <summary>Warfare charges a held secondary (the bows' fan, the greatbows' rain).</summary>
        public static bool Charging
        {
            get
            {
                _charging = _charging ?? AccessTools.Field(Plugin.TypeNamed("TherzieLibrary.ChargeThrow"), "Charging");
                return _charging != null && (bool)_charging.GetValue(null);
            }
        }

        public static void CancelCharge(VPlayer vp) => AccessTools.Method(Plugin.TypeNamed("TherzieLibrary.ChargeThrow"), "Cancel")?.Invoke(null, new object[] { vp });

        /// <summary>A crossbow whose guard button takes aim (Warfare's CrossbowSight).</summary>
        public static bool Sights(ItemDrop.ItemData crossbow) =>
            Controller.IsCrossbow(crossbow) && Ask("Warfare.CrossbowSight", "Get", typeof(ItemDrop.ItemData), crossbow) != null;

        private static FieldInfo _releaseK, _releaseTime;

        /// <summary>A charged heavy's throw is one of Warfare's own at full charge (its javelins pin, its axes bounce).</summary>
        public static void FullThrow()
        {
            if (!On)
            {
                return;
            }
            System.Type t = _releaseK == null ? Plugin.TypeNamed("TherzieLibrary.ChargeThrow") : null;
            _releaseK = _releaseK ?? AccessTools.Field(t, "LastReleaseK");
            _releaseTime = _releaseTime ?? AccessTools.Field(t, "LastReleaseTime");
            _releaseK?.SetValue(null, 1f);
            _releaseTime?.SetValue(null, Time.time);
        }
    }

    public partial class Combat
    {
        private static readonly AccessTools.FieldRef<Attack, Humanoid> AttackCharacter = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
        private static readonly AccessTools.FieldRef<Attack, int> ChainLevel = AccessTools.FieldRefAccess<Attack, int>("m_currentAttackCainLevel");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> AttackAmmo = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_ammoItem");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> LastUsedAmmo = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_lastUsedAmmo");
        private static readonly AccessTools.FieldRef<Attack, float> AttackDrawn = AccessTools.FieldRefAccess<Attack, float>("m_attackDrawPercentage");

        /// <summary>This swing's Valheim attack for each weapon that strikes in it, and what other mods add to its damage.</summary>
        private readonly Dictionary<ItemDrop.ItemData, (Attack Attack, float Bonus)> _echoes = new Dictionary<ItemDrop.ItemData, (Attack, float)>();
        private int _echoSerial = -1;

        private static bool HasSecondary(ItemDrop.ItemData weapon) => !string.IsNullOrEmpty(weapon.m_shared.m_secondaryAttack?.m_attackAnimation);

        /// <summary>A copy of one of the weapon's attacks as its bearer's.</summary>
        internal static Attack Borne(VPlayer vp, ItemDrop.ItemData weapon, Attack of)
        {
            Attack attack = (of ?? new Attack()).Clone();
            AttackCharacter(attack) = vp;
            AttackWeapon(attack) = weapon;
            return attack;
        }

        /// <summary>The swing's Valheim attack: the weapon's secondary for a heavy, else its primary, started once (Attack.Start, for other mods).</summary>
        private (Attack Attack, float Bonus) EchoOf(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon)
        {
            if (_echoSerial != _actSerial)
            {
                _echoSerial = _actSerial;
                _echoes.Clear();
            }
            if (!_echoes.TryGetValue(weapon, out (Attack Attack, float Bonus) echo))
            {
                bool heavy = Heavy(p);
                Attack of = heavy && HasSecondary(weapon) ? weapon.m_shared.m_secondaryAttack : weapon.m_shared.m_attack;
                Attack attack = Borne(vp, weapon, of);
                if (attack.m_attackChainLevels > 1)
                {
                    ChainLevel(attack) = ChainStep(p) % attack.m_attackChainLevels;
                }
                _echoes[weapon] = echo = (attack, _kicking || of == null ? 1f : StartEcho(vp, weapon, attack, heavy) * (heavy ? Echo.ArmorShare(vp, weapon) : 1f));
            }
            return echo;
        }

        /// <summary>Which of a light combo this blow is (Light3: 2); 0 for any other.</summary>
        private static int ChainStep(SimPlayer p)
        {
            if (p.AirAttackState.HasValue || p.State != StateKind.Act || !p.Act.Id.IsAttack)
            {
                return 0;
            }
            AttackKind k = p.Act.Id.Kind;
            return k <= AttackKind.Light6 ? k - AttackKind.Light1 : k >= AttackKind.LeftLight1 && k <= AttackKind.LeftLight6 ? k - AttackKind.LeftLight1
                : k >= AttackKind.PairedLight1 && k <= AttackKind.PairedLight6 ? k - AttackKind.PairedLight1 : 0;
        }

        /// <summary>Runs Attack.Start for other mods (Warfare's gems and essences set the attack up there); returns what they add to its damage.</summary>
        private static float StartEcho(VPlayer vp, ItemDrop.ItemData weapon, Attack attack, bool heavy)
        {
            if (!Echo.On || weapon.m_dropPrefab == null)
            {
                return 1f;
            }
            float damage = attack.m_damageMultiplier, health = attack.m_attackHealthPercentage;
            AsCurrent(vp, attack, heavy, () =>
            {
                Echo.Run(vp, "StartAttack", () => Echo.Run(attack, "Start", null, vp, null, null, null, null, weapon, null, 99f, 1f), null, heavy);
                if (heavy && weapon.m_dropPrefab.name.StartsWith("DualSword"))
                {
                    // (What the combo's charges add to the spin is set only as Valheim's first blow has gone.)
                    Echo.Run(attack, "OnAttackTrigger");
                    // (Its spin wards off blows 0.2 to 0.45 s after its start: Elden Ring's heavies don't.)
                    Echo.Set("Warfare.DualSwordDance._spinStart", -99f);
                }
            });
            if (attack.m_attackHealthPercentage > health)
            {
                // (The blood gem's price.)
                vp.UseHealth(Mathf.Min(vp.GetHealth() - 1f, vp.GetHealth() * (attack.m_attackHealthPercentage - health) / 100f));
            }
            // (Bonuses only: its battlehammers' heavy starts weaker for a second spin that Elden Ring's doesn't have.)
            return damage > 0f ? Mathf.Max(1f, attack.m_damageMultiplier / damage) : 1f;
        }

        /// <summary>A projectile leaving, inside Attack.FireProjectileBurst: what other mods change on the attack there goes on its hit; fire is given the speed's share.</summary>
        private static void EchoShot(VPlayer vp, Attack shot, bool secondary, HitData data, System.Action<float> fire)
        {
            float damage = shot.m_damageMultiplier, stagger = shot.m_staggerMultiplier, force = shot.m_forceMultiplier, speed = shot.m_projectileVel;
            float Share(float now, float was) => was > 0f ? now / was : 1f;
            AsCurrent(vp, shot, secondary, () => Echo.Run(shot, "FireProjectileBurst", () =>
            {
                data.m_damage.Modify(Share(shot.m_damageMultiplier, damage));
                data.m_staggerMultiplier *= Share(shot.m_staggerMultiplier, stagger);
                data.m_pushForce *= Share(shot.m_forceMultiplier, force);
                fire(Share(shot.m_projectileVel, speed));
            }));
        }

        /// <summary>Does it with that attack as the player's current one, as other mods look for it.</summary>
        private static void AsCurrent(VPlayer vp, Attack attack, bool secondary, System.Action act)
        {
            (Attack, bool) was = (CurrentAttack(vp), CurrentSecondary(vp));
            (CurrentAttack(vp), CurrentSecondary(vp)) = (attack, secondary);
            try
            {
                act();
            }
            finally
            {
                (CurrentAttack(vp), CurrentSecondary(vp)) = was;
            }
        }

        /// <summary>A swing's window opening, for what other mods do on Valheim's: a light attack's (Warfare's scythes reap, and cut a furrow with the third).</summary>
        private void EchoWindow(VPlayer vp, SimPlayer p, ItemDrop.ItemData weapon)
        {
            if (Echo.On && weapon?.m_dropPrefab != null && !_kicking && !Heavy(p) && !Throws(p) && !(p.State == StateKind.Act && SimPlayer.IsSkill(p.Act.Id))
                && weapon.m_shared.m_attack?.m_attackProjectile == null)
            {
                Attack attack = EchoOf(vp, p, weapon).Attack;
                AsCurrent(vp, attack, false, () => Echo.Run(attack, "DoMeleeAttack"));
            }
        }

        /// <summary>
        /// Warfare's pairs count their blows inside Valheim's trigger: every third of the maces' dazes, the swords' charge
        /// their spin (once a swing, whoever else it hits), the axes' leap gives stamina back.
        /// </summary>
        private void EchoBlow(Attack attack, ItemDrop.ItemData weapon, System.Action blow)
        {
            string name = Echo.On ? weapon.m_dropPrefab?.name ?? "" : "";
            if (name.StartsWith("DualMace") || name.StartsWith("DualAxe") || name.StartsWith("DualSword") && _hitThisWindow.Count == 1)
            {
                Echo.Run(attack, "OnAttackTrigger", blow);
            }
            else
            {
                blow();
            }
        }

        /// <summary>An area attack's own patches (Warfare's meteor, fire, poison cloud, bone burst...), its middle at a point; null: where the attack has it.</summary>
        private static void EchoArea(VPlayer vp, Attack attack, Vector3? at, System.Action body = null)
        {
            if (at is Vector3 middle)
            {
                Transform origin = string.IsNullOrEmpty(attack.m_attackOriginJoint) ? vp.transform : Utils.FindChild(vp.GetVisual().transform, attack.m_attackOriginJoint) ?? vp.transform;
                Vector3 to = Quaternion.Inverse(vp.transform.rotation) * (middle - origin.position);
                (attack.m_attackOffset, attack.m_attackHeight, attack.m_attackRange) = (to.x, to.y, to.z);
            }
            Echo.AreaOf = AttackWeapon(attack);
            try
            {
                AsCurrent(vp, attack, true, () => Echo.Run(attack, "OnAttackTrigger", () => Echo.Run(attack, "DoAreaAttack", body)));
            }
            finally
            {
                Echo.AreaOf = null;
            }
        }
    }
}
