using System.Collections.Generic;
using System.Linq;
using Eldenheim.Anim;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using Input = Eldenheim.Sim.Input;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// Owns the local player while an Elden Ring-mapped weapon (or bare fists)
    /// is out: the sandbox's sim, ticked at 60 Hz inside Valheim's motion
    /// step, moves the body through PhysX and chooses the pose. Valheim keeps
    /// everything else (inventory, building, swimming, riding...).
    /// </summary>
    public partial class Controller : MonoBehaviour
    {
        public static Controller Local;
        public static Clips Clips;

        public bool Active { get; private set; }
        public SimPlayer Sim { get; private set; }
        public bool BlockingNow;
        /// <summary>The hit being judged met the raised guard, whether a shield can stop it in Valheim or not.</summary>
        internal bool Guarded { get; private set; }
        public Character LockTarget;
        public readonly List<string> Log = new List<string>();
        public string Why = "";

        private VPlayer _vp;
        private Rigidbody _body;
        private Animator _animator;
        private VisEquipment _vis;
        private readonly Bindings _bindings = new Bindings();
        private readonly PhysicsLevel _level = new PhysicsLevel();
        private readonly Combat _combat = new Combat();
        private SkillFx _fx;

        /// <summary>The weapon skills' own effects (SkillFx), made with the player's visual.</summary>
        private SkillFx Fx => _fx ?? (_fx = new SkillFx(transform, Traverse.Create(_vp).Field("m_visual").GetValue<GameObject>())
                                      { HiddenByOwner = t => _hidden.Any(h => h != null && t.IsChildOf(h.transform)) });
        private readonly Combat.Blade _rightBlade = new Combat.Blade(), _leftBlade = new Combat.Blade();
        private Steps _steps;
        private Chooser _chooser;
        private Retarget _retarget;
        private PoseOutput _pose;
        private Quaternion[] _local;
        private float _acc;
        private float _weight;
        private ItemDrop.ItemData _lastRight, _lastLeft;
        private Grip _lastGrip;
        // The grip last chosen for these hands: a portal, a chair or a redraw keeps it instead of the default.
        private ItemDrop.ItemData _chosenRight, _chosenLeft;
        private Grip _chosenGrip;
        private GameObject _lastRightInstance, _lastLeftInstance;
        private Vector3 _bladeRight, _bladeLeft;
        private Vector2 _rangeRight, _rangeLeft;
        // A paired weapon's blade lines run beside the attach points (zero for held items).
        private Vector3 _offsetRight, _offsetLeft;
        private float _radiusRight, _radiusLeft;
        private float _clock;
        private bool _recenter;
        private float _bodyY;
        // The drawn height's easing over a step (Pose), and the sim height and place it was last eased from.
        private float _stepEase, _rootY;
        private Vector3 _rootAt;
        private float _grip;
        private bool _counterSounded;
        // The body follows the sim a tick behind, interpolated, so it moves
        // evenly although 60 Hz ticks fall unevenly into 50 Hz physics steps.
        private Vector3 _tickFrom, _tickTo, _expected;
        private float _yawFrom, _yawTo;

        private static readonly AccessTools.FieldRef<CharacterAnimEvent, Vector3> HeadLookDir = AccessTools.FieldRefAccess<CharacterAnimEvent, Vector3>("m_headLookDir");
        private CharacterAnimEvent _animEvent;
        private static readonly AccessTools.FieldRef<Character, Vector3> RootMotion = AccessTools.FieldRefAccess<Character, Vector3>("m_rootMotion");
        private static readonly AccessTools.FieldRef<Character, Vector3> CurrentVel = AccessTools.FieldRefAccess<Character, Vector3>("m_currentVel");
        private static readonly AccessTools.FieldRef<Character, float> MaxAirAltitude = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static readonly AccessTools.FieldRef<Character, bool> Running = AccessTools.FieldRefAccess<Character, bool>("m_running");
        private static readonly AccessTools.FieldRef<Character, float> LastGroundTouch = AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
        private static readonly AccessTools.FieldRef<Character, float> JumpTimer = AccessTools.FieldRefAccess<Character, float>("m_jumpTimer");
        private static readonly AccessTools.FieldRef<Character, Vector3> PushForce = AccessTools.FieldRefAccess<Character, Vector3>("m_pushForce");
        private static readonly AccessTools.FieldRef<Character, bool> HasGroundContact = AccessTools.FieldRefAccess<Character, bool>("m_groundContact");
        private static readonly AccessTools.FieldRef<Character, Vector3> ContactNormal = AccessTools.FieldRefAccess<Character, Vector3>("m_groundContactNormal");
        private static readonly AccessTools.FieldRef<Character, Vector3> ContactPoint = AccessTools.FieldRefAccess<Character, Vector3>("m_groundContactPoint");
        private static readonly AccessTools.FieldRef<Character, Collider> LowestContact = AccessTools.FieldRefAccess<Character, Collider>("m_lowestContactCollider");
        private static readonly AccessTools.FieldRef<Character, bool> Sliding = AccessTools.FieldRefAccess<Character, bool>("m_sliding");
        private static readonly AccessTools.FieldRef<Character, bool> WallRunning = AccessTools.FieldRefAccess<Character, bool>("m_wallRunning");
        private Vector3 _carry;
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> RightItem = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_rightItem");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> LeftItem = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_leftItem");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightInstance = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> LeftInstance = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_leftItemInstance");
        private static readonly System.Func<PlayerController, bool, bool> TakeInput =
            AccessTools.MethodDelegate<System.Func<PlayerController, bool, bool>>(AccessTools.Method(typeof(PlayerController), "TakeInput"));
        private PlayerController _playerController;

        public static Controller For(VPlayer vp)
        {
            Controller c = vp.GetComponent<Controller>();
            if (c == null)
            {
                c = vp.gameObject.AddComponent<Controller>();
            }
            return c;
        }

        private void Awake()
        {
            _vp = GetComponent<VPlayer>();
            _body = GetComponent<Rigidbody>();
            _vis = GetComponent<VisEquipment>();
            _nview = GetComponent<ZNetView>();
            _animator = Traverse.Create(_vp).Field("m_animator").GetValue<Animator>();
            _nview?.Register<int, ZDOID, Vector3, Vector3>(LookRpc, RemoteLook);
            _nview?.Register<ZDOID, int, float, bool>(EffectRpc, RemoteEffect);
            All.Add(this);
        }

        private void OnDestroy()
        {
            _fx?.Destroy();
            HideSkillHud();
            EndCasting(true);
            All.Remove(this);
            if (Local == this)
            {
                Local = null;
            }
        }

        /// <summary>Another player's character: posed from what its owner sends (PLAN §3.7), never simulated here.</summary>
        private bool Remote => _nview != null && _nview.IsValid() && !_nview.IsOwner();

        /// <summary>Whether Eldenheim poses this character now (the local player or another player).</summary>
        public static bool Posing(Character c) => c is VPlayer && c.TryGetComponent(out Controller k) && k.Active;

        // A remote player's Humanoid holds no items: these stand in, from VisEquipment's synced hashes.
        public ItemDrop.ItemData Right => Remote ? _remoteRight : RightItem(_vp);

        /// <summary>In an attack (grounded or in the air): no equipping, sheathing or drawing.</summary>
        /// <summary>(Not reloading: the crossbow can be put away from that.)</summary>
        public bool Attacking => Active && Sim != null && (Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && !IsReloading(Sim) || Casting || Sim.AirAttackState.HasValue);

        public ItemDrop.ItemData Left => Remote ? _remoteLeft : LeftItem(_vp);

        // --- Other players ------------------------------------------------------

        private static readonly List<Controller> All = new List<Controller>();
        private static readonly int StateKey = "eh_pose".GetStableHashCode(), DataKey = "eh_data".GetStableHashCode();
        private static readonly AccessTools.FieldRef<VisEquipment, int> RightHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentRightItemHash");
        private static readonly AccessTools.FieldRef<VisEquipment, int> LeftHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentLeftItemHash");
        private static readonly AccessTools.FieldRef<VisEquipment, int> RightQuality = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentRightItemQuality");
        private static readonly AccessTools.FieldRef<VisEquipment, int> LeftQuality = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentLeftItemQuality");
        private static readonly AccessTools.FieldRef<VisEquipment, int> LeftVariant = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentLeftItemVariant");
        private ZNetView _nview;
        private byte[] _sent, _got;
        private uint _revision;
        /// <summary>The players the local one was told of, whose data is of another build.</summary>
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private ItemDrop.ItemData _remoteRight, _remoteLeft;
        private bool _sentInvincible;
        private static readonly int CoatKey = "eh_coat".GetStableHashCode(), CoatItemKey = "eh_coat_item".GetStableHashCode();
        private int _sentCoat, _sentCoatItem;
        private const string TargetKey = "eh_target", LookRpc = "EldenheimLook", EffectRpc = "EldenheimEffect";
        private static readonly int AimKey = "eh_aim".GetStableHashCode(), AimAtKey = "eh_aim_at".GetStableHashCode();
        private ZDOID _sentTarget = ZDOID.None;
        private int _sentAim;
        private Vector3 _sentAimAt;

        /// <summary>What only the owner's machine knows of (its blows' marks, Moonlight's waves): drawn here, and told to the others.</summary>
        public enum Look { Blood, BlackBurn, RedMark, PoisonBurst, Bloom, Moonlight, IgonLands, Glintblades, Worn }

        /// <summary>The local player's: draws it and tells the others. strike: a shot's, here alone.</summary>
        public static void Show(Look look, Character target, Vector3 at, Vector3 way = default, System.Func<Collider, Vector3, bool> strike = null)
        {
            if (Local == null)
            {
                return;
            }
            Local.Draw(look, target, at, way, strike);
            if (Local._nview != null && Local._nview.IsValid())
            {
                Local._nview.InvokeRPC(ZNetView.Everybody, LookRpc, (int)look, target != null ? target.GetZDOID() : ZDOID.None, at, way);
            }
        }

        private void RemoteLook(long sender, int look, ZDOID target, Vector3 at, Vector3 way)
        {
            // (Its owner drew it already.)
            if (Remote)
            {
                Draw((Look)look, Synced(target), at, way, null);
            }
        }

        /// <summary>A throw or a lingering frost or poison (Combat.OnOwned) on a creature: done by the game that owns it, as only there its body and effects can change.</summary>
        internal static void Effect(Character target, int effect, float value, bool exactly = false)
        {
            ZNetView nview = target != null ? target.GetComponent<ZNetView>() : null;
            if (nview == null || !nview.IsValid())
            {
                return;
            }
            if (nview.IsOwner())
            {
                Combat.OnOwned(target, effect, value, exactly);
            }
            else if (Local != null && Local._nview != null && Local._nview.IsValid())
            {
                Local._nview.InvokeRPC(nview.GetZDO().GetOwner(), EffectRpc, target.GetZDOID(), effect, value, exactly);
            }
        }

        private void RemoteEffect(long sender, ZDOID target, int effect, float value, bool exactly)
        {
            Character character = Synced(target);
            if (character != null && character.GetComponent<ZNetView>().IsOwner())
            {
                Combat.OnOwned(character, effect, value, exactly);
            }
        }

        private static Character Synced(ZDOID id) =>
            id.IsNone() ? null : ZNetScene.instance?.FindInstance(id)?.GetComponent<Character>();

        private void Draw(Look look, Character target, Vector3 at, Vector3 way, System.Func<Collider, Vector3, bool> strike)
        {
            switch (look)
            {
                case Look.Blood:
                    SkillFx.Visual(Combat.BloodMist, at);
                    SkillFx.Sound(at, 3f, "sfx_weapons_blood_impact");
                    break;
                case Look.BlackBurn when target != null: SkillFx.BlackBurn(target, 3f); break;
                case Look.RedMark when target != null: SkillFx.MarkRed(target, Combat.DragonboltFor); break;
                case Look.PoisonBurst: SkillFx.Visual("vfx_blob_attack", at); break;
                case Look.Bloom: SkillFx.Bloom(at, 3.4f); break;
                case Look.IgonLands: ErSounds.PlayEffect(_vp, SkillFx.IgonHit, 0f, 2.5f, at, SkillFx.IgonGain); break;
                case Look.Worn when target != null: WearTold(target, way); break;
                case Look.Glintblades: Phalanx.Make(transform, 3, 1f, () => strike, _vp); break;
                case Look.Moonlight:
                    Shot.Cut(at, way, strike, 26f, 8f, SkillFx.MoonlightCut, false, SkillFx.FrostTrail);
                    SoftFlash.Make(at + transform.forward * 0.7f, new Vector2(3f, 0.2f), new Color(1.2f, 1.9f, 3f, 0.7f), 0.2f);
                    ErSounds.PlayEffect(_vp, SkillFx.MoonWave, 0f, 2.5f);
                    break;
            }
        }

        /// <summary>The owner: the sim's pose state into the ZDO (empty while Eldenheim is off), only when it changed.</summary>
        private void Publish(bool on)
        {
            if (_nview == null || !_nview.IsValid() || !_nview.IsOwner())
            {
                return;
            }
            ZDO zdo = _nview.GetZDO();
            // Valheim's own flag for other clients' IsDodgeInvincible: an attack they
            // judge (their creatures, their hits) then meets the roll's i-frames and
            // sends the perfect dodge (HitWhileDodging), whose effects are networked.
            bool invincible = on && Sim != null && Sim.Invincible();
            if (invincible != _sentInvincible)
            {
                _sentInvincible = invincible;
                zdo.Set(ZDOVars.s_dodgeinv, invincible);
            }
            // The weapon's coat (its flames, sparks or glow), for other clients and replays to draw it too.
            (Combat.Element worn, ItemDrop.ItemData wears) = WeaponCoat();
            int coat = on ? (int)worn : 0;
            int coatItem = coat != 0 && wears?.m_dropPrefab != null ? wears.m_dropPrefab.name.GetStableHashCode() : 0;
            if (coat != _sentCoat || coatItem != _sentCoatItem)
            {
                _sentCoat = coat;
                _sentCoatItem = coatItem;
                zdo.Set(CoatKey, coat);
                zdo.Set(CoatItemKey, coatItem);
            }
            PublishLook(zdo, on);
            // What a skill is aimed at, for the others to draw its shots and strikes there: the locked target, else how far up the owner looks.
            ZDOID target = on && LockTarget != null ? LockTarget.GetZDOID() : ZDOID.None;
            if (target != _sentTarget)
            {
                _sentTarget = target;
                zdo.Set(TargetKey, target);
            }
            if (on && Sim != null && Sim.State == StateKind.Act && (SimPlayer.IsSkill(Sim.Act.Id) || SimPlayer.IsCast(Sim.Act.Id)))
            {
                int aim = Mathf.RoundToInt(Mathf.Asin(Mathf.Clamp(_vp.GetLookDir().y, -1f, 1f)) * Mathf.Rad2Deg);
                if (aim != _sentAim)
                {
                    _sentAim = aim;
                    zdo.Set(AimKey, aim);
                }
                // A spell's shots go to the crosshair's point: drawn along the owner's look alone, they passed beside whom they struck.
                Vector3 at = !Casting ? _sentAimAt : LockTarget != null ? Vector3.zero : V(((Fx.IStage)this).Aim(V(_vp.GetEyePoint())));
                if ((at - _sentAimAt).sqrMagnitude > 0.01f)
                {
                    _sentAimAt = at;
                    zdo.Set(AimAtKey, at);
                }
            }
            byte[] now = on && Sim != null ? PoseState.Write(Sim) : System.Array.Empty<byte>();
            if (_sent != null && now.SequenceEqual(_sent))
            {
                return;
            }
            _sent = now;
            zdo.Set(StateKey, now);
            zdo.Set(DataKey, Plugin.DataHash);
        }

        /// <summary>
        /// Another player with Eldenheim on: a stand-in sim filled from its ZDO
        /// (frames moved on between updates) drives the same chooser and
        /// retarget as the local player's. Footsteps and effects arrive
        /// through Valheim's own networking.
        /// </summary>
        /// <summary>The body's capsule when crouched (Valheim's stays its full 1.85 m): under a 1 m gap, a building piece's half height (the head is drawn to 1.2 m).</summary>
        private const float CrouchHeight = 0.98f;
        /// <summary>How tall blows find a crouched body: a draugr's swing, a line 1.2 m up, still meets it.</summary>
        private const float CrouchHitHeight = 1.3f;
        private CapsuleCollider _capsule;
        /// <summary>While the body's capsule is low: what blows meet instead, touching nothing itself.</summary>
        private CapsuleCollider _hitCapsule;
        private float _standHeight;
        private Vector3 _standCentre;
        private static readonly Collider[] Overhead = new Collider[16];

        /// <summary>Crouched under something too low to stand up.</summary>
        public bool LowCeiling { get; private set; }

        /// <summary>
        /// The body is low while crouched or rolling, whoever moves it (Eldenheim or Valheim) and for other
        /// players too (a creature's blows are judged on its owner's machine), until there is room to stand.
        /// Blows find it a little taller crouched, and at its full height in a roll (whose i-frames are its defence). In Raptor of the
        /// Mists' crouch they find it as high as the head is drawn, down to the crouched height; in a cast, as low and as high as its pose reaches (CastBody).
        /// </summary>
        private void FitCapsule()
        {
            if (_capsule == null)
            {
                _capsule = GetComponent<CapsuleCollider>();
                _standHeight = _capsule.height;
                _standCentre = _capsule.center;
                var hit = new GameObject("EldenheimHitbox");
                hit.transform.SetParent(transform, false);
                _hitCapsule = hit.AddComponent<CapsuleCollider>();
                _hitCapsule.radius = _capsule.radius;
                _hitCapsule.excludeLayers = ~0;
                _hitCapsule.enabled = false;
            }
            bool low = _capsule.height < _standHeight;
            LowCeiling = low && !_vp.IsDead() && !RoomToStand();
            bool crouched = LowCeiling || Settings.On && (Remote && Active ? Sim.Crouching : _vp.IsCrouching());
            bool rolling = Settings.On && (Active ? Sim != null && Sim.State == StateKind.Act && Sim.Act.Id.IsRollLike : _vp.InDodge());
            bool raptor = Settings.On && Active && Sim != null && InRaptor();
            float from = 0f, to = _standHeight;
            bool cast = Settings.On && Active && CastBody.Fit(Sim, _reachLow, _reachHigh, _standHeight, CrouchHeight, out from, out to);
            low = crouched || rolling || raptor || cast && from <= 0f;
            Stand(_capsule, low ? CrouchHeight : _standHeight);
            Stand(_hitCapsule, cast ? to - from : crouched ? CrouchHitHeight : raptor ? Mathf.Clamp(HeadHeight() + HeadTop, CrouchHitHeight, _standHeight) : _standHeight);
            _hitCapsule.center += Vector3.up * from;
            _hitCapsule.gameObject.layer = gameObject.layer;
            _hitCapsule.enabled = low || cast;
            _level.Low = low;
            if (Sim != null)
            {
                Sim.LowCeiling = LowCeiling && !Remote;
            }
        }

        /// <summary>The head bone's way to the top of the body's capsule, standing (m). ESTIMATED.</summary>
        private const float HeadTop = 0.25f;
        private Transform _head;

        /// <summary>The drawn head over the feet (m); as if standing without a pose.</summary>
        private float HeadHeight()
        {
            if (_head == null)
            {
                _head = _retarget?.Bones.Find(t => t != null && t.name == "Head");
            }
            return _head != null ? _head.position.y - transform.position.y : _standHeight;
        }

        /// <summary>From where to where the drawn body reached over its feet in this cast, last frame (m).</summary>
        private float _reachLow, _reachHigh = float.MaxValue;

        private static readonly (string Bone, float Thick)[] BodyParts =
        {
            ("Neck", CastBody.Neck), ("Pelvis", CastBody.Hips), ("L_Calf", CastBody.Knee), ("R_Calf", CastBody.Knee),
            ("L_Foot", CastBody.Ankle), ("R_Foot", CastBody.Ankle), ("L_Toe0", CastBody.Toe), ("R_Toe0", CastBody.Toe),
        };

        /// <summary>Measured as the pose is written: Valheim's own animation has the bones again by the next physics step.</summary>
        private void Reach()
        {
            (_reachLow, _reachHigh) = (0f, float.MaxValue);
            if (!Active || !CastBody.Shapes(Sim) || _retarget == null || !_retarget.ByName.TryGetValue("Head", out Transform head))
            {
                return;
            }
            float feet = transform.position.y, middle = head.position.y + head.up.y * CastBody.HeadMiddle - feet;
            (_reachLow, _reachHigh) = (middle - CastBody.Head, middle + CastBody.Head);
            foreach ((string bone, float thick) in BodyParts)
            {
                if (_retarget.ByName.TryGetValue(bone, out Transform t))
                {
                    _reachLow = Mathf.Min(_reachLow, t.position.y - feet - thick);
                    _reachHigh = Mathf.Max(_reachHigh, t.position.y - feet + thick);
                }
            }
        }

        /// <summary>A capsule of this height, its foot where the standing body's is.</summary>
        private void Stand(CapsuleCollider capsule, float height)
        {
            capsule.height = height;
            capsule.center = _standCentre - Vector3.up * ((_standHeight - height) * 0.5f);
        }

        private bool RoomToStand()
        {
            float radius = _capsule.radius - 0.05f, foot = _standCentre.y - _standHeight * 0.5f;
            Vector3 at = transform.position;
            int n = Physics.OverlapCapsuleNonAlloc(at + Vector3.up * (foot + CrouchHeight), at + Vector3.up * (foot + _standHeight - radius), radius,
                                                   Overhead, PhysicsLevel.GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (Overhead[i].attachedRigidbody != _body)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Test harness (hitbox): the capsule, and the pose's head over the feet.</summary>
        public string CapsuleStatus()
        {
            Transform head = _retarget?.Bones.Find(t => t.name == "Head");
            return $"capsule {_capsule.height:0.00} centre {_capsule.center.y:0.00} radius {_capsule.radius:0.00}, stands {_standHeight:0.00} at {_standCentre.y:0.00}; "
                 + $"head bone {(head != null ? head.position.y - transform.position.y : 0f):0.00}; low ceiling {LowCeiling}, crouching {_vp.IsCrouching()}; a level ray from ahead meets it at "
                 + string.Join(" ", new[] { 0.3f, 0.6f, 0.9f, 1.1f, 1.4f, 1.7f }.Where(h => (_hitCapsule.enabled ? _hitCapsule : _capsule).Raycast(new Ray(transform.position + transform.forward * 3f + Vector3.up * h, -transform.forward), out _, 5f)));
        }

        private void FixedUpdate()
        {
            FitCapsule();
            if (!Remote)
            {
                return;
            }
            float dt = Time.fixedDeltaTime;
            ZDO zdo = _nview.GetZDO();
            bool fresh = false;
            if (zdo.DataRevision != _revision)
            {
                _revision = zdo.DataRevision;
                byte[] got = zdo.GetByteArray(StateKey);
                if (got != null && (_got == null || !got.SequenceEqual(_got)))
                {
                    _got = got;
                    fresh = true;
                }
            }
            RemoteParries(zdo);
            int theirs = zdo.GetInt(DataKey);
            // (Not while this one's own data is still being made.)
            if (theirs != 0 && Plugin.DataHash != 0 && theirs != Plugin.DataHash && MessageHud.instance != null && Warned.Add(_vp.GetPlayerName()))
            {
                string warning = $"{_vp.GetPlayerName()} has a different version of Eldenheim or Elden Ring. You see each other with Valheim's animations.";
                MessageHud.instance.ShowMessage(MessageHud.MessageType.Center, warning);
                Plugin.Report(warning);
            }
            bool on = Clips != null && ErData.Loaded && Plugin.DataHash != 0 && theirs == Plugin.DataHash
                      && _got != null && _got.Length > 1 && !_vp.IsDead()
                      && _animator != null && _animator.isInitialized && _animator.avatar != null && _animator.avatar.isValid;
            if (on)
            {
                if (Sim == null)
                {
                    Sim = new SimPlayer(new Vec3(0f, 0f, 0f));
                }
                if (fresh || !Active)
                {
                    StateKind wasState = Sim.State;
                    ActionId wasAct = Sim.Act.Id;
                    float wasF = Sim.Act.F, wasAirF = Sim.AirAttackState?.F ?? -1f;
                    on = PoseState.Read(_got, Sim);
                    // A late update would step the frame back (moved on here meanwhile), which reads as a new swing: hold it.
                    if (on && Sim.State == wasState && Sim.Act.Id == wasAct && Sim.Act.F < wasF && wasF - Sim.Act.F < 3f)
                    {
                        Sim.Act.F = wasF;
                    }
                    if (on && Sim.AirAttackState is AirAttack air && air.F < wasAirF && wasAirF - air.F < 3f)
                    {
                        air.F = wasAirF;
                        Sim.AirAttackState = air;
                    }
                }
                else
                {
                    PoseState.Advance(Sim, dt);
                }
            }
            if (on && !Active)
            {
                Active = true;
                BuildPose();
            }
            else if (!on && Active)
            {
                Active = false;
                _combat.StopTrails();
                _fx?.End();
                EndCasting();
                RestoreHandVisuals();
                RestorePoles();
            }
            if (!Active)
            {
                FadeOutPose(dt);
                return;
            }
            _clock += dt;
            // Where the synced transform is: a two-handed window's trail goes to the hand nearer its sweep.
            Vec3 at = Space.ToSim(transform.position), went = (at - Sim.Pos) * (1f / dt);
            went = new Vec3(went.X, 0f, went.Z);
            // How it walks in a stance isn't sent: from how the body moves (a leap: teleported).
            Sim.StanceWalk = Sim.State == StateKind.Act && SimPlayer.Walking(Sim.Act) && went.Length() < 12f
                ? Sim.StanceWalk + (went - Sim.StanceWalk) * (1f - Mathf.Exp(-dt / 0.1f)) : Vec3.Zero;
            Sim.Pos = at;
            Sim.Yaw = Space.YawToSim(transform.eulerAngles.y);
            _remoteRight = RemoteItem(_remoteRight, RightHash(_vis), RightQuality(_vis), 0);
            _remoteLeft = RemoteItem(_remoteLeft, LeftHash(_vis), LeftQuality(_vis), LeftVariant(_vis));
            HandVisuals(Sim);
            SkillWind(Sim);
            TrackBlades();
            Fx.Bind(_retarget?.Bones, _retarget?.RightAttach, _retarget?.LeftAttach, _retarget?.Hips, PhantomPose);
            // The owner's coat, on whichever held item it published (none if that item is no longer held).
            int coatHash = zdo.GetInt(CoatItemKey);
            Fx.CoatItem = coatHash == 0 ? null : coatHash == RightHash(_vis) ? _remoteRight : coatHash == LeftHash(_vis) ? _remoteLeft : null;
            Fx.Coat = coatHash != 0 && Fx.CoatItem == null ? Combat.Element.None : (Combat.Element)zdo.GetInt(CoatKey);
            Fx.Dry = zdo.GetBool(DryKey);
            Fx.Target = Synced(zdo.GetZDOID(TargetKey));
            Fx.Update(Sim, _rightBlade, _leftBlade, false, null, null, Quaternion.Euler(-zdo.GetInt(AimKey), 0f, 0f) * Vector3.forward);
            _combat.RemoteTrails(_vp, Sim, _rightBlade, _leftBlade);
            RemoteSounds();
            RangedSounds();
            // Nothing reads a remote's event log.
            Log.Clear();
        }

        private static ItemDrop.ItemData RemoteItem(ItemDrop.ItemData had, int hash, int quality, int variant)
        {
            if (hash == 0 || ObjectDB.instance == null)
            {
                return null;
            }
            if (had != null && had.m_dropPrefab != null && had.m_dropPrefab.name.GetStableHashCode() == hash && had.m_quality == quality && had.m_variant == variant)
            {
                return had;
            }
            GameObject prefab = ObjectDB.instance.GetItemPrefab(hash);
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            if (drop == null)
            {
                return null;
            }
            ItemDrop.ItemData item = drop.m_itemData.Clone();
            item.m_dropPrefab = prefab;
            item.m_quality = quality;
            item.m_variant = variant;
            return item;
        }

        // --- When Eldenheim owns the player -------------------------------------

        private static int Weapon(string name) => System.Array.FindIndex(ErData.Weapons, w => w.Name == name);

        /// <summary>The ER class whose moveset the item uses.</summary>
        internal static string MovesetClass(ItemDrop.ItemData item) => ClassOf(item, IsTwoHanded(item), Hands.IsPair(item));

        private static bool IsTwoHanded(ItemDrop.ItemData item) => item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon;

        /// <summary>Whether Eldenheim plays this Valheim weapon.</summary>
        // (Weapons only: armour and food carry Valheim's default skill type, Swords.)
        public static bool Playable(ItemDrop.ItemData item) =>
            item != null && item.IsWeapon() && ClassOf(item, IsTwoHanded(item), Hands.IsPair(item)) is string name && (ErData.Weapons == null || Weapon(name) >= 0);

        /// <summary>
        /// The ER class a Valheim weapon plays as, or null: the F1 menu's
        /// choice for its type (Weapons). ER's greatswords share an animation
        /// category but differ by style (Claymore 125, Inseparable Sword 128);
        /// the sandbox's "Greatsword" is the colossal swords.
        /// </summary>
        private static string ClassOf(ItemDrop.ItemData item, bool twoHanded, bool dual) =>
            // Valheim files torches under clubs; ER has its own torch moveset.
            item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch ? "Torch"
            // (Struck with only while there is no spell to cast: Player.Casts.)
            : Catalysts.Of(item) is Catalysts.Kind kind ? kind.Staff ? "Staff" : "Seal"
            : MovesetKey(item, twoHanded, dual) is string key
                ? (Settings.PerWeaponMovesets.Value && Settings.ItemChoice(item, Settings.ItemMoveset) is string own && Settings.ClassesFor(key).Contains(own)
                    && ManagerRules.MovesetAllowed(key, own)
                    ? Settings.DataClass(own) : (Settings.MovesetChoice(key) == Settings.ClassDefault ? Settings.DataClass(UniqueMoveset(item, key)) : null) ?? Settings.ClassFor(key))
                : null;

        /// <summary>The weapons whose moveset is one of these by default (their type's otherwise), as UniqueSkills: Valheim's, and Therzie's Warfare's ("_TW").</summary>
        private static readonly Dictionary<string, string> UniqueMovesets = new Dictionary<string, string>
        {
            { "SledgeDemolisher", "Giant-Crusher" }, { "SledgeGold", "Giant-Crusher" }, { "SledgeGold_BloodLightning", "Giant-Crusher" }, { "SledgeGold_FrostFire", "Giant-Crusher" },
            // A blade on each side of the handle.
            { "AxeDvergr_TW", "Warped Axe" }, { "AxeJotunBane", "Warped Axe" },
            // The two curved pairs.
            { "DualSwordBlackmetal_TW", "Scimitar" }, { "DualSwordFlametal_TW", "Scimitar" },
        };

        /// <summary>The same for whole classes of Warfare's, by how their prefabs' names start (its claymores and atgeirs have their type's).</summary>
        private static readonly (string Prefix, string Moveset)[] WarfareMovesets =
        {
            ("Bastard", "Knight's Greatsword"), ("Lance", "Lance"), ("Warpike", "Guardian's Swordspear"), ("Trident", "Spear of the Impaler"),
            ("Battlehammer", "Crescent Moon Axe"),
        };

        /// <summary>The weapon's own default moveset (a menu name), if it has one and the server allows it.</summary>
        internal static string UniqueMoveset(ItemDrop.ItemData item, string key) =>
            item?.m_dropPrefab != null && (UniqueMovesets.TryGetValue(item.m_dropPrefab.name, out string unique)
                || (unique = key == "OneHandedClubs" && Hands.IsPair(item) ? "Mace"
                    : key == "Bows" && item.m_dropPrefab.name.StartsWith("Greatbow") ? "Greatbow"
                    : WarfareMovesets.FirstOrDefault(m => item.m_dropPrefab.name.StartsWith(m.Prefix) && item.m_dropPrefab.name.EndsWith("_TW")).Moveset) != null)
            && ManagerRules.MovesetAllowed(key, unique) ? unique : null;

        /// <summary>The F1 Movesets (and Weapon Skills) entry for a Valheim weapon, or null (torches, tools...).</summary>
        private static string MovesetKey(ItemDrop.ItemData item, bool twoHanded, bool dual)
        {
            if (item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch)
            {
                return null;
            }
            switch (item.m_shared.m_skillType)
            {
                case Skills.SkillType.Swords: return dual ? "PairedSwords" : twoHanded ? "TwoHandedSwords" : "OneHandedSwords";
                case Skills.SkillType.Knives: return "Knives";
                case Skills.SkillType.Clubs: return twoHanded && !dual ? "TwoHandedClubs" : "OneHandedClubs";
                // (As dual maces: a power stance of the one-handed.)
                case Skills.SkillType.Axes: return twoHanded && !dual ? "TwoHandedAxes" : "OneHandedAxes";
                case Skills.SkillType.Polearms: return "Polearms";
                case Skills.SkillType.Spears: return "Spears";
                // (The grappling hook is of a bow's type too, and neither of these.)
                case Skills.SkillType.Bows: return IsBow(item) ? "Bows" : null;
                case Skills.SkillType.Crossbows: return IsCrossbow(item) ? "Crossbows" : null;
                // Knuckles and claws (bare hands stay Fist).
                case Skills.SkillType.Unarmed: return "Knuckles";
                default:
                    int skill = (int)item.m_shared.m_skillType;
                    return skill == ScytheSkill ? "Scythes" : skill == ThrowingSkill ? "ThrowingAxes" : null;
            }
        }

        // Other mods' own skills (Therzie's Warfare, through SkillManager): the type is |stable hash of the skill's name|.
        internal static readonly int ScytheSkill = System.Math.Abs("Scythes".GetStableHashCode()), ThrowingSkill = System.Math.Abs("Throwing".GetStableHashCode());

        /// <summary>
        /// ER classes whose two hands don't share a handle: the fists (category
        /// 42), the hand-to-hand arts (55) and the throwing blades (53, a blade in each hand).
        /// </summary>
        public static bool Handless(int weapon) =>
            weapon == ErData.FIST || weapon >= 0 && weapon < ErData.Weapons.Length && ErData.Weapons[weapon].Category is byte c && (c == 42 || c == 55 || c == 53);

        /// <summary>The ER right weapon, left armament and grip for what Valheim has equipped, or false.</summary>
        public static bool Map(ItemDrop.ItemData right, ItemDrop.ItemData left, out int weapon, out int leftHand, out Grip grip)
        {
            weapon = ErData.FIST;
            leftHand = ErData.FIST;
            grip = Grip.OneHand;
            if (left != null)
            {
                switch (left.m_shared.m_itemType)
                {
                    case ItemDrop.ItemData.ItemType.Shield:
                        leftHand = ErData.SHIELD;
                        break;
                    case ItemDrop.ItemData.ItemType.Torch:
                        leftHand = ErData.TORCH;
                        break;
                    case ItemDrop.ItemData.ItemType.Bow when IsBow(left) && right == null:
                        // In the left hand, as Valheim holds it, and drawn with the right.
                        leftHand = ClassOf(left, false, false) is string bow ? Weapon(bow) : -1;
                        grip = Grip.TwoHandLeft;
                        return leftHand >= 0;
                    case ItemDrop.ItemData.ItemType.Bow when IsCrossbow(left):
                    case ItemDrop.ItemData.ItemType.OneHandedWeapon:
                    case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
                        string leftClass = Hands.IsHandWeapon(left) ? ClassOf(left, IsTwoHanded(left), false) : null;
                        leftHand = leftClass != null ? Weapon(leftClass) : -1;
                        if (leftHand < 0)
                        {
                            return false;
                        }
                        break;
                    default:
                        return false;
                }
            }
            if (right == null)
            {
                // Both hands empty: the BareHands choice (Fist, or a hand-to-hand art, held in both hands as knuckles are).
                int bare = left == null ? Weapon(Settings.ClassFor("BareHands") ?? "Fist") : -1;
                if (bare >= 0 && bare != ErData.FIST)
                {
                    weapon = bare;
                    grip = Handless(bare) ? Grip.TwoHandRight : Grip.OneHand;
                }
                return true;
            }
            bool twoHanded = IsTwoHanded(right);
            bool pair = Hands.IsPair(right);
            string name = ClassOf(right, twoHanded, pair);
            weapon = name != null ? Weapon(name) : -1;
            if (weapon < 0)
            {
                return false;
            }
            if (pair && right.m_shared.m_skillType == Skills.SkillType.Unarmed)
            {
                // Knuckles and claws: one item on both hands, held two-handed.
                leftHand = ErData.FIST;
                grip = Grip.TwoHandRight;
            }
            else if (pair)
            {
                // Skoll and Hati, the dual axes: one item, a weapon in each hand,
                // so the power stance (ER's two-handed grip would bring both
                // hands onto one handle).
                leftHand = weapon;
            }
            else if ((twoHanded || IsCrossbow(right)) && left == null)
            {
                // A Valheim two-hander starts in both hands; with an off-hand it is held in one.
                grip = Grip.TwoHandRight;
            }
            return true;
        }

        private static bool Throwing(ItemDrop.ItemData item) => (int?)item?.m_shared.m_skillType == ThrowingSkill;

        private bool Wanted(out string why)
        {
            why = "";
            if (!Settings.On || Clips == null || !ErData.Loaded)
            {
                why = "disabled or no data";
                return false;
            }
            if (_animator == null || !_animator.isInitialized || _animator.avatar == null || !_animator.avatar.isValid)
            {
                // The retarget reads the skeleton's bind pose: wait for it.
                why = "animator not ready";
                return false;
            }
            if (_vp.IsDead() || _vp.IsAttached() || _vp.InIntro() || _vp.IsDebugFlying() || _vp.IsTeleporting() || _vp.InPlaceMode())
            {
                why = "busy";
                return false;
            }
            if (Swimming())
            {
                why = "swimming";
                return false;
            }
            if (GrapplingPoint.m_localGrappler != null)
            {
                why = "grappling";
                return false;
            }
            if (ValheimMoves() is string valheim)
            {
                why = valheim;
                return false;
            }
            if (Settings.ValheimEmptyHanded.Value && Right == null && Left == null)
            {
                why = "empty hands (ValheimEmptyHanded)";
                return false;
            }
            if (!Settings.WarfareThrowing.Value && (Throwing(Right) || Throwing(Left)))
            {
                why = "a throwing weapon (WarfareThrowing)";
                return false;
            }
            if (!Map(Right, Left, out _, out _, out _))
            {
                why = "not an Elden Ring weapon";
                return false;
            }
            return true;
        }

        /// <summary>
        /// A sim set up for Valheim: its fall damage and stamina rules, guard
        /// while sprinting, the power-stance crouch attack. Turning is the
        /// sandbox's (on a dime).
        /// </summary>
        private SimPlayer NewSim(Vec3 pos, float yaw) => new SimPlayer(pos)
        {
            Yaw = yaw,
            GuardWhileSprinting = true,
            ExternalFallDamage = true,
            PairedCrouchAttack = true,
            CanAfford = CanAfford,
            CanCast = CanCast,
            CanAffordAir = CanAffordAir,
            SkillPaid = SkillPaid,
            // Valheim's fall damage passes 50 (of its 100 cap) beyond 12 m.
            HeavyLandingFall = 12f,
            EarlyRollAttacks = true,
            QueueCrouch = true,
            NoAirJumpBuffer = true,
            JumpAttackChains = true,
            NoFlinch = true,
            MinLandingFall = 1.5f,
            // Below Valheim's own fall-damage height (Character.c_MinFallHeight), a drop doesn't stop a run.
            StopLandingFall = 4f,
            StepDown = 0.6f,
            LightLandings = true,
            JumpTurnFrames = 6f,
            NoAirAttackBuffer = true,
            LandFollowUps = true,
            LandInPlace = true,
            ResumeAirAttacks = true,
            FallAttacks = true,
            AttacksOffLedges = true,
            ReverseBackstepFrames = 4f,
            BackstepAttackTurn = 1800f,
        };

        private void Enter()
        {
            Active = true;
            // Valheim's last attack isn't the player's any more: other mods go on moving the body by it (Warfare's dual maces' slam).
            Combat.CurrentAttack(_vp)?.Stop();
            Combat.CurrentAttack(_vp) = null;
            Sim = NewSim(Space.ToSim(_body.position), Space.YawToSim(transform.eulerAngles.y));
            // On at the speed Valheim was moving (out of the water, say), not from a standstill.
            Vector3 moving = _body.linearVelocity;
            Sim.Speed = Mathf.Min(new Vector3(moving.x, 0f, moving.z).magnitude, ErData.SPRINT_SPEED);
            _level.Self = _body;
            _carry = Vector3.zero;
            // Wading out of deep water, or drawing a weapon while running on Valheim's movement
            // (ValheimEmptyHanded), with the run key down sprints on (a held key sprints, it never dodges).
            if (_vp.InWater() || _vp.IsRunning())
            {
                _bindings.IgnoreHeld(Settings.SeparateSprint.Value ? "Sprint" : "Dodge");
                if (_vp.IsRunning())
                {
                    Sim.SprintOn();
                }
            }
            else
            {
                _bindings.IgnoreHeld();
            }
            _acc = 0f;
            _tickFrom = _tickTo = _expected = _body.position;
            _groundY = _body.position.y;
            _yawFrom = _yawTo = transform.eulerAngles.y;
            // The rig first: the blade's axis is measured on its attach point.
            BuildPose();
            SyncEquipment(force: true);
            _steps?.Silence();
        }

        /// <summary>The HUD's skill name and symbol hidden (Eldenheim off, or the player gone).</summary>
        private void HideSkillHud()
        {
            if (Local == this && _skillLabel != null)
            {
                _skillLabel.gameObject.SetActive(false);
            }
            if (Local == this && _skillIcon != null)
            {
                _skillIcon.gameObject.SetActive(false);
            }
        }

        private static readonly System.Reflection.MethodInfo SetCrouch = AccessTools.Method(typeof(VPlayer), "SetCrouch");

        private void Exit()
        {
            Active = false;
            if (LowCeiling)
            {
                // Valheim's own crouch goes on (Patches.SetCrouch keeps it while there is no room).
                SetCrouch?.Invoke(_vp, new object[] { true });
            }
            HideSkillHud();
            EndCasting();
            _body.useGravity = true;
            // Valheim's own motion (swimming, say) carries on at the speed the body had, not its own stale one.
            Vector3 moving = _body.linearVelocity;
            CurrentVel(_vp) = new Vector3(moving.x, 0f, moving.z);
            _combat.StopTrails();
            // A skill cut off here leaves nothing behind: a Blinkbolt's hidden body and its passing through creatures, the
            // left hand's copy, the coats on the blades.
            _fx?.End();
            _level.Ghost = false;
            _body.excludeLayers = 0;
            Hitboxes.Begin();
            Hitboxes.End();
            _vis?.SetWeaponTrails(false);
            RestoreHandVisuals();
            RestorePoles();
            LockTarget = null;
            Publish(false);
        }

        private void BuildPose()
        {
            if (_pose != null || Clips == null)
            {
                return;
            }
            // The body itself: skinned gear (knuckles, armour) shares its bone list
            // but not its bind pose, so "most bones" can pick the wrong mesh.
            SkinnedMeshRenderer body = _vis != null ? _vis.m_bodyModel : null;
            if (body == null)
            {
                GameObject visual = Traverse.Create(_vp).Field("m_visual").GetValue<GameObject>();
                body = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(s => s.bones.Length).First();
            }
            _retarget = new Retarget(Clips, transform, body);
            _named.Clear();
            var driven = new List<Transform>(_retarget.Bones);
            if (_retarget.RightAttach != null)
            {
                driven.Add(_retarget.RightAttach);
            }
            if (_retarget.LeftAttach != null)
            {
                driven.Add(_retarget.LeftAttach);
            }
            _pose = new PoseOutput(driven, _retarget.Hips, body, _retarget.Bones.Count, transform);
            _chooser = new Chooser(Clips);
            _steps = new Steps(_vp, Clips);
            _local = new Quaternion[_retarget.Bones.Count];
            Plugin.Trace("pose: " + _retarget.Report);
        }

        /// <summary>
        /// Valheim's equipment → the sim's hands. A change of what a hand holds
        /// (equipping, sheathing, drawing) plays ER's swap for that hand: the
        /// right hand's if the right item changed, else the left's. The new
        /// item shows from the swap's change-over frame.
        /// </summary>
        private void SyncEquipment(bool force)
        {
            ItemDrop.ItemData right = Right, left = Left;
            if (!force && right == _lastRight && left == _lastLeft && Settings.MovesetVersion == _lastMovesets)
            {
                return;
            }
            bool rightChanged = right != _lastRight, settingChanged = Settings.MovesetVersion != _lastMovesets;
            _lastMovesets = Settings.MovesetVersion;
            _lastRight = right;
            _lastLeft = left;
            _lastGrip = (Grip)255;
            if (!Map(right, left, out int weapon, out int leftHand, out Grip grip))
            {
                return;
            }
            if ((right != null || left != null) && right == _chosenRight && left == _chosenLeft)
            {
                grip = _chosenGrip;
            }
            bool animate = !force && !settingChanged && !_syncInstantly && Sim.State != StateKind.Dead
                           && (weapon != Sim.Weapon || leftHand != Sim.Left || grip != Sim.Grip);
            _syncInstantly = false;
            if (animate)
            {
                Sim.SwapState = new Swap
                {
                    Kind = rightChanged ? SwapKind.NextWeapon : SwapKind.NextLeft,
                    F = 0f, Grip = grip, Weapon = weapon, Left = leftHand, Applied = false,
                };
                _swapTo = new Vector3Int(weapon, leftHand, (int)grip);
                _swapping = true;
                Log.Add($"swap: {Sim.SwapState.Value.Kind} to {ErData.Weapons[weapon].Name}/{ErData.Weapons[leftHand].Name} {grip}");
                return;
            }
            _swapping = false;
            Sim.SwapState = null;
            Sim.Weapon = weapon;
            Sim.Left = leftHand;
            Sim.Grip = grip;
        }

        private bool _syncInstantly, _swapping;
        private Vector3Int _swapTo;

        /// <summary>The next equipment change applies at once, with no swap (a thrown spear leaving the hand).</summary>
        public void SyncInstantly() => _syncInstantly = true;

        /// <summary>A swap of ours that was cut short (a hit cancels swaps) still lands its new hands.</summary>
        private void FinishSwap()
        {
            if (!_swapping || Sim.SwapState.HasValue)
            {
                return;
            }
            _swapping = false;
            Sim.Weapon = _swapTo.x;
            Sim.Left = _swapTo.y;
            Sim.Grip = (Grip)_swapTo.z;
        }

        /// <summary>Which hand's new item is still waiting for the swap's change-over frame (null: none).</summary>
        private SwapKind? SwapHiding()
        {
            if (_swapping && Sim.SwapState is Swap swap && !swap.Applied)
            {
                return swap.Kind;
            }
            return null;
        }

        private void FlushSwingLog()
        {
            if (_combat.SwingLog != null)
            {
                Log.Add(_combat.SwingLog);
                _combat.SwingLog = null;
            }
        }

        /// <summary>
        /// The held item's blade direction in the attach point's space (its
        /// longest extent, away from the grip), and how far along it the
        /// item reaches (from, to), in metres.
        /// </summary>
        /// <summary>
        /// One hand's blade of a skinned paired weapon: the vertices of the
        /// posed mesh nearer this hand than the other, in this hand's attach
        /// space; the axis points to its far end (the head).
        /// </summary>
        private struct SkinnedPair
        {
            public Vector3 AxisRight, AxisLeft, OffsetRight, OffsetLeft;
            public Vector2 RangeRight, RangeLeft;
            public float RadiusRight, RadiusLeft;
        }

        private static readonly Dictionary<string, SkinnedPair> SkinnedCache = new Dictionary<string, SkinnedPair>();

        /// <summary>The skinned item's vertices as posed now, in world space.</summary>
        private static List<Vector3> BakeSkinned(GameObject instance)
        {
            var world = new List<Vector3>();
            foreach (SkinnedMeshRenderer smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                foreach (Vector3 v in baked.vertices)
                {
                    world.Add(smr.transform.TransformPoint(v));
                }
                Object.Destroy(baked);
            }
            return world;
        }

        /// <summary>
        /// A blade along points in an attach's space: the axis points to their
        /// far end (the head), on a line through their middle (offset from the
        /// attach point, square to the axis).
        /// </summary>
        private static Vector3 FitBlade(List<Vector3> points, out Vector3 offset, out Vector2 range, out float radius)
        {
            offset = Vector3.zero;
            range = Vector2.zero;
            radius = 0f;
            if (points.Count == 0)
            {
                return Vector3.zero;
            }
            float far = points.Max(v => v.magnitude);
            Vector3 sum = Vector3.zero;
            foreach (Vector3 v in points.Where(v => v.magnitude >= far * 0.6f))
            {
                sum += v;
            }
            Vector3 axis = sum.normalized;
            Vector3 middle = Vector3.zero;
            foreach (Vector3 v in points)
            {
                middle += v;
            }
            middle /= points.Count;
            offset = middle - axis * Vector3.Dot(middle, axis);
            float reach = points.Max(v => Vector3.Dot(v, axis));
            float widest = 0f;
            foreach (Vector3 v in points)
            {
                float along = Vector3.Dot(v, axis);
                if (along >= reach * 0.6f)
                {
                    widest = Mathf.Max(widest, (v - offset - axis * along).magnitude);
                }
            }
            range = new Vector2(reach * 0.3f, reach);
            radius = widest + 0.02f;
            return axis;
        }

        /// <summary>
        /// Just over the widest the item gets around its axis in its far 40%
        /// (the head or point): its vertices where the mesh is readable, else
        /// its box's corners.
        /// </summary>
        private static float HeadRadius(Transform attach, Vector3 axis, float far)
        {
            float widest = 0f;
            foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }
                IEnumerable<Vector3> points = mesh.isReadable ? mesh.vertices : Corners(mesh.bounds);
                foreach (Vector3 v in points)
                {
                    Vector3 local = attach.InverseTransformPoint(mf.transform.TransformPoint(v));
                    float along = Vector3.Dot(local, axis);
                    if (along >= far * 0.6f)
                    {
                        widest = Mathf.Max(widest, (local - axis * along).magnitude);
                    }
                }
            }
            return widest + 0.02f;
        }

        private Vector3 BladeAxis(Transform attach, ItemDrop.ItemData item, out Vector2 range, out float radius)
        {
            range = Vector2.zero;
            radius = 0f;
            if (attach == null || attach.childCount == 0)
            {
                return Vector3.zero;
            }
            var bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }
                foreach (Vector3 corner in Corners(mf.sharedMesh.bounds))
                {
                    Vector3 local = attach.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }
            if (!any)
            {
                return Vector3.zero;
            }
            Vector3 size = bounds.size, c = bounds.center;
            Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right * Mathf.Sign(c.x) :
                           size.y >= size.z ? Vector3.up * Mathf.Sign(c.y) : Vector3.forward * Mathf.Sign(c.z);
            // The longest part's own long axis: an item can sit at a slant in
            // its attach point (Valheim's atgeirs are ~25° off its Z), and the
            // attach-space box only finds the nearest attach axis.
            MeshFilter longest = attach.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh != null)
                .OrderByDescending(m => m.transform.TransformVector(m.sharedMesh.bounds.size).magnitude).FirstOrDefault();
            if (longest != null)
            {
                Vector3 along = LongAxis(longest, attach);
                if (Vector3.Dot(along, axis) < 0f)
                {
                    along = -along;
                }
                Plugin.Trace($"blade: {item?.m_shared.m_name} mesh axis {along:F3}, {Vector3.Angle(along, axis):0.0}° from the attach box axis");
                axis = along;
            }
            float colliderRadius = 0f;
            if (item != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon && ColliderLine(item, out float halfWidth) is Vector3 line
                && Vector3.Angle(line, axis) is float off && off > 5f && off < 175f)
            {
                // The item's own long collider is its shaft or blade line: a part sticking out
                // sideways (a scythe's blade, Warfare's Doombringer) tilts the mesh's axis.
                // Measured over vanilla's two-handers, none is more than 5° off its collider.
                Plugin.Trace($"blade: {item.m_shared.m_name} collider line {off:0.0}° from the mesh axis, used instead");
                axis = line;
                // Its width too: what sticks out sideways is left to ER's own blade (the Reaper's).
                colliderRadius = halfWidth + 0.02f;
            }
            if (item != null && item.m_shared.m_skillType == Skills.SkillType.Spears && axis.z > 0f != HeadForward(item))
            {
                // Every Valheim spear has its head towards the attach point's -Z (measured
                // over all 14). Splitnir and the wooden spear sit centred on the hand, so
                // the longer half doesn't tell which end the head is.
                axis = -axis;
            }
            if (item != null && (int)item.m_shared.m_skillType == ScytheSkill && axis.z < 0f)
            {
                // Warfare's scythes: the blade is at the attach point's +Z end (measured over all 11), the shaft longer behind the hand.
                axis = -axis;
            }
            if (IsCrossbow(item))
            {
                // The stock is longer behind the hand than the bow is ahead of it.
                axis = Vector3.forward;
            }
            float far = 0f;
            foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh != null)
                {
                    foreach (Vector3 corner in Corners(mf.sharedMesh.bounds))
                    {
                        far = Mathf.Max(far, Vector3.Dot(attach.InverseTransformPoint(mf.transform.TransformPoint(corner)), axis));
                    }
                }
            }
            // From a third of the way out (a haft's grip, a head's), but a sword's blade from just past the guard.
            bool sword = item != null && item.m_shared.m_skillType == Skills.SkillType.Swords;
            range = new Vector2(far * (sword ? SwordGuard : 0.3f), far);
            // At most a big sledge head's (vanilla's widest is the pickaxe, 0.73 m): a blade
            // sticking out sideways (a scythe's 1.3 m) would make one giant sphere.
            radius = colliderRadius > 0f ? colliderRadius : Mathf.Min(HeadRadius(attach, axis, far), MaxBladeRadius);
            foreach (MeleeWeaponTrail trail in attach.GetComponentsInChildren<MeleeWeaponTrail>(true))
            {
                // A trail drawn past the item's end (Warfare's Giant Club: 2.5 m on a 1.45 m club) ends where it does.
                Transform tip = TrailTip(trail);
                float past = tip != null ? Vector3.Dot(attach.InverseTransformPoint(tip.position), axis) - far : 0f;
                if (past > 0.1f)
                {
                    tip.position -= attach.TransformVector(axis * past);
                    Plugin.Trace($"blade: {item?.m_shared.m_name} trail tip pulled in {past:0.00} m to the item's end");
                }
            }
            Plugin.Trace($"blade: {item?.m_shared.m_name} on {attach.name} bounds {bounds.center:F2} size {bounds.size:F2} → axis {axis}, reach {far:0.00} m, radius {radius:0.000} m");
            return axis;
        }

        private const float MaxBladeRadius = 0.75f;
        internal static readonly AccessTools.FieldRef<MeleeWeaponTrail, Transform> TrailTip = AccessTools.FieldRefAccess<MeleeWeaponTrail, Transform>("_tip");

        /// <summary>
        /// A mesh's longest side as drawn, in space's coordinates: its scale
        /// counts (Warfare's blackmetal greatswords are a small cube stretched
        /// 69 times along Y, so the unscaled box points the wrong way).
        /// </summary>
        private static Vector3 LongAxis(MeshFilter mesh, Transform space)
        {
            Vector3 e = mesh.sharedMesh.bounds.size;
            Vector3 x = space.InverseTransformVector(mesh.transform.TransformVector(new Vector3(e.x, 0f, 0f)));
            Vector3 y = space.InverseTransformVector(mesh.transform.TransformVector(new Vector3(0f, e.y, 0f)));
            Vector3 z = space.InverseTransformVector(mesh.transform.TransformVector(new Vector3(0f, 0f, e.z)));
            Vector3 longest = x.sqrMagnitude >= y.sqrMagnitude && x.sqrMagnitude >= z.sqrMagnitude ? x : y.sqrMagnitude >= z.sqrMagnitude ? y : z;
            return longest.normalized;
        }

        /// <summary>
        /// The long axis of the item's own box or capsule collider (in its
        /// attach point's space, towards the collider's middle), if it is at
        /// least three times longer than it is wide (and half its width); null
        /// otherwise. Read from the prefab: held copies lose their colliders.
        /// </summary>
        private static Vector3? ColliderLine(ItemDrop.ItemData item, out float halfWidth)
        {
            halfWidth = 0f;
            Transform attach = item.m_dropPrefab != null ? item.m_dropPrefab.transform.Find("attach") : null;
            if (attach == null)
            {
                return null;
            }
            foreach (Collider c in attach.GetComponentsInChildren<Collider>(true))
            {
                Vector3 size, centre;
                if (c is BoxCollider box)
                {
                    size = box.size;
                    centre = box.center;
                }
                else if (c is CapsuleCollider cap)
                {
                    size = Vector3.one * (2f * cap.radius);
                    size[cap.direction] = Mathf.Max(cap.height, 2f * cap.radius);
                    centre = cap.center;
                }
                else
                {
                    continue;
                }
                Vector3[] sides =
                {
                    attach.InverseTransformVector(c.transform.TransformVector(new Vector3(size.x, 0f, 0f))),
                    attach.InverseTransformVector(c.transform.TransformVector(new Vector3(0f, size.y, 0f))),
                    attach.InverseTransformVector(c.transform.TransformVector(new Vector3(0f, 0f, size.z))),
                };
                Vector3[] bySize = sides.OrderByDescending(v => v.sqrMagnitude).ToArray();
                if (bySize[0].magnitude < 3f * bySize[1].magnitude)
                {
                    return null;
                }
                // Towards the collider's middle: the blade's side of the grip.
                Vector3 line = bySize[0].normalized;
                halfWidth = bySize[1].magnitude * 0.5f;
                return Vector3.Dot(attach.InverseTransformPoint(c.transform.TransformPoint(centre)), line) < 0f ? -line : line;
            }
            return null;
        }

        /// <summary>Therzie's war pikes and tridents (Warfare; "WarpikeMain", "WarpikeMainFix" from 2.0) have their head towards the attach point's +Z, unlike every vanilla spear.</summary>
        private static bool HeadForward(ItemDrop.ItemData item) => item.m_shared.m_attack?.m_attackAnimation?.StartsWith("WarpikeMain") == true;

        private static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
            {
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            }
        }

        // --- What each hand shows ---------------------------------------------------

        /// <summary>
        /// rig.rs's show(): two-handing the left armament brings it over to
        /// the right hand (and the right weapon is put away); two-handing
        /// either puts the left hand's shield or weapon away.
        /// </summary>
        private void HandVisuals(SimPlayer p)
        {
            if (_vis == null || _retarget == null)
            {
                return;
            }
            GameObject right = RightInstance(_vis), left = LeftInstance(_vis);
            bool twoLeft = p.Grip == Grip.TwoHandLeft;
            // (The Starlight Shards are crushed in the right hand: what it holds is put away meanwhile.)
            bool uses = p.State == StateKind.Act && SimPlayer.IsUse(p.Act.Id);
            // A Smithscript weapon is gone from the hand that threw it, and reforms there a moment later.
            (bool thrownRight, bool thrownLeft) = Combat.ThrownHands(p);
            if (left != null && _retarget.LeftAttach != null && _retarget.RightAttach != null)
            {
                Transform want = twoLeft && !BowHeld(p) ? _retarget.RightAttach : _retarget.LeftAttach;
                if (left.transform.parent != want)
                {
                    left.transform.SetParent(want, false);
                }
                bool show = (p.Grip == Grip.OneHand && !PutsAway(p, true) || twoLeft) && !(uses && twoLeft && !BowHeld(p)) && SwapHiding() != SwapKind.NextLeft && !(twoLeft ? thrownRight : thrownLeft);
                Show(left, show);
            }
            if (right != null)
            {
                // A pair with a mesh for each hand loses only the thrown one (below).
                bool gone = _pairHands != null && _pairHands.Length > 0 ? thrownRight && thrownLeft : thrownRight;
                Show(right, !twoLeft && !uses && !PutsAway(p, false) && SwapHiding() != SwapKind.NextWeapon && !gone);
            }
            SheatheIdleHand(p);
            SheatheForUse(!uses ? null : !twoLeft ? Right : BowHeld(p) ? null : Left);
            bool twinChanged = TwinBlade(p, twoLeft ? left : right, thrownLeft);
            // Re-measure the blades whenever what sits on an attach point changed.
            bool slide = false;
            if (twinChanged || p.Grip != _lastGrip || right != _lastRightInstance || left != _lastLeftInstance)
            {
                slide = true;
                RestorePoles();
                LetPairGo();
                _lastGrip = p.Grip;
                _lastRightInstance = right;
                _lastLeftInstance = left;
                ItemDrop.ItemData inRight = twoLeft ? Left : Right;
                // Two-handing the left brings it onto the right attach point, where the right weapon stays hidden:
                // measured without that one (an atgeir there was taken for the sword's blade).
                Transform away = twoLeft && right != null && right != left && right.transform.parent == _retarget.RightAttach ? right.transform : null;
                away?.SetParent(null, false);
                try
                {
                    _bladeRight = BladeAxis(_retarget.RightAttach, inRight, out _rangeRight, out _radiusRight);
                }
                finally
                {
                    away?.SetParent(_retarget.RightAttach, false);
                }
                _leftShield = Left != null && Left.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
                if (_chooser != null)
                {
                    // An empty left hand guards as ER's fist does: its EquipParamWeapon row
                    // (21000000) has guard style 2, the small shield's forearm raised in front.
                    _chooser.ShieldStyle = _leftShield ? ShieldStyle(Left) : Left == null ? 2 : 0;
                }
                _leftShield &= _twin == null;
                _bladeLeft = _twin != null ? BladeAxis(_retarget.LeftAttach, null, out _rangeLeft, out _radiusLeft)
                    : twoLeft || Left == null ? Vector3.zero
                    : _leftShield ? ShieldFace(_retarget.LeftAttach) : BladeAxis(_retarget.LeftAttach, Left, out _rangeLeft, out _radiusLeft);
                // Paired weapons (Skoll and Hati, the dual axes) are one skinned mesh on the body, nothing on the attach points:
                // each hand's blade is its half of that mesh. Knuckles and claws keep the fists.
                _skinnedBlades = false;
                _pairSplit = null;
                _offsetRight = _offsetLeft = Vector3.zero;
                if (Hands.IsPair(Right) && Right.m_shared.m_skillType != Skills.SkillType.Unarmed && _bladeRight == Vector3.zero)
                {
                    _pairKey = Right.m_dropPrefab != null ? Right.m_dropPrefab.name : Right.m_shared.m_name;
                    if (IsJavelin(Right))
                    {
                        HoldJavelins();
                    }
                    else
                    {
                        HoldPair(right);
                    }
                    if (SkinnedCache.TryGetValue(_pairKey, out SkinnedPair pair) || NamedPair(right, out pair))
                    {
                        SkinnedCache[_pairKey] = pair;
                        UsePair(pair);
                    }
                    else
                    {
                        // Fists until the hands have moved apart enough to tell the halves apart (PairSplit).
                        _pairSplit = new PairSplit { Instance = right };
                    }
                }
                _rightBlade.Clear();
                _leftBlade.Clear();
                MeasureClaws(right);
                _pairHands = Hands.IsPair(Right) && right != null
                    ? right.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => HandOf(s) != 0).ToArray<Renderer>() : null;
            }
            if (_pairHands != null && Shown(right))
            {
                foreach (Renderer r in _pairHands)
                {
                    r.enabled = !(HandOf(r) == 1 ? thrownRight : thrownLeft);
                }
            }
            if (slide && !_skinnedBlades)
            {
                _rangeRight = SlidePole(twoLeft ? left : right, twoLeft ? Left : Right, _retarget.RightAttach, _bladeRight, _rangeRight);
                if (!_leftShield && _bladeLeft != Vector3.zero)
                {
                    _rangeLeft = SlidePole(left, Left, _retarget.LeftAttach, _bladeLeft, _rangeLeft);
                }
                _shaftRight = Ends(twoLeft ? left : right, _retarget.RightAttach, _bladeRight);
                _shaftLeft = Ends(left, _retarget.LeftAttach, _bladeLeft);
                Plugin.Trace($"shaft: right {_shaftRight:F2}, left {_shaftLeft:F2}");
            }
            _rightBlade.Item = twoLeft ? Left : Right;
            _rightBlade.Instance = twoLeft ? left : right;
            // A torch strikes as itself (its fire, Clubs), not as a bare fist.
            bool leftStrikes = Hands.IsLeftWeapon(Left) || Left != null && Left.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch;
            _leftBlade.Item = leftStrikes ? Left : null;
            _leftBlade.Instance = leftStrikes && !twoLeft ? left : null;
        }

        private GameObject _twin, _twinOf;

        /// <summary>
        /// Two-handing the Smithscript Dagger throws from both hands: the left
        /// shows a copy of the knife two-handed (either hand's goes to the right
        /// attach point), whatever is equipped there. True if the copy came or went.
        /// </summary>
        private bool TwinBlade(SimPlayer p, GameObject knife, bool thrownLeft)
        {
            bool want = p.Grip != Grip.OneHand && knife != null && _retarget.LeftAttach != null
                        && !Hands.IsPair(Right) && ErData.Weapons[p.Moveset().Weapon].Category == 53;
            bool changed = false;
            if (_twin != null && (!want || _twinOf != knife))
            {
                DropTwin();
                changed = true;
            }
            if (want && _twin == null)
            {
                _twinOf = knife;
                _twin = Instantiate(knife, _retarget.LeftAttach, false);
                foreach (Collider c in _twin.GetComponentsInChildren<Collider>(true))
                {
                    Destroy(c);
                }
                foreach (MeleeWeaponTrail t in _twin.GetComponentsInChildren<MeleeWeaponTrail>(true))
                {
                    Destroy(t);
                }
                changed = true;
            }
            if (_twin != null)
            {
                bool show = !thrownLeft && SwapHiding() != (p.Grip == Grip.TwoHandLeft ? SwapKind.NextLeft : SwapKind.NextWeapon);
                foreach (Renderer r in _twin.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = show;
                }
            }
            return changed;
        }

        private void DropTwin()
        {
            if (_twin != null)
            {
                // Gone at once: the blade's axis is measured from what's left on the attach point.
                _twin.transform.SetParent(null, false);
                Destroy(_twin);
            }
            _twin = null;
            _twinOf = null;
        }

        private bool _leftShield, _skinnedBlades;
        /// <summary>A held pair's skinned meshes named for one hand (empty: one mesh for both; null: not a pair).</summary>
        private Renderer[] _pairHands;
        private string _pairKey;
        private PairSplit _pairSplit;

        /// <summary>
        /// A paired weapon's one skinned mesh, baked now and then: each vertex
        /// belongs to the hand it keeps still against (its drift in that hand's
        /// attach space stays near zero while the hands move apart).
        /// </summary>
        private sealed class PairSplit
        {
            public GameObject Instance;
            public Vector3[] R0, L0;
            public float[] DriftR, DriftL;
            public float Next;
        }

        private void UsePair(SkinnedPair pair)
        {
            _bladeRight = pair.AxisRight;
            _offsetRight = pair.OffsetRight;
            _offsetLeft = pair.OffsetLeft;
            _rangeRight = pair.RangeRight;
            _radiusRight = pair.RadiusRight;
            _bladeLeft = pair.AxisLeft;
            _rangeLeft = pair.RangeLeft;
            _radiusLeft = pair.RadiusLeft;
            _skinnedBlades = _bladeRight != Vector3.zero && _bladeLeft != Vector3.zero;
            _rightBlade.Clear();
            _leftBlade.Clear();
        }

        private void SplitPair()
        {
            PairSplit s = _pairSplit;
            if (s == null || Time.time < s.Next)
            {
                return;
            }
            s.Next = Time.time + 0.1f;
            if (s.Instance == null)
            {
                _pairSplit = null;
                return;
            }
            Transform ra = _retarget.RightAttach, la = _retarget.LeftAttach;
            List<Vector3> world = BakeSkinned(s.Instance);
            if (s.R0 == null || s.R0.Length != world.Count)
            {
                s.R0 = world.Select(w => ra.InverseTransformPoint(w)).ToArray();
                s.L0 = world.Select(w => la.InverseTransformPoint(w)).ToArray();
                s.DriftR = new float[world.Count];
                s.DriftL = new float[world.Count];
                return;
            }
            int sure = 0;
            for (int i = 0; i < world.Count; i++)
            {
                s.DriftR[i] = Mathf.Max(s.DriftR[i], (ra.InverseTransformPoint(world[i]) - s.R0[i]).magnitude);
                s.DriftL[i] = Mathf.Max(s.DriftL[i], (la.InverseTransformPoint(world[i]) - s.L0[i]).magnitude);
                if (Mathf.Abs(s.DriftR[i] - s.DriftL[i]) > 0.05f)
                {
                    sure++;
                }
            }
            if (sure < world.Count * 0.9f)
            {
                return;
            }
            var right = new List<Vector3>();
            var left = new List<Vector3>();
            for (int i = 0; i < world.Count; i++)
            {
                // Vertices still in doubt (by the wrists, or not yet moved) are left out.
                if (s.DriftL[i] - s.DriftR[i] > 0.05f)
                {
                    right.Add(s.R0[i]);
                }
                else if (s.DriftR[i] - s.DriftL[i] > 0.05f)
                {
                    left.Add(s.L0[i]);
                }
            }
            var pair = new SkinnedPair();
            pair.AxisRight = FitBlade(right, out pair.OffsetRight, out pair.RangeRight, out pair.RadiusRight);
            pair.AxisLeft = FitBlade(left, out pair.OffsetLeft, out pair.RangeLeft, out pair.RadiusLeft);
            Plugin.Trace($"blade: {_pairKey} split by motion: right {right.Count} vertices, reach {pair.RangeRight.y:0.00} m, radius {pair.RadiusRight:0.000} m; " +
                          $"left {left.Count}, reach {pair.RangeLeft.y:0.00} m, radius {pair.RadiusLeft:0.000} m");
            SkinnedCache[_pairKey] = pair;
            _pairSplit = null;
            UsePair(pair);
        }
        private int _lastMovesets;
        private readonly HashSet<GameObject> _hidden = new HashSet<GameObject>();

        /// <summary>
        /// Shows or hides a held item by its renderers. (Deactivating it would
        /// lose its swing trail for good: MeleeWeaponTrail destroys its mesh
        /// when disabled and only builds one in Start.)
        /// </summary>
        private void Show(GameObject item, bool show)
        {
            if (item == null || show != _hidden.Contains(item))
            {
                return;
            }
            if (show)
            {
                _hidden.Remove(item);
            }
            else
            {
                _hidden.Add(item);
            }
            foreach (Renderer r in item.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = show;
            }
            // A torch's light shines from a hidden torch too: off with it, and
            // its LightLod (which turns lights on by distance) paused; back as they were.
            if (!show)
            {
                var off = new List<Behaviour>();
                foreach (Light l in item.GetComponentsInChildren<Light>(true))
                {
                    LightLod lod = l.GetComponent<LightLod>();
                    if (lod != null && lod.enabled)
                    {
                        lod.enabled = false;
                        off.Add(lod);
                    }
                    else if (l.enabled && lod == null)
                    {
                        off.Add(l);
                    }
                    l.enabled = false;
                }
                _hiddenLights[item] = off.ToArray();
            }
            else if (_hiddenLights.TryGetValue(item, out Behaviour[] lights))
            {
                _hiddenLights.Remove(item);
                foreach (Behaviour b in lights.Where(b => b != null))
                {
                    b.enabled = true;
                }
            }
        }

        private readonly Dictionary<GameObject, Behaviour[]> _hiddenLights = new Dictionary<GameObject, Behaviour[]>();

        private bool Shown(GameObject item) => item != null && item.activeInHierarchy && !_hidden.Contains(item);

        /// <summary>
        /// Grip to tip of ER's pole classes: a pole is held where its tip reaches as far.
        /// The halberds' are measured from the game's models (wp_a_1001, 1003, 0907: the
        /// box's far end from the model's origin, the grip); the rest follow tools/extract.py BLADES.
        /// </summary>
        private static readonly Dictionary<string, float> PoleTip = new Dictionary<string, float>
        {
            { "Halberd", 1.87f }, { "Banished Knight's Halberd", 1.90f }, { "Short Spear", 1.66f }, { "Smithscript Spear", 1.66f }, { "Great Spear", 2.26f },
            { "Guardian's Swordspear", 1.84f }, { "Cross-Naginata", 2.0f },
            { "Spear of the Impaler", 2.2f }, { "Messmer Soldier's Spear", 2.3f },
            // (A crossbow is held by its trigger, not under its bow as Valheim's left hand does.)
            { "Arbalest", 1.2f }, { "Pulley Crossbow", 1.2f }, { "Spread Crossbow", 1.2f },
            { "Swift Spear", 1.7f }, { "Lucerne", 1.9f }, { "Golem's Halberd", 2.2f },
            // (Warfare's scythes are held right under the blade, 1.6 m of shaft behind the hand.)
            { "Reaper", 1.42f }, { "Grave Scythe", 1.5f },
        };

        private readonly Dictionary<GameObject, Vector3> _poleRest = new Dictionary<GameObject, Vector3>();

        /// <summary>
        /// Valheim's poles are gripped elsewhere along the shaft than ER's (an
        /// atgeir reaches 2.24 m past the hand, ER's halberd 1.85; a spear 1.12,
        /// ER's 1.66): slide the item along its own axis until the tip reaches
        /// ER's, so it neither digs into the ground nor puts the hand at the tip.
        /// Returns the item's reach, moved by as much.
        /// </summary>
        private Vector2 SlidePole(GameObject instance, ItemDrop.ItemData item, Transform attach, Vector3 axis, Vector2 range)
        {
            if (instance == null || item == null || axis == Vector3.zero)
            {
                return range;
            }
            string cls = MovesetClass(item);
            if (cls == null || !PoleTip.TryGetValue(cls, out float tip))
            {
                return range;
            }
            // Never more than 0.4 m up the shaft (an atgeir's 0.37): Warfare's 3.5 m lances would
            // be held a metre past their hand guard.
            float shift = Mathf.Max(tip - range.y, -0.4f);
            if (!_poleRest.ContainsKey(instance))
            {
                _poleRest[instance] = instance.transform.localPosition;
            }
            Vector3 along = instance.transform.parent.InverseTransformVector(attach.TransformVector(axis));
            instance.transform.localPosition = _poleRest[instance] + along.normalized * (IsScythe(item) ? shift + ScytheUp : shift);
            Plugin.Trace($"pole: {item.m_shared.m_name} slid {shift:+0.00;-0.00} m (tip {range.y:0.00} → {tip:0.00})");
            return range + Vector2.one * shift;
        }

        private void RestorePoles()
        {
            foreach (var kv in _poleRest)
            {
                if (kv.Key != null)
                {
                    kv.Key.transform.localPosition = kv.Value;
                }
            }
            _poleRest.Clear();
        }

        /// <summary>
        /// A shield's outer face in its attach point's space: its thinnest
        /// extent, on the side the shield's bulk sits (the hand is behind it).
        /// </summary>
        private static Vector3 ShieldFace(Transform attach)
        {
            if (attach == null)
            {
                return Vector3.zero;
            }
            var bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }
                foreach (Vector3 corner in Corners(mf.sharedMesh.bounds))
                {
                    Vector3 local = attach.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }
            if (!any)
            {
                return Vector3.zero;
            }
            Vector3 size = bounds.size, c = bounds.center;
            Vector3 face = size.x <= size.y && size.x <= size.z ? Vector3.right * Sign(c.x) :
                           size.y <= size.z ? Vector3.up * Sign(c.y) : Vector3.forward * Sign(c.z);
            float thinnest = Mathf.Min(size.x, size.y, size.z), next = size.x + size.y + size.z - thinnest - Mathf.Max(size.x, size.y, size.z);
            if (thinnest > 0.9f * next)
            {
                // No side clearly thinnest (Warfare's round Barnacle Shield, 0.96 against 0.99 m):
                // the way every vanilla and Warfare shield faces, -Y.
                face = Vector3.down;
            }
            Plugin.Trace($"shield: bounds {bounds.center:F2} size {bounds.size:F2} → face {face}");
            return face;
        }

        private static float Sign(float v) => v < 0f ? -1f : 1f;

        /// <summary>The ER left weapon bone's axis the left item lines up with (see Retarget.LeftAttachRotation).</summary>
        public static Vector3 LeftBladeAxis = Vector3.down, ShieldFaceAxis = Vector3.forward;

        private static readonly System.Reflection.MethodInfo AttachBackItem = AccessTools.Method(typeof(VisEquipment), "AttachBackItem");
        private static readonly System.Reflection.MethodInfo TriggerEquipEffect = AccessTools.Method(typeof(Humanoid), "TriggerEquipEffect");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightBack = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightBackItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> LeftBack = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_leftBackItemInstance");
        private ItemDrop.ItemData _sheathed;
        private GameObject _sheathedBack;
        private bool _sheathMirrored;
        private Transform _sheathBone;
        private Matrix4x4 _sheathLocal;
        private Grip _sheathGrip;

        /// <summary>
        /// Two-handing one weapon puts the other hand's item (weapon or
        /// shield) on the back, where Valheim keeps it sheathed, with Valheim's
        /// equip sound; going back to one hand draws it again.
        /// </summary>
        /// <summary>
        /// Something in each hand, one-handed: a skill (the right weapon's), and some spells, show the other hand's (weapon, shield,
        /// torch) in its sheath while they play, as two-handing does; only the look, nothing is unequipped or heard.
        /// </summary>
        private bool PutsAway(SimPlayer p, bool left) =>
            p.Grip == Grip.OneHand && p.State == StateKind.Act && (left && SimPlayer.IsSkill(p.Act.Id) || Spells.PutsAway(p.Act.Id, !left))
            && Right != null && Left != null && Left != Right && !Hands.IsPair(Left);

        private void SheatheIdleHand(SimPlayer p)
        {
            ItemDrop.ItemData idle = p.Grip == Grip.TwoHandRight || PutsAway(p, true) ? Left : p.Grip == Grip.TwoHandLeft || PutsAway(p, false) ? Right : null;
            if (Hands.IsPair(Right))
            {
                idle = null;
            }
            if (idle == _sheathed && (_sheathedBack != null || idle == null))
            {
                _sheathGrip = p.Grip;
                return;
            }
            bool gripChanged = _sheathGrip != p.Grip && (Right == _lastRight && Left == _lastLeft);
            if (_sheathedBack != null)
            {
                Destroy(_sheathedBack);
                _sheathedBack = null;
            }
            ItemDrop.ItemData sound = idle ?? _sheathed;
            _sheathed = idle;
            _sheathGrip = p.Grip;
            if (idle != null && idle.m_dropPrefab != null && AttachBackItem != null)
            {
                _sheathedBack = AttachBackItem.Invoke(_vis, new object[] { idle.m_dropPrefab.name.GetStableHashCode(), idle.m_variant, idle == Right, idle.m_quality }) as GameObject;
            }
            // Valheim hangs a one-handed weapon from either hand where the main
            // hand's goes: the off-hand one hangs mirrored, as in power stance.
            _sheathMirrored = false;
            if (_sheathedBack != null && idle == Left && Hands.IsHandWeapon(Left) && _sheathedBack.name != Catalysts.Sheathed)
            {
                FaceOut(_sheathedBack.transform);
                _sheathMirrored = Mirrored(_sheathedBack.transform, out _sheathBone, out _sheathLocal);
            }
            // The owner's equip effect is networked: a remote copy would play it twice.
            // (Not for the off-hand skill's grip: only the look of the main weapon on the back.)
            if (gripChanged && sound != null && !Remote && Time.time > _quietSheathUntil)
            {
                TriggerEquipEffect?.Invoke(_vp, new object[] { sound });
            }
        }

        private ItemDrop.ItemData _usedFor;
        private GameObject _usedBack;
        private Transform _usedBone;
        private Matrix4x4 _usedLocal;

        /// <summary>What the right hand holds, on the back while that hand uses an item (null: it doesn't), beside what a grip put there. Without a sound.</summary>
        private void SheatheForUse(ItemDrop.ItemData held)
        {
            if (held == _usedFor)
            {
                return;
            }
            if (_usedBack != null)
            {
                Destroy(_usedBack);
            }
            (_usedFor, _usedBack, _usedBone) = (held, null, null);
            if (held == null || held.m_dropPrefab == null || AttachBackItem == null || Hands.IsPair(held))
            {
                return;
            }
            _usedBack = AttachBackItem.Invoke(_vis, new object[] { held.m_dropPrefab.name.GetStableHashCode(), held.m_variant, held == Right, held.m_quality }) as GameObject;
            if (_usedBack != null && held == Left && Hands.IsHandWeapon(Left) && _usedBack.name != Catalysts.Sheathed)
            {
                FaceOut(_usedBack.transform);
                Mirrored(_usedBack.transform, out _usedBone, out _usedLocal);
            }
        }

        /// <summary>
        /// Sheathed in power stance, both weapons hang on the same back point:
        /// the left one is mirrored across the spine so the two cross.
        /// </summary>
        private void CrossSheathed()
        {
            if (_sheathMirrored && _sheathedBack != null)
            {
                Hang(_sheathedBack.transform, _sheathBone, _sheathLocal);
            }
            if (_usedBone != null && _usedBack != null)
            {
                Hang(_usedBack.transform, _usedBone, _usedLocal);
            }
            GameObject right = _vis != null ? RightBack(_vis) : null, left = _vis != null ? LeftBack(_vis) : null;
            if (right == null || left == null || right.transform.parent != left.transform.parent || left.name == Catalysts.Sheathed)
            {
                _crossRight = null;
                return;
            }
            Transform r = right.transform;
            if (r != _crossRight || left.transform != _crossLeft)
            {
                if (r != _facedRight)
                {
                    // Once per item: FaceOut turns it half a turn, and Mirrored can fail a frame (it would turn back).
                    FaceOut(r);
                    _facedRight = r;
                }
                if (!Mirrored(r, out _crossBone, out _crossLocal))
                {
                    return;
                }
                _crossRight = r;
                _crossLeft = left.transform;
            }
            Hang(left.transform, _crossBone, _crossLocal);
        }

        private static void Hang(Transform item, Transform bone, Matrix4x4 local)
        {
            Matrix4x4 m = bone.localToWorldMatrix * local;
            item.SetPositionAndRotation(m.GetColumn(3), m.rotation);
        }

        /// <summary>
        /// Where <paramref name="from"/>'s mirror image across the spine hangs,
        /// relative to the skeleton bone it hangs from. Taken in the bind pose,
        /// once (the body's pose as it is sheathed must not count).
        /// </summary>
        private bool Mirrored(Transform from, out Transform bone, out Matrix4x4 local)
        {
            local = Matrix4x4.identity;
            bone = SkinnedAncestor(from, out Matrix4x4 bind);
            if (bone == null)
            {
                return false;
            }
            Matrix4x4 mirror = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            Matrix4x4 inBind = bind * bone.worldToLocalMatrix * from.localToWorldMatrix;
            local = bind.inverse * (mirror * inBind * mirror);
            return true;
        }

        /// <summary>
        /// Turns a hanging item half a turn about its shaft if its head's heavy
        /// side (an axe's blade) faces the body's middle, so it faces outward and
        /// its mirror image faces outward on the other side. The shaft is the
        /// longest mesh's own long axis through the grip (the item's origin):
        /// items can sit at a slant (atgeirs ~25°), so not the item's own axes.
        /// Items with no heavy side (swords) are left alone.
        /// </summary>
        private void FaceOut(Transform item)
        {
            MeshFilter longest = item.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh != null)
                .OrderByDescending(m => m.transform.TransformVector(m.sharedMesh.bounds.size).magnitude).FirstOrDefault();
            if (longest == null)
            {
                return;
            }
            Vector3 e = longest.sharedMesh.bounds.size;
            Vector3 meshAxis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
            Vector3 shaft = item.InverseTransformDirection(longest.transform.TransformDirection(meshAxis)).normalized;
            Bounds b = default;
            bool any = false;
            foreach (MeshFilter mf in item.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }
                foreach (Vector3 corner in Corners(mf.sharedMesh.bounds))
                {
                    Vector3 at = item.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (any)
                    {
                        b.Encapsulate(at);
                    }
                    else
                    {
                        b = new Bounds(at, Vector3.zero);
                        any = true;
                    }
                }
            }
            Vector3 c = b.center, side = c - shaft * Vector3.Dot(c, shaft);
            if (item.TransformVector(side).magnitude < 0.03f)
            {
                return;
            }
            // In the character's space: +x is its right. Outward = the side the head hangs on.
            float headX = transform.InverseTransformPoint(item.TransformPoint(c)).x;
            float sideX = transform.InverseTransformDirection(item.TransformDirection(side)).x;
            if (headX * sideX < 0f)
            {
                item.localRotation *= Quaternion.AngleAxis(180f, shaft);
            }
        }

        /// <summary>The nearest skinned body bone above t, and its bind pose in the character's own space.</summary>
        private Transform SkinnedAncestor(Transform t, out Matrix4x4 bind)
        {
            bind = Matrix4x4.identity;
            SkinnedMeshRenderer body = _vis != null ? _vis.m_bodyModel : null;
            if (body == null)
            {
                return null;
            }
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                int i = System.Array.IndexOf(body.bones, p);
                if (i >= 0 && i < body.sharedMesh.bindposes.Length)
                {
                    bind = transform.worldToLocalMatrix * body.transform.localToWorldMatrix * body.sharedMesh.bindposes[i].inverse;
                    return p;
                }
            }
            return null;
        }

        private Transform _crossRight, _crossLeft, _crossBone, _facedRight;
        private Matrix4x4 _crossLocal;

        // --- A skill's wind ------------------------------------------------------
        //
        // Elden Ring's Spinning Slash raises a ring of wind round the feet as it spins.
        // Valheim's nearest is the Fallen Valkyrie's spin (fx_fallenfalkyrie_spin): its
        // "Swirl Edge" particles alone (no feathers, sound or networking), shrunk from its
        // 7 m to about 1.5 m and paled, on the player, emitting through the hit windows.
        // Every client makes its own from the synced action.

        private static GameObject _windPrefab;
        private static bool _windLooked;
        private GameObject _wind;
        private ParticleSystem[] _windPs;
        // Fainter rings stacked above the floor's, up to a metre, and dust blown round with them.
        private static readonly float[] WindLayers = { 0.33f, 0.66f, 1f };
        private Transform[] _windLayers, _windSide;
        private ParticleSystem _windDust;
        private float _windSpin;
        private bool _windOn;

        private ActionId _windAct;
        private float _windF;
        private int _windHit = -1;

        /// <summary>
        /// Spinning Slash paid in full: the wind rises again for each hit window (from 4 frames before it),
        /// as wide as the blade's tip reaches and turning the way the blade sweeps. Not for a weak part.
        /// </summary>
        private void SkillWind(SimPlayer p)
        {
            int hit = -1;
            Hit[] hits = null;
            bool acting = p != null && p.State == StateKind.Act;
            float ring = 0f;
            if (acting && SimPlayer.FullSkill(p.Act.Id))
            {
                string skill = ErData.Skills[p.Act.Id.Skill].Name;
                hits = p.Act.Id.Def().Hits;
                for (int i = 0; i < hits.Length; i++)
                {
                    // Spinning Slash's every hit; a blast round the player (Storm Stomp, the storms) as wide as it reaches.
                    // (Thunderstorm's: a Stormcaller with lightning in it. Storm Kick's first part: its gust, a frame bullet.)
                    bool blast = hits[i].Throw == 3 && Combat.BulletShape(skill, out float radius, out float length) && length == 0f
                                 && skill != "Gravitas" && skill != "Waves of Darkness"
                                 && (Combat.SkillElement(skill) == Combat.Element.None && !Combat.Round33(skill) || skill == "Thunderstorm");
                    if (skill == "Storm Kick" && SimPlayer.AsFirst(p.Act.Id.Kind) == AttackKind.Skill1 && p.Act.F >= Combat.KickRing && p.Act.F <= 40f)
                    {
                        hit = i;
                        ring = Combat.KickRadius;
                    }
                    if ((skill == "Spinning Slash" || blast) && p.Act.F >= hits[i].From - 4f && p.Act.F <= hits[i].To + (blast ? 8f : 0f))
                    {
                        hit = i;
                        ring = blast && Combat.BulletShape(skill, out float r, out _) ? r : 0f;
                    }
                }
            }
            if (acting && (p.Act.Id != _windAct || p.Act.F < _windF))
            {
                _windHit = -1;
            }
            if (acting)
            {
                _windAct = p.Act.Id;
                _windF = p.Act.F;
            }
            bool on = hit >= 0;
            bool again = on && hit != _windHit;
            if (on == _windOn && !again)
            {
                return;
            }
            _windOn = on;
            if (on)
            {
                _windHit = hit;
                if (_wind == null)
                {
                    MakeWind();
                }
                if (_wind == null)
                {
                    return;
                }
                // The tip's reach (the prefab's ring has a 7 m radius) and which way it sweeps.
                float reach = 0f, turn = 0f;
                float[][] blade = hits[hit].Blade;
                for (int i = 0; i < blade.Length; i++)
                {
                    reach = Mathf.Max(reach, Mathf.Sqrt(blade[i][3] * blade[i][3] + blade[i][5] * blade[i][5]));
                    if (i > 0)
                    {
                        turn += blade[i - 1][3] * blade[i][5] - blade[i - 1][5] * blade[i][3];
                    }
                }
                if (ring > 0f)
                {
                    reach = ring * 0.8f / 0.9f;
                    turn = 0f;
                }
                float scale = Mathf.Max(reach, 0.8f) * 0.9f / 7f;
                // The prefab turns against the curved sword's sweep: mirrored, it turns with it (either way round).
                _wind.transform.localScale = new Vector3(turn > 0f ? -scale : scale, scale, scale);
                // The layers a metre up at most, whatever the ring's size, each a little wider.
                for (int i = 0; i < _windLayers.Length; i++)
                {
                    // (The ring lies in its xy plane, its z up.)
                    _windLayers[i].localPosition = Vector3.forward * (WindLayers[i] / scale);
                    _windLayers[i].localScale = Vector3.one;
                    // On the ground, as wide as the ring, spreading sideways half as far as the layers climb (at half the ring's size
                    // they were lost inside it).
                    _windSide[i].localPosition = Vector3.up * (WindLayers[i] * 0.5f / scale);
                    _windSide[i].localScale = Vector3.one;
                }
                // The dust round the ring's edge, turning as the ring does (mirrored, the other way).
                ParticleSystem.ShapeModule dustShape = _windDust.shape;
                dustShape.radius = Mathf.Max(reach, 0.8f) * 0.9f;
                ParticleSystem.VelocityOverLifetimeModule dustSpin = _windDust.velocityOverLifetime;
                dustSpin.orbitalZ = new ParticleSystem.MinMaxCurve(_windSpin * (turn > 0f ? -1f : 1f));
                Plugin.Trace($"skill wind: reach {reach:0.0}, scale {scale:0.00}, dust radius {dustShape.radius:0.0} spin {dustSpin.orbitalZMultiplier}");
                // Storm Kick's round the weapon, not the player.
                bool kick = p.Act.Id.Skill >= 0 && ErData.Skills[p.Act.Id.Skill].Name == "Storm Kick" && _rightBlade.Valid;
                _wind.transform.localPosition = new Vector3(0f, 0.15f, 0f);
                _windDust.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                if (kick)
                {
                    // (Where Combat strikes.)
                    Vector3 middle = Combat.KickAt(transform, _rightBlade);
                    _wind.transform.position = new Vector3(middle.x, _wind.transform.position.y, middle.z);
                    _windDust.transform.position = new Vector3(middle.x, _windDust.transform.position.y, middle.z);
                }
                LeaveWind();
                string winds = p.Act.Id.Skill >= 0 ? ErData.Skills[p.Act.Id.Skill].Name : null;
                if (winds == "Spinning Slash" || winds == "Storm Stomp" || winds == "Storm Assault")
                {
                    // Stormcaller's strokes with it, as wide as it strikes, turning as the blade does.
                    SkillFx.StormWind(transform.position, ring > 0f ? ring : Mathf.Max(reach, 0.8f), transform, turn > 0f ? -1f : 1f);
                }
            }
            foreach (ParticleSystem ps in _windPs ?? new ParticleSystem[0])
            {
                if (ps == null)
                {
                    continue;
                }
                // Each window starts it anew (the last ring fades on).
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                if (on)
                {
                    ps.Play();
                }
            }
        }

        /// <summary>A copy of the ring left where it rose, fading there, as the other goes on with the player (only to see).</summary>
        private void LeaveWind()
        {
            GameObject left = Instantiate(_wind, _wind.transform.position, _wind.transform.rotation);
            left.name = "EldenheimSkillWindLeft";
            left.transform.localScale = _wind.transform.lossyScale;
            foreach (ParticleSystem ps in left.GetComponentsInChildren<ParticleSystem>())
            {
                ParticleSystem.MainModule main = ps.main;
                main.loop = false;
                ps.Play();
            }
            Destroy(left, 2.5f);
        }

        /// <summary>Copies of the bare ring, fading one to the next (placed per window, by the ring's size).</summary>
        private Transform[] WindCopies(string what, List<ParticleSystem> layerPs)
        {
            var copies = new Transform[WindLayers.Length];
            for (int i = 0; i < WindLayers.Length; i++)
            {
                GameObject layer = Instantiate(_wind, _wind.transform, false);
                layer.name = "EldenheimSkillWind" + what + i;
                layer.transform.localRotation = Quaternion.identity;
                for (int k = layer.transform.childCount - 1; k >= 0; k--)
                {
                    DestroyImmediate(layer.transform.GetChild(k).gameObject);
                }
                copies[i] = layer.transform;
                foreach (ParticleSystem ps in layer.GetComponents<ParticleSystem>())
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ParticleSystem.MainModule main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.loop = true;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.startLifetimeMultiplier *= 0.4f;
                    main.startColor = new Color(0.86f, 0.88f, 0.92f, 0.2f * (1f - WindLayers[i] / (what == "Side" ? 2f : 1.25f)));
                    layerPs.Add(ps);
                }
            }
            return copies;
        }

        private void MakeWind()
        {
            if (!_windLooked && ZNetScene.instance != null)
            {
                _windLooked = true;
                _windPrefab = ZNetScene.instance.GetPrefab("fx_fallenfalkyrie_spin")?.transform.Find("Swirl Edge")?.gameObject;
                if (_windPrefab == null)
                {
                    Plugin.Report("skill wind: fx_fallenfalkyrie_spin's Swirl Edge not found");
                }
            }
            if (_windPrefab == null)
            {
                return;
            }
            _wind = Instantiate(_windPrefab, transform, false);
            _wind.name = "EldenheimSkillWind";
            // At once, not at the frame's end: the trail below and the ring left behind (LeaveWind, this same frame) copy
            // _wind, and copied the prefab's own effects with it, spraying the Valkyrie's spin on a skill's first wind.
            for (int i = _wind.transform.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(_wind.transform.GetChild(i).gameObject);
            }
            _wind.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            // The ring turns about the player (its own space: in world space its motes orbited the points they rose
            // at, and the ring went askew as the player moved and turned); a fainter copy beside it leaves its motes
            // where they rose, not turning, a trail that runs into the ring left behind (LeaveWind).
            GameObject trail = Instantiate(_wind, _wind.transform, false);
            trail.name = "EldenheimSkillWindTrail";
            trail.transform.localPosition = Vector3.zero;
            trail.transform.localRotation = Quaternion.identity;
            trail.transform.localScale = Vector3.one;
            _windPs = _wind.GetComponents<ParticleSystem>().Concat(trail.GetComponents<ParticleSystem>()).ToArray();
            foreach (ParticleSystem ps in _windPs)
            {
                bool trailing = ps.gameObject == trail;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.loop = true;
                main.simulationSpace = trailing ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
                main.startLifetimeMultiplier *= 0.4f;
                main.startColor = new Color(0.86f, 0.88f, 0.92f, trailing ? 0.2f : 0.2f);
                if (trailing)
                {
                    // A wake like Storm Blade's: more motes the further the player goes, gone as fast as the ring's.
                    ParticleSystem.VelocityOverLifetimeModule orbit = ps.velocityOverLifetime;
                    orbit.enabled = false;
                    ParticleSystem.EmissionModule emission = ps.emission;
                    emission.rateOverDistanceMultiplier = 25f;
                }
            }
            // The layers above: copies of the bare ring, fading with height (placed per window, by the ring's size).
            var layerPs = new List<ParticleSystem>();
            _windLayers = WindCopies("Layer", layerPs);
            _windSide = WindCopies("Side", layerPs);
            // Which way the ring turns as made (its motes orbit about its up): the dust turns with it.
            ParticleSystem.VelocityOverLifetimeModule ringSpin = _wind.GetComponent<ParticleSystem>().velocityOverLifetime;
            // (Its z is up: the prefab's motes orbit about z, at -10.)
            float made = ringSpin.enabled ? ringSpin.orbitalZMultiplier : 0f;
            _windSpin = (made < 0f ? -1f : 1f) * 3f;
            {
                ParticleSystem rp = _wind.GetComponent<ParticleSystem>();
                Plugin.Trace($"skill wind: the ring's orbit {ringSpin.orbitalX.mode}/{ringSpin.orbitalXMultiplier} {ringSpin.orbitalY.mode}/{ringSpin.orbitalYMultiplier} " +
                             $"{ringSpin.orbitalZ.mode}/{ringSpin.orbitalZMultiplier}, vel {ringSpin.x.mode}/{ringSpin.xMultiplier} {ringSpin.y.mode}/{ringSpin.yMultiplier} " +
                             $"{ringSpin.z.mode}/{ringSpin.zMultiplier} space {ringSpin.space}, shape {rp.shape.shapeType} rot {rp.shape.rotation} arc {rp.shape.arcMode}/{rp.shape.arcSpeedMultiplier}, " +
                             $"rot over life {rp.rotationOverLifetime.enabled}, local rot {_wind.transform.localEulerAngles}, the dust's {_windSpin}");
            }
            // Dust: small brown motes off the ground at the ring's edge, carried round and up, fading.
            _windDust = SkillFx.Particles(transform, "EldenheimSkillWindDust", new Color(0.66f, 0.58f, 0.47f, 0.75f), 0.1f, 1.1f, 0f, world: false);
            _windDust.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            _windDust.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            {
                ParticleSystem.MainModule main = _windDust.main;
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
                main.loop = true;
                ParticleSystem.ShapeModule shape = _windDust.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radiusThickness = 0.35f;
                // (The circle lies in the system's xy: turned -90 about x it lies on the ground, its z up.)
                ParticleSystem.VelocityOverLifetimeModule v = _windDust.velocityOverLifetime;
                v.enabled = true;
                v.space = ParticleSystemSimulationSpace.Local;
                v.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                v.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                v.z = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
                v.radial = new ParticleSystem.MinMaxCurve(0.15f);
                ParticleSystem.EmissionModule e = _windDust.emission;
                e.rateOverTime = 90f;
                _windDust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            _windPs = _windPs.Concat(layerPs).Concat(new[] { _windDust }).ToArray();
        }

        private void RestoreHandVisuals()
        {
            SheatheForUse(null);
            if (_sheathedBack != null)
            {
                Destroy(_sheathedBack);
                _sheathedBack = null;
            }
            _sheathed = null;
            if (_vis == null || _retarget == null)
            {
                return;
            }
            DropTwin();
            LetPairGo();
            GameObject right = RightInstance(_vis), left = LeftInstance(_vis);
            if (left != null && _retarget.LeftAttach != null)
            {
                left.transform.SetParent(_retarget.LeftAttach, false);
                left.SetActive(true);
            }
            right?.SetActive(true);
            foreach (GameObject item in _hidden.ToList())
            {
                Show(item, true);
            }
            _hidden.Clear();
            foreach (Renderer r in _pairHands?.Where(r => r != null) ?? Enumerable.Empty<Renderer>())
            {
                r.enabled = true;
            }
            _pairHands = null;
            _lastGrip = (Grip)255;
        }

        /// <summary>A seal strikes as the fist round it.</summary>
        private static bool IsSeal(ItemDrop.ItemData item) => Catalysts.Of(item)?.Staff == false;

        /// <summary>Where each blade is in the world now (after the last pose), for the item sweep.</summary>
        private void TrackBlades()
        {
            if (_retarget == null)
            {
                return;
            }
            SplitPair();
            // Each hand on its own: a bare hand, or knuckles/claws (skinned onto
            // both hands), strikes with the hand itself; a held item with its blade.
            bool skinnedPair = Hands.IsPair(Right) && !_skinnedBlades;
            // What the right hand holds: two-handing the left armament brings it over.
            ItemDrop.ItemData inRight = Sim.Grip == Grip.TwoHandLeft ? Left : Right;
            if (inRight == null || skinnedPair || IsSeal(inRight))
            {
                TrackFist(_rightBlade, "RightHand", "RightHandMiddle1");
            }
            else
            {
                Track(_rightBlade, _javelinRight ?? _retarget.RightAttach, _bladeRight, _rangeRight, _offsetRight);
                _rightBlade.Radius = _radiusRight;
            }
            (_rightBlade.Half, _leftBlade.Half) = _skinnedBlades ? ("RightHand", "LeftHand") : (null, null);
            // A bare left hand is a fist whatever the grip: bare fists held two-handed
            // still strike with both (fist two-handed Light2's second blow is the left).
            if (_skinnedBlades)
            {
                // A paired weapon's left half.
                _leftBlade.Item = Right;
                _leftBlade.Instance = _rightBlade.Instance;
                Track(_leftBlade, _javelinLeft ?? _retarget.LeftAttach, _bladeLeft, _rangeLeft, _offsetLeft);
                _leftBlade.Radius = _radiusLeft;
            }
            else if (skinnedPair || (Sim.Grip == Grip.OneHand ? Left == null : inRight == null))
            {
                // Two-handed bare fists put the other hand's item on the back: that hand strikes bare too.
                _leftBlade.Item = skinnedPair ? Right : null;
                if (!skinnedPair)
                {
                    _leftBlade.Instance = null;
                }
                TrackFist(_leftBlade, "LeftHand", "LeftHandMiddle1");
            }
            else if (Sim.Grip == Grip.OneHand && IsSeal(Left))
            {
                TrackFist(_leftBlade, "LeftHand", "LeftHandMiddle1");
            }
            else if (Sim.Grip != Grip.OneHand)
            {
                // Both hands on one two-handed weapon: it strikes with the right hand's blade.
                _leftBlade.Clear();
            }
            else
            {
                Track(_leftBlade, _retarget.LeftAttach, _bladeLeft, _rangeLeft);
                _leftBlade.Radius = _radiusLeft;
            }
        }

        private ErPose _phantomEr;
        // One label for the HUD, whichever character is the local one (a respawn makes a new Controller).
        private static TMPro.TMP_Text _skillLabel;
        private static UnityEngine.UI.Image _skillIcon;
        private static string _skillShown;
        private static Vector3? _skillAt;
        private static HotkeyBar _hotbar;
        private static readonly Vector3[] HudCorners = new Vector3[4];

        /// <summary>
        /// The held weapon's skill, in white in the Forsaken power's name's font and size, a small sword before
        /// it, where the SkillName setting has it. Nothing when it has none.
        /// </summary>
        private void SkillHud()
        {
            Hud hud = Hud.instance;
            if (hud == null || hud.m_gpRoot == null || hud.m_gpName == null)
            {
                return;
            }
            if (_skillLabel == null)
            {
                // (A HUD remade by Valheim drops the old ones with it.)
                foreach (Transform old in hud.m_gpRoot.parent)
                {
                    if (old.name == "EldenheimSkillName" || old.name == "EldenheimSkillIcon")
                    {
                        Destroy(old.gameObject);
                    }
                }
                // A label of its own in the power name's font and look (a copy of that label kept whatever sizes it to fit
                // its text: the name moved and changed size from skill to skill). One size, starting at its left edge.
                var text = new GameObject("EldenheimSkillName", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
                text.transform.SetParent(hud.m_gpRoot.parent, false);
                TMPro.TMP_Text power = hud.m_gpName;
                _skillLabel = text.GetComponent<TMPro.TMP_Text>();
                _skillLabel.font = power.font;
                _skillLabel.fontSharedMaterial = power.fontSharedMaterial;
                _skillLabel.fontStyle = power.fontStyle;
                _skillLabel.fontSize = power.enableAutoSizing ? power.fontSizeMax : power.fontSize;
                _skillLabel.enableAutoSizing = false;
                _skillLabel.color = Color.white;
                _skillLabel.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
                _skillLabel.enableWordWrapping = false;
                _skillLabel.overflowMode = TMPro.TextOverflowModes.Overflow;
                _skillLabel.raycastTarget = false;
                var rt = (RectTransform)text.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(400f, _skillLabel.fontSize * 1.5f);
                var icon = new GameObject("EldenheimSkillIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                icon.transform.SetParent(hud.m_gpRoot.parent, false);
                _skillIcon = icon.GetComponent<UnityEngine.UI.Image>();
                _skillIcon.sprite = SkillWheel.Icon("_ashofwar") ?? ObjectDB.instance?.GetItemPrefab("SwordIron")?.GetComponent<ItemDrop>()?.m_itemData.GetIcon();
                _skillIcon.preserveAspect = true;
                ((RectTransform)icon.transform).pivot = new Vector2(0f, 0.5f);
                Plugin.Report($"skill hud: label under {hud.m_gpRoot.parent.name}, font {_skillLabel.fontSize}, icon {(_skillIcon.sprite != null ? _skillIcon.sprite.name : "none")}");
            }
            string name = Sim != null && Sim.Skill >= 0 && Sim.Skill < ErData.Skills.Length ? ErData.Skills[Sim.Skill].Name : null;
            bool show = name != null && Active && Settings.SkillName.Value != SkillNameSpot.Off && !Hud.IsUserHidden();
            _skillLabel.gameObject.SetActive(show);
            _skillIcon.gameObject.SetActive(show && _skillIcon.sprite != null);
            if (!show)
            {
                return;
            }
            if (name != _skillShown)
            {
                _skillLabel.text = name;
                _skillShown = name;
            }
            float size = _skillLabel.fontSize * _skillLabel.transform.lossyScale.y;
            // The symbol's left edge, centred in height; it is 1.92 font sizes tall, with a clear border of about 0.2.
            Vector3 at;
            if (_hotbar == null)
            {
                _hotbar = hud.GetComponentInChildren<HotkeyBar>(true);
            }
            if (Settings.SkillName.Value == SkillNameSpot.AboveHotbar && _hotbar != null && _hotbar.transform.childCount > 0)
            {
                ((RectTransform)_hotbar.transform.GetChild(0)).GetWorldCorners(HudCorners);
                at = HudCorners[1] + new Vector3(-0.2f, 1.1f) * size;
            }
            else if (Settings.SkillName.Value == SkillNameSpot.UnderFood && hud.m_foodIcons.Length > 0)
            {
                // Their slots' left edge, below the fork under them.
                ((RectTransform)hud.m_foodIcons[0].transform.parent).GetWorldCorners(HudCorners);
                at = HudCorners[0];
                hud.m_foodIcon.rectTransform.GetWorldCorners(HudCorners);
                at = new Vector3(at.x, Mathf.Min(at.y, HudCorners[0].y)) + new Vector3(-0.2f, -1f) * size;
            }
            else
            {
                // Just right of the power's icon and name block, centred on it. While Valheim hides that block (no
                // power chosen), where it last was shown.
                if (hud.m_gpRoot.gameObject.activeInHierarchy || !_skillAt.HasValue)
                {
                    hud.m_gpRoot.GetWorldCorners(HudCorners);
                    _skillAt = (HudCorners[2] + HudCorners[3]) * 0.5f;
                }
                at = _skillAt.Value + Vector3.right * size * 0.4f;
            }
            var iconRect = (RectTransform)_skillIcon.transform;
            iconRect.sizeDelta = new Vector2(_skillLabel.fontSize * 1.92f, _skillLabel.fontSize * 1.92f);
            iconRect.position = at;
            _skillLabel.transform.position = at + Vector3.right * size * 2.12f;
        }

        /// <summary>SkillFx's phantom: the current act's clip at a frame, retargeted onto this player's bones.</summary>
        private bool PhantomPose(float frame, Quaternion[] local, out Vector3 hips, out Quaternion right, out Quaternion left)
        {
            hips = Vector3.zero;
            right = left = Quaternion.identity;
            Clip clip = Sim != null && Sim.State == StateKind.Act && Clips != null ? Clips.Get(Sim.Act.Id.Def().Source) : null;
            if (clip == null || _retarget == null || local.Length != _retarget.Bones.Count)
            {
                return false;
            }
            if (_phantomEr == null)
            {
                _phantomEr = new ErPose(Clips.Bones.Length);
            }
            Clips.Sample(clip, Mathf.Min(frame, clip.Frames - 1), false, _phantomEr);
            _retarget.Solve(_phantomEr, local, out hips);
            if (_retarget.RightAttach != null)
            {
                right = _retarget.RightAttachRotation(_phantomEr, _bladeRight);
            }
            if (_retarget.LeftAttach != null)
            {
                left = _retarget.LeftAttachRotation(_phantomEr, _bladeLeft, _leftShield ? ShieldFaceAxis : LeftBladeAxis);
            }
            return true;
        }

        private const float FIST_REACH = 0.3f;

        // (Kept: reading every bone's name each tick makes garbage.)
        private readonly Dictionary<string, Transform> _named = new Dictionary<string, Transform>();

        private Transform Bone(string name)
        {
            if (!_named.TryGetValue(name, out Transform bone))
            {
                _named[name] = bone = _retarget.Bones.Find(t => t != null && t.name == name);
            }
            return bone;
        }

        /// <summary>
        /// A bare (or clawed) hand strikes along the whole forearm, elbow to
        /// past the knuckles: the fist moves include elbow strikes.
        /// </summary>
        private void TrackFist(Combat.Blade b, string wrist, string knuckle)
        {
            Transform w = Bone(wrist), k = Bone(knuckle);
            if (w == null || k == null)
            {
                b.Clear();
                return;
            }
            Vector3 dir = (k.position - w.position).normalized;
            Vector3 from = w.parent != null ? w.parent.position : w.position;
            b.Attach = null;
            (Vector3 end, float radius) = wrist == "RightHand" ? _clawRight : _clawLeft;
            Vector3 fist = k.position + dir * FIST_REACH;
            // Worn claws as far and as wide as they are, no less than a fist.
            b.Move(from, radius > 0f && Vector3.Dot(w.TransformPoint(end) - fist, dir) + radius > 0f ? w.TransformPoint(end) : fist);
            b.Radius = radius;
        }

        /// <summary>A sword's blade starts this far along it from the hand (the guard sits just past the grip). ESTIMATED.</summary>
        private const float SwordGuard = 0.1f;

        private void Track(Combat.Blade b, Transform attach, Vector3 axis, Vector2 range, Vector3 offset = default)
        {
            if (attach == null || axis == Vector3.zero || !Shown(b.Instance))
            {
                b.Clear();
                return;
            }
            b.Attach = attach;
            b.HeldA = offset + axis * range.x;
            b.HeldB = offset + axis * range.y;
            b.Move(attach.TransformPoint(b.HeldA), attach.TransformPoint(b.HeldB));
        }

        // --- Every frame ---------------------------------------------------------

        /// <summary>The player animator's update mode as Valheim's player prefab has it (null until the prefab is found).</summary>
        private static AnimatorUpdateMode? _valheimUpdateMode;

        /// <summary>
        /// The pose is written once a frame, before Valheim's animator would next
        /// run. Another mod setting the player's animator to update every rendered
        /// frame (ValheimPerformanceOverhaul does, on spawn) has the animator write
        /// over it before the frame is drawn: Valheim's own mode is put back.
        /// </summary>
        private void KeepUpdateMode()
        {
            if (_animator == null)
            {
                return;
            }
            if (!_valheimUpdateMode.HasValue)
            {
                Animator prefab = ZNetScene.instance?.GetPrefab("Player")?.GetComponentInChildren<Animator>(true);
                if (prefab == null)
                {
                    return;
                }
                _valheimUpdateMode = prefab.updateMode;
            }
            if (_animator.updateMode != _valheimUpdateMode.Value)
            {
                Plugin.Report($"player animator updates {_animator.updateMode} (another mod's change): back to Valheim's {_valheimUpdateMode.Value}");
                _animator.updateMode = _valheimUpdateMode.Value;
            }
        }

        /// <summary>Game.m_staminaRegenRate is the setting's now, not the world's.</summary>
        private static bool _regenSet;
        /// <summary>What this player's own Eitr rate has been multiplied by (Settings.EitrRegenScale).</summary>
        private float _eitrScale = 1f;

        private void Update()
        {
            KeepUpdateMode();
            // Less than deltaTime after an extra physics step's pose (PoseForStep), which already moved the pose's timers on.
            float poseDt = Time.time - _posedAt;
            _posedAt = Time.time;
            if (Remote)
            {
                if (Active && Sim != null)
                {
                    Pose(Sim, poseDt, (Time.time - Time.fixedTime) / Consts.DT, _clock + (Time.time - Time.fixedTime));
                }
                WritePose();
                DriveTrails();
                return;
            }
            if (_vp != VPlayer.m_localPlayer)
            {
                return;
            }
            // Here, not in Awake: every player's character has a Controller, and the local player is known only after spawning.
            Local = this;
            HookBeforeCloth();
            float eitrScale = Settings.On ? Settings.EitrRegenScale.Value : 1f;
            if (_eitrScale != eitrScale)
            {
                // (Valheim multiplies this by all else: gear, meads, rest.)
                _vp.m_eiterRegen *= eitrScale / _eitrScale;
                _eitrScale = eitrScale;
            }
            if (!Settings.On)
            {
                Hands.Release(_vp);
                if (_regenSet)
                {
                    // Switched off in play: the world's own rate again, as Game.UpdateWorldRates reads it.
                    _regenSet = false;
                    Game.m_staminaRegenRate = ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey("staminaregenrate", out string rate)
                        && float.TryParse(rate, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out float own) ? own / 100f : 1f;
                }
            }
            else
            {
                Hands.TakeCrossbow(_vp);
                Game.m_staminaRegenRate = Settings.StaminaRegenRate.Value / 100f;
                _regenSet = true;
            }
            bool wanted = Wanted(out Why);
            if (wanted && !Active)
            {
                Enter();
            }
            else if (!wanted && Active)
            {
                Exit();
            }
            if (!Active)
            {
                FadeOutPose(Time.deltaTime);
                WritePose();
                return;
            }
            SyncEquipment(force: false);
            SkillWheel.WarmUp();
            Sim.Skill = SkillFor(Sim.Grip == Grip.TwoHandLeft ? Left : Right);
            _combat.BoostHeld(InHands);
            RoarHeld();
            if (_playerController == null)
            {
                _playerController = _vp.GetComponent<PlayerController>();
            }
            bool input = TakeInput != null && _playerController != null && TakeInput(_playerController, false);
            // Valheim lets the player walk with the inventory or map open; only attacks are held back.
            bool menu = InventoryGui.IsVisible() || Minimap.IsOpen() || StoreGui.IsVisible() || Hud.IsPieceSelectionVisible();
            float camYaw = GameCamera.instance != null ? GameCamera.instance.transform.eulerAngles.y : transform.eulerAngles.y;
            // A gamepad gets no input at all with the inventory open (Valheim's TakeInput);
            // LeftJoystickInventory and DodgeInInventory let the stick walk and B dodge there.
            bool padInventory = !input && ZInput.IsGamepadActive() && InventoryGui.IsVisible() && !Menu.IsVisible()
                                && (Settings.LeftJoystickInventory.Value || Settings.DodgeInInventory.Value);
            Bindings.MoveValheimButtons(Active);
            // Through a Forsaken power's animation the player stands still, as in Valheim. (An emote ends on any
            // input, Patches.SetControls, so that goes on.)
            bool powering = Powering();
            _bindings.Gather(!powering && (input || padInventory || Bindings.ForcedStick.HasValue || Bindings.Forced.Count > 0), menu, camYaw, padInventory, Hud.InRadial());
            LockSwitching(input && !menu && !Hud.InRadial());
            ReadySpells(input && !menu && !Hud.InRadial());
            // Every rendered frame, at this frame's point between sim ticks (the
            // physics step runs at 50 Hz: a pose made there steps visibly).
            Pose(Sim, poseDt, (_acc + Time.time - Time.fixedTime) / Consts.DT, _clock + (Time.time - Time.fixedTime));
            // Written here, before Unity updates particles (and cloth): a torch's
            // flame emitted from where Valheim's animator had left the hand
            // trailed fire between the two places.
            WritePose();
            DriveTrails();
        }

        // MagicaCloth simulates capes just before the LateUpdate scripts
        // (MagicaManager.beforeLateUpdateDelegate): a pose written in LateUpdate
        // reaches the cloth a frame late, against a body it wasn't simulated
        // on, and capes thrash. The pose is written ahead of the cloth, first
        // in its list (re-hooked every frame: others may reorder it), and in
        // LateUpdate only on a frame the hook didn't run.
        private static readonly MagicaCloth2.MagicaManager.UpdateMethod BeforeCloth = () =>
        {
            foreach (Controller c in All)
            {
                c.WritePose();
            }
        };
        private static MagicaCloth2.MagicaManager.UpdateMethod _hooked;
        private int _posedFrame = -1;

        // Swing trails on posed players, by owner (null: not a player's); and whether a trail step is ours.
        private static readonly Dictionary<MeleeWeaponTrail, Controller> TrailOwners = new Dictionary<MeleeWeaponTrail, Controller>();
        private static bool _drivingTrails;
        private static readonly List<MeleeWeaponTrail> TrailScratch = new List<MeleeWeaponTrail>();

        /// <summary>
        /// Valheim samples a swing trail on each physics step (50 Hz, MonoUpdaters). The
        /// frame's first step still had the last frame's pose, so on a dip in the frame
        /// rate a trail point came from an older pose and the arc kinked, and at a fast
        /// swing's speed (Milady's) the points sat 0.4 m apart. A posed player's trails
        /// sample here instead, every rendered frame, right after the pose is written.
        /// </summary>
        internal static bool TrailDrivenHere(MeleeWeaponTrail trail)
        {
            if (_drivingTrails)
            {
                return false;
            }
            Controller owner = TrailOwner(trail);
            return owner != null && owner.Active;
        }

        private static Controller TrailOwner(MeleeWeaponTrail trail)
        {
            if (!TrailOwners.TryGetValue(trail, out Controller owner))
            {
                if (TrailOwners.Count > 256)
                {
                    // Items come and go: forget the destroyed ones.
                    foreach (MeleeWeaponTrail gone in TrailOwners.Keys.Where(k => k == null).ToList())
                    {
                        TrailOwners.Remove(gone);
                    }
                }
                owner = trail != null ? trail.GetComponentInParent<Controller>() : null;
                TrailOwners[trail] = owner;
            }
            return owner;
        }

        private void DriveTrails()
        {
            if (!Active || Time.deltaTime <= 0f)
            {
                return;
            }
            Combat.FollowAddedTrails();
            TrailScratch.Clear();
            foreach (IMonoUpdater u in MeleeWeaponTrail.Instances)
            {
                if (u is MeleeWeaponTrail t && t != null && TrailOwner(t) == this)
                {
                    TrailScratch.Add(t);
                }
            }
            _drivingTrails = true;
            try
            {
                foreach (MeleeWeaponTrail t in TrailScratch)
                {
                    t.CustomFixedUpdate(Time.deltaTime);
                }
            }
            finally
            {
                _drivingTrails = false;
            }
        }

        private void WritePose()
        {
            if (_posedFrame == Time.frameCount)
            {
                return;
            }
            _posedFrame = Time.frameCount;
            _pose?.Write();
            Reach();
        }

        private float _posedAt;
        private int _stepFrame = -1;

        /// <summary>Before each physics step (MonoUpdaters.FixedUpdate, whose last updater is the swing trails).</summary>
        internal static void BeforePhysicsStep()
        {
            foreach (Controller c in All)
            {
                try
                {
                    c.PoseForStep();
                }
                catch (System.Exception e)
                {
                    // Thrown from here it would stop every Valheim updater in this physics step.
                    Plugin.Report("pose for a physics step failed: " + e);
                }
            }
        }

        /// <summary>
        /// Valheim's animator runs after each physics step and overwrites the
        /// bones. A slow frame has several steps, and from the second on the
        /// swing trail and the blades would read Valheim's pose (the tip 2 m off
        /// the swing): those steps get the pose at their own time. Not outside
        /// attacks, where nothing reads the bones in the physics step.
        /// </summary>
        private void PoseForStep()
        {
            // The frame's first step still has the pose the last Update wrote.
            if (_stepFrame != Time.frameCount)
            {
                _stepFrame = Time.frameCount;
                return;
            }
            if (!Active || Sim == null || Sim.State != StateKind.Act && !Sim.AirAttackState.HasValue)
            {
                return;
            }
            // This step hasn't run yet: the sim and clock are a step behind Time.time here.
            float step = Time.fixedDeltaTime;
            Pose(Sim, Time.time - _posedAt, (_acc + step) / Consts.DT, _clock + step, feet: false);
            _posedAt = Time.time;
            _pose?.Write();
            Reach();
        }

        private static bool _clothFailed;

        private static void HookBeforeCloth()
        {
            if (_clothFailed)
            {
                return;
            }
            try
            {
                MagicaCloth2.MagicaManager.UpdateMethod now = MagicaCloth2.MagicaManager.beforeLateUpdateDelegate;
                if (now != null && ReferenceEquals(now, _hooked))
                {
                    return;
                }
                System.Delegate[] list = now?.GetInvocationList();
                if (list == null || list.Length == 0 || !list[0].Equals(BeforeCloth))
                {
                    var rest = (MagicaCloth2.MagicaManager.UpdateMethod)System.Delegate.Remove(now, BeforeCloth);
                    MagicaCloth2.MagicaManager.beforeLateUpdateDelegate = (MagicaCloth2.MagicaManager.UpdateMethod)System.Delegate.Combine(BeforeCloth, rest);
                }
                _hooked = MagicaCloth2.MagicaManager.beforeLateUpdateDelegate;
            }
            catch (System.Exception e)
            {
                // Without MagicaCloth the LateUpdate write still poses the body.
                Plugin.Report("cloth hook failed: " + e.Message);
                _clothFailed = true;
            }
        }

        private double _netTime;

        /// <summary>The clock jumped (a replay skipped through, or a sleep): another player's spells of before are gone, and what they do now shows at once, paused too.</summary>
        private void AfterSkip()
        {
            double was = _netTime;
            _netTime = ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0;
            if (was == 0.0 || System.Math.Abs(_netTime - was - Time.deltaTime) < 1.0)
            {
                return;
            }
            _caster?.Clear();
            _worn.Clear();
            _castFrame = -1f;
            FixedUpdate();
        }

        private void LateUpdate()
        {
            if (Remote)
            {
                AfterSkip();
            }
            WritePose();
            _fx?.LateUpdate();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            CastFrame();
            _spent += this == Local ? watch.Elapsed.TotalMilliseconds : 0.0;
            if (Active && Commands.Tracing)
            {
                ChestPitch = MeasureChest();
                Transform head = _retarget?.Hips != null ? FindDeep(_retarget.Hips, "Head") : null;
                HeadDebug = head != null ? $"{Vector3.SignedAngle(transform.forward, Vector3.ProjectOnPlane(head.forward, transform.up), transform.up):0},{head.forward.y * Mathf.Rad2Deg:0}" : "";
                Transform lh = _retarget?.Hips != null ? FindDeep(_retarget.Hips, "LeftHand") : null;
                Vector3 l = lh != null ? transform.InverseTransformPoint(lh.position) : Vector3.zero;
                Transform rh = _retarget?.Hips != null ? FindDeep(_retarget.Hips, "RightHand") : null;
                Vector3 r = rh != null ? transform.InverseTransformPoint(rh.position) : Vector3.zero;
                int erRh = Clips.Bone("R_Hand");
                Vector3 er = erRh >= 0 ? _chooser.Shown.Pos[erRh] : Vector3.zero;
                HandDebug = $"rhand {r.x:0.00},{r.y:0.00},{r.z:0.00} er {er.x:0.00},{er.y:0.00},{er.z:0.00} lhand {l.x:0.000},{l.y:0.000},{l.z:0.000} grip {_grip:0.00} raw {_gripRaw:0.00} erOff {_retarget?.GripErOff:0.000} along {_retarget?.GripErAlong:0.000} armOut {_armOut:0.000} shaft {_shaftOut.magnitude:0.000} slide {_chooser?.SlideRight:0.00}/{OnShaft(_chooser?.SlideRight ?? 0f, _shaftRight):0.00}";
            }
            if (Settings.On)
            {
                // Also while Valheim moves the player (a workbench): two sheathed weapons hang crossed, not one over the other.
                CrossSheathed();
            }
            if (!Active)
            {
                return;
            }
            // Locked on, the camera (which follows the player's look) turns to the target.
            Vector3? at = LockPoint();
            if (!at.HasValue && Hud.InRadial())
            {
                // Valheim stops updating the look while its radial menu is open, and the eye
                // (a child of the body) then turns with it: walking sideways spun player and camera.
                _vp.SetMouseLook(Vector2.zero);
            }
            if (at.HasValue)
            {
                Vector3 dir = at.Value - _vp.GetEyePoint();
                dir.y = Mathf.Min(dir.y, 0f) - 0.25f * dir.magnitude * 0.3f;
                _vp.SetLookDir(Vector3.Slerp(_vp.GetLookDir(), dir.normalized, 1f - Mathf.Exp(-12f * Time.deltaTime)));
            }
            else if (TakeRecenter())
            {
                _vp.SetLookDir(transform.forward, 0.2f);
            }
            else
            {
                AutoRotateCamera();
            }
        }

        /// <summary>CameraAutoRotation: fastest turn (degrees a second, moving straight across the view at a run). ESTIMATE.</summary>
        private const float AutoRotateRate = 60f;
        /// <summary>CameraAutoRotation: how long after the right stick turns the camera it is left alone (s).</summary>
        private const float AutoRotateHold = 3f;
        private float _autoRotateIdle;

        /// <summary>
        /// CameraAutoRotation (gamepad, no lock-on): the look turns toward the way the body moves,
        /// most when moving across the view, not at all moving straight away or toward it.
        /// </summary>
        private void AutoRotateCamera()
        {
            if (!Settings.CameraAutoRotation.Value || !(ZInput.IsGamepadActive() || Commands.AsGamepad) || Hud.InRadial() || InventoryGui.IsVisible() || Minimap.IsOpen())
            {
                return;
            }
            _autoRotateIdle = Mathf.Abs(ZInput.GetJoyRightStickX()) > 0.1f ? 0f : _autoRotateIdle + Time.deltaTime;
            Vector3 moved = (_tickTo - _tickFrom) / Consts.DT;
            moved.y = 0f;
            float speed = moved.magnitude;
            if (_autoRotateIdle < AutoRotateHold || speed < 0.5f)
            {
                return;
            }
            Vector3 look = _vp.GetLookDir();
            look.y = 0f;
            if (look.sqrMagnitude < 1e-4f)
            {
                return;
            }
            float off = Vector3.SignedAngle(look, moved, Vector3.up);
            // Moving toward the camera (off near ±180) the sine is ~0 too: the camera doesn't swing round.
            float rate = AutoRotateRate * Mathf.Sin(off * Mathf.Deg2Rad) * Mathf.Clamp01(speed / ErData.RUN_SPEED);
            _vp.SetMouseLook(new Vector2(rate * Time.deltaTime, 0f));
        }

        // --- The physics step (Character.UpdateMotion is replaced by this) -------

        // The body's (and so the camera's) height on foot, smoothed (GroundY).
        private float _groundY, _groundRate;

        /// <summary>
        /// The height the body is sent to after a tick. On foot over uneven
        /// ground the sim's height climbs in uneven steps (its cast moves from one
        /// terrain facet to the next: 9 then 19 cm a tick up a 56° slope) and the
        /// body, and the camera on it, jittered: there it runs on at the slope's
        /// smoothed rate, kept within 12 cm of the sim's (PhysX holding the body
        /// back that little is ignored). Steps, the air and teleports are the sim's as they are.
        /// </summary>
        private float GroundY(Vector3 to, Vector3 from)
        {
            float simY = to.y, change = simY - _groundY;
            float moved = new Vector2(to.x - from.x, to.z - from.z).magnitude;
            bool planted = !Sim.Airborne() && Sim.State != StateKind.Air && Sim.State != StateKind.Dead;
            if (!planted || Mathf.Abs(change) > 0.12f + 1.2f * moved)
            {
                _groundRate = 0f;
                return _groundY = simY;
            }
            _groundRate += (change / Consts.DT - _groundRate) * (1f - Mathf.Exp(-10f * Consts.DT));
            float y = _groundY + _groundRate * Consts.DT;
            y += (simY - y) * (1f - Mathf.Exp(-12f * Consts.DT));
            // Never under the ground, and on steep ground a little clear of it, where its contact drags the capsule back down the slope.
            float lift = _level != null ? 0.03f * Mathf.InverseLerp(0.9f, 0.7f, _level.GroundNormal.y) : 0f;
            return _groundY = Mathf.Clamp(y, simY + lift, simY + 0.12f);
        }

        /// <summary>Test harness (ytrace): the ground model and how far PhysX last held the body from where it was sent.</summary>
        internal PhysicsLevel Level => _level;
        internal Vector3 LastMiss;
        internal float HipsY => _bodyY;

        /// <summary>Test harness: the drawn hips' height in the world.</summary>
        internal float DrawnHipsY => _retarget?.Hips != null ? _retarget.Hips.position.y : 0f;
        internal float AimShown => _chooser?.AimShown ?? 0f;
        internal string ShownClip => _chooser?.Clip;
        internal float PoseWeight => _weight;
        internal string FeetDebug => _retarget == null ? "" : $"sink {_retarget.LastSink:0.000} feet {_retarget.FootLift[0]:0.000} {_retarget.FootLift[1]:0.000}";
        /// <summary>Test harness: the chest's pitch against the body (degrees, up positive).</summary>
        internal float ChestPitch;
        internal string HandDebug;
        /// <summary>Test harness (ytrace): the head bone's facing against the body (yaw, pitch in degrees).</summary>
        internal string HeadDebug;
        private float _armOut, _gripRaw;
        /// <summary>How far the two-handed weapon is held out from where ER has it, off the torso (character space, eased).</summary>
        private Vector3 _shaftOut;
        private const float SHAFT_OUT = 0.25f;

        private void Regrip(Vector3 hips) =>
            _grip = _retarget.GripLeftHand(_chooser.Shown, _local, hips, _gripHold, _chooser.GuardAlong, _chooser.GuardWeight, _chooser.SlideRight);
        private readonly Quaternion[] _leftArmShown = new Quaternion[3];
        private bool _leftArmHeld;
        private float _leftArmEase;

        /// <summary>
        /// While the left arm is pushed out of the torso, its rotations ease from the
        /// last frame's (about 40 ms). Crossing the body through the torso's middle
        /// (two-handed grips, Milady's heavy as its second swing ends) the push's way
        /// out flipped between front and back from one frame to the next: the hand
        /// jumped 10-20 cm each way.
        /// </summary>
        private void SteadyLeftArm(float pushed, float dt)
        {
            int[] arm = _retarget.ArmBones(1);
            if (arm == null || arm.Any(i => i < 0))
            {
                return;
            }
            // On for a moment after the push ends too, so the arm eases back onto the handle, not snaps.
            _leftArmEase = pushed > 0.005f ? 0.12f : Mathf.Max(_leftArmEase - dt, 0f);
            if (_leftArmEase > 0f && _leftArmHeld && dt > 0f)
            {
                float k = 1f - Mathf.Exp(-25f * dt);
                for (int i = 0; i < 3; i++)
                {
                    _local[arm[i]] = Quaternion.Slerp(_leftArmShown[i], _local[arm[i]], k);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                _leftArmShown[i] = _local[arm[i]];
            }
            _leftArmHeld = true;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            foreach (Transform c in t.GetComponentsInChildren<Transform>())
            {
                if (c.name == name)
                {
                    return c;
                }
            }
            return null;
        }

        private float MeasureChest()
        {
            {
                Transform chest = _retarget?.Hips != null ? _retarget.Hips.Find("Spine/Spine1/Spine2") : null;
                if (chest == null)
                {
                    return 0f;
                }
                Vector3 up = transform.InverseTransformDirection(chest.up);
                return Mathf.Atan2(-up.z, up.y) * Mathf.Rad2Deg;
            }
        }

        public void FixedTick(float dt)
        {
            _clock += dt;
            RootMotion(_vp) = Vector3.zero;
            // Valheim's own landing (fall damage, land sound) reads the highest
            // point since the ground: track it as its UpdateMotion would.
            // The two timers the replaced UpdateMotion advances: without them
            // OnCollisionStay ignores every contact (m_jumpTimer < 0.1), so
            // Valheim never touches ground: no fall damage, no ground material.
            LastGroundTouch(_vp) += dt;
            JumpTimer(_vp) += dt;
            if (!_vp.IsOnGround())
            {
                MaxAirAltitude(_vp) = Mathf.Max(MaxAirAltitude(_vp), _body.position.y);
            }
            Running(_vp) = false;
            _body.useGravity = false;
            _steps?.Silence(Sim, _pose != null ? _pose.LegsTurn : 0f, ValheimBlocks(Sim));

            // Collision is PhysX's: wherever the body fell short of where it
            // was sent, the sim is held back by as much.
            Vector3 miss = _body.position - _expected;
            LastMiss = miss;
            Stabbed(new Vector2(miss.x, miss.z).magnitude);
            if (miss.magnitude > 2f)
            {
                // Teleported (or pushed far): start again from the body.
                Sim.Pos = Space.ToSim(_body.position);
                _tickFrom = _tickTo = _expected = _body.position;
                _groundY = _body.position.y;
            }
            else
            {
                if (Mathf.Abs(miss.y) <= 0.3f)
                {
                    miss.y = 0f;
                }
                if (new Vector2(miss.x, miss.z).magnitude > 0.01f || miss.y != 0f)
                {
                    Vec3 shift = Space.ToSim(_expected + miss) - Space.ToSim(_expected);
                    Sim.Pos.X += shift.X;
                    Sim.Pos.Z += shift.Z;
                    Sim.Pos.Y += shift.Y;
                    _tickFrom += miss;
                    _tickTo += miss;
                    _groundY += miss.y;
                }
            }

            // Valheim's pushback (traps only, see Patches.RpcDamaged): at 20 m/s its way while it lasts.
            Vector3 push = PushForce(_vp);
            if (push != Vector3.zero && Sim.State != StateKind.Dead)
            {
                _level.Slide(ref Sim.Pos, Space.ToSim(push.normalized * (20f * dt)));
            }
            // Standing on a moving body (a ship's deck, a lox's back): carried along,
            // as Character.ApplyGroundForce. Off it (a jump, a fall) its speed carries on until the ground.
            if (!Sim.Airborne() && Sim.State != StateKind.Air)
            {
                Rigidbody under = _level.GroundBody;
                _carry = under != null ? under.GetPointVelocity(_body.position) : Vector3.zero;
                _carry.y = 0f;
            }
            Sim.Pos.X -= _carry.x * dt;
            Sim.Pos.Z += _carry.z * dt;

            _acc += dt;
            while (_acc >= Consts.DT)
            {
                _acc -= Consts.DT;
                _tickFrom = Space.ToUnity(Sim.Pos);
                _tickFrom.y = _groundY;
                _yawFrom = Space.YawToUnityDeg(Sim.Yaw);
                Tick(_bindings.Take());
                _tickTo = Space.ToUnity(Sim.Pos);
                _tickTo.y = GroundY(_tickTo, _tickFrom);
                _yawTo = Space.YawToUnityDeg(Sim.Yaw);
            }

            GroundContact();

            SimPlayer p = Sim;
            float alpha = Mathf.Clamp01(_acc / Consts.DT);
            Vector3 target = Vector3.Lerp(_tickFrom, _tickTo, alpha);
            _body.linearVelocity = (target - _body.position) / dt;
            _expected = target;
            _body.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(_yawFrom, _yawTo, alpha), 0f);
            HandVisuals(p);
            SkillWind(p);
            Fx.Bind(_retarget?.Bones, _retarget?.RightAttach, _retarget?.LeftAttach, _retarget?.Hips, PhantomPose);
            Fx.Target = LockTarget;
            (Fx.Coat, Fx.CoatItem) = WeaponCoat();
            _combat.GhostBlade = Fx.GhostBlade;
            Fx.Update(p, _rightBlade, _leftBlade, true,
                      (h, stagger) => _combat.ShotStrike(_vp, Sim, AttackItem(Sim.Act.Id, -1), h, stagger), _combat.Boosting, _vp.GetLookDir());
            SkillHud();
            SpellHud();
            Publish(true);
            DrawHitboxes();
            // (Valheim's own block walks, and steps, itself.)
            if (_chooser != null && _chooser.Shown != null && !ValheimBlocks(p))
            {
                Vector3 v = (_tickTo - _tickFrom) / Consts.DT;
                _steps?.Feet(p, _chooser.Shown, new Vector2(v.x, v.z).magnitude);
            }
        }

        /// <summary>
        /// Valheim's ground contact from the sim's ground (OnCollisionStay sees
        /// few contacts of a body moved by velocity without gravity): footstep
        /// and landing materials, landings and fall damage (UpdateGroundContact),
        /// the slide sound, and steps on steep ground sprinted up (wall run).
        /// </summary>
        private void GroundContact()
        {
            bool grounded = !Sim.Airborne() && Sim.State != StateKind.Air && Sim.State != StateKind.Dead;
            if (grounded && _level.GroundCollider != null)
            {
                HasGroundContact(_vp) = true;
                ContactNormal(_vp) = _level.GroundNormal;
                ContactPoint(_vp) = _level.GroundPoint;
                LowestContact(_vp) = _level.GroundCollider;
            }
            Sliding(_vp) = grounded && _level.Slippage > 0.5f;
            WallRunning(_vp) = grounded && Sim.Sprinting && _level.OnSteep;
        }

        /// <summary>HitboxDebug: each held item's hit capsule always (green, red while a hit window is open) and the sim's ER blade capsule in its windows (yellow).</summary>
        private void DrawHitboxes()
        {
            Hitboxes.Begin();
            if (Settings.HitboxDebug.Value && Active)
            {
                Color c = _combat.Live ? Hitboxes.Live : Hitboxes.Idle;
                foreach (Combat.Blade b in new[] { _rightBlade, _leftBlade })
                {
                    if (b.Valid)
                    {
                        Hitboxes.Capsule(b.A, b.B, Mathf.Max(b.Radius, _combat.Live ? _combat.Radius : 0.05f), c);
                    }
                }
                if (_combat.Live)
                {
                    foreach ((Vector3 a, Vector3 e) in _combat.ErCapsules)
                    {
                        Hitboxes.Capsule(a, e, _combat.Radius, Hitboxes.ErBlade);
                    }
                }
                var aoe = _combat.AoeShown;
                if (Time.time - aoe.Time < 0.5f)
                {
                    // The slam's sphere, as a flat disc seen from above: a short fat capsule.
                    Hitboxes.Capsule(aoe.At - Vector3.up * 0.01f, aoe.At + Vector3.up * 0.01f, aoe.Radius, Hitboxes.Live);
                }
            }
            if (Settings.IframeDebug.Value && Active && Sim.Invincible())
            {
                // The whole body, while hits pass through it.
                Hitboxes.Capsule(transform.position + Vector3.up * 0.35f, transform.position + Vector3.up * 1.55f, 0.35f, Hitboxes.Iframes);
            }
            else if (Settings.IframeDebug.Value && Active && LegsClear() && _retarget?.Hips != null)
            {
                // Only the legs, in a jump: blows below the hips pass under.
                Hitboxes.Capsule(transform.position + Vector3.up * 0.15f, _retarget.Hips.position, 0.25f, Hitboxes.Iframes);
            }
            if (Settings.HyperarmorDebug.Value && Active && Hyperarmor.On(Sim))
            {
                Hitboxes.Capsule(transform.position + Vector3.up * 0.65f, transform.position + Vector3.up * 1.25f, 0.65f, Hitboxes.Armored);
            }
            Hitboxes.End();
        }

        private static readonly System.Action<Character> StopEmote = AccessTools.MethodDelegate<System.Action<Character>>(AccessTools.Method(typeof(Character), "StopEmote"));

        private void Tick(Input inp)
        {
            // An emote (sitting too) ends on moving or any button, as in Valheim (whose own check sees none of Eldenheim's input).
            if ((inp.Wish(out _) || inp.Dodge.Pressed || inp.Jump.Pressed || inp.Light.Pressed || inp.Heavy.Pressed || inp.Guard.Pressed
                 || inp.Skill.Pressed || inp.Crouch) && _vp.InEmote())
            {
                StopEmote(_vp);
            }
            Exhaustion();
            // The sim's stamina is a view of Valheim's, in the sandbox's units.
            float scale = ErData.MAX_STAMINA / Mathf.Max(_vp.GetMaxStamina(), 1f);
            Sim.Stamina = _vp.GetStamina() * scale;
            // As Valheim: asking to sprint, roll or jump on an empty bar flashes it.
            if (Sim.Stamina <= 0f && (inp.Jump.Pressed || inp.Dodge.Held || inp.Dodge.Released))
            {
                Hud.instance?.StaminaBarEmptyFlash();
            }
            Sim.Hp = ErData.MAX_HP;
            _level.CastFrom = Space.ToUnity(Sim.Pos).y + PhysicsLevel.CastUp;

            TrackBlades();
            Locking(inp);
            FinishSwap();
            if (!_swapping && !Sim.SwapState.HasValue && !_skillFromLeft && Right == _lastRight && Left == _lastLeft)
            {
                (_chosenRight, _chosenLeft, _chosenGrip) = (Right, Left, Sim.Grip);
            }
            if (Hands.IsPair(Right))
            {
                // Paired weapons are one item for both hands: always held as the pair.
                inp.TwoHandRight = inp.TwoHandLeft = false;
            }
            if (BowHeld(Sim))
            {
                inp.TwoHandRight = inp.TwoHandLeft = false;
            }
            if (_leftShield)
            {
                // A shield is never held two-handed.
                inp.TwoHandLeft = false;
            }
            Sim.EmptyHandGuards = Settings.EmptyHandGuard.Value;
            // (Not with Warfare's crossbows: the guard button is their aim.)
            Sim.RangedGuards = Settings.BowBlock.Value && !Echo.Sights(_vp.GetCurrentWeapon());
            Sim.BetterJumping = Settings.BetterJumping.Value;
            Sim.ShortRunLandings = true;
            Sim.InstantSprint = Settings.SeparateSprint.Value;
            // Paired weapons work as claws do: light attacks (their power-stance
            // set), guard on the guard button.
            Sim.PairedOnLight = Hands.IsPair(Right) && Right.m_shared.m_skillType != Skills.SkillType.Unarmed;
            // As Elden Ring: a Main-gauche in the left hand power-stances with a thrusting sword.
            Sim.PairsLeft = Weapon("Main-gauche");
            Sim.PairsRight = Weapon("Rapier");
            Sim.PairByType = true;
            if (Sim.HeavyFollowUps.Count == 0)
            {
                foreach (string heavy in new[] { "Flaming Strike", "Flame Skewer", "Raging Beast", "Dynastic Sickleplay", "Blinkbolt: Twinaxe",
                                                 "Blinkbolt: Long-hafted Axe", "Glintblade Phalanx", "Tremendous Phalanx", "Glintstone Dart", "Solitary Moon Slash",
                                                 "Storm Kick", "Dynast's Finesse", "Earthshaker", "Waves of Darkness" })
                {
                    Sim.HeavyFollowUps.Add(ErData.SkillIndex(heavy));
                }
            }
            Sim.HeavyDebounce = 1f;
            Sim.DodgeIframes = Settings.ValheimIframes.Value ? ValheimDodgeIframes * Consts.ANIM_FPS : 0f;
            Sim.FeintIframes = Settings.FeintIframes.Value ? 7f : 0f;
            Sim.AttacksFaceCamera = Settings.AttackTowardCamera.Value;
            Sim.DodgeRecovery = Settings.ValheimIframes.Value ? ValheimDodgeGap : 0f;
            if (Picking)
            {
                // As ER: picking something up, you walk (no running, sprinting or rolling) until it's done.
                inp.Walk = true;
                inp.Dodge = default;
            }
            if (inp.Tilt() >= Consts.STICK_DEADZONE)
            {
                // Moving off a fire: Eldenheim's walk again (Valheim's interact pose would slide along with no steps).
                _feedStart = -100f;
            }
            if (_vp.IsEncumbered() || StatusSpeed() <= 0f)
            {
                // As Valheim: encumbered (or held fast, Immobilized) there's no jumping, dodging or running.
                inp.Jump = default;
                inp.Dodge = default;
            }
            AirAndSkills(inp);
            Character aim = LockTarget != null ? LockTarget : AutoTarget(inp);
            Vec3? target = aim != null ? Space.ToSim(aim.transform.position) : (Settings.AttackTowardCamera.Value != Casting ? null : ThrowFacing()) ?? GuardFacing(inp) ?? AimFacing();
            AimInput(ref inp);
            SpendStab(ref inp);
            LoadsIn();
            Sim.AimPitch = RangedPitch(inp.CamYaw) ?? FreeAim(aim);
            bool wasActing = Sim.State == StateKind.Act;
            ActionId wasAct = Sim.Act.Id;
            float wasF = Sim.Act.F;
            bool wasAir = Sim.AirAttackState.HasValue;
            _wasAirF = Sim.AirAttackState?.F ?? -1f;
            _level.NoSlide = Sim.Sprinting;
            Vec3 before = Sim.Pos;
            Ghost();
            // (An attack pressed before Raptor's lift: up at once, so the press is heard in the air, a jump attack.)
            RaptorAir(inp.Light.Pressed || inp.Heavy.Pressed);
            if (inp.Skill.Pressed && OffHandSkill())
            {
                // As Elden Ring: a main hand with No Skill plays the off-hand's, with the off-hand's armament (held in both
                // hands for it, no swap, until the skill is done).
                Sim.Grip = Grip.TwoHandLeft;
                Sim.Skill = SkillFor(Left);
                _skillFromLeft = Sim.SkillFromLeft = true;
                _quietSheathUntil = Time.time + 0.3f;
            }
            Sim.Step(inp, _level, target, InCombat());
            Shards.Tick(_vp, Sim);
            if (_skillFromLeft && !(Sim.State == StateKind.Act && SimPlayer.IsSkill(Sim.Act.Id)) && Sim.Buffer != Req.Skill)
            {
                _skillFromLeft = Sim.SkillFromLeft = false;
                if (Sim.Grip == Grip.TwoHandLeft && !Sim.SwapState.HasValue)
                {
                    Sim.Grip = Grip.OneHand;
                    _quietSheathUntil = Time.time + 0.3f;
                }
            }
            if (!wasAir && Sim.AirAttackState is AirAttack back && back.Resumed)
            {
                Log.Add($"jump attack: off an edge at frame {back.F:0}, back in the air");
            }
            Ice(before);
            RaptorAir(false);
            Combat.AimAt = LockTarget != null ? LockTarget.GetCenterPoint() : (Vector3?)null;
            _combat.AfterTick(_vp, Sim, _rightBlade, _leftBlade, Log);
            LoadsOut();
            RangedSounds();
            FlushSwingLog();
            Steps.Started started = _steps?.AfterTick(Sim) ?? Steps.Started.None;
            GuardCounterSound();

            // Stamina is Valheim's: its own costs for moving, the weapon's for attacking.
            switch (started)
            {
                case Steps.Started.Jump:
                    JumpStamina();
                    // As Character.Jump: leave the ground behind for a moment.
                    LastGroundTouch(_vp) = 1f;
                    JumpTimer(_vp) = 0f;
                    break;
                case Steps.Started.Dodge:
                    Use("dodge", DodgeStamina?.Invoke(_vp, null) is float d ? d : _vp.m_dodgeStaminaUsage);
                    _vp.RaiseSkill(Skills.SkillType.Dodge, 0.1f);
                    Echo.Dodged(_vp);
                    break;
            }
            if (Sim.Sprinting && Sim.State == StateKind.Ground)
            {
                RunStamina(Consts.DT);
            }
            ChargeAttacks(wasActing && wasAct.Equals(Sim.Act.Id) && Sim.Act.F >= wasF ? wasF : -1f, wasAir);
            PauseRegen();
            Sneak(Consts.DT);
            NoiseFor(Sim);
        }

        private static readonly AccessTools.FieldRef<VPlayer, float> StaminaField = AccessTools.FieldRefAccess<VPlayer, float>("m_stamina");
        private static readonly AccessTools.FieldRef<VPlayer, float> RegenTimer = AccessTools.FieldRefAccess<VPlayer, float>("m_staminaRegenTimer"),
            EitrRegenTimer = AccessTools.FieldRefAccess<VPlayer, float>("m_eitrRegenTimer");

        /// <summary>
        /// Valheim stops regenerating only in its own attacks and dodges: here,
        /// whenever the sim doesn't (an action before its recovery frame, a
        /// press waiting for one, the air), Valheim's regeneration waits too.
        /// </summary>
        private void PauseRegen()
        {
            if (Sim.State == StateKind.Act && SimPlayer.IsUse(Sim.Act.Id))
            {
                return;
            }
            if (Casting && !SimPlayer.IsFailedCast(Sim.Act.Id))
            {
                // As in Valheim's own attacks, a staff's too: neither comes back meanwhile. (A cast that fails pays nothing: Eitr goes on.)
                EitrRegenTimer(_vp) = Mathf.Max(EitrRegenTimer(_vp), 0.05f);
            }
            bool waiting = Sim.Buffer == Req.Light || Sim.Buffer == Req.Heavy || Sim.Buffer == Req.Left;
            // A stance's end (lowering the weapon, striking nothing) regenerates as standing does.
            bool lowering = Sim.State == StateKind.Act && Sim.Act.Id.Kind == AttackKind.SkillStanceEnd && Sim.Act.Id.Def().Hits.Length == 0;
            if ((!Sim.Regenerating || waiting) && !lowering)
            {
                RegenTimer(_vp) = Mathf.Max(RegenTimer(_vp), 0.05f);
                if (!waiting && Holding())
                {
                    StanceRegen();
                }
            }
        }

        /// <summary>A held stance that doesn't strike (Square Off, Unsheathe, Overhead Stance, Wing Stance), entered or held on.</summary>
        private bool Holding() =>
            Sim.State == StateKind.Act && Sim.Act.Id.Skill >= 0
            && (Sim.Act.Id.Kind == AttackKind.SkillStance || Sim.Act.Id.Kind == AttackKind.SkillLoop || Sim.Act.Id.Kind == AttackKind.SkillLoopWeak)
            && Sim.Act.Id.Def().Hits.Length == 0;

        /// <summary>Valheim's stamina regeneration (Player.UpdateStats) at its guard's 0.8, for a tick.</summary>
        private void StanceRegen()
        {
            float max = _vp.GetMaxStamina(), now = _vp.GetStamina();
            if (now >= max || _vp.IsEncumbered())
            {
                return;
            }
            float rate = (_vp.m_staminaRegen + (1f - now / max) * _vp.m_staminaRegen * _vp.m_staminaRegenTimeMultiplier) * 0.8f;
            float mult = 1f;
            _vp.GetSEMan().ModifyStaminaRegen(ref mult);
            _vp.AddStamina(rate * mult * Consts.DT * Game.m_staminaRegenRate);
        }

        // Running dry in an attack: the bar stays empty until that attack is
        // over, so nothing can start meanwhile and the chain can't go on (the
        // next press is a first attack). Then Valheim's regeneration as usual.
        private bool _exhausted;

        /// <summary>
        /// An attack's cost. Regeneration restarts from the sim's recovery
        /// frame (PauseRegen), not after Valheim's own 1 s delay.
        /// </summary>
        private void UseAttack(string what, float stamina)
        {
            float left = _vp.GetStamina() - stamina * Game.m_staminaRate;
            Use(what, stamina);
            RegenTimer(_vp) = 0f;
            if (Settings.NegativeStamina.Value && left <= 0f)
            {
                _exhausted = true;
                Log.Add("stamina: out");
            }
        }

        /// <summary>Before each tick: while exhausted, the bar stays at zero.</summary>
        private void Exhaustion()
        {
            if (!_exhausted)
            {
                return;
            }
            bool attacking = Sim.State == StateKind.Act && Sim.Act.Id.IsAttack || Sim.AirAttackState.HasValue;
            if (!attacking)
            {
                _exhausted = false;
                Log.Add("stamina: recovered");
                return;
            }
            StaminaField(_vp) = 0f;
            Hud.instance?.StaminaBarEmptyFlash();
        }

        private static readonly System.Reflection.MethodInfo OnSneaking = AccessTools.Method(typeof(VPlayer), "OnSneaking");
        private float _sneakTimer;

        /// <summary>
        /// Per tick: Valheim's slow fall (the feather cape's fall-speed cap)
        /// with stronger steering, a little air control otherwise, and the Run
        /// and Jump skills' scaling (sprint speed 1 + 0.25 × Run, as
        /// GetRunSpeedFactor; jump 1 + 0.4 × Jump, as Character.Jump), and
        /// status effects' speed (Wind Run, meads) and jump (Lightfoot) mods.
        /// </summary>
        private void AirAndSkills(Input inp)
        {
            var fall = new Vector3(0f, -1000f, 0f);
            _vp.GetSEMan().ModifyWalkVelocity(ref fall);
            bool slow = fall.y > -999f;
            Sim.MaxFallSpeed = slow ? -fall.y : 0f;
            bool sprint = inp.Dodge.Held && Sim.DodgeHold >= Consts.SPRINT_HOLD_FRAMES;
            Sim.AirSpeed = slow ? (sprint ? ErData.SPRINT_SPEED : ErData.RUN_SPEED) : ErData.RUN_SPEED;
            Sim.AirAccel = slow ? 12f : 2.5f;
            float speed = StatusSpeed() * (1f - DeepSnow());
            if (_vp.IsEncumbered())
            {
                // Character.UpdateWalking: the crouch speed, and no moving at all on an empty bar (Player.CanMove).
                speed *= _vp.HaveStamina() ? _vp.m_crouchSpeed / ErData.RUN_SPEED : 0f;
                if (Sim.State == StateKind.Ground && Sim.Speed > 0.1f)
                {
                    _vp.UseStamina(_vp.m_encumberedStaminaDrain * Consts.DT);
                }
            }
            Sim.SprintScale = SprintScale() * speed;
            Sim.MoveScale = Mathf.Max(1f + GearMovement(), 0.1f) * speed;
            Sim.SprintScale *= Wading(ErData.SPRINT_SPEED * Sim.SprintScale);
            Sim.MoveScale *= Wading(ErData.RUN_SPEED * Sim.MoveScale);
            // Valheim's own speeds: drawing a bow doesn't slow its jog (encumbered, speed is already the crouch's).
            bool own = Settings.BowWalkSpeed.Value;
            Sim.AimWalk = own ? (_vp.IsEncumbered() ? ErData.RUN_SPEED : _vp.m_speed) * Sim.MoveScale : 0f;
            Sim.AimWalkLow = own ? (_vp.IsEncumbered() ? ErData.RUN_SPEED : _vp.m_crouchSpeed) * speed : 0f;
            Sim.AimWalk *= _aimSlow;
            Sim.AimWalkLow *= _aimSlow;
            var jump = new Vector3(0f, _vp.m_jumpForce * (1f + _vp.GetSkillFactor(Skills.SkillType.Jump) * 0.4f), 0f);
            _vp.GetSEMan().ApplyStatusEffectJumpMods(ref jump);
            // As high as Valheim's own jump (Character.Jump, then gravity alone: v² / 2g; 1.8 m at Jump 15).
            Sim.JumpHeight = jump.y * jump.y / (2f * Mathf.Max(-Physics.gravity.y, 0.1f));
        }

        private static readonly AccessTools.FieldRef<Character, Heightmap.Biome> LastBiome = AccessTools.FieldRefAccess<Character, Heightmap.Biome>("m_lastBiome");
        private static readonly AccessTools.FieldRef<Character, Heightmap> LastHeightmap = AccessTools.FieldRefAccess<Character, Heightmap>("m_lastHeightmap");
        private static readonly AccessTools.FieldRef<Character, Vector3> LastGroundHeight = AccessTools.FieldRefAccess<Character, Vector3>("m_lastGroundHeight");
        private static readonly AccessTools.FieldRef<Character, Vector3> LastDeepSnowWalkPos = AccessTools.FieldRefAccess<Character, Vector3>("m_lastDeepSnowWalkPos");
        private static readonly AccessTools.FieldRef<Character, Vector3> LastSnowPieceRemove = AccessTools.FieldRefAccess<Character, Vector3>("m_lastSnowPieceRemove");
        private static readonly AccessTools.FieldRef<Character, bool> IceShoes = AccessTools.FieldRefAccess<Character, bool>("m_iceShoes");
        private static readonly AccessTools.FieldRef<Character, bool> Skating = AccessTools.FieldRefAccess<Character, bool>("m_skating");
        private static readonly int SnowPieceMask = LayerMask.GetMask("piece", "piece_nonsolid", "item", "terrain");
        private static readonly Collider[] SnowPieces = new Collider[32];
        private static readonly int SlipperyMask = LayerMask.GetMask("static_solid", "Default");
        private Vector3 _iceVel;

        /// <summary>
        /// Character.UpdateWalking's Deep North snow: the trail it leaves (the
        /// walk object that clears the snow), the snow brushed off pieces, and
        /// the slow (a share of speed) for how deep the player stands in it.
        /// </summary>
        /// <summary>How deep the feet are in water or tar (m).</summary>
        private float LiquidDepth() => Mathf.Max(0f, _vp.GetLiquidLevel() - transform.position.y);

        /// <summary>
        /// Valheim swims once the feet leave the bottom. The sim hands over when the
        /// water is deeper than the swim depth by SWIM_IN; Valheim then floats the body
        /// with the feet that far down. It takes back over only when the feet are on the
        /// bottom in water shallower than the swim depth by SWIM_OUT. Without that gap the
        /// two passed the body back and forth every frame and it stuck: Valheim's float
        /// lifted it into the sim's depth, the sim set it back on the bottom past Valheim's.
        /// Wading in between, still Valheim's "swimming" (Character.IsSwimming), is the sim's.
        /// </summary>
        private bool Swimming() => Active
            ? LiquidDepth() > _vp.m_swimDepth + SWIM_IN
            : _vp.IsSwimming() && (!_vp.IsOnGround() || LiquidDepth() > _vp.m_swimDepth - SWIM_OUT);

        /// <summary>The swim hand-off's gap (m), either side of Valheim's swim depth. ESTIMATE.</summary>
        private const float SWIM_IN = 0.3f, SWIM_OUT = 0.2f;

        /// <summary>
        /// The share of a speed left wading, as Character.ApplyLiquidResistance takes it:
        /// speed − speed² × 0.05 (tar: 0.1) × how deep, full at a third of the body's height.
        /// </summary>
        private float Wading(float speed)
        {
            float depth = LiquidDepth();
            if (depth <= 0f || _vp.GetSEMan().HaveStatusEffect(SEMan.s_statusEffectTared))
            {
                return 1f;
            }
            float share = Mathf.Clamp01(depth / (_standHeight / 3f));
            return Mathf.Max(1f - speed * share * (_vp.InWater() ? 0.05f : 0.1f), 0.1f);
        }

        private float DeepSnow()
        {
            Vector3 pos = transform.position;
            float slow = 0f;
            Heightmap hm = LastHeightmap(_vp);
            if (LastBiome(_vp) == Heightmap.Biome.DeepNorth && _vp.m_deepSnowSlowMax != 0f && hm != null)
            {
                float depth = hm.GetCultivationMask(pos) * _vp.m_deepSnowSlowMaxHeight;
                if (depth > _vp.m_deepSnowSlowStartHeight)
                {
                    if (_vp.m_deepSnowWalkObj != null && Vector3.Distance(LastDeepSnowWalkPos(_vp), pos) > _vp.m_deepSnowWalkObjDist)
                    {
                        if (_vp.IsOnHeightmap())
                        {
                            Instantiate(_vp.m_deepSnowWalkObj, pos, transform.rotation);
                        }
                        LastDeepSnowWalkPos(_vp) = pos;
                    }
                    float top = LastGroundHeight(_vp).y + depth;
                    if (pos.y < top)
                    {
                        slow = (top - pos.y - _vp.m_deepSnowSlowStartHeight) / (_vp.m_deepSnowSlowMaxHeight - _vp.m_deepSnowSlowStartHeight) * _vp.m_deepSnowSlowMax;
                    }
                }
            }
            if (LastBiome(_vp) == Heightmap.Biome.DeepNorth && Vector3.Distance(LastSnowPieceRemove(_vp), pos) > _vp.m_snowWalkPieceDist)
            {
                LastSnowPieceRemove(_vp) = pos;
                int n = Physics.OverlapSphereNonAlloc(pos, _vp.m_snowWalkPieceRadius, SnowPieces, SnowPieceMask);
                for (int i = 0; i < n; i++)
                {
                    WearNTear piece = SnowPieces[i].GetComponentInParent<WearNTear>();
                    if (piece != null && piece.m_snowBuildup > _vp.m_snowWalkPieceMin)
                    {
                        piece.ChangeSnow(-_vp.m_snowWalkPieceRemove);
                        _vp.m_snowWalkPiecelEffect.Create(SnowPieces[i].transform.position, SnowPieces[i].transform.rotation);
                    }
                }
            }
            return Mathf.Clamp01(slow);
        }

        /// <summary>
        /// On ice (Character.ApplySlippery: a frictionless static solid, no ice
        /// shoes) the player keeps its momentum: moving, the velocity turns
        /// toward the sim's by Valheim's slippery control (1% a physics step,
        /// half that sprinting); with no input it coasts (99.9% kept a step).
        /// </summary>
        private void Ice(Vec3 before)
        {
            Vector3 moved = Space.ToUnity(Sim.Pos) - Space.ToUnity(before);
            Vector3 want = new Vector3(moved.x, 0f, moved.z) / Consts.DT;
            Collider ground = _level.GroundCollider;
            bool onIce = !Sim.Airborne() && Sim.State != StateKind.Air && ground != null && ground.sharedMaterial != null
                         && !(ground.sharedMaterial.dynamicFriction > 0f) && !IceShoes(_vp)
                         && (SlipperyMask & ground.gameObject.layer) != 0; // Valheim's own test (mask & layer number)
            if (!onIce)
            {
                _iceVel = want;
                return;
            }
            // Valheim's control is per 50 Hz physics step; the sim ticks at 60 Hz.
            float steps = Consts.DT * 50f;
            bool skating = Skating(_vp);
            float control = skating ? (Sim.Sprinting ? _vp.m_skatingControlRun : _vp.m_skatingControl)
                                    : (Sim.Sprinting ? _vp.m_slipperyControlRun : _vp.m_slipperyControl);
            if (want.sqrMagnitude > 0.01f)
            {
                _iceVel = Vector3.Lerp(_iceVel, want, 1f - Mathf.Pow(1f - control, steps));
            }
            else
            {
                _iceVel *= Mathf.Pow(skating ? _vp.m_skatingBreaking : _vp.m_slipperyBreaking, steps);
            }
            Vector3 slip = (_iceVel - want) * Consts.DT;
            _level.Slide(ref Sim.Pos, Space.ToSim(slip));
        }

        /// <summary>
        /// Status effects' speed factor (Tared, Slimed, Frost, Immobilized, meads,
        /// Moder's power, Wind Run), as Valheim's walk applies them: 0 held fast.
        /// </summary>
        private float StatusSpeed()
        {
            float speed = 1f;
            _vp.GetSEMan().ApplyStatusEffectSpeedMods(ref speed, Space.DirToUnity(Sim.MoveDir));
            return speed;
        }

        /// <summary>
        /// The gear's movement modifier (negative slows), as Valheim sums it, for speed and stamina alike. Bonuses
        /// (Fenris armour) always count; penalties with GearPenalties, or with WeaponPenalties those of what the
        /// hands hold. What two-handing has put on the back never slows.
        /// </summary>
        private float GearMovement()
        {
            ItemDrop.ItemData onBack = Hands.IsPair(Right) ? null : Sim.Grip == Grip.TwoHandRight ? Left : Sim.Grip == Grip.TwoHandLeft ? Right : null;
            float sum = 0f;
            foreach (ItemDrop.ItemData item in _vp.GetInventory().GetEquippedItems())
            {
                bool slows = item != onBack && (Settings.GearPenalties.Value || Settings.WeaponPenalties.Value && (item == Right || item == Left));
                sum += slows ? item.m_shared.m_movementModifier : Mathf.Max(item.m_shared.m_movementModifier, 0f);
            }
            return sum;
        }

        /// <summary>
        /// GetRunSpeedFactor: 1 + 0.25 × Run skill, times 1 + 1.5 × the gear's
        /// movement modifier (GearMovement). Walking and running pay
        /// 1 + the modifier, as Valheim's jog (MoveScale), and the sprint
        /// never falls below 1.1 × that run.
        /// </summary>
        private float SprintScale()
        {
            float movement = GearMovement();
            float skill = 1f + _vp.GetSkillFactor(Skills.SkillType.Run) * 0.25f;
            // From Valheim's own run speed (m_runSpeed, 7), not Elden Ring's sprint (6.8): the same speed at the same skill.
            float scale = _vp.m_runSpeed / Mathf.Max(ErData.SPRINT_SPEED, 0.01f) * skill * Mathf.Max(1f + movement * 1.5f, 0f);
            float run = Mathf.Max(1f + movement, 0.1f);
            return Mathf.Max(scale, ErData.RUN_SPEED * run * 1.1f / Mathf.Max(ErData.SPRINT_SPEED, 0.01f));
        }

        /// <summary>
        /// Sneaking (crouched and moving on the ground): Valheim's own
        /// OnSneaking (stamina and Sneak skill) with SneakStamina, else just the
        /// skill, raised as it does.
        /// </summary>
        private void Sneak(float dt)
        {
            // As Player.UpdateCrouch: an empty bar stands the player up, when sneaking costs stamina.
            if (Settings.SneakStamina.Value && Sim.Crouching && !Sim.LowCeiling && !_vp.HaveStamina())
            {
                Sim.Crouching = false;
            }
            if (!Sneaking)
            {
                return;
            }
            if (Settings.SneakStamina.Value && OnSneaking != null)
            {
                OnSneaking.Invoke(_vp, new object[] { dt });
                return;
            }
            _sneakTimer += dt;
            if (_sneakTimer > 1f)
            {
                _sneakTimer = 0f;
                _vp.RaiseSkill(Skills.SkillType.Sneak, BaseAI.InStealthRange(_vp) ? 1f : 0.1f);
            }
        }

        /// <summary>Crouched and moving on the ground (Valheim's IsSneaking).</summary>
        public bool Sneaking => Active && Sim != null && Sim.Crouching && Sim.State == StateKind.Ground && Sim.Speed > 0.1f;

        private bool _catapulted;

        /// <summary>Held by a catapult's arm: Valheim moves the player until it lands and is steered (Wanted).</summary>
        public void Catapulted() => _catapulted = true;

        private static readonly System.Reflection.FieldInfo Vagons = AccessTools.Field(typeof(Vagon), "m_instances");

        /// <summary>
        /// Where Valheim's own movement takes over: thrown by a catapult (until
        /// a move input once released), pulling a cart or battering ram, at a
        /// crafting station's menu.
        /// </summary>
        private string ValheimMoves()
        {
            if (_catapulted && _vp.transform.parent == null && _vp.GetMoveDir().sqrMagnitude > 0.01f)
            {
                _catapulted = false;
            }
            if (_catapulted)
            {
                return "catapult";
            }
            foreach (Vagon v in (List<Vagon>)Vagons.GetValue(null))
            {
                if (v != null && v.IsAttached(_vp))
                {
                    return "pulling";
                }
            }
            if (_vp.GetCurrentCraftingStation() != null && InventoryGui.IsVisible())
            {
                return "crafting";
            }
            return null;
        }

        private float _lastDodgeRoll = -1f;

        /// <summary>Valheim's perfect dodge (effect and Dodge skill): once per roll, not once per collider an enemy swing touches.</summary>
        public bool FirstDodgeThisRoll()
        {
            float start = _clock - Sim.Act.F / Consts.ANIM_FPS;
            if (Mathf.Abs(start - _lastDodgeRoll) < 0.05f)
            {
                return false;
            }
            _lastDodgeRoll = start;
            return true;
        }

        private void Use(string what, float stamina)
        {
            _vp.UseStamina(stamina);
            CombatLog.SpentStamina(what, stamina);
            if (what != "sprint")
            {
                Log.Add($"stamina: {what} {stamina:0.0}");
            }
        }

        private static readonly System.Reflection.MethodInfo DodgeStamina = AccessTools.Method(typeof(VPlayer), "GetDodgeStaminaUse");
        private float _runSkillTimer;

        /// <summary>Player.CheckRun's drain (Run skill, equipment, status effects), and its skill raise.</summary>
        private void RunStamina(float dt)
        {
            float drain = _vp.m_runStaminaDrain * Mathf.Lerp(1f, 0.5f, _vp.GetSkillFactor(Skills.SkillType.Run));
            drain -= drain * GearMovement();
            drain += drain * _vp.GetEquipmentRunStaminaModifier();
            // The sim's X is Unity's mirrored (see Space).
            _vp.GetSEMan().ModifyRunStaminaDrain(drain, ref drain, new Vector3(-Sim.MoveDir.X, 0f, Sim.MoveDir.Z));
            Use("sprint", dt * drain * Game.m_moveStaminaRate);
            _runSkillTimer += dt;
            if (_runSkillTimer > 1f && _vp.HaveStamina())
            {
                _runSkillTimer = 0f;
                _vp.RaiseSkill(Skills.SkillType.Run);
            }
        }

        /// <summary>Player.OnJump's cost, and Character.Jump's skill raise.</summary>
        private void JumpStamina()
        {
            float cost = _vp.m_jumpStaminaUsage - _vp.m_jumpStaminaUsage * GearMovement() + _vp.m_jumpStaminaUsage * _vp.GetEquipmentJumpStaminaModifier();
            _vp.GetSEMan().ModifyJumpStaminaUsage(cost, ref cost);
            Use("jump", cost * Game.m_moveStaminaRate);
            _vp.RaiseSkill(Skills.SkillType.Jump);
        }

        // --- Attack stamina ---------------------------------------------------------
        //
        // Each hit costs, when its window opens, the weapon's own Valheim
        // attack stamina (Attack.GetAttackStamina: skill, gear, status
        // effects) in ER's proportion: the moveset's first light attack costs
        // exactly one vanilla swing. Each hit is charged to the hand that
        // swings it (in power stance, each weapon its own cost). As in vanilla,
        // an attack whose first hit can't be paid for doesn't start, and what
        // starts is charged in full (it doesn't get cheaper near empty).

        private ItemDrop.ItemData Unarmed => _vp.m_unarmedWeapon != null ? _vp.m_unarmedWeapon.m_itemData : null;

        /// <summary>The Valheim item for an attack's hit (power stance: the nearer blade; -1: its first).</summary>
        private ItemDrop.ItemData AttackItem(ActionId id, int hit)
        {
            ItemDrop.ItemData item;
            Combat.Swinging hand = Combat.HandFor(Sim, id);
            if (hand == Combat.Swinging.Left || Sim.Grip == Grip.TwoHandLeft)
            {
                item = Left;
            }
            else if (hand == Combat.Swinging.Both && hit >= 0 && Sim.WindowHit(hit) is ActiveHit h)
            {
                Vector3 mid = (Space.ToUnity(h.SweepA[SimPlayer.SWEEP_STEPS - 1]) + Space.ToUnity(h.SweepB[SimPlayer.SWEEP_STEPS - 1])) * 0.5f;
                item = Combat.Nearer(_rightBlade, _leftBlade, mid)?.Item ?? Right;
            }
            else
            {
                item = Right;
            }
            return item ?? Unarmed;
        }

        /// <summary>Hits this close (frames) are one swing's (a twinblade's two ends), paid once.</summary>
        private const float SameSwing = 6f;

        /// <summary>
        /// A hit's ER stamina. Elden Ring puts a combo's cost on one of its swings, and a few attacks' (Milady's third light,
        /// its rolling attack) on none the data reads: charged per hit, those swings were free. A swing without one costs its
        /// attack's (the other grip's, else the moveset's first light's). Not for skills, jump landings or bullets. A power
        /// stance's attack costs both blades (as every class's data has it); Milady's has only one's, so its first blow pays the other's.
        /// </summary>
        private static float HitStamina(ActionId id, int i)
        {
            Hit[] hits = id.Def().Hits;
            if (i == 0 && hits[0].Stamina <= 0f && id.Kind.ToString().StartsWith("Paired") && !SimPlayer.IsJumpLanding(id.Kind))
            {
                return hits.Max(h => h.Stamina);
            }
            if (hits[i].Stamina > 0f || hits[i].Throw == 3 || SimPlayer.IsSkill(id) || SimPlayer.IsJumpLanding(id.Kind)
                || id.Kind.ToString().StartsWith("Paired") || i > 0 && hits[i].From - hits[i - 1].From < SameSwing)
            {
                return hits[i].Stamina;
            }
            float most = hits.Max(h => h.Stamina);
            if (most <= 0f && new Moveset(id.Moveset.Weapon, !id.Moveset.TwoHand).Attack(id.Kind) is ActionDef other && other.Hits.Length > 0)
            {
                most = other.Hits.Max(h => h.Stamina);
            }
            if (most <= 0f && id.Moveset.Attack(AttackKind.Light1) is ActionDef light && light.Hits.Length > 0)
            {
                most = light.Hits[0].Stamina;
            }
            return most;
        }

        /// <summary>A hit's (or air attack's) ER stamina, in this item's Valheim stamina.</summary>
        private float AttackCost(Moveset m, ItemDrop.ItemData item, float erStamina)
        {
            ActionDef light = (m.Has(AttackKind.Light1) ? m : new Moveset(m.Weapon, false)).Attack(AttackKind.Light1);
            // The sim charges a grounded attack per hit (its ActionDef.Stamina is not spent).
            float reference = light != null ? light.Hits.Sum(h => h.Stamina) : 0f;
            float weaponCost = WeaponStamina(item);
            return reference > 0f && weaponCost > 0f ? weaponCost * erStamina / reference : erStamina * _vp.GetMaxStamina() / ErData.MAX_STAMINA;
        }

        /// <summary>Charges the hits whose windows opened this tick (frames after fromF), and an air attack that began.</summary>
        private float _wasAirF;

        private void ChargeAttacks(float fromF, bool wasAir)
        {
            if (Sim.AirAttackState is AirAttack shot ? SimPlayer.IsRanged(shot.Moveset.Weapon) : SimPlayer.IsRangedAct(Sim.Act.Id))
            {
                // A bow's or crossbow's shots are paid as they leave (PayShot).
                return;
            }
            if (Sim.AirAttackState is AirAttack air && !wasAir && !air.Resumed)
            {
                ItemDrop.ItemData item = (Sim.Grip == Grip.TwoHandLeft ? Left : Right) ?? Unarmed;
                UseAttack($"jump attack ({item?.m_shared.m_name})", AttackCost(air.Moveset, item, air.Def.Stamina));
            }
            // A multi-hit jump attack's later blows are paid as they come in the air (the landing then skips them).
            if (Sim.AirAttackState is AirAttack still && wasAir && SimPlayer.LaterBlow(still, out ActionDef later) is int after && after >= 0)
            {
                for (int i = after; i < later.Hits.Length; i++)
                {
                    if (later.Hits[i].From > _wasAirF && later.Hits[i].From <= still.F)
                    {
                        ItemDrop.ItemData item = (Sim.Grip == Grip.TwoHandLeft ? Left : Right) ?? Unarmed;
                        UseAttack($"jump attack blow {i + 1} ({item?.m_shared.m_name})", AttackCost(still.Moveset, item, later.Hits[i].Stamina));
                    }
                }
            }
            if (Sim.State != StateKind.Act || !Sim.Act.Id.IsAttack)
            {
                return;
            }
            // Landing from it: the air attack paid for the swing the landing carries on; a blow
            // of the landing's own that it starts at (a long fall: Act.NewStrike) is due now.
            if (wasAir)
            {
                if (!Sim.Act.NewStrike)
                {
                    return;
                }
                fromF = Sim.Act.F - 0.01f;
            }
            ActionId id = Sim.Act.Id;
            Hit[] hits = id.Def().Hits;
            // A jump attack's landing: the hits within its first swing are the air attack's, already paid
            // (landing before the swing's window, they would come out after the landing's first tick).
            uint paid = SimPlayer.IsJumpLanding(id.Kind) ? SimPlayer.SwingHits(id.Def()) : 0u;
            for (int i = 0; i < hits.Length; i++)
            {
                if ((paid & (1u << i)) == 0 && hits[i].From > fromF && hits[i].From <= Sim.Act.F)
                {
                    ItemDrop.ItemData item = AttackItem(id, i);
                    float cost = AttackCost(id.Moveset, item, HitStamina(id, i));
                    UseAttack($"{id} hit {i + 1} ({item?.m_shared.m_name})", i == 0 && Combat.Heavy(Sim) && Echo.Stabs(item) ? Echo.StabStamina(_vp, cost) : cost);
                }
            }
        }

        /// <summary>
        /// The sim asks before an attack starts. ER (NegativeStamina): any
        /// stamina left will do (the sim checks that itself). Vanilla: enough
        /// for its first hit.
        /// </summary>
        private bool CanAfford(ActionId id)
        {
            if (SimPlayer.IsRangedAct(id) ? !HasAmmo(id) : !CanAffordStamina(id))
            {
                return false;
            }
            // A skill's attack paid in full spends its FP (adrenaline) as it starts.
            if (SimPlayer.FullSkill(id))
            {
                float fp = SkillFp(id);
                if (!Settings.SkillsFree.Value && fp > 0f)
                {
                    CombatLog.AdrenalineReason = id.ToString();
                    _vp.AddAdrenaline(-fp);
                }
                Log.Add($"skill: {id} ({(Settings.SkillsFree.Value ? "free" : fp + " adrenaline")})");
            }
            else if (SimPlayer.IsSkill(id) && !Settings.SkillsFree.Value && SkillFp(id) > 0f)
            {
                // Played without its FP (the animation alone): the bar flashes red, as stamina's does.
                Patches.AdrenalineShort();
            }
            // The buffs: Elden Ring's next attack 1.5x (Determination) or 1.8x (Royal Knight's Resolve);
            // without the FP, the animation alone.
            string skill = id.Skill >= 0 && id.Skill < ErData.Skills.Length && SimPlayer.ChainPart(id) == 1 ? ErData.Skills[id.Skill].Name : null;
            // Bloody Slash spends 5% of the player's health too (never the last of it).
            if (skill == "Bloody Slash" && SimPlayer.FullSkill(id))
            {
                _vp.SetHealth(Mathf.Max(1f, _vp.GetHealth() - _vp.GetMaxHealth() * 0.05f));
            }
            // Flaming Strike's follow-up sets the weapon aflame.
            if (id.Skill >= 0 && id.Skill < ErData.Skills.Length && ErData.Skills[id.Skill].Name == "Flaming Strike"
                && SimPlayer.ChainPart(id) == 2 && SimPlayer.FullSkill(id))
            {
                _combat.CoatWith(Combat.Element.Fire, Sim.Grip == Grip.TwoHandLeft ? Left : Right);
            }
            // Flame Skewer and Flame Spear enwreathe the weapon in flame as they begin (Elden Ring's 15 s, 40 s).
            string started = id.Skill >= 0 && id.Skill < ErData.Skills.Length ? ErData.Skills[id.Skill].Name : null;
            if ((started == "Flame Skewer" && SimPlayer.ChainPart(id) == 1 || started == "Flame Spear") && SimPlayer.FullSkill(id))
            {
                _combat.CoatWith(Combat.Element.Fire, Sim.Grip == Grip.TwoHandLeft ? Left : Right, Combat.CoatSeconds(started));
            }
            // Round 33's buffs: their coats (and Flare's charge, Moonlight's waves) as they begin.
            if (skill != null && Combat.Round33(skill) && SimPlayer.FullSkill(id))
            {
                _combat.Buff33(skill, Sim.Grip == Grip.TwoHandLeft ? Left : Right);
            }
            if (skill == "War Cry" || skill == "Barbaric Roar" || skill == "Braggart's Roar")
            {
                // (Its buff comes with the roar itself: RoarHeld.)
                _roaring = skill;
                _roarItem = SkillItem;
            }
            if ((skill == "Determination" || skill == "Royal Knight's Resolve") && SimPlayer.FullSkill(id))
            {
                _combat.Boost(skill == "Determination" ? 1.5f : 1.8f, Sim.Grip == Grip.TwoHandLeft ? Left : Right);
            }
            return true;
        }

        /// <summary>
        /// Elden Ring's FP for a skill's action (SwordArtsParam, per button: L1, L2, R1, R2), spent as
        /// Valheim's adrenaline. A chain's first part is the skill button's (L2), its later parts R2's
        /// (Spinning Slash 6, then 12); a stance costs L2's (0 for Square Off), its light R1's, its heavy R2's.
        /// </summary>
        public static float SkillFp(ActionId id)
        {
            if (id.Skill < 0 || id.Skill >= ErData.Skills.Length)
            {
                return 0f;
            }
            float[] fp = ErData.Skills[id.Skill].Fp;
            float cost;
            // (Moon-and-Fire Stance's further lights cost what its first does.)
            if (SimPlayer.ChainPart(id) > 1 && ErData.Skills[id.Skill].Name == "Moon-and-Fire Stance")
            {
                return Mathf.Max(fp[2], 0f) * Settings.AdrenalineCostScale.Value;
            }
            switch (id.Kind)
            {
                // (The Stamp's follow-ups are R2's.)
                case AttackKind.SkillLight: case AttackKind.SkillLightWeak: cost = fp[2] >= 0f ? fp[2] : fp[3]; break;
                case AttackKind.SkillRelease: case AttackKind.SkillReleaseWeak: cost = 0f; break;
                // (Palm Blast's charged part carries on from its quick one, paid as that began.)
                case AttackKind.SkillHeavy: case AttackKind.SkillHeavyWeak: cost = ErData.Skills[id.Skill].Name == "Palm Blast" ? 0f : fp[3]; break;
                case AttackKind.SkillStance: cost = fp[1]; break;
                default: cost = SimPlayer.ChainPart(id) > 1 && fp[3] >= 0f ? fp[3] : fp[1]; break;
            }
            // Raptor of the Mists: its crouch is free, its escape pays (Elden Ring's 6 "upon activation").
            if (ErData.Skills[id.Skill].Name == "Raptor of the Mists" && SimPlayer.ChainPart(id) == 1)
            {
                cost = 0f;
            }
            // Troll's Roar: its slam is paid for with the roar.
            if (ErData.Skills[id.Skill].Name == "Troll's Roar" && SimPlayer.ChainPart(id) == 2)
            {
                cost = 0f;
            }
            return Mathf.Max(cost, 0f) * Settings.AdrenalineCostScale.Value;
        }

        /// <summary>
        /// The skill a held item plays: the F1 choice for its Valheim weapon type (Weapon Skills), its
        /// Elden Ring class's own by default; -1 for none.
        /// </summary>
        private int SkillFor(ItemDrop.ItemData item, bool fromOther = false)
        {
            int own = Suited(item, OwnSkill(item));
            if (own >= 0 || fromOther || item != null && item != Right && item != Left)
            {
                return own;
            }
            // As Elden Ring: a hand with no skill (No Skill, a class without one, an empty hand) plays the armament in the
            // other hand's, if it has one. Only held one-handed: a weapon held in both hands has no other armament.
            ItemDrop.ItemData other = item == Right ? Left : Right;
            bool oneHand = Sim == null || Sim.Grip == Grip.OneHand;
            return oneHand && other != null && other != item ? OwnSkill(other) : -1;
        }

        /// <summary>
        /// Eldenheim Manager puts the first skill its list allows in place of one it doesn't, whether or not the weapon can play it
        /// (a greatbow's Raptor of the Mists): the first that it can, or none.
        /// </summary>
        private static int Suited(ItemDrop.ItemData item, int skill)
        {
            if (skill < 0 || item == null || !(MovesetClass(item) is string name))
            {
                return skill;
            }
            int weapon = Weapon(name);
            if (SkillSuits(weapon, ErData.Skills[skill].Name))
            {
                return skill;
            }
            string fits = ManagerRules.Skills(MovesetKey(item, IsTwoHanded(item), Hands.IsPair(item)))?.FirstOrDefault(s => ErData.SkillIndex(s) >= 0 && SkillSuits(weapon, s));
            return fits != null ? ErData.SkillIndex(fits) : -1;
        }

        /// <summary>A held item's own skill (bare hands': the bare skill when both are empty); -1 for none.</summary>
        private int OwnSkill(ItemDrop.ItemData item)
        {
            if (Catalysts.Of(item) is Catalysts.Kind kind)
            {
                return kind.Staff ? ErData.SkillIndex(Settings.StaffSkill) : -1;  // (the staffs' one skill)
            }
            if (ErData.Skills.Length == 0)
            {
                return -1;
            }
            if (item == null)
            {
                // Bare hands kick: both empty, or the bare right hand held two-handed (an off-hand item kept through a sheathe).
                // (Or the bare left held two-handed, the right's weapon sheathed.)
                bool bare = Right == null && Left == null
                    || Sim != null && (Sim.Grip == Grip.TwoHandRight && Right == null || Sim.Grip == Grip.TwoHandLeft && Left == null);
                return bare ? BareSkill(false) : -1;
            }
            string key = MovesetKey(item, IsTwoHanded(item), Hands.IsPair(item));
            // The item's own (PerWeaponSkills), else its type's.
            string choice = (Settings.PerWeaponSkills.Value ? Settings.ItemChoice(item, Settings.ItemSkill) : null)
                            ?? (key != null ? Settings.SkillChoice(key) : Settings.ClassDefaultSkill);
            if (choice == Settings.NoSkill)
            {
                return -1;
            }
            // (One no longer offered: the default.)
            int weapon = MovesetClass(item) is string name ? Weapon(name) : -1;
            if (choice != Settings.ClassDefaultSkill && Settings.SkillsFor(key).Contains(choice) && SkillSuits(weapon, choice))
            {
                return ErData.SkillIndex(choice);
            }
            // A Valheim weapon a skill suits plays it unless another is chosen for it (or its type).
            if (item.m_dropPrefab != null && UniqueSkills.TryGetValue(item.m_dropPrefab.name, out string unique))
            {
                return ErData.SkillIndex(unique);
            }
            return weapon >= 0 && weapon < ErData.DefaultSkills.Length ? ErData.DefaultSkills[weapon] : -1;
        }

        /// <summary>Every bow and crossbow but the greatbow has Raptor of the Mists; only the Arbalest, of the crossbows, Flare, O Serpent.</summary>
        private static bool SkillSuits(int weapon, string skill) =>
            skill == "Flare, O Serpent" ? !SimPlayer.IsCrossbow(weapon) || ErData.Weapons[weapon].Name == "Arbalest" : skill != "Raptor of the Mists" || !SimPlayer.IsRanged(weapon) || ErData.Action(ActionId.SkillAction(weapon, ErData.SkillIndex(skill), AttackKind.Skill1)) != null;

        /// <summary>Whether the weapon the wheel is for can play this skill.</summary>
        public bool SkillSuits(string skill) => !(SkillItem is ItemDrop.ItemData item) || !(MovesetClass(item) is string name) || SkillSuits(Weapon(name), skill);

        /// <summary>Valheim's own weapons whose skill is one of these by default (the class's otherwise).</summary>
        private static readonly Dictionary<string, string> UniqueSkills = new Dictionary<string, string>
        {
            { "AtgeirBlackmetal", "Black Flame Tornado" }, { "AtgeirHimminAfl", "Thunderbolt" }, { "MaceSilver", "Hoarfrost Stomp" },
            { "AxeBerzerkrLightning", "Blinkbolt: Twinaxe" }, { "FistBjornClaw", "Red Bear Hunt" }, { "SledgeDemolisher", "Surge of Faith" },
            { "CrossbowRipper", "Repeating Fire" }, { "CrossbowRipperBlood", "Repeating Fire" }, { "CrossbowRipperLightning", "Repeating Fire" }, { "CrossbowRipperNature", "Repeating Fire" },
        };

        private bool _skillFromLeft;

        /// <summary>A roar's buff on the armament that roared.</summary>
        private struct Roar
        {
            public ItemDrop.ItemData Item;
            public float Until, Damage;
            /// <summary>Its heavies (the sim's RoarSet).</summary>
            public int Set;
            public bool Brag;
        }

        private readonly List<Roar> _roars = new List<Roar>();
        private string _roaring;
        private ItemDrop.ItemData _roarItem;

        /// <summary>A roar under way gives its buff the moment it is heard (Elden Ring's: War Cry and Barbaric Roar +7.5% for 40 s, Braggart's Roar +10% for 60 s; without FP 6 s of their heavies).</summary>
        private void Roaring()
        {
            if (_roaring == null)
            {
                return;
            }
            if (Sim.State != StateKind.Act || Combat.SkillName(Sim) != _roaring)
            {
                _roaring = null;
                return;
            }
            if (Sim.Act.F < SkillFx.RoarHeard(_roaring))
            {
                return;
            }
            bool full = SimPlayer.FullSkill(Sim.Act.Id), brag = _roaring == "Braggart's Roar";
            _combat.ClearBuffs(_roarItem);
            _roars.RemoveAll(r => r.Item == _roarItem);
            _roars.Add(new Roar { Item = _roarItem, Until = Time.time + Combat.RoarSeconds(_roaring, full), Damage = !full ? 1f : brag ? 1.1f : 1.075f, Set = _roaring == "Barbaric Roar" ? 1 : 2, Brag = full && brag });
            Log.Add($"roar: {_roaring} on {_roarItem?.m_shared.m_name ?? "bare hands"} at frame {Sim.Act.F:0}, {_roars.Count} held");
            _roaring = null;
        }

        /// <summary>
        /// Each frame: a roar lasts its time while the armament that roared is held, or sheathed (R); another in its hand, it put away, or
        /// the other hand's held in both hands ends it. Its heavies are that armament's: not the main hand's for an off hand's roar, unless
        /// in power stance (its damage: Combat.Roars). One on each hand's: Braggart's share of the damage taken and its stamina count twice.
        /// </summary>
        private void RoarHeld()
        {
            Roaring();
            bool paired = Left != null && Right != null && Sim.Paired();
            for (int i = _roars.Count - 1; i >= 0; i--)
            {
                Roar r = _roars[i];
                bool held = InHands(r.Item) || r.Item != null && Hands.Sheathed(_vp, r.Item);
                // One buff a weapon: another begun on it since ends the roar (the roar ended those before it as it began).
                bool replaced = _combat.Buffed(r.Item);
                if (!held || replaced || Time.time >= r.Until)
                {
                    Log.Add($"roar: over ({(!held ? "its armament no longer held" : replaced ? "another buff on it" : "its time")})");
                    _roars.RemoveAt(i);
                }
            }
            ItemDrop.ItemData main = Sim.Grip == Grip.TwoHandLeft && !_skillFromLeft ? Left : Right;
            int own = _roars.FindIndex(r => r.Item == main);
            Sim.RoarHeavies = own >= 0 || paired;
            Sim.RoarLeft = _roars.Count > 0 ? _roars.Max(r => r.Until) - Time.time : 0f;
            Sim.RoarSet = _roars.Count > 0 ? _roars[Mathf.Max(own, 0)].Set : 0;
            Sim.RoarDamage = _roars.Count > 0 ? _roars.Max(r => r.Damage) : 1f;
            Sim.RoarBrags = _roars.Count(r => r.Brag);
            _combat.RoarBoth = paired;
            _combat.Roars.Clear();
            _combat.Roars.AddRange(_roars.Select(r => (r.Item, r.Damage)));
        }

        /// <summary>Whether a skill's coat, boost or roar is on it.</summary>
        internal bool SkillBuffed(ItemDrop.ItemData item) => _combat.Buffed(item) || _roars.Exists(r => r.Item == item);

        /// <summary>One buff a weapon: a spell's ends the skills'.</summary>
        internal void EndSkillBuffs(ItemDrop.ItemData item)
        {
            _combat.ClearBuffs(item);
            _roars.RemoveAll(r => r.Item == item);
        }

        /// <summary>In either hand. (An off hand's skill holds it in both hands for a moment: that isn't putting the main hand's away.)</summary>
        private bool InHands(ItemDrop.ItemData item) =>
            item != null && (item == Right && !(Sim.Grip == Grip.TwoHandLeft && !_skillFromLeft) || item == Left && !(Sim.Grip == Grip.TwoHandRight && Left != Right));

        /// <summary>Braggart's Roar: stamina comes back 20% faster while it lasts (Elden Ring's +10 a second), for each weapon that roared.</summary>
        public float RoarRegen => Sim != null ? 1f + 0.2f * Sim.RoarBrags : 1f;

        /// <summary>Test harness: the skills each hand resolves to.</summary>
        public string SkillDebug() => $"sim skill {Sim?.Skill} grip {Sim?.Grip}, right {SkillFor(Right)} (own {SkillFor(Right, true)}), left {SkillFor(Left, true)}, roar {Sim?.RoarLeft:0} s set {Sim?.RoarSet} x{Sim?.RoarDamage:0.00} heavies {Sim?.RoarHeavies} regen x{RoarRegen:0.0}";
        private float _quietSheathUntil;

        /// <summary>A one-handed main weapon (or an empty main hand) without a skill of its own, beside an off-hand weapon (not a shield) with one.</summary>
        private bool OffHandSkill() =>
            Sim.Grip == Grip.OneHand && !_skillFromLeft && Left != null && Left != Right && (Right == null || !Hands.IsPair(Right))
            && Left.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Shield && SkillFor(Right, true) < 0 && SkillFor(Left, true) >= 0;

        /// <summary>The skill a weapon has itself (its own or its class's; No Skill shows as none), or null.</summary>
        public string SkillNameFor(ItemDrop.ItemData item)
        {
            int skill = SkillFor(item, true);
            return skill >= 0 && skill < ErData.Skills.Length ? ErData.Skills[skill].Name : null;
        }

        /// <summary>The held weapon (the main hand's, the left when it alone is held two-handed); null for bare hands.</summary>
        public ItemDrop.ItemData SkillItem => Sim != null && Sim.Grip == Grip.TwoHandLeft ? Left : Right;

        /// <summary>The held weapon's Weapon Skills key (its Valheim weapon type); null for bare hands (always Kick).</summary>
        public string SkillKey()
        {
            ItemDrop.ItemData item = SkillItem;
            return item == null ? null : Catalysts.Of(item)?.Staff == true ? Settings.Staffs : MovesetKey(item, IsTwoHanded(item), Hands.IsPair(item));
        }

        /// <summary>Bare hands' skill: their F1 choice, or their class's (Kick when the choice has no animation).</summary>
        private static int BareSkill(bool classDefault)
        {
            string choice = classDefault ? Settings.ClassDefaultSkill : Settings.SkillChoice("BareHands");
            if (choice == Settings.ClassDefaultSkill || !Settings.BareSkills.Contains(choice))
            {
                choice = Settings.BareClassSkill(Settings.ClassFor("BareHands") ?? "Fist");
            }
            int skill = ErData.SkillIndex(choice);
            return skill >= 0 ? skill : ErData.SkillIndex("Kick");
        }

        /// <summary>The skill the held weapon has as Class default: its own (UniqueSkills), else its class's in Elden Ring; -1 for none.</summary>
        public int ClassSkill()
        {
            ItemDrop.ItemData item = SkillItem;
            if (item == null)
            {
                return BareSkill(true);
            }
            if (Catalysts.Of(item) is Catalysts.Kind kind)
            {
                return kind.Staff ? ErData.SkillIndex(Settings.StaffSkill) : -1;
            }
            if (item.m_dropPrefab != null && UniqueSkills.TryGetValue(item.m_dropPrefab.name, out string unique))
            {
                return ErData.SkillIndex(unique);
            }
            int weapon = MovesetClass(item) is string name ? Weapon(name) : -1;
            return weapon >= 0 && weapon < ErData.DefaultSkills.Length ? ErData.DefaultSkills[weapon] : -1;
        }

        /// <summary>The sim asks whether a skill's part plays in full: enough adrenaline for its FP (or SkillsFree).</summary>
        private bool SkillPaid(ActionId id) => Settings.SkillsFree.Value || _vp.GetAdrenaline() >= SkillFp(id);

        private bool CanAffordStamina(ActionId id)
        {
            Hit[] hits = id.Def().Hits;
            if (hits.Length == 0 || Settings.NegativeStamina.Value)
            {
                return true;
            }
            float cost = AttackCost(id.Moveset, AttackItem(id, -1), HitStamina(id, 0));
            if (_vp.HaveStamina(cost + 0.1f))
            {
                return true;
            }
            Hud.instance?.StaminaBarEmptyFlash();
            Log.Add($"stamina: {id} refused ({_vp.GetStamina():0.0} < {cost:0.0})");
            return false;
        }

        private bool CanAffordAir(Moveset m, AirAttackDef def)
        {
            if (SimPlayer.IsRanged(m.Weapon))
            {
                return HasAmmo(ActionId.Attack(m, AttackKind.Shot));
            }
            if (Settings.NegativeStamina.Value)
            {
                return true;
            }
            ItemDrop.ItemData item = (Sim.Grip == Grip.TwoHandLeft ? Left : Right) ?? Unarmed;
            if (_vp.HaveStamina(AttackCost(m, item, def.Stamina) + 0.1f))
            {
                return true;
            }
            Hud.instance?.StaminaBarEmptyFlash();
            return false;
        }

        /// <summary>Attack.GetAttackStamina, for the weapon's primary attack.</summary>
        private float WeaponStamina(ItemDrop.ItemData item)
        {
            Attack attack = item?.m_shared.m_attack;
            if (attack == null || attack.m_attackStamina <= 0f)
            {
                return 0f;
            }
            float cost = attack.m_attackStamina * (1f + _vp.GetEquipmentAttackStaminaModifier());
            cost = Echo.Starting(Combat.Heavy(Sim), () =>
            {
                float paid = cost;
                _vp.GetSEMan().ModifyAttackStaminaUsage(cost, ref paid);
                return paid;
            });
            cost -= cost * 0.33f * _vp.GetSkillFactor(item.m_shared.m_skillType);
            return Mathf.Max(cost, 0f);
        }

        /// <summary>The guard counter's own ER sound, once as it comes out.</summary>
        private void GuardCounterSound(float late = 0f)
        {
            bool counter = Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && Sim.Act.Id.Kind == AttackKind.GuardCounter;
            if (counter && !_counterSounded)
            {
                ErSounds.PlaySignature(_vp, Sim.Act.Id.Def().Source, late);
                Log.Add("guard counter sound " + Sim.Act.Id.Def().Source);
            }
            _counterSounded = counter;
        }

        /// <summary>
        /// Another player's ER sounds, from its synced state as it changes: the
        /// guard counter's (as far into the clip as the update arrived) and the
        /// guard break's (the owner plays it in Blocked).
        /// </summary>
        private void RemoteSounds()
        {
            GuardCounterSound(Sim.State == StateKind.Act ? Sim.Act.F / Consts.ANIM_FPS : 0f);
            bool broken = Sim.State == StateKind.Act && Sim.Act.Id == ActionId.GuardBreak;
            if (broken && !_breakSounded)
            {
                ErSounds.PlayGuardBreak(_vp);
            }
            _breakSounded = broken;
        }

        private bool _breakSounded;

        // --- I-frames -------------------------------------------------------------

        /// <summary>
        /// Valheim's dodge, measured 2026-11-11 (a lone vanilla dodge, Player.InDodge and IsDodgeInvincible):
        /// invincible 0.44 s from its start, and a new one can start 0.92 s after it. The animator plays the
        /// 1.5 s clip about 1.6 times fast, so its DodgeMortal event (0.70 s) isn't the window. Chained vanilla
        /// dodges look longer (1.12 s apart, 0.62 s invincible) only because each blends in for 0.18 s,
        /// invincible already; Eldenheim's roll starts at once.
        /// </summary>
        private const float ValheimDodgeIframes = 0.44f, ValheimDodgeGap = 0.92f;

        /// <summary>In the air and clear of the ground: hits below the hips miss (Incoming, the sim's Jumped).</summary>
        private bool LegsClear() => Sim != null && (Sim.Airborne() && Sim.Pos.Y - _level.Height(Sim.Pos.X, Sim.Pos.Z) > Consts.JUMP_CLEARANCE || SkillAirborne() || CastBody.Raised(Sim, _reachLow));

        private bool Below(Vector3 point) => _retarget?.Hips != null && point.y < _retarget.Hips.position.y;

        /// <summary>A blow at this point misses: below the hips of a body in the air, clear of the ground (Incoming's Jumped), or under a caster a cast has raised.</summary>
        public bool PassesUnder(Vector3 point, Character by, Attack attack) => Active && !Remote && (CastBody.Raised(Sim, _reachLow) ? UnderCast(point, by, attack) : LegsClear() && Below(point));

        /// <summary>
        /// By how high the attack really goes: Valheim's own height of it over the attacker's feet and how wide it is (the body it met is the standing one, and the raised).
        /// shortcut: not how far it tilts up on the way, a few cm at arm's length; needed if a tall one's blow from below should come out higher.
        /// </summary>
        private bool UnderCast(Vector3 point, Character by, Attack attack)
        {
            float at = attack != null && by != null && string.IsNullOrEmpty(attack.m_attackOriginJoint) ? Mathf.Min(point.y, by.transform.position.y + attack.m_attackHeight) : point.y;
            float top = at + (attack != null ? attack.m_attackRayWidth + attack.m_attackRayWidthCharExtra : 0f);
            return CastBody.Under(_reachLow, top - transform.position.y, by != null ? by.GetHeight() * by.transform.lossyScale.y : 0f);
        }

        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");

        /// <summary>IframeDebug: the window the current dodge has, and where in it the player is.</summary>
        public string IframeStatus()
        {
            if (!Sim?.Invincible() ?? true)
            {
                if (LegsClear())
                {
                    return "in the air: legs invincible (hits below the hips)";
                }
            }
            if (Sim == null || Sim.State != StateKind.Act)
            {
                return Sim != null && Sim.Invincible() ? "invincible" : "";
            }
            ActionDef d = Sim.Act.Id.Def();
            bool dodge = Sim.Act.Id.Tag == ActionTag.Roll || Sim.Act.Id.Tag == ActionTag.CrouchRoll || Sim.Act.Id.Tag == ActionTag.Backstep;
            bool feint = Sim.Act.Id.IsAttack && (Sim.Act.Id.Kind == AttackKind.Feint1 || Sim.Act.Id.Kind == AttackKind.Feint2);
            string window = feint && Sim.FeintIframes > 0f ? $"0-{Sim.FeintIframes:0} (FeintIframes)" : dodge && Sim.DodgeIframes > 0f ? $"0-{Sim.DodgeIframes:0.#} (Valheim's)" : d.IframesTo > d.IframesFrom ? $"{d.IframesFrom:0}-{d.IframesTo:0} (Elden Ring's)" : "none";
            return $"{d.Name} frame {Sim.Act.F:0} of {d.Total:0}, i-frames {window}{(Sim.Invincible() ? "  INVINCIBLE" : "")}";
        }

        // --- Parries ----------------------------------------------------------------

        private static readonly int ParryKey = "eh_parry".GetStableHashCode();
        private EffectList _vanillaParry, _quietParry;
        private int _parries, _seenParries = -1;

        /// <summary>
        /// Humanoid.BlockAttack starts on the local player: with ParrySound on,
        /// Valheim's parry effect plays without its sound for this hit (its
        /// sound prefabs are networked, so nobody hears it), and ER's plays.
        /// </summary>
        public void QuietParry()
        {
            if (!Settings.On || !Settings.ParrySound.Value || _vp.m_perfectBlockEffect == null)
            {
                return;
            }
            if (_quietParry == null || _vanillaParry != _vp.m_perfectBlockEffect)
            {
                _vanillaParry = _vp.m_perfectBlockEffect;
                _quietParry = new EffectList
                {
                    m_effectPrefabs = _vanillaParry.m_effectPrefabs
                        .Where(e => e.m_prefab == null || e.m_prefab.GetComponentInChildren<ZSFX>(true) == null && e.m_prefab.GetComponentInChildren<AudioSource>(true) == null)
                        .ToArray(),
                };
            }
            _vp.m_perfectBlockEffect = _quietParry;
        }

        /// <summary>BlockAttack is over: Valheim's own parry effect back.</summary>
        public void LoudParry()
        {
            if (_vanillaParry != null && _vp.m_perfectBlockEffect == _quietParry)
            {
                _vp.m_perfectBlockEffect = _vanillaParry;
            }
        }

        /// <summary>The quiet parry effect is being played: a parry. ER's sound, here and (through the ZDO) for everyone else.</summary>
        public static void Parried(EffectList list)
        {
            Controller c = Local;
            if (c == null || list != c._quietParry)
            {
                return;
            }
            ErSounds.PlayParry(c._vp);
            if (c._nview != null && c._nview.IsValid() && c._nview.IsOwner())
            {
                c._nview.GetZDO().Set(ParryKey, ++c._parries);
            }
        }

        /// <summary>Another player's parries, by the count in its ZDO.</summary>
        private void RemoteParries(ZDO zdo)
        {
            int n = zdo.GetInt(ParryKey);
            if (_seenParries >= 0 && n != _seenParries && Settings.ParrySound.Value)
            {
                ErSounds.PlayParry(_vp);
            }
            _seenParries = n;
        }

        private void NoiseFor(SimPlayer p)
        {
            float noise = p.State == StateKind.Act ? 15f : p.Sprinting ? 20f : p.Speed > ErData.WALK_SPEED + 0.5f ? 10f : p.Speed > 0.1f ? 5f : 0f;
            if (p.Crouching)
            {
                noise *= 0.5f;
            }
            if (noise > 0f)
            {
                _vp.AddNoise(noise);
            }
        }

        private bool InCombat()
        {
            foreach (Character c in Character.GetAllCharacters())
            {
                BaseAI ai = c.GetBaseAI();
                if (ai != null && ai.IsAlerted() && BaseAI.IsEnemy(_vp, c) && Vector3.Distance(c.transform.position, transform.position) < 25f)
                {
                    return true;
                }
            }
            return false;
        }

        private void Locking(Input inp)
        {
            // A killed creature is destroyed at once (Character.OnDeath): the lock reads as a destroyed object, not as dead.
            bool killed = (object)LockTarget != null && (LockTarget == null || LockTarget.IsDead());
            if (killed || LockTarget != null && Vector3.Distance(LockTarget.transform.position, transform.position) > Settings.LockOnRange.Value * 1.5f)
            {
                // Elden Ring's Auto Lock-On: a kill moves the lock on (the camera is still looking that way).
                LockTarget = killed && Settings.AutoLockOn.Value ? NearestInView() : null;
            }
            if (!inp.Lock)
            {
                return;
            }
            if (LockTarget != null)
            {
                LockTarget = null;
                return;
            }
            LockTarget = NearestInView();
            if (LockTarget == null && !Settings.NoLockOnRecentre.Value)
            {
                _recenter = true;
            }
        }

        /// <summary>
        /// The enemy nearest the crosshair: the angle off the camera's ray
        /// decides, distance only between ones about as near it (1° per 2 m).
        /// </summary>
        private Character NearestInView()
        {
            Transform cam = GameCamera.instance != null ? GameCamera.instance.transform : transform;
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (Character c in LockCandidates())
            {
                Vector3 to = c.GetCenterPoint() - cam.position;
                float off = Vector3.Angle(to, cam.forward);
                if (off > 75f)
                {
                    continue;
                }
                float score = off + Vector3.Distance(c.transform.position, transform.position) * 0.5f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        private const float AUTO_TARGET_RANGE = 6f;
        private Character _autoTarget;

        /// <summary>
        /// UnlockedAimAssist (ER's Auto Target), unlocked: the enemy an attack turns toward. Picked when an
        /// attack is pressed, the nearest within range and 75° of the way pushed
        /// (or faced); kept through the combo, and only steered by until its
        /// last hit, so dodging out of it stays free.
        /// </summary>
        private Character AutoTarget(Input inp)
        {
            bool attacking = Sim.State == StateKind.Act && Sim.Act.Id.IsAttack;
            Hit[] hits = attacking ? Sim.Act.Id.Def().Hits : null;
            bool swinging = attacking && hits.Length > 0 && Sim.Act.F < hits[hits.Length - 1].To;
            if (!Settings.AutoTarget.Value || !swinging && !inp.Light.Pressed && !inp.Heavy.Pressed)
            {
                _autoTarget = null;
                return null;
            }
            if (_autoTarget != null && (_autoTarget.IsDead() || Vector3.Distance(_autoTarget.transform.position, transform.position) > AUTO_TARGET_RANGE * 1.5f))
            {
                _autoTarget = null;
            }
            if (_autoTarget == null && (inp.Light.Pressed || inp.Heavy.Pressed))
            {
                Vector3 way = Space.ToUnity(Sim.Pos + (inp.Wish(out Vec3 wish) ? wish : Sim.Facing())) - Space.ToUnity(Sim.Pos);
                way.y = 0f;
                float bestScore = float.MaxValue;
                foreach (Character c in LockCandidates())
                {
                    Vector3 to = c.transform.position - transform.position;
                    to.y = 0f;
                    float off = Vector3.Angle(way, to);
                    if (to.magnitude > AUTO_TARGET_RANGE || off > 75f)
                    {
                        continue;
                    }
                    float score = to.magnitude + off * 0.05f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        _autoTarget = c;
                    }
                }
            }
            return swinging ? _autoTarget : null;
        }

        /// <summary>
        /// A Smithscript attack still to throw, with no target: the body turns
        /// the camera's way, as far as the attack can turn, for the throw to
        /// leave the way the player looks.
        /// </summary>
        private Vec3? ThrowFacing()
        {
            bool throwing = Sim.AirAttackState is AirAttack air ? air.Def.Throw != 0 && air.F < air.Def.To
                : Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && Sim.Act.Id.Def().Hits.Any(h => (h.Throw == 1 || h.Throw == 2) && Sim.Act.F < h.To);
            // (A spell too goes where the player looks, with AttackTowardCamera alone.)
            throwing |= Casting && !SimPlayer.IsFailedCast(Sim.Act.Id);
            if (!throwing || GameCamera.instance == null)
            {
                return null;
            }
            Vector3 way = GameCamera.instance.transform.forward;
            way.y = 0f;
            return way.sqrMagnitude > 1e-4f ? Space.ToSim(transform.position + way.normalized * 20f) : (Vec3?)null;
        }

        /// <summary>
        /// GuardTowardCamera, unlocked: while the guard is up the body faces the
        /// camera's way and moves strafing, as when locked on (EmptyHandGuard's
        /// two-handed guard too).
        /// </summary>
        private Vec3? GuardFacing(Input inp)
        {
            if (!Settings.GuardTowardCamera.Value || !inp.Guard.Held || !Sim.Guarding || Sim.State != StateKind.Ground || GameCamera.instance == null)
            {
                return null;
            }
            Vector3 way = GameCamera.instance.transform.forward;
            way.y = 0f;
            return way.sqrMagnitude > 1e-4f ? Space.ToSim(transform.position + way.normalized * 20f) : (Vec3?)null;
        }

        /// <summary>
        /// Unlocked (and with no Auto Target), a ground attack aims up or down
        /// the way the camera looks, within FreeAimVertical degrees: the blade
        /// path at once, the drawn upper body easing there (Chooser). Level
        /// outside attacks.
        /// </summary>
        private float FreeAim(Character aim)
        {
            bool attacking = Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && !SimPlayer.IsJumpLanding(Sim.Act.Id.Kind) && !Sim.AirAttackState.HasValue;
            bool draws = Sim.State == StateKind.Act && Sim.DrawsSpellBow;
            if (draws)
            {
                // (Loretta's bow, with the body, as far as its arrows go: at the target, or as the camera looks.)
                Vector3 way = aim != null ? aim.GetCenterPoint() - _vp.GetEyePoint() : _vp.GetLookDir();
                return Mathf.Clamp(Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude), -SimPlayer.BowUp * Mathf.Deg2Rad, SimPlayer.BowUp * Mathf.Deg2Rad);
            }
            if (!attacking || aim != null)
            {
                return 0f;
            }
            float most = Settings.FreeAimVertical.Value * Mathf.Deg2Rad;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(_vp.GetLookDir().y, -1f, 1f)), -most, most);
            // Straightening up with the attack's own recovery: full until its last hit is over, none
            // by the frame it can be left by moving (or its end), so the tilt fades as the swing ends.
            ActionDef def = Sim.Act.Id.Def();
            float from = def.Hits.Length > 0 ? def.Hits[def.Hits.Length - 1].To : 0f;
            float to = def.CancelMove > from + 1f ? def.CancelMove : def.Total;
            return pitch * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, Sim.Act.F)));
        }

        /// <summary>What lock-on can target: living enemies (and PvP players) in range.</summary>
        private static readonly int SightMask = LayerMask.GetMask("Default", "static_solid", "piece", "terrain");

        private IEnumerable<Character> LockCandidates()
        {
            foreach (Character c in Character.GetAllCharacters())
            {
                // The training dummy is no one's enemy (its own faction).
                if (c == _vp || c.IsDead() || !(BaseAI.IsEnemy(_vp, c) || c.GetFaction() == Character.Faction.TrainingDummy || c.IsPlayer() && c.IsPVPEnabled()))
                {
                    continue;
                }
                // Not through walls, rock or the ground (small stones and bushes don't hide it);
                // a target on those layers itself (the dummy is a piece) doesn't hide itself.
                if (Physics.Linecast(_vp.GetEyePoint(), c.GetCenterPoint(), out RaycastHit block, SightMask, QueryTriggerInteraction.Ignore)
                    && block.collider.GetComponentInParent<Character>() != c)
                {
                    continue;
                }
                if (Vector3.Distance(c.transform.position, transform.position) <= Settings.LockOnRange.Value)
                {
                    yield return c;
                }
            }
        }

        // Switching targets, as in Elden Ring: a flick of the camera (mouse or
        // right stick) left or right moves the lock to the next target that way.
        private float _flick, _switchWait;
        private bool _stickCentred = true;

        private void LockSwitching(bool input)
        {
            _switchWait -= Time.deltaTime;
            float stick = 0f;
            UnityEngine.InputSystem.Gamepad pad = UnityEngine.InputSystem.Gamepad.current;
            if (pad != null)
            {
                stick = pad.rightStick.ReadValue().x;
            }
            bool centred = Mathf.Abs(stick) < 0.3f;
            if (LockTarget == null || !input)
            {
                _flick = 0f;
                _stickCentred = centred;
                return;
            }
            // Mouse travel, fading over ~0.15 s: a deliberate flick, not a drift.
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            float dx = mouse != null ? mouse.delta.ReadValue().x : 0f;
            _flick = _flick * Mathf.Exp(-Time.deltaTime / 0.15f) + dx;
            // The stick: armed once back in the middle, it switches as soon as it is
            // pushed half way (the moment it leaves the middle used to disarm it,
            // so a flick that took a few frames to get far did nothing), once per push.
            if (centred)
            {
                _stickCentred = true;
            }
            if (_stickCentred && Mathf.Abs(stick) > 0.5f)
            {
                _stickCentred = false;
                SwitchTarget(stick > 0f ? 1 : -1);
                return;
            }
            if (Mathf.Abs(_flick) < Settings.LockSwitchFlick.Value || _switchWait > 0f)
            {
                return;
            }
            int dir = _flick > 0f ? 1 : -1;
            _flick = 0f;
            _switchWait = 0.3f;
            SwitchTarget(dir);
        }

        /// <summary>The lock moves to the nearest target on that side (1: right), seen from the camera.</summary>
        public void SwitchTarget(int dir)
        {
            if (LockTarget == null)
            {
                return;
            }
            Transform cam = GameCamera.instance != null ? GameCamera.instance.transform : transform;
            Vector3 current = LockTarget.GetCenterPoint() - cam.position;
            current.y = 0f;
            Character best = null;
            float bestAngle = 120f;
            foreach (Character c in LockCandidates())
            {
                if (c == LockTarget)
                {
                    continue;
                }
                Vector3 to = c.GetCenterPoint() - cam.position;
                if (Vector3.Dot(to, cam.forward) <= 0f)
                {
                    continue;
                }
                to.y = 0f;
                float angle = Vector3.SignedAngle(current, to, Vector3.up) * dir;
                if (angle > 1f && angle < bestAngle)
                {
                    bestAngle = angle;
                    best = c;
                }
            }
            if (best != null)
            {
                LockTarget = best;
                Log.Add($"lock: switched {(dir > 0 ? "right" : "left")} to {best.name}");
            }
        }

        private static Texture2D _dot;

        /// <summary>The lock-on dot, on the target's centre.</summary>
        private void OnGUI()
        {
            if (!Active || !Settings.LockOnDot.Value || Event.current.type != EventType.Repaint || GameCamera.instance == null)
            {
                return;
            }
            Vector3? at = LockPoint();
            Camera cam = GameCamera.instance.GetComponent<Camera>();
            if (!at.HasValue || cam == null)
            {
                return;
            }
            // Viewport, not pixels: Valheim renders the 3D view below screen resolution.
            Vector3 v = cam.WorldToViewportPoint(at.Value);
            if (v.z <= 0f)
            {
                return;
            }
            if (_dot == null)
            {
                _dot = DotTexture(32);
            }
            float size = Mathf.Max(Screen.height / 70f, 10f);
            GUI.DrawTexture(new Rect(v.x * Screen.width - size / 2f, (1f - v.y) * Screen.height - size / 2f, size, size), _dot);
        }

        /// <summary>A white disc with a soft dark rim.</summary>
        private static Texture2D DotTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float r = n / 2f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude / r;
                    float rim = Mathf.Clamp01((1f - d) * 8f);
                    float core = Mathf.Clamp01((0.62f - d) * 8f);
                    var colour = Color.Lerp(new Color(0.1f, 0.08f, 0.05f, 0.75f), new Color(1f, 0.97f, 0.88f, 1f), core);
                    colour.a *= rim;
                    tex.SetPixel(x, y, colour);
                }
            }
            tex.Apply();
            return tex;
        }

        /// <summary>Where the camera should look while locked on (Unity), if locked.</summary>
        public Vector3? LockPoint()
        {
            if (LockTarget != null)
            {
                return LockTarget.GetCenterPoint();
            }
            return null;
        }

        public bool TakeRecenter()
        {
            bool r = _recenter;
            _recenter = false;
            return r;
        }

        /// <summary>
        /// A hit reaching the local player (Character.RPC_Damage, on the owner).
        /// Returns false to drop it. The sim judges i-frames, jumps and the
        /// guard; Valheim applies whatever lands.
        /// </summary>
        public bool Incoming(HitData hit)
        {
            BlockingNow = Guarded = false;
            _judging = true;
            if (!Active)
            {
                return true;
            }
            _fell = hit.m_hitType == HitData.HitType.Fall;
            if (_fell)
            {
                return true;
            }
            Character attacker = hit.GetAttacker();
            Vector3 from = attacker != null ? attacker.transform.position : hit.m_point - hit.m_dir;
            _hitFrom = Space.ToSim(from);
            // The Stamp's brace takes less of a blow.
            float taken = _fx?.DamageTaken ?? 1f;
            if (taken < 1f)
            {
                hit.ApplyModifier(taken);
                Log.Add($"stamp brace: damage x{taken:0.0}");
            }
            // Infinite poise: hits hurt but neither stagger nor push; only a
            // heavy blow knocks down (Damaged). The sim judges i-frames and the
            // guard's arc; Valheim's block meter breaks the guard (Blocked).
            float stagger = hit.m_staggerMultiplier;
            hit.m_staggerMultiplier = 0f;
            // Blows don't shove (ER's poise). Traps (no attacker: spikes) and a
            // creature shaking the player off its back (the gjall) push, as Valheim's pushback.
            Rigidbody under = _level.GroundBody;
            if (attacker != null && !(under != null && under.GetComponent<Character>() == attacker))
            {
                hit.m_pushForce = 0f;
            }
            // As in ER, a jump carries the legs over a blow: a hit landing below
            // the hips misses while the body is in the air, clear of the ground (the sim's JUMP_CLEARANCE).
            Transform hips = _retarget?.Hips;
            bool low = hit.m_point != Vector3.zero && Below(hit.m_point);
            if (low && SkillAirborne() || hit.m_point != Vector3.zero && CastBody.Raised(Sim, _reachLow) && UnderCast(hit.m_point, attacker, !hit.m_ranged && attacker is Humanoid h ? CurrentAttack(h) : null))
            {
                // A leaping skill or cast high enough: the blow passes under the legs (the sim's own Jumped is for its own air).
                Log.Add("Incoming under a leaping skill or raised cast: passes under");
                return false;
            }
            // Spinning Strikes' spin turns arrows: held, and its start's from as the spin gets going (not its finishers).
            AttackKind spin = Sim.State == StateKind.Act ? Sim.Act.Id.Kind : AttackKind.Light1;
            if (hit.m_ranged && Sim.State == StateKind.Act && (spin == AttackKind.SkillLoop || spin == AttackKind.SkillLoopWeak
                    || spin == AttackKind.SkillStance && Sim.Act.F >= (Sim.Act.Id.Def().FirstHit?.From ?? 0f) - SpinGuardEarly)
                && Sim.Act.Id.Skill >= 0 && ErData.Skills[Sim.Act.Id.Skill].Name == "Spinning Strikes")
            {
                // Blocked as Valheim blocks, with the spinning weapon (its block power, stamina, sound, the block
                // meter), from whatever side: the spin turns it whichever way the arrow comes.
                _deflecting = true;
                BlockingNow = hit.m_blockable;
                hit.m_dir = -transform.forward;
                hit.m_staggerMultiplier = stagger;
                Log.Add("Incoming ranged: blocked by Spinning Strikes");
                return true;
            }
            // Raptor of the Mists: a blow landing on its crouch is escaped (no hit), up into the air on wings.
            if (RaptorCrouching())
            {
                if (Sim.Escape())
                {
                    Log.Add($"Incoming on Raptor of the Mists' crouch: escaped ({Sim.Act.Id})");
                    return false;
                }
                // Too little adrenaline: the blow hurts (a heavy one knocks down), else the crouch plays on.
                Patches.AdrenalineShort();
            }
            HitResult result = Sim.ReceiveHit(new Incoming { Damage = 0f, Stamina = 0f, From = _hitFrom, Low = low, Level = HurtLevel.Small }, _level);
            Log.Add($"Incoming {hit.GetTotalDamage():0} at {(hips != null ? hit.m_point.y - hips.position.y : 0f):+0.00;-0.00} m from the hips → {result}");
            switch (result)
            {
                case HitResult.Dodged:
                    return !hit.m_dodgeable;
                case HitResult.Jumped:
                    return false;
                case HitResult.Blocked:
                case HitResult.GuardBroken:
                    BlockingNow = hit.m_blockable;
                    Guarded = true;
                    // As Valheim: what gets past the guard fills the block meter again in ApplyDamage.
                    hit.m_staggerMultiplier = stagger;
                    return true;
                default:
                    return true;
            }
        }

        /// <summary>Raptor of the Mists' crouch escapes a blow from this frame to this one. ESTIMATED (Elden Ring's is the crouch's start).</summary>
        private const float RaptorFrom = 3f, RaptorTo = 33f;
        /// <summary>
        /// Its escape is drawn this many times its root's lift (about 2.5 m at the top: the pose has no root height of its own, the
        /// lift is all drawn), where it is left in the air at that height.
        /// </summary>
        private const float RaptorMore = 2f;
        /// <summary>Its lift has begun once the root is this far up (m).</summary>
        private const float RaptorLiftFrom = 0.05f;
        /// <summary>Its rise and fall pulled this many times a jump's gravity: at one it hung in the air, its jump attacks hard to land.</summary>
        private const float RaptorGravity = 2.2f;
        /// <summary>Its escape rises to this height (m) above where it left the ground (its drawn lift doubled, 2.5 m, was too high).</summary>
        private const float RaptorPeak = 2f;

        /// <summary>
        /// A Blinkbolt's dash through its i-frames, not locked on: through creatures (PhysX's contacts and the sim's ground casts
        /// both leave them out).
        /// </summary>
        private void Ghost()
        {
            bool ghost = LockTarget == null && Combat.SkillName(Sim)?.StartsWith("Blinkbolt") == true && SimPlayer.ChainPart(Sim.Act.Id) == 1 && Sim.Invincible();
            _level.Ghost = ghost;
            // An attack's lunge is stopped by a creature as by a wall, not lifted onto a short one's back, over its blow (not one leaping).
            _level.NoClimb = Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && !SkillAirborne();
            _body.excludeLayers = ghost ? GhostLayers : 0;
        }

        private static readonly int GhostLayers = LayerMask.GetMask("character", "character_net", "character_ghost", "character_noenv");
        /// <summary>Until then the body is drawn at the sim's height while the physical body catches up (it lags a tick or more).</summary>
        private float _catchUpUntil;
        /// <summary>How high the cast has raised the drawn body, besides what its pose does (the sim stays on the ground).</summary>
        private float _castLift;
        private bool _raptorUp;

        /// <summary>In Raptor of the Mists' crouch, from going down to up again.</summary>
        private bool InRaptor() =>
            Sim.State == StateKind.Act && SimPlayer.ChainPart(Sim.Act.Id) == 1 && ErData.Skills[Sim.Act.Id.Skill].Name == "Raptor of the Mists";

        private bool RaptorCrouching() => InRaptor() && Sim.Act.F >= RaptorFrom && Sim.Act.F < RaptorTo;

        /// <summary>
        /// Raptor of the Mists' escape (paid in full), at the top of its lift: left in the air there, falling as after a jump,
        /// its light or heavy a jump attack (Elden Ring's: "as if a normal jump was performed").
        /// </summary>
        private void RaptorAir(bool attack)
        {
            bool escaping = Sim.State == StateKind.Act && Sim.Act.Id.Kind == AttackKind.Skill2 && SimPlayer.IsSkill(Sim.Act.Id)
                            && ErData.Skills[Sim.Act.Id.Skill].Name == "Raptor of the Mists";
            if (!escaping)
            {
                _raptorUp = false;
                return;
            }
            ActionDef def = Sim.Act.Id.Def();
            float start = -1f;
            for (float f = 0f; f <= def.Total; f += 1f)
            {
                if (start < 0f && def.UpAt(f) > RaptorLiftFrom)
                {
                    start = f;
                }
            }
            // As its lift begins, not at its top: rising there as a jump does, the body (and the camera) with it, and an attack
            // pressed on the way up a jump attack. (Left at the top, the camera stayed below till then and an attack there was a
            // ground one.)
            if (!_raptorUp && (start >= 0f && Sim.Act.F >= start || attack))
            {
                _raptorUp = true;
                float now = Mathf.Max(def.UpAt(Sim.Act.F), 0f) * RaptorMore, peak = Mathf.Max(RaptorPeak, now);
                // (Measured: at the switch the drawn lift went with the act while the body took three frames to rise: it sank to
                // the ground and rose again. Drawn at the sim's height meanwhile, and the jump's pose shown at once.)
                Sim.TakeToAir(now, Mathf.Sqrt(2f * Consts.GRAVITY * RaptorGravity * Mathf.Max(0f, peak - now)), RaptorGravity);
                // The body there now, not over the next ticks (it lagged a tick or more, followed by its velocity).
                Vector3 up = _body.position;
                up.y = Space.ToUnity(Sim.Pos).y;
                _body.position = up;
                transform.position = up;
                _groundY = up.y;
                _tickFrom.y = up.y;
                _catchUpUntil = Time.time + 0.5f;
                if (_chooser != null)
                {
                    _chooser.SnapNext = true;
                }
                Log.Add($"Raptor of the Mists: in the air {now:0.0} m up at frame {Sim.Act.F:0}, rising to {peak:0.0} m");
            }
        }

        private Vec3 _hitFrom;
        private bool _fell;

        // Inside RPC_Damage, between Incoming and Damaged: Valheim's IsBlocking is the sim's verdict on this hit.
        private bool _judging;
        // The block meter when this hit's BlockAttack began; -1 when it wasn't blocked.
        private float _meterBefore = -1f;

        /// <summary>Humanoid.BlockAttack starts: the block meter before it.</summary>
        public void BlockStarting(float meter) => _meterBefore = meter;

        /// <summary>
        /// Valheim's IsBlocking: the sim's verdict during a hit, otherwise its
        /// guard, from the frame it starts, so Valheim's parry timer runs.
        /// </summary>
        public bool Blocking => _judging ? BlockingNow
            : Sim != null && (Sim.GuardUp() || Sim.AttackGuard() || Sim.State == StateKind.Act && Sim.Act.Id == ActionId.GuardHit);

        /// <summary>The item that guards (Valheim's GetCurrentBlocker): its block power, parry bonus and sound.</summary>
        public ItemDrop.ItemData Blocker => Sim == null ? null
            : _deflecting ? (Sim.Grip == Grip.TwoHandLeft ? Left : Right) ?? Left ?? Right
            : Sim.Grip == Grip.TwoHandRight || Sim.GuardsWithRight() || Sim.AttackGuard() ? Right : Left;

        // Spinning Strikes blocks the arrow being judged.
        private bool _deflecting;
        /// <summary>Frames before its start's first blow that Spinning Strikes already turns arrows (its spin under way).</summary>
        private const float SpinGuardEarly = 8f;

        /// <summary>After Valheim applied a hit: one that took a large share of maximum health, unblocked, knocks the player down.</summary>
        public void Damaged(float lost)
        {
            _judging = false;
            _deflecting = false;
            if (_meterBefore >= 0f)
            {
                // After all of Valheim's damage: both its block and the blow's remainder fill the meter.
                float before = _meterBefore;
                _meterBefore = -1f;
                Blocked(before, _vp.GetStaggerPercentage());
            }
            if (!Active || Sim == null || BlockingNow || _vp.IsDead() || lost < Settings.KnockdownPercent.Value / 100f * _vp.GetMaxHealth())
            {
                return;
            }
            if (_fell)
            {
                // A fall that hurts this much lands as ER's long fall: flat on the back.
                Sim.React(ActionId.LandHeavy);
                Log.Add($"heavy landing: fall took {lost:0} of {_vp.GetMaxHealth():0}");
                return;
            }
            if (Hyperarmor.On(Sim))
            {
                Log.Add($"hyperarmor: no knockdown, lost {lost:0} of {_vp.GetMaxHealth():0} in {Sim.Act.Id} at frame {Sim.Act.F:0}");
                return;
            }
            Sim.Knockdown(_hitFrom);
            Log.Add($"knockdown: lost {lost:0} of {_vp.GetMaxHealth():0}");
        }

        /// <summary>
        /// After a blocked hit: a full block meter
        /// breaks the guard; one blow that alone fills most of it throws the
        /// player back.
        /// </summary>
        private void Blocked(float before, float after)
        {
            if (!Active || Sim == null)
            {
                return;
            }
            if (after >= 1f)
            {
                Sim.React(ActionId.GuardBreak);
                ErSounds.PlayGuardBreak(_vp);
                Log.Add("guard break");
            }
            else if (after - before >= Settings.GuardBlowPercent.Value / 100f)
            {
                Sim.React(ActionId.GuardBlow);
                Log.Add($"guard blow: meter {before:0.00} → {after:0.00}");
            }
        }

        // --- The pose -------------------------------------------------------------

        /// <summary>The pose at <paramref name="alpha"/> sim ticks past the last one (above 1: a frame drawn before the next tick).</summary>
        private void Pose(SimPlayer p, float dt, float alpha, float time, bool feet = true)
        {
            if (_pose == null)
            {
                return;
            }
            // Using a Forsaken power, an emote or feeding a fire, Valheim's own animation shows; /sit is ER's Rest gesture instead.
            bool resting = _chooser != null && _chooser.HasRest && _vp != null && EmoteState(_vp) == "sit";
            if (_chooser != null)
            {
                _chooser.Resting = resting;
                _chooser.PickupAt = PickupFrame < _chooser.PickupFrames ? PickupFrame : -1f;
            }
            bool blocks = Active && ValheimBlocks(p);
            float want = Active && !blocks && !Powering() && !Feeding() && (resting || !Emoting()) ? 1f : 0f;
            _weight = Mathf.MoveTowards(_weight, want, dt / 0.15f);
            _pose.Weight = _weight;
            if (!Active || _chooser == null)
            {
                return;
            }
            BlockHold(p, blocks, dt);
            _pose.Legs = Mathf.MoveTowards(_pose.Legs, SimPlayer.WalksAimed(p) && _steps != null && _steps.VanillaWalks() ? 1f : 0f, dt / 0.2f);
            if (_animEvent == null)
            {
                _animEvent = _vp.GetComponentInChildren<CharacterAnimEvent>();
            }
            // Valheim's head look (it still works out where, and syncs it to other players).
            Vector3 headLook = _animEvent != null ? HeadLookDir(_animEvent) : Vector3.zero;
            _chooser.HeadLook = headLook != Vector3.zero ? transform.InverseTransformDirection(headLook) : Vector3.zero;
            _chooser.HeadLookOff = p.State == StateKind.Dead || p.State == StateKind.Act && (p.Act.Id.IsAttack || SimPlayer.IsCast(p.Act.Id)) || p.AirAttackState.HasValue;
            if (!_chooser.Update(p, time, dt, alpha))
            {
                return;
            }
            _retarget.Solve(_chooser.Shown, _local, out Vector3 hips);
            if (StraightenBow(p, hips, dt))
            {
                _retarget.Solve(_chooser.Shown, _local, out hips);
            }
            int pelvis = Clips.Bone("Pelvis");
            Vector3 hipLine = _chooser.Shown.Rot[pelvis] * Quaternion.Inverse(Clips.Rest.Rot[pelvis]) * Vector3.right;
            float legsTurn = Mathf.Atan2(-hipLine.z, hipLine.x) * Mathf.Rad2Deg;
            _pose.LegsTurn = _pose.Legs <= 0f ? legsTurn : Mathf.MoveTowardsAngle(_pose.LegsTurn, legsTurn, 400f * dt);

            // The sim snaps the body up and down whole steps; the body eases
            // onto the new height instead, and each foot finds its own ground.
            bool planted = !p.Airborne() && p.State != StateKind.Air && p.State != StateKind.Dead;
            // The drawn height is the physics body's: it is sent to the sim's
            // height smoothed on slopes (GroundY), and Unity interpolates it
            // between physics steps more evenly than the 60 Hz ticks are.
            float bodyY = transform.position.y;
            float rootY = bodyY;
            Vector3 simAt = Vector3.Lerp(_tickFrom, _tickTo, Mathf.Clamp01(alpha));
            float moved = new Vector2(simAt.x - _rootAt.x, simAt.z - _rootAt.z).magnitude;
            if (!planted || Mathf.Abs(rootY - _bodyY) > 1f)
            {
                _bodyY = rootY;
                _stepEase = 0f;
            }
            else
            {
                // Only a step (more height than a slope of ~50° gives for how far
                // the body went) eases; slopes are followed as they are (their
                // height comes smoothed: GroundY). Easing those too left the body
                // lagging 0.1-0.3 m behind on a slope, bobbing with the speed.
                float change = rootY - _rootY;
                if (Mathf.Abs(change) > 0.05f + 1.2f * moved)
                {
                    _stepEase -= change;
                }
                _stepEase *= Mathf.Exp(-16f * dt);
                _bodyY = rootY + _stepEase;
            }
            _rootY = rootY;
            _rootAt = simAt;
            hips.y += _bodyY - bodyY;
            float flatSpeed = new Vector2(_tickTo.x - _tickFrom.x, _tickTo.z - _tickFrom.z).magnitude / Consts.DT;
            _retarget.LiftReach = Mathf.Lerp(0.5f, 0.15f, Mathf.InverseLerp(0.5f, 3f, flatSpeed));
            string skillNow = p.State == StateKind.Act && !p.SkillOver() ? Combat.SkillName(p) : null;
            _retarget.HoppingFeet = skillNow == "Wild Strikes" || skillNow == "Spinning Strikes";
            _retarget.PlaceFeet(_local, ref hips, charPoint =>
            {
                Vector3 world = transform.TransformPoint(charPoint);
                float groundY;
                // From hip height: up a steep slope the ground ahead of the body is higher than 0.6 m.
                if (Physics.Raycast(new Vector3(world.x, _bodyY + 1f, world.z), Vector3.down, out RaycastHit hit, 1.8f, PhysicsLevel.GroundMask, QueryTriggerInteraction.Ignore))
                {
                    groundY = hit.point.y;
                }
                else
                {
                    return null;
                }
                return groundY - _bodyY;
            }, planted, feet ? dt : 0f);
            // Two-handed, the left hand goes onto the handle.
            // (Not paired items: each hand holds its own axe, knife or claw.)
            // Not while a swap plays: the hands trade the weapon around the
            // body, and a hand pinned to the handle drags its arm through the torso.
            // Bare fists (and the hand-to-hand arts) have no handle to grip.
            // (Not in Spinning Strikes: the clip's own free left arm, not one dragged round to the handle as the spear whirls.)
            bool bow = BowHeld(p);
            bool gripping = !bow && !SimPlayer.IsCrossbow(p.Weapon) && !Hands.IsPair(Right) && !p.SwapState.HasValue && !Handless(p.Weapon) && !IsSeal(p.Grip == Grip.TwoHandLeft ? Left : Right) && skillNow != "Spinning Strikes"
                            && SkillFx.Floats(p) == SkillFx.Floating.None
                            && (p.Grip != Grip.OneHand || Chooser.GuardsTwoHanded(p));
            // Through a jump (take-off, the air, falls and the landing; not jump
            // attacks, which have their own grip) a two-handed weapon stays in
            // both hands, fading back to the clip's own grip after.
            bool jumping = !p.AirAttackState.HasValue && p.Grip != Grip.OneHand && (p.State == StateKind.Air || p.State == StateKind.Act && IsJumpAct(p.Act.Id.Tag));
            _gripHold = Mathf.MoveTowards(_gripHold, jumping ? 1f : 0f, dt / 0.2f);
            // The right arm out of the torso first: the left hand then grips the handle where it went.
            _retarget.ArmDepth = 0f;
            if (Settings.ArmsOutOfTorso && !bow)
            {
                _retarget.KeepArmOut(0, _local, hips);
            }
            bool guarding = p.Guarding || p.State == StateKind.Act && p.Act.Id == ActionId.GuardHit;
            _grip = 0f;
            if (gripping)
            {
                Regrip(hips);
            }
            // Kept out of the torso, the left hand comes off the handle: it opens as it leaves.
            // Not on guard: the hand stays on the weapon where ER's guard holds it.
            // (Nor through Spinning Strikes: the spin passes the arms over the head and round the body as ER's
            // twinblade spin does, and pushing the left one out of the torso each frame made it jump.)
            bool spinning = skillNow == "Spinning Strikes";
            if (Settings.ArmsOutOfTorso && !bow && !(guarding && _grip > 0f) && !spinning)
            {
                // First the weapon out from the body, and both hands with it: ER's left hand slides down a pole's shaft to the belly,
                // which is thicker here, and pushed out by itself it let go of the shaft.
                Vector3 need = Vector3.zero;
                for (int i = 0; i < 3 && _grip > 0f && _retarget.KeepArmOut(1, _local, hips) > 0.005f; i++)
                {
                    Vector3 more = Vector3.ClampMagnitude(need + _retarget.ArmMoved * _grip, SHAFT_OUT) - need;
                    need += more;
                    _retarget.MoveHand(0, _local, hips, more);
                    Regrip(hips);
                }
                _shaftOut = Vector3.Lerp(need, _shaftOut, Mathf.Exp(-15f * dt));
                if (_grip > 0f && (_shaftOut - need).sqrMagnitude > 1e-6f)
                {
                    // (Eased: the right hand from where the passes left it to there.)
                    _retarget.MoveHand(0, _local, hips, _shaftOut - need);
                    Regrip(hips);
                }
                _armOut = _retarget.KeepArmOut(1, _local, hips);
                _gripRaw = _grip;
                _grip *= Mathf.Clamp01(1f - _armOut / 0.08f);
                SteadyLeftArm(_armOut, dt);
            }
            ArmPeak = Mathf.Max(ArmPeak, _retarget.ArmDepth);
            if (_grip > 0f)
            {
                _retarget.CloseLeftHand(_local, _grip);
            }
            NockIdle(p, hips, dt);
            StillHand(p, skillNow, dt);
            GripApart(p, skillNow, dt);
            if (skillNow == "Divine Beast Frost Stomp")
            {
                _retarget.LimitThigh(_local, ThighMost, ThighTwist);
            }
            for (int i = 0; i < _local.Length; i++)
            {
                _pose.Set(i, _local[i]);
            }
            int slot = _local.Length;
            if (_retarget.RightAttach != null)
            {
                Quaternion? crossbow = CrossbowRotation(p, false);
                // (Not what is skinned to the hands, or is out of them.)
                bool slides = crossbow == null && _bladeRight != Vector3.zero && !Hands.IsPair(Right) && SkillFx.Floats(p) == SkillFx.Floating.None;
                _pose.Slide(slot, _retarget.SlideOffset(_chooser.Shown, false, Vector3.up, slides ? OnShaft(_chooser.SlideRight, _shaftRight) : 0f));
                _pose.Set(slot++, crossbow ?? ScytheRotation(p) ?? CatalystRotation(p, false) ?? _retarget.RightAttachRotation(_chooser.Shown, _bladeRight));
            }
            if (_retarget.LeftAttach != null)
            {
                bool slides = !bow && !_leftShield && _bladeLeft != Vector3.zero && !Hands.IsPair(Right) && _twin == null && CrossbowRotation(p, true) == null;
                _pose.Slide(slot, _retarget.SlideOffset(_chooser.Shown, true, LeftBladeAxis, slides ? OnShaft(_chooser.SlideLeft, _shaftLeft) : 0f));
                _pose.Set(slot, BowRotation(p) ?? CrossbowRotation(p, true) ?? CatalystRotation(p, true) ?? _retarget.LeftAttachRotation(_chooser.Shown, _bladeLeft, _leftShield ? ShieldFaceAxis : LeftBladeAxis));
            }
            _castLift = Mathf.MoveTowards(_castLift, SimPlayer.IsCast(p.Act.Id) && p.State == StateKind.Act && !p.Airborne() ? p.Act.Id.Def().Lifted(_chooser.Frame) : 0f, 10f * dt);
            float catchUp = Time.time < _catchUpUntil ? Mathf.Max(0f, Space.ToUnity(Sim.Pos).y - transform.position.y) : 0f;
            Vector3 world = transform.TransformPoint(hips) + Vector3.up * (SkillLift(Sim) + _castLift + catchUp);
            _pose.SetHipsLocal(_retarget.Hips.parent.InverseTransformPoint(world));
        }

        /// <summary>A staff's or a seal's model is the game's own, so it stands in the hand exactly as there (FxDraw.Held, Caster.InHand).</summary>
        private Quaternion? CatalystRotation(SimPlayer p, bool left)
        {
            ItemDrop.ItemData held = left ? Left : p.Grip == Grip.TwoHandLeft ? Left : Right;
            return Catalysts.Of(held) == null ? (Quaternion?)null
                : _retarget.HeldRotation(_chooser.Shown, left, Vector3.forward, Vector3.up, left ? Vector3.down : Vector3.up, left ? Vector3.back : Vector3.forward);
        }

        /// <summary>The held items' two ends along their blades, from the hand (m): butt, tip.</summary>
        private Vector2 _shaftRight, _shaftLeft;

        /// <summary>A slide of the weapon through the hand, no further than leaves the hand on it (Valheim's hafts can be shorter than ER's).</summary>
        private static float OnShaft(float slide, Vector2 ends) => Mathf.Clamp(slide, Mathf.Min(0.15f - ends.y, 0f), Mathf.Max(-0.05f - ends.x, 0f));

        private static Vector2 Ends(GameObject item, Transform attach, Vector3 axis)
        {
            var ends = Vector2.zero;
            foreach (MeshFilter mf in item != null && attach != null ? item.GetComponentsInChildren<MeshFilter>() : new MeshFilter[0])
            {
                foreach (Vector3 corner in mf.sharedMesh != null ? Corners(mf.sharedMesh.bounds) : Enumerable.Empty<Vector3>())
                {
                    float at = Vector3.Dot(attach.InverseTransformPoint(mf.transform.TransformPoint(corner)), axis);
                    ends = new Vector2(Mathf.Min(ends.x, at), Mathf.Max(ends.y, at));
                }
            }
            return ends;
        }

        private float _gripHold, _apart;

        /// <summary>The lower foot's height (world), as posed, for the test commands.</summary>
        public float LowestFoot() => _retarget.Bones.Where(t => t != null && (t.name == "LeftFoot" || t.name == "RightFoot")).Min(t => t.position.y);

        private int _apartHand = -2;
        private Vector3 _apartAxis;
        /// <summary>The left weapon leans this far out from the right one (degrees), so the two heads don't run together. ESTIMATED.</summary>
        private const float ApartLean = 40f;

        /// <summary>Thunderstorm whirls one weapon in both hands. Of a pair, the left hand leans its own out at the wrist: both heads up, side by side.</summary>
        private void GripApart(SimPlayer p, string skill, float dt)
        {
            bool on = skill == "Thunderstorm" && p.State == StateKind.Act && Hands.IsPair(Right);
            _apart = Mathf.MoveTowards(_apart, on ? 1f : 0f, dt / 0.2f);
            if (_apart <= 0f)
            {
                return;
            }
            if (_apartHand == -2)
            {
                _apartHand = _retarget.Bones.FindIndex(b => b != null && b.name == "LeftHand");
                Transform hand = _apartHand >= 0 ? _retarget.Bones[_apartHand] : null, finger = hand != null ? hand.Find("LeftHandMiddle1") : null, thumb = hand != null ? hand.Find("LeftHandThumb1") : null;
                // (Across the palm: the axis a wrist tips a weapon forward and back on.)
                _apartAxis = finger != null && thumb != null ? Vector3.Cross(finger.localPosition.normalized, thumb.localPosition.normalized).normalized : Vector3.zero;
            }
            if (_apartHand >= 0 && _apartAxis != Vector3.zero)
            {
                _local[_apartHand] = _local[_apartHand] * Quaternion.AngleAxis(-ApartLean * _apart, _apartAxis);
            }
        }

        /// <summary>
        /// Divine Beast Frost Stomp throws its leg up past the shoulder: no further than this from its rest, nor twisted more than this about
        /// itself at the hip (degrees; the clip's some 130 drew Valheim's skin there to a thread).
        /// </summary>
        private const float ThighMost = 95f, ThighTwist = 30f;

        private int[] _stillBones;
        private Quaternion[] _heldStill;
        private float _still, _drive;

        /// <summary>
        /// While the weapon floats out of the hand (Spinning Weapon, Devonia's Vortex) the whole right arm is held
        /// still as it let go: the clips turn it round with the weapon, from the shoulder down.
        /// </summary>
        private void StillHand(SimPlayer p, string skill, float dt)
        {
            SkillFx.Floating floats = SkillFx.Floats(p);
            // Eochaid's: the arm held out at the blade it drives.
            bool drives = floats == SkillFx.Floating.Drill;
            _drive = Mathf.MoveTowards(_drive, drives ? 1f : 0f, dt / (drives ? 0.12f : 0.2f));
            if (_drive > 0f)
            {
                // (The left hand a fist.)
                _retarget.LeftFist(_local, Mathf.SmoothStep(0f, 1f, _drive));
                _retarget.PointRightArm(_local, Mathf.SmoothStep(0f, 1f, _drive));
            }
            bool on = floats != SkillFx.Floating.None && !drives;
            if (!on && _still <= 0f)
            {
                return;
            }
            if (_stillBones == null)
            {
                // (The fingers too: the clips turn them round the weapon.)
                _stillBones = Enumerable.Range(0, _retarget.Bones.Count).Where(i => _retarget.Bones[i] is Transform b
                    && (b.name == "RightShoulder" || b.name == "RightArm" || b.name == "RightForeArm" || b.name.StartsWith("RightHand"))).ToArray();
            }
            if (on && _still <= 0f)
            {
                _heldStill = _stillBones.Select(i => _local[i]).ToArray();
            }
            // (At once as it lets go; eased back to the clip's as it takes it again.)
            _still = on ? 1f : Mathf.MoveTowards(_still, 0f, dt / 0.15f);
            for (int i = 0; i < _stillBones.Length; i++)
            {
                _local[_stillBones[i]] = Quaternion.Slerp(_local[_stillBones[i]], _heldStill[i], _still);
            }
        }

        /// <summary>
        /// Paid in full, Storm Assault's leap and Wing Stance's heavy rise higher than ER's own (its root
        /// lift drawn again, about 1 m more: some 2 m at the top). The drawn body only: the sim stays grounded.
        /// </summary>
        private float SkillLift(SimPlayer p)
        {
            // (Over: the chooser's frame is the stance's, not the skill's.)
            if (p == null || p.State != StateKind.Act || p.SkillOver() || !SimPlayer.FullSkill(p.Act.Id) || _chooser == null)
            {
                return 0f;
            }
            string skill = ErData.Skills[p.Act.Id.Skill].Name;
            float more = skill == "Storm Assault" || skill == "Loretta's Slash" || skill == "Wing Stance" && p.Act.Id.Kind == AttackKind.SkillHeavy
                         || skill == "Ground Slam" && p.Act.Id.Kind == AttackKind.Skill1 ? 1.1f
                         : skill == "Spinning Gravity Thrust" || skill == "Aspects of the Crucible: Wings" ? 1.7f
                         : skill == "Raptor of the Mists" && p.Act.Id.Kind == AttackKind.Skill2 ? RaptorMore : 0f;
            if (skill == "Ancient Lightning Spear")
            {
                // It hangs in the air in the pose itself, its root on the ground: raised further while it does.
                float f = _chooser.Frame;
                return SpearRise * (SimPlayer.AsFirst(p.Act.Id.Kind) == AttackKind.Skill1 ? Mathf.SmoothStep(0f, 1f, (f - 12f) / 14f) * Mathf.SmoothStep(1f, 0f, (f - 72f) / 14f)
                    : Mathf.SmoothStep(1f, 0f, (f - 10f) / 14f));
            }
            if (more <= 0f)
            {
                return 0f;
            }
            p.Act.Id.Def().MotionAt(_chooser.Frame, out _, out float up, out _);
            return Mathf.Max(up, 0f) * more;
        }

        /// <summary>
        /// Paid in full, the leaping skills (Storm Assault, Wing Stance's heavy, Loretta's Slash, Ground Slam's
        /// leap, Dragonwound Slash) carry the legs over low blows as a jump does, once the drawn body is that high (JUMP_CLEARANCE).
        /// </summary>
        private const float SpearRise = 0.8f, WolfUp = 19f, WolfDown = 50f;

        private bool SkillAirborne()
        {
            SimPlayer p = Sim;
            if (p == null || p.State != StateKind.Act || p.SkillOver() || !SimPlayer.FullSkill(p.Act.Id) || _chooser == null)
            {
                return false;
            }
            string skill = ErData.Skills[p.Act.Id.Skill].Name;
            bool leaps = skill == "Storm Assault" || skill == "Loretta's Slash" || skill == "Ground Slam" && p.Act.Id.Kind == AttackKind.Skill1
                         || skill == "Wing Stance" && p.Act.Id.Kind == AttackKind.SkillHeavy
                         || skill == "Spinning Gravity Thrust" || skill == "Aspects of the Crucible: Wings";
            // (Its somersault is in the pose, not the root: its feet over JUMP_CLEARANCE between these frames, measured.)
            if (skill == "Wolf's Assault")
            {
                return _chooser.Frame >= WolfUp && _chooser.Frame < WolfDown;
            }
            // (The same: its leap, 16-49; let go early, the fall of it alone.)
            if (skill == "Dragonwound Slash")
            {
                return p.Act.Id.Kind == AttackKind.Skill1 ? _chooser.Frame >= 16f && _chooser.Frame < 49f : _chooser.Frame < 15f;
            }
            if (!leaps)
            {
                return false;
            }
            p.Act.Id.Def().MotionAt(_chooser.Frame, out _, out float up, out _);
            return Mathf.Max(up, 0f) + SkillLift(p) > Consts.JUMP_CLEARANCE;
        }

        /// <summary>Valheim's shields as ER's: tower shields are greatshields (1), bucklers small shields (2), the rest medium (0).</summary>
        /// <summary>ER's guard style for a shield: 1 greatshield (any shield that can't parry: towers, the Serpent Scale), 2 small (bucklers), 0 medium.</summary>
        private static int ShieldStyle(ItemDrop.ItemData shield)
        {
            string name = shield.m_dropPrefab != null ? shield.m_dropPrefab.name : shield.m_shared.m_name;
            return shield.m_shared.m_timedBlockBonus <= 1f || name.IndexOf("Tower", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 1
                : name.IndexOf("Buckler", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 0;
        }

        internal static bool IsJumpAct(ActionTag t) => t == ActionTag.Jump || t >= ActionTag.LandLight && t <= ActionTag.LandFall;

        private static readonly int GuardianPowerState = Animator.StringToHash("gpower");

        /// <summary>
        /// Valheim's animator is in its Forsaken power state (Player.StartGuardianPower's "gpower" trigger,
        /// which also fires the power itself from the clip's event). Eldenheim keeps the player (grip, sim)
        /// but its pose fades out, so Valheim's animation shows; each weapon stays on its hand's attach point.
        /// Synced triggers play it on other clients' animators too, so this holds for remote players as well.
        /// </summary>
        private bool Powering() =>
            _animator != null && _animator.isInitialized
            && (_animator.GetCurrentAnimatorStateInfo(0).shortNameHash == GuardianPowerState
                || _animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).shortNameHash == GuardianPowerState);

        // Valheim's interact animation in seconds (measured in game): how long feeding a fire shows it.
        private const float VanillaInteract = 1.93f;
        // ER's pickup plays this much faster than ER's own.
        private const float PickupSpeed = 1.33f;
        private float _pickupStart = -100f, _feedStart = -100f;

        // How long Valheim's pickup keeps you to a walk (its "minoraction" tag on animator layer 1, measured in game).
        private const float VanillaPickupWalk = 0.56f;
        private bool Picking => Time.time - _pickupStart < VanillaPickupWalk;

        private float PickupFrame => (Time.time - _pickupStart) * Consts.ANIM_FPS * PickupSpeed;

        /// <summary>Valheim's interact animation for an item picked up (Patches.InteractAnimation): ER's pickup.</summary>
        public void PickedUp()
        {
            if (Active && Sim != null && Sim.State == StateKind.Ground)
            {
                _pickupStart = Time.time;
            }
        }

        /// <summary>Fuel, ore or food put in a fire, kiln, smelter or cooking station: Valheim's own interact animation shows.</summary>
        public void Fed(float yaw)
        {
            _feedStart = Time.time;
            // Facing it, as Valheim turned the body.
            Sim.Yaw = Space.YawToSim(yaw);
            _yawFrom = _yawTo = yaw;
        }

        private bool Feeding() => Time.time - _feedStart < VanillaInteract;

        private static readonly AccessTools.FieldRef<VPlayer, string> EmoteState = AccessTools.FieldRefAccess<VPlayer, string>("m_emoteState");

        /// <summary>
        /// Valheim plays an emote (sitting too): its animator's emote state, or a looping one set. Its pose
        /// shows as a Forsaken power's does; synced, so for remote players as well.
        /// </summary>
        private bool Emoting() => _vp != null && _animator != null && _animator.isInitialized && _vp.InEmote();

        public void FadeOutPose(float dt)
        {
            if (_pose == null)
            {
                return;
            }
            _weight = Mathf.MoveTowards(_weight, 0f, dt / 0.15f);
            _pose.Weight = _weight;
        }

        public string Status()
        {
            SimPlayer p = Sim;
            if (!Active)
            {
                Transform spine = Utils.FindChild(transform, "Spine1"), arm = Utils.FindChild(transform, "RightForeArm");
                return $"inactive ({Why}) spine {spine?.localRotation.eulerAngles:F1} forearm {arm?.localRotation.eulerAngles:F1} animator {_animator.enabled} {_animator.GetCurrentAnimatorStateInfo(0).shortNameHash}";
            }
            string state = p.State == StateKind.Act ? p.Act.Id + $" f={p.Act.F:0.0}" : p.State.ToString();
            string blade = "";
            if (_retarget?.RightAttach != null && _bladeRight != Vector3.zero && _chooser != null)
            {
                int w = Clips.Bone("R_Weapon");
                Vector3 have = _retarget.RightAttach.TransformDirection(_bladeRight);
                Vector3 want = transform.rotation * (_chooser.Shown.Rot[w] * Vector3.up);
                blade = $" blade {Vector3.Angle(have, want):0}deg off ER, pointing {have:F2}";
            }
            if (_retarget?.LeftAttach != null && _bladeLeft != Vector3.zero && _chooser != null)
            {
                Vector3 have = _retarget.LeftAttach.TransformDirection(_bladeLeft);
                Vector3 want = transform.rotation * _retarget.LeftWeaponAxis(_chooser.Shown, _leftShield ? ShieldFaceAxis : LeftBladeAxis);
                Vector3 local = transform.InverseTransformDirection(have);
                blade += $" left {(_leftShield ? "shield face" : "blade")} {Vector3.Angle(have, want):0}deg off ER, pointing {local:F2} (char)";
            }
            if (_grip > 0f && _retarget?.Bones != null)
            {
                Transform wrist = _retarget.Bones.Find(b => b.name == "LeftHand");
                if (wrist != null)
                {
                    blade += $" grip off by {Vector3.Distance(wrist.position, transform.TransformPoint(_retarget.GripTarget)):0.00} m" +
                             $" (attach computed {transform.InverseTransformPoint(transform.TransformPoint(_retarget.GripAttach)):F2} vs real {transform.InverseTransformPoint(_retarget.RightAttach.position):F2}," +
                             $" wrist {transform.InverseTransformPoint(wrist.position):F2}, wrist to shaft line {ShaftDistance(wrist.position):0.00} m, ER {_retarget.GripErOff:0.00} m)";
                }
            }
            return $"{(Active ? "active" : "inactive (" + Why + ")")}{blade} weapon {ErData.Weapons[p.Weapon].Name}/{ErData.Weapons[p.Left].Name} {p.Grip} " +
                   $"state {state} speed {p.Speed:0.00} stamina {p.Stamina:0.0} clip {_chooser?.Clip} f={_chooser?.Frame:0.0} pose weight {_weight:0.00} guard {_chooser?.GuardClip} " +
                   $"crouch {p.Crouching} sneaking {Sneaking} vh crouch {_vp.IsCrouching()} sneak {_vp.IsSneaking()} worst bone {_pose?.WorstBone()} grip {_grip:0.00} arms in (peak) {ArmPeak:0.000} m fall top {MaxAirAltitude(_vp):0.00} y {transform.position.y:0.00} steps '{_steps?.Last}' lock {(LockTarget != null ? LockTarget.name : "-")} last hit {_combat.LastHit}";
        }

        /// <summary>
        /// Debug: where the held item's shaft really is, from its vertices in
        /// thin slices across the axis (attach space): centroid of the cross
        /// section at several distances along the axis.
        /// </summary>
        public string ShaftSections()
        {
            Transform attach = _retarget?.RightAttach;
            if (attach == null || _bladeRight == Vector3.zero)
            {
                return "no item";
            }
            var parts = new List<string>();
            foreach (float at in new[] { -0.6f, -0.3f, 0f, 0.3f, 0.6f, 1.0f })
            {
                Vector3 sum = Vector3.zero;
                int n = 0;
                foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null || !mf.sharedMesh.isReadable)
                    {
                        continue;
                    }
                    foreach (Vector3 v in mf.sharedMesh.vertices)
                    {
                        Vector3 local = attach.InverseTransformPoint(mf.transform.TransformPoint(v));
                        if (Mathf.Abs(Vector3.Dot(local, _bladeRight) - at) < 0.05f)
                        {
                            sum += local;
                            n++;
                        }
                    }
                }
                parts.Add(n > 0 ? $"{at:+0.0;-0.0}: {sum / n:F3} ({n})" : $"{at:+0.0;-0.0}: -");
            }
            foreach (MeshFilter mf in attach.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }
                Bounds b = mf.sharedMesh.bounds;
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 hi = -lo;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 l = attach.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    lo = Vector3.Min(lo, l);
                    hi = Vector3.Max(hi, l);
                }
                parts.Add($"part {mf.name} [{mf.GetComponent<Renderer>()?.enabled}] centre {(lo + hi) * 0.5f:F3} size {hi - lo:F3}");
            }
            Transform lg = _retarget.LeftAttach;
            string left = lg != null ? $" left grip point in right attach space {attach.InverseTransformPoint(lg.position):F3}" : "";
            return string.Join("; ", parts) + left;
        }

        private float ShaftDistance(Vector3 p)
        {
            Vector3 o = _retarget.RightAttach.position, d = _retarget.RightAttach.TransformDirection(_bladeRight).normalized;
            Vector3 v = p - o;
            return (v - d * Vector3.Dot(v, d)).magnitude;
        }

        public Retarget Retargeter => _retarget;

        /// <summary>The deepest an elbow or wrist went into the torso (before being pushed out) since the test last reset it.</summary>
        public float ArmPeak;
        public Chooser Chooser => _chooser;
    }
}
