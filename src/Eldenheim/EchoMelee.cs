using System.Collections.Generic;
using System.Reflection;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    // Warfare's charged secondaries on Eldenheim's heavies: the dual knives' Shadowstab (its own charge, ring and
    // teleport), the dwarven fists' lightning and the flametal fists' fire.
    internal static partial class Echo
    {
        private static readonly Dictionary<string, MethodInfo> Called = new Dictionary<string, MethodInfo>();

        /// <summary>One of Warfare's own static methods, by "Type.Method"; null (reported once) if it isn't there.</summary>
        public static object Call(string method, params object[] args)
        {
            if (!On)
            {
                return null;
            }
            if (!Called.TryGetValue(method, out MethodInfo m))
            {
                int dot = method.LastIndexOf('.');
                System.Type type = Plugin.TypeNamed(method.Substring(0, dot));
                Called[method] = m = type != null ? AccessTools.Method(type, method.Substring(dot + 1)) : null;
                if (m == null)
                {
                    Plugin.Report($"Warfare: {method} not found");
                }
            }
            return m?.Invoke(null, args);
        }

        /// <summary>What Warfare runs as a charge begins, fills or ends (ChargeThrow's delegates: the fists' glow and lightning).</summary>
        private static void Tell(string what, params object[] args) =>
            (AccessTools.Field(Plugin.TypeNamed("TherzieLibrary.ChargeThrow"), what)?.GetValue(null) as System.Delegate)?.DynamicInvoke(args);

        private static T Of<T>(object config, string field) => config != null && AccessTools.Field(config.GetType(), field)?.GetValue(config) is T t ? t : default;

        /// <summary>How Warfare charges the weapon's secondary (its ChargeThrowConfig), or null.</summary>
        private static object ChargeOf(ItemDrop.ItemData weapon) => Ask("TherzieLibrary.ChargeThrow", "Get", typeof(ItemDrop.ItemData), weapon);

        /// <summary>Dual knives whose heavy charges a step through the shadows.</summary>
        public static bool Stabs(ItemDrop.ItemData knives) => Hands.IsPair(knives) && Of<bool>(ChargeOf(knives), "Shadowstab");

        private static MethodInfo _currentCharge;

        /// <summary>How full Warfare's charge is (0..1); null with none.</summary>
        public static float? Charge
        {
            get
            {
                _currentCharge = _currentCharge ?? AccessTools.PropertyGetter(Plugin.TypeNamed("TherzieLibrary.ChargeThrow"), "CurrentCharge");
                return Charging && _currentCharge != null ? (float)_currentCharge.Invoke(null, null) : (float?)null;
            }
        }

        /// <summary>Dual knives' heavies do less in heavy armor (Warfare's own share, 1 to 0.6).</summary>
        public static float ArmorShare(VPlayer vp, ItemDrop.ItemData weapon) =>
            weapon?.m_dropPrefab != null && weapon.m_dropPrefab.name.StartsWith("DualKnife") && Call("TherzieLibrary.ShadowstabTW.ArmorFactor", vp, weapon) is float f ? f : 1f;

        // --- Fists ----------------------------------------------------------------------

        private static GameObject _chargeSound;

        private static void Sound(string prefab, Vector3 at, bool charge = false)
        {
            GameObject found = string.IsNullOrEmpty(prefab) ? null : ZNetScene.instance?.GetPrefab(prefab);
            GameObject made = found != null ? Object.Instantiate(found, at, Quaternion.identity) : null;
            if (charge)
            {
                _chargeSound = made;
            }
        }

        /// <summary>Fists Warfare charges: 1 lightning (dwarven), 2 fire (flametal), 0 neither.</summary>
        public static int FistCharge(ItemDrop.ItemData fists)
        {
            object config = fists?.m_shared.m_skillType == Skills.SkillType.Unarmed ? ChargeOf(fists) : null;
            return Of<bool>(config, "Dash") ? 2 : Of<int>(config, "FullFx") != 0 ? 1 : 0;
        }

        /// <summary>Their charge begins, to be full after so long.</summary>
        public static void FistBegins(VPlayer vp, ItemDrop.ItemData fists, Vector3 hand, float full)
        {
            object config = ChargeOf(fists);
            Tell("Began", vp, config, full);
            Sound(Of<string>(config, "ChargeSound"), hand, true);
        }

        /// <summary>...is full...</summary>
        public static void FistFull(VPlayer vp, ItemDrop.ItemData fists, Vector3 hand)
        {
            object config = ChargeOf(fists);
            Tell("FullyCharged", vp, config);
            Sound(Of<string>(config, "FullChargeEffect"), hand);
            Sound(Of<string>(config, "FullChargeSound"), hand);
        }

        /// <summary>How far round the player the weapon's fully charged blow reaches (the dwarven fists' lightning); 0: it has none.</summary>
        public static float FullSweep(Attack attack, ItemDrop.ItemData weapon)
        {
            if (FistCharge(weapon) != 1 || !(Of<System.Delegate>(ChargeOf(weapon), "FullChargeAttack") is System.Delegate full))
            {
                return 0f;
            }
            Attack at = attack.Clone();
            full.DynamicInvoke(at);
            return at.m_attackAngle >= 360f ? at.m_attackRange : 0f;
        }

        /// <summary>...or over: let go, struck, broken off. strikes: the full charge's blow is about to land (its lightning comes 0.15 s later).</summary>
        public static void FistEnds(VPlayer vp, ItemDrop.ItemData fists, bool strikes)
        {
            if (_chargeSound != null)
            {
                if (_chargeSound.GetComponent<ZNetView>() is ZNetView net && net.IsValid())
                {
                    net.Destroy();
                }
                else
                {
                    Object.Destroy(_chargeSound);
                }
            }
            _chargeSound = null;
            object config = ChargeOf(fists);
            if (config == null)
            {
                return;
            }
            if (strikes && Of<int>(config, "FullFx") is int fx && fx != 0)
            {
                Call("Warfare.FistChargeFxTW.Signal", vp, fx | 4);
            }
            else
            {
                Tell("Ended", vp, config);
                if (strikes)
                {
                    // (Its dash's sounds.)
                    Sound("sfx_fader_firewall_fireburst", vp.GetCenterPoint());
                    Sound("sfx_frozenking_charge_whoosh", vp.GetCenterPoint());
                }
            }
        }

        // The flametal fists' swings leave fire: Warfare's own look (its dash's slash, FistFlametalDashTW.FireX).
        private static ParticleSystem _fire;

        private static ParticleSystem Fire()
        {
            if (_fire != null)
            {
                return _fire;
            }
            var go = new GameObject("EldenheimFistFire");
            _fire = go.AddComponent<ParticleSystem>();
            _fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _fire.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1500;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
            main.gravityModifier = -0.15f;
            ParticleSystem.EmissionModule emission = _fire.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = _fire.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.04f;
            ParticleSystem.ColorOverLifetimeModule fade = _fire.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);
            if (Call("Warfare.ChargeTrailTW.FireMaterial") is Material fire)
            {
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = fire;
            }
            _fire.Play();
            return _fire;
        }

        // --- Bastard swords' wind --------------------------------------------------------

        private const string Wind = "Warfare.BastardWind.";
        private static readonly AccessTools.FieldRef<MeleeWeaponTrail, Transform> TrailBase = AccessTools.FieldRefAccess<MeleeWeaponTrail, Transform>("_base");

        /// <summary>One of its wind's prefabs; null with the wind off in Warfare's settings.</summary>
        private static GameObject WindPrefab(string field) => Call(Wind + "get_On") is true ? Field(Wind + field)?.GetValue(null) as GameObject : null;

        /// <summary>
        /// Warfare's wind along the blade (it starts with an animation Eldenheim doesn't play), along the item's own swing trail
        /// as Warfare lays it, in its gem's colour; null without one.
        /// </summary>
        public static GameObject BladeWind(VPlayer vp, Combat.Blade blade)
        {
            MeleeWeaponTrail trail = blade.Instance != null
                ? System.Array.Find(blade.Instance.GetComponentsInChildren<MeleeWeaponTrail>(), t => !t.name.StartsWith("Eldenheim")) : null;
            Transform from = trail != null ? TrailBase(trail) : null, tip = trail != null ? Controller.TrailTip(trail) : null;
            if (from == null || tip == null || WindPrefab("_wind") == null)
            {
                return null;
            }
            var wind = Call(Wind + "Start", from, tip) as GameObject;
            if (wind != null && Gem(vp) is Color gem)
            {
                Call(Wind + "Tint", wind, gem);
            }
            return wind;
        }

        public static void EndWind(GameObject wind)
        {
            if (wind != null)
            {
                Call(Wind + "Stop", wind);
            }
        }

        /// <summary>Warfare's gust on the ground, made here if the heavy's own effects came without it. Returns what came of it, for the log.</summary>
        public static string Gust(GameObject[] made, Vector3 at, Quaternion facing)
        {
            if (made != null && System.Array.Exists(made, g => g != null && g.name.StartsWith("vfx_bastard_area_TW")))
            {
                return "shown";
            }
            GameObject gust = WindPrefab("_area");
            if (gust == null)
            {
                return "off in Warfare's settings, or not in this Warfare";
            }
            Object.Instantiate(gust, at, facing);
            return "missing from the weapon's effects, added";
        }

        /// <summary>Warfare's gem colour for its fists' fire; null: fire's own.</summary>
        private static Color? Gem(VPlayer vp) => Call("Warfare.BastardWind.GemTint", vp.GetComponent<VisEquipment>()) as Color?;

        /// <summary>Fire along what a claw has swept since the last tick.</summary>
        public static void ClawFire(VPlayer vp, Combat.Blade claw)
        {
            if (claw == null || !claw.Valid || !claw.PrevValid)
            {
                return;
            }
            // (The claw's outer half: a fist's blade starts at the elbow.)
            Vector3 a0 = Vector3.Lerp(claw.PrevA, claw.PrevB, 0.5f), a1 = Vector3.Lerp(claw.A, claw.B, 0.5f);
            int n = Mathf.Min(Mathf.CeilToInt(Vector3.Distance(claw.PrevB, claw.B) * 70f), 60);
            Color? gem = Gem(vp);
            ParticleSystem fire = Fire();
            for (int i = 0; i < n; i++)
            {
                float t = Random.value, out01 = Mathf.Sqrt(Random.value);
                Color colour = gem is Color g ? Color.Lerp(g, Color.white, Random.value * 0.45f) : Color.Lerp(new Color(1f, 0.4f, 0.05f), new Color(1f, 0.85f, 0.45f), Random.value);
                fire.Emit(new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(Vector3.Lerp(a0, a1, t), Vector3.Lerp(claw.PrevB, claw.B, t), out01), startColor = colour, applyShapeToPosition = true,
                }, 1);
            }
        }

    }

    public partial class Controller
    {
        // --- The dual knives' Shadowstab ---------------------------------------------------
        //
        // Warfare's charge runs on the held heavy as its greatbows' does (FeedAim): it draws the ring, locks on what is by it
        // and steps the player there. The heavy's own charge waits for it: let go, it strikes on the far side.

        private bool _stabs, _stabSpent;
        private float _stabAt;
        private float? _stabYaw;

        /// <summary>Before Player.PlayerAttackInput's patches: true while they charge (or let go) a stab.</summary>
        private bool FeedStab()
        {
            ItemDrop.ItemData knives = Active && Sim != null ? _vp.GetCurrentWeapon() : null;
            bool heavy = knives != null && Echo.Stabs(knives) && !Sim.AirAttackState.HasValue && Sim.State == StateKind.Act && Combat.Heavy(Sim);
            bool charge = heavy && Combat.Charged(Sim) && Sim.Act.F < Sim.Act.Id.Def().ChargeTo;
            if (!_stabs)
            {
                if (Sim != null)
                {
                    Sim.ChargeShare = null;
                }
                if (!charge || !_heavyHeld)
                {
                    return false;
                }
                _stabs = true;
            }
            else if (!charge && !(heavy && Echo.Charging))
            {
                _stabs = false;
                if (Echo.Charging)
                {
                    Echo.CancelCharge(_vp);
                }
                Sim.ChargeShare = null;
                return false;
            }
            AimFeeds = _aimHeavy = true;
            SecondaryHold(_vp) = charge && _heavyHeld;
            Echo.Released = () =>
            {
                // Warfare has turned the body the way it steps.
                _stabAt = Time.time;
                _stabYaw = transform.eulerAngles.y;
                _stabSpent = _heavyHeld;
                FaceStab();
                Plugin.Trace($"shadowstab: let go at {Echo.Charge:0.00}, frame {Sim.Act.F:0.0} of {Sim.Act.Id}");
            };
            return true;
        }

        private void FaceStab()
        {
            Sim.Yaw = Space.YawToSim(_stabYaw.Value);
            _yawFrom = _yawTo = _stabYaw.Value;
        }

        /// <summary>The step made (seen as the body far from where it was sent): facing as Warfare left it.</summary>
        private void Stabbed(float miss)
        {
            if (_stabYaw.HasValue && (miss > 0.5f || Time.time > _stabAt + 0.3f))
            {
                if (miss > 0.5f)
                {
                    FaceStab();
                }
                _stabYaw = null;
            }
        }

        /// <summary>A charge Warfare let go by itself (no stamina left): the button counts as let go until it is.</summary>
        private void SpendStab(ref Eldenheim.Sim.Input inp)
        {
            _stabSpent &= inp.Heavy.Held;
            if (_stabSpent)
            {
                inp.Heavy.Held = false;
            }
        }
    }

    public partial class Combat
    {
        private int _fistSerial = -1;
        private bool _fistFull;
        private ItemDrop.ItemData _fists;

        /// <summary>Warfare's charged fists on the heavy's own charge: its glow and sound as it fills, its lightning with the blow.</summary>
        private void FistCharges(VPlayer vp, SimPlayer p, Blade right, List<string> log)
        {
            ItemDrop.ItemData weapon = right?.Item;
            bool charged = !p.AirAttackState.HasValue && Charged(p) && p.Act.Id.Def().HasCharge;
            if (_fistSerial >= 0 && (!charged || _fistSerial != _actSerial || weapon != _fists))
            {
                _fistSerial = -1;
                Echo.FistEnds(vp, _fists, false);
            }
            if (!charged || Echo.FistCharge(weapon) == 0)
            {
                return;
            }
            ActionDef def = p.Act.Id.Def();
            if (_fistSerial < 0)
            {
                if (p.Act.F >= def.ChargeTo)
                {
                    return;
                }
                (_fistSerial, _fistFull, _fists) = (_actSerial, false, weapon);
                Echo.FistBegins(vp, weapon, right.B, Mathf.Max(0.1f, (def.ChargeTo - p.Act.F) / Consts.ANIM_FPS));
            }
            if (!_fistFull && p.Act.F >= def.ChargeTo)
            {
                _fistFull = true;
                Echo.FistFull(vp, weapon, right.B);
                log.Add($"fists: {weapon.m_shared.m_name} fully charged");
            }
            if (_fistFull && def.Hits.Length > 0 && p.Act.F >= def.Hits[0].From - FistLead)
            {
                _fistSerial = -1;
                Echo.FistEnds(vp, weapon, true);
            }
        }

        /// <summary>Warfare's impact comes 0.15 s after its charge is let go.</summary>
        private const float FistLead = 0.15f * Consts.ANIM_FPS;
    }
}
