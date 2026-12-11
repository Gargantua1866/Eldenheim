using System.Collections.Generic;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using Input = Eldenheim.Sim.Input;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    /// <summary>Bows and crossbows in Valheim's hands: how they are held, which are loaded, what they cost, and aiming.</summary>
    public partial class Controller
    {
        public static bool IsCrossbow(ItemDrop.ItemData item) =>
            item != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow && item.m_shared.m_skillType == Skills.SkillType.Crossbows;

        public static bool IsBow(ItemDrop.ItemData item) =>
            item != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow && item.m_shared.m_skillType == Skills.SkillType.Bows;

        /// <summary>A bow is what is held (in the left hand, as Valheim has it: the sim's left armament, two-handed).</summary>
        private static bool BowHeld(SimPlayer p) => p != null && p.Grip == Grip.TwoHandLeft && SimPlayer.IsBow(p.Left);

        /// <summary>What a shot leaves from: the hand that holds the bow or that crossbow.</summary>
        internal Transform ShotFrom(bool left) =>
            BowHeld(Sim) || left && Sim.Grip == Grip.OneHand ? _retarget?.LeftAttach : _retarget?.RightAttach;

        // --- Which crossbows are loaded -------------------------------------------------

        // Kept by the weapon itself: sheathed, or put on the back for the other hand's, it stays loaded; unequipped, it isn't.
        private static readonly HashSet<ItemDrop.ItemData> LoadedItems = new HashSet<ItemDrop.ItemData>();

        private void LoadsIn()
        {
            LoadedItems.RemoveWhere(i => i != Right && i != Left && !Hands.Sheathed(_vp, i));
            Sim.LoadedRight = Right != null && LoadedItems.Contains(Right);
            Sim.LoadedLeft = Left != null && LoadedItems.Contains(Left);
            Sim.ReloadRight = IsCrossbow(Right) ? Right.GetWeaponLoadingTime() : 1f;
            Sim.ReloadLeft = IsCrossbow(Left) ? Left.GetWeaponLoadingTime() : 1f;
        }

        private void LoadsOut()
        {
            Store(Right, Sim.LoadedRight);
            Store(Left, Sim.LoadedLeft);
            if (Sim.State == StateKind.Act && SimPlayer.IsRangedAct(Sim.Act.Id) && SimPlayer.IsReload(Sim.Act.Id.Kind))
            {
                ItemDrop.ItemData item = Sim.LeftShoots(Sim.Act.Id) ? Left : Right;
                (float from, float loaded) = SimPlayer.ReloadSpan(Sim.Act.Id);
                if (item != null && Sim.Act.F < loaded)
                {
                    _vp.UseStamina(item.m_shared.m_attack.m_reloadStaminaDrain * Consts.DT);
                }
            }
        }

        /// <summary>The arrow on the bow.</summary>
        public ItemDrop.ItemData NockedAmmo() => Combat.AmmoFor(_vp, Left, Sim != null && Sim.AltAmmo);

        private static void Store(ItemDrop.ItemData item, bool loaded)
        {
            if (IsCrossbow(item))
            {
                if (loaded)
                {
                    LoadedItems.Add(item);
                }
                else
                {
                    LoadedItems.Remove(item);
                }
            }
        }

        /// <summary>Whether a held crossbow's model shows its bolt (WeaponLoadState): null where Eldenheim doesn't play it.</summary>
        public static bool? ShowsLoaded(WeaponLoadState state)
        {
            Controller c = state.GetComponentInParent<Controller>();
            if (c == null || !c.Active || c.Sim == null || c._vis == null)
            {
                return null;
            }
            GameObject left = LeftInstance(c._vis);
            return left != null && state.transform.IsChildOf(left.transform) ? c.Sim.LoadedLeft : c.Sim.LoadedRight;
        }

        // --- The sounds of the draw and the reload (every client its own) ------------------

        private ActionId _rangedAct;
        private float _rangedF;

        private void RangedSounds()
        {
            bool acting = Sim.State == StateKind.Act && SimPlayer.IsRangedAct(Sim.Act.Id);
            ActionId id = acting ? Sim.Act.Id : default;
            bool began = acting && (id != _rangedAct || Sim.Act.F < _rangedF && !SimPlayer.IsHold(id.Kind));
            float was = began ? -1f : _rangedF;
            _rangedAct = id;
            _rangedF = acting ? Sim.Act.F : -1f;
            if (!acting)
            {
                return;
            }
            Vector3 at = transform.position + Vector3.up * 1.3f;
            if (began && SimPlayer.IsBow(id.A) && (SimPlayer.IsDraw(id.Kind) || id.Kind == AttackKind.SkillStance))
            {
                SkillFx.Sound(at, 2f, "sfx_bow_draw");
            }
            if (SimPlayer.IsReload(id.Kind))
            {
                if (began)
                {
                    SkillFx.Sound(at, 3f, "sfx_reload_start");
                }
                float loaded = SimPlayer.ReloadSpan(id).Loaded;
                if (was < loaded && Sim.Act.F >= loaded && !began)
                {
                    SkillFx.Sound(at, 2f, "sfx_reload_done");
                }
            }
        }

        // --- Costs ------------------------------------------------------------------------

        /// <summary>A shot's stamina: a bow's by its kind (Combat.ShotStamina), a crossbow's (weaponClass -1) Valheim's own.</summary>
        internal void PayShot(ItemDrop.ItemData weapon, int weaponClass) =>
            UseAttack($"shot ({weapon.m_shared.m_name})", weaponClass >= 0 ? Combat.ShotStamina(_vp, weapon, weaponClass) : WeaponStamina(weapon));

        /// <summary>A bow's draw or a shot without an arrow for it: Valheim's message, and nothing starts.</summary>
        private bool HasAmmo(ActionId id)
        {
            ItemDrop.ItemData weapon = Sim.LeftShoots(id) ? Left : Right;
            if (SimPlayer.IsReload(id.Kind) || id.Kind == AttackKind.SkillStanceEnd || SimPlayer.IsJumpLanding(id.Kind) || weapon == null
                || string.IsNullOrEmpty(weapon.m_shared.m_ammoType) || Combat.AmmoFor(_vp, weapon, false) != null)
            {
                return true;
            }
            _vp.Message(MessageHud.MessageType.Center, "$msg_outof " + weapon.m_shared.m_ammoType);
            return false;
        }

        // --- Aiming -----------------------------------------------------------------------

        /// <summary>The guard button held with a bow (or a crossbow and nothing to guard with): the camera closes in over the shoulder.</summary>
        public bool AimingIn { get; private set; }
        /// <summary>How far the camera is in (0..1), eased.</summary>
        public static float AimIn;

        private void AimInput(Input inp) =>
            AimingIn = inp.Guard.Held && Sim.AimsWithGuard() && Sim.State != StateKind.Dead && !Sim.Sprinting;

        /// <summary>How far the bow is drawn (0..1), for Valheim's crosshair.</summary>
        public float Drawn()
        {
            if (!Active || Sim == null || Sim.State != StateKind.Act || !SimPlayer.Drawing(Sim.Act.Id))
            {
                return 0f;
            }
            return SimPlayer.IsDraw(Sim.Act.Id.Kind) || Sim.Act.Id.Kind == AttackKind.SkillStance ? Mathf.InverseLerp(SimPlayer.DrawSpan(Sim.Act.Id).From, SimPlayer.DrawSpan(Sim.Act.Id).Drawn, Sim.Act.F) : 1f;
        }

        /// <summary>The upper body leans up or down to where a bow or crossbow shoots (lock-on or not).</summary>
        private float? RangedPitch()
        {
            bool air = Sim.AirAttackState is AirAttack a && SimPlayer.IsRanged(a.Moveset.Weapon);
            if (!air && !(Sim.State == StateKind.Act && SimPlayer.Aims(Sim.Act.Id)))
            {
                return null;
            }
            if (Sim.Act.Id.Skill >= 0 && !air && ErData.Skills[Sim.Act.Id.Skill].Name is string skill && (skill == "Sky Shot" || skill == "Rain of Arrows" || skill == "Radahn's Rain"))
            {
                // Its clip shoots up already.
                return 0f;
            }
            Vector3 from = Combat.ShotOrigin(_vp, ShotFrom(false)), to = Combat.ShotAim(_vp) - from;
            return Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude), -1.1f, 1.1f);
        }

        /// <summary>Aiming in while on foot: faces the camera's way, strafing.</summary>
        private Vec3? AimFacing()
        {
            if (!AimingIn || Sim.State != StateKind.Ground || GameCamera.instance == null)
            {
                return null;
            }
            Vector3 way = GameCamera.instance.transform.forward;
            way.y = 0f;
            return way.sqrMagnitude > 1e-4f ? Space.ToSim(transform.position + way.normalized * 20f) : (Vec3?)null;
        }

        // --- The camera (Patches: GameCamera.GetCameraPosition and UpdateCamera, after) -------

        private const float AimFov = 0.62f;
        private static readonly Vector3 AimOffset = new Vector3(0.55f, 0.12f, -1.5f);

        public static void AimCamera(float dt, ref Vector3 pos, Quaternion rot)
        {
            Controller c = Local;
            AimIn = Mathf.MoveTowards(AimIn, c != null && c.Active && c.AimingIn ? 1f : 0f, dt / 0.18f);
            if (AimIn <= 0f || c == null)
            {
                return;
            }
            Vector3 eye = c._vp.GetEyePoint(), to = eye + rot * AimOffset;
            if (Physics.SphereCast(eye, 0.2f, (to - eye).normalized, out RaycastHit hit, (to - eye).magnitude, PhysicsLevel.GroundMask, QueryTriggerInteraction.Ignore))
            {
                to = eye + (to - eye).normalized * hit.distance;
            }
            pos = Vector3.Lerp(pos, to, Mathf.SmoothStep(0f, 1f, AimIn));
        }

        public static void AimZoom(Camera camera, Camera sky, float fov)
        {
            if (AimIn > 0f && camera != null)
            {
                camera.fieldOfView = Mathf.Lerp(fov, fov * AimFov, Mathf.SmoothStep(0f, 1f, AimIn));
                if (sky != null)
                {
                    sky.fieldOfView = camera.fieldOfView;
                }
            }
        }

        // --- How they sit in the hands ---------------------------------------------------

        // In Valheim's attach points a bow's limbs run along Z and its arrow along X; a crossbow's bolt runs along Z, its top Y (measured over
        // the prefabs). Elden Ring's weapon bones: the bow's arrow is the left one's X, its limbs down its Y; a crossbow's bolt the right
        // one's Y (the left one's -Y), its underside X. (The baked bones' X and Z are turned round: bake_unity.py.)
        private Quaternion? BowRotation(SimPlayer p) =>
            BowHeld(p) ? _retarget.HeldRotation(_chooser.Shown, true, Vector3.right, Vector3.back, Vector3.left, Vector3.down) : (Quaternion?)null;

        private Quaternion? CrossbowRotation(SimPlayer p, bool leftHand)
        {
            ItemDrop.ItemData item = leftHand ? Left : p.Grip == Grip.TwoHandLeft ? Left : Right;
            if (!IsCrossbow(item) || leftHand && p.Grip == Grip.TwoHandLeft)
            {
                return null;
            }
            // The Hand Ballista in both hands lies along another axis of the bone (its own clips': X ahead, Y up).
            Quaternion held = _retarget.HeldRotation(_chooser.Shown, leftHand, Vector3.forward, Vector3.up, leftHand ? Vector3.down : Vector3.up, Vector3.right);
            return leftHand || _ballistaHeld <= 0f ? held
                : Quaternion.Slerp(held, _retarget.HeldRotation(_chooser.Shown, false, Vector3.forward, Vector3.up, Vector3.left, Vector3.up), _ballistaHeld);
        }

        private static bool BallistaHeld(SimPlayer p) => p != null && p.Grip != Grip.OneHand && SimPlayer.IsCrossbow(p.Weapon) && ErData.Weapons[p.Weapon].Category == 52;

        /// <summary>How far the ballista is held its own way (0..1), eased: its skill (Repeating Fire) holds it by the trigger, as a crossbow.</summary>
        private float _ballistaHeld;

        private GameObject _ballista;
        private Vector3 _ballistaSlid;

        /// <summary>After the pose: a two-handed Hand Ballista goes to the hand that holds it (Retarget.InLeftHand), by its foregrip.</summary>
        private void PlaceBallista(SimPlayer p)
        {
            GameObject held = !BallistaHeld(p) || _vis == null ? null : p.Grip == Grip.TwoHandLeft ? LeftInstance(_vis) : RightInstance(_vis);
            bool skill = p.State == StateKind.Act && p.Act.Id.IsAttack && p.Act.Id.Skill >= 0;
            _ballistaHeld = held == null ? 0f : Mathf.MoveTowards(_ballista != held ? 1f : _ballistaHeld, skill ? 0f : 1f, Time.deltaTime / 0.15f);
            if (_ballista != null && _ballista != held && _poleRest.ContainsKey(_ballista))
            {
                _ballista.transform.localPosition = _ballistaSlid;
            }
            if (held == null || !_poleRest.TryGetValue(held, out Vector3 rest) || _retarget?.LeftAttach == null)
            {
                _ballista = null;
                return;
            }
            if (_ballista != held)
            {
                _ballista = held;
                _ballistaSlid = held.transform.localPosition;
            }
            Transform at = held.transform.parent;
            Vector3 right = at.TransformPoint(rest), left = right + _retarget.LeftAttach.position - at.position;
            held.transform.position = Vector3.Lerp(at.TransformPoint(_ballistaSlid), Vector3.Lerp(right, left, _retarget.InLeftHand(_chooser.Shown)), _ballistaHeld);
        }
    }
}
