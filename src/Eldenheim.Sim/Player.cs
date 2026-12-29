using System;

namespace Eldenheim.Sim
{
    // Port of src/sim/player.rs.

    public static class SimMath
    {
        /// <summary>Yaw 0 faces +Z; positive yaw turns toward +X.</summary>
        public static Vec3 DirOf(float yaw) => new Vec3(F.Sin(yaw), 0f, F.Cos(yaw));
        public static float YawOf(Vec3 dir) => F.Atan2(dir.X, dir.Z);
        public static float AngleDiff(float from, float to) => F.RemEuclid(to - from + F.PI, F.TAU) - F.PI;
        public static float TurnToward(float yaw, float goal, float maxStep) => yaw + F.Clamp(AngleDiff(yaw, goal), -maxStep, maxStep);
        public static float Approach(float value, float goal, float maxStep) => value + F.Clamp(goal - value, -maxStep, maxStep);

        /// <summary>Shortest distance between the segments a-b and c-d.</summary>
        public static float SegmentDistance(Vec3 a, Vec3 b, Vec3 c, Vec3 d)
        {
            Vec3 u = b - a, v = d - c, w = a - c;
            float uu = u.Dot(u), uv = u.Dot(v), vv = v.Dot(v), uw = u.Dot(w), vw = v.Dot(w);
            float denom = uu * vv - uv * uv;
            float s = denom > 1e-8f ? F.Clamp((uv * vw - vv * uw) / denom, 0f, 1f) : 0f;
            float t = vv > 1e-8f ? F.Clamp((uv * s + vw) / vv, 0f, 1f) : 0f;
            if (uu > 1e-8f)
            {
                s = F.Clamp((uv * t - uw) / uu, 0f, 1f);
            }
            return (a + u * s).Distance(c + v * t);
        }
    }

    public struct Button
    {
        public bool Held, Pressed, Released;
    }

    public struct Input
    {
        /// <summary>Movement stick: x right, y forward, relative to the camera.</summary>
        public Vec2 Mv;
        public float CamYaw;
        public Button Dodge, Jump, Light, Heavy, Guard, Skill;
        public bool Crouch, Lock, Walk, TwoHandRight, TwoHandLeft, NextWeapon, NextLeft;

        public float Tilt() => F.Min(Mv.Length(), 1f);

        public bool Wish(out Vec3 dir)
        {
            dir = Vec3.Zero;
            if (Mv.Length() < Consts.STICK_DEADZONE)
            {
                return false;
            }
            Vec3 forward = SimMath.DirOf(CamYaw);
            var right = new Vec3(-forward.Z, 0f, forward.X);
            dir = (forward * Mv.Y + right * Mv.X).Normalize();
            return true;
        }
    }

    public enum Req : byte { Light, Heavy, Left, Dodge, Jump, Skill }

    public enum LeftButton { Guard, Attack, Aim }

    public struct Act
    {
        public ActionId Id;
        public float F;
        public uint Landed;
        public uint Paid;
        /// <summary>A jump attack's landing whose strike is a blow of its own, not the air swing carried on (Land).</summary>
        public bool NewStrike;
    }

    public struct Swap
    {
        public SwapKind Kind;
        public float F;
        public Grip Grip;
        public int Weapon;
        public int Left;
        public bool Applied;
    }

    public struct AirAttack
    {
        public bool Heavy;
        public bool Paired;
        public Moveset Moveset;
        public AirAttackDef Def;
        public float F;
        public bool HitDone;
        /// <summary>Carried back into the air from its landing (ResumeAirAttacks): already paid for.</summary>
        public bool Resumed;
    }

    public struct Air
    {
        public Vec3 Vel;
        public bool Jumped;
        public float F;
        /// <summary>Knocked off a ledge by a hit (flinch, guard blow or break): tumbles back, lands in the sprawl.</summary>
        public bool Thrown;
        /// <summary>Gravity times this (0: once, as a jump's).</summary>
        public float Gravity;
        public bool Falling => !Jumped || F >= Consts.JUMP_BECOMES_FALL;
    }

    public enum StateKind : byte { Ground, Act, Air, Dead }

    public class Incoming
    {
        public float Damage, Stamina;
        public Vec3 From;
        public bool Low;
        public HurtLevel Level;
    }

    public enum HitResult { Ignored, Dodged, Jumped, Blocked, GuardBroken, Hit, Killed }

    public class ActiveHit
    {
        public float Attack, Mv, GuardDamage, Stop, Radius;
        public Vec3[] SweepA = new Vec3[Player.SWEEP_STEPS];
        public Vec3[] SweepB = new Vec3[Player.SWEEP_STEPS];
    }

    public partial class Player
    {
        public const int SWEEP_STEPS = 5;
        private const float RESPAWN_FRAMES = 90f;

        public Vec3 Pos;
        public float Yaw;
        public float Hp;
        public float Stamina;
        public StateKind State;
        public Act Act;
        public Air Air;
        public float DeadT;
        public float Speed;
        public Vec3 MoveDir;
        /// <summary>Eldenheim: the walk while holding a stance (Square Off, Wild Strikes...), per second; zero standing.</summary>
        public Vec3 StanceWalk;
        public bool Sprinting, Crouching, Guarding;
        /// <summary>Eldenheim: crouched with no room to stand: on foot the player stays crouched, and neither sprints nor jumps.</summary>
        public bool LowCeiling;
        public Load Load;
        public int Weapon;
        public int Left;
        public Grip Grip;
        public bool InCombat;
        public Req? Buffer;
        public AirAttack? AirAttackState;
        public Swap? SwapState;
        public float HitStop;
        public Vec3 Spawn;
        private float _guardT;
        private float _guardCounter;
        private float _dodgeHold;
        private bool _dodgeArmed;
        private bool _sprintSpent;
        private float _jumpBase;
        private float _peak;

        // Eldenheim's departures from the sandbox. The defaults are the
        // sandbox's behaviour (what the replay test checks); Eldenheim sets them.
        /// <summary>The guard can be raised while sprinting, without ending the sprint.</summary>
        public bool GuardWhileSprinting;
        /// <summary>With nothing in the left hand, the guard button guards with the right weapon instead of punching.</summary>
        public bool EmptyHandGuards;
        /// <summary>Falls never hurt or kill here: the host applies its own fall damage.</summary>
        public bool ExternalFallDamage;
        /// <summary>Move straight where the stick points while the body turns towards it (instead of along the facing).</summary>
        public bool MoveAlongWish;
        public float TurnRun = Consts.TURN_RUN, TurnSprint = Consts.TURN_SPRINT;
        /// <summary>The drop that ends in the heavy (knocked-down) landing.</summary>
        public float HeavyLandingFall = Consts.FALL_HEAVY_LANDING;
        /// <summary>Asked before an attack starts; false and it doesn't (the host's stamina rules).</summary>
        public Func<ActionId, bool> CanAfford;
        public Func<Moveset, AirAttackDef, bool> CanAffordAir;
        /// <summary>Crouched, the left button does the power-stance crouch attack (the rolling one, as in ER).</summary>
        public bool PairedCrouchAttack;
        /// <summary>Attacks pressed any time in a roll or backstep are kept for its attack window (not only from its input frame).</summary>
        public bool EarlyRollAttacks;
        /// <summary>Crouch pressed during an action takes effect as it ends (instead of being lost).</summary>
        public bool QueueCrouch;
        /// <summary>Jump pressed while already in the air is ignored (no second jump on landing).</summary>
        public bool NoAirJumpBuffer;
        /// <summary>As in ER: after a jumping attack the light chain goes on at its second attack.</summary>
        public bool JumpAttackChains;
        /// <summary>A heavy press this many frames or fewer after the heavy button came up is ignored (a bouncing button after a charge).</summary>
        public float HeavyDebounce;
        /// <summary>Paired weapons (one item in both hands, like claws): the light button plays the power-stance attacks and the guard button guards.</summary>
        public bool PairedOnLight;
        /// <summary>
        /// Eldenheim: a left-hand class that also power-stances with one other
        /// right-hand class (Elden Ring's Main-gauche with a thrusting sword),
        /// playing the right weapon's power stance; -1 for none.
        /// </summary>
        public int PairsLeft = -1, PairsRight = -1;
        /// <summary>Eldenheim: two classes of one Elden Ring weapon type power-stance (as Elden Ring's do), and PairsLeft with any of PairsRight's type.</summary>
        public bool PairByType;
        /// <summary>
        /// Eldenheim: the chain skills (by index) whose follow-up is the heavy button's, open as soon as the first part's
        /// last blow is done (Flaming Strike's, Flame Skewer's, Raging Beast's).
        /// </summary>
        public readonly System.Collections.Generic.HashSet<int> HeavyFollowUps = new System.Collections.Generic.HashSet<int>();
        /// <summary>Rolls and backsteps are invincible from their start for this many frames instead of ER's own windows (0: ER's).</summary>
        public float DodgeIframes;
        /// <summary>Eldenheim: feints are invincible from their start for this many frames (0: ER's, none).</summary>
        public float FeintIframes;
        /// <summary>
        /// Eldenheim: an attack with no target starts the way the camera looks, then follows it only as far as the
        /// attack itself can turn (its tracking), as it would the stick.
        /// </summary>
        public bool AttacksFaceCamera;
        private float _camYaw;
        /// <summary>AttacksFaceCamera: the camera's way as the attack was started, until the body has turned to it.</summary>
        private float? _aimYaw;

        private void TurnToAim()
        {
            if (_aimYaw is float aim)
            {
                Yaw = SimMath.TurnToward(Yaw, aim, F.ToRadians(Consts.TURN_RUN) * Consts.DT);
                if (F.Abs(SimMath.AngleDiff(Yaw, aim)) < 0.01f)
                {
                    _aimYaw = null;
                }
            }
        }

        /// <summary>The way a jump goes on while its attack turns the body to the camera.</summary>
        private float? _jumpYaw;

        /// <summary>Eldenheim: the skill played in both hands is done but for its way out (its last blow struck, free to move).</summary>
        public bool SkillOver()
        {
            if (State != StateKind.Act || Grip == Grip.OneHand || SkillFromLeft || !IsSkill(Act.Id))
            {
                return false;
            }
            ActionDef def = Act.Id.Def();
            return Act.F >= def.CancelMove && Act.F >= def.LastHitEnd;
        }
        /// <summary>
        /// Eldenheim (ValheimIframes): the least time (s) from one roll or backstep to the next, as
        /// Valheim's own dodge can't start again until its clip is over; a press sooner waits for it.
        /// </summary>
        public float DodgeRecovery;
        private float _sinceDodge = 1000f;
        private bool DodgeTooSoon() => DodgeRecovery > 0f && _sinceDodge < DodgeRecovery;
        /// <summary>Infinite poise: hits hurt but never stagger or knock down (guarding still reacts).</summary>
        public bool NoFlinch;
        /// <summary>Walking off a drop smaller than this lands without a landing animation (metres; 0: always one).</summary>
        public float MinLandingFall;
        /// <summary>A drop walked or run off lands in the fall landing (which stops) only from this high; a shorter one lands as a jump does, running on (0: every one).</summary>
        public float StopLandingFall;
        /// <summary>A drop this small (metres) while walking is followed down instead of falling.</summary>
        public float StepDown;
        /// <summary>A jump that lands while moving but not sprinting plays the light landing (the running one is for sprints).</summary>
        public bool LightLandings;
        /// <summary>Steering in the air: the speed (m/s) the stick can push towards, and how fast (m/s²). 0: none.</summary>
        public float AirSpeed, AirAccel;
        /// <summary>Falls no faster than this (m/s; 0: no limit), and never end in a heavy landing (a slow-fall effect).</summary>
        public float MaxFallSpeed;
        /// <summary>For this many frames after take-off a jump turns at once to where the stick points.</summary>
        public float JumpTurnFrames;
        /// <summary>Eldenheim (Valheim's jump): a jump leaves the ground at once, from the clip's first rising frame.</summary>
        /// <summary>
        /// Eldenheim (BetterJumping): a jump leaves the ground at once (no crouch first), and a light landing with the
        /// stick held runs straight on at the speed it came down with (sprinting on if sprint is held) instead of the landing.
        /// </summary>
        public bool BetterJumping;
        /// <summary>Eldenheim: a running or sprinting landing let go of stops at its move-cancel frame (it slid on to its end).</summary>
        public bool ShortRunLandings;
        /// <summary>Sprint speed and jump height multipliers (the host's skills).</summary>
        public float SprintScale = 1f, JumpScale = 1f;
        /// <summary>Eldenheim: how high (m) every jump takes the feet, as the host's own jump; sets JumpScale per jump. 0: JumpScale as given.</summary>
        public float JumpHeight;
        /// <summary>Walking, running and crouched speed multiplier (the host's gear).</summary>
        public float MoveScale = 1f;
        /// <summary>Eldenheim: a held dodge button sprints from the first frame (its separate sprint button).</summary>
        public bool InstantSprint;
        /// <summary>Attack presses during an air attack are ignored (nothing queued after it lands).</summary>
        public bool NoAirAttackBuffer;
        /// <summary>
        /// Eldenheim: a jump attack's air swing stays live after it strikes (the
        /// host remembers what each blade struck), and on landing only the
        /// landing's hits that fall within that swing are skipped, not all of
        /// them: a later blow (the power-stance battle axe's second chop) still strikes.
        /// </summary>
        public bool LandFollowUps;
        /// <summary>Eldenheim: a jump attack landing mid-swing goes on at the swing's frame, never stepping back to the landing's first hit.</summary>
        public bool LandInPlace;
        /// <summary>
        /// Eldenheim: a jump attack's landing that walks off a ledge (or a creature's
        /// back) goes on in the air and lands again (in its short landing once the
        /// swing is over), instead of ending in a plain fall.
        /// </summary>
        public bool ResumeAirAttacks;
        /// <summary>Eldenheim: an air attack can start in any fall, not only a jump's.</summary>
        public bool FallAttacks;
        /// <summary>
        /// Eldenheim: a ground attack that goes over a ledge plays on while falling; from its
        /// cancel frames an attack press turns it into a fall (an air attack once high enough),
        /// and at its end it is a fall. Back on the ground it simply goes on.
        /// </summary>
        public bool AttacksOffLedges;
        /// <summary>AttacksOffLedges: the attack is falling, at this speed (m/s, up positive).</summary>
        public bool ActFalling;
        private float _actFallVel, _actGravity = 1f;
        /// <summary>How high above the ground a fall has to be for FallAttacks (m). ESTIMATE.</summary>
        public const float FALL_ATTACK_HEIGHT = 1f;
        /// <summary>
        /// Eldenheim: Elden Ring's free aim, unlocked: how far (radians, up positive)
        /// the attack's blade path is tilted about the hips, as the drawn upper body is.
        /// </summary>
        public float AimPitch;
        /// <summary>Set by the host: the way to face for a shot to go where it aims (the camera isn't behind the bow), or null: the camera's.</summary>
        public float? ShotYaw;
        /// <summary>Height above the feet the aim tilts about (about the hips).</summary>
        public const float AIM_PIVOT = 1f;
        /// <summary>
        /// Eldenheim: Elden Ring's reverse backstep (which the sandbox lacks). A
        /// move input within this many frames of a backstep's start, not locked
        /// on, turns the body to face it, so the backstep carries the other way
        /// (back: forward; left: right; forward: a plain backstep). 0: off.
        /// </summary>
        public float ReverseBackstepFrames;
        /// <summary>
        /// Eldenheim: a backstep attack, not locked on, turns this fast (°/s)
        /// towards the stick until its first hit, so it can follow a reverse
        /// backstep the way it went. 0: the sandbox's turning.
        /// </summary>
        public float BackstepAttackTurn;
        /// <summary>
        /// Eldenheim: whether the host's FP (Valheim's adrenaline) pays for a weapon
        /// skill's part (1 or 2); false plays the part's weaker copy. Null: always.
        /// </summary>
        public Func<ActionId, bool> SkillPaid;
        /// <summary>Whether stamina regenerated on the last step (the host pauses its own regeneration otherwise).</summary>
        public bool Regenerating { get; private set; }
        private bool _crouchQueued;
        private float _sinceHeavyUp = 999f;

        public Player(Vec3 spawn)
        {
            Reset(spawn);
        }

        private void Reset(Vec3 spawn)
        {
            Pos = spawn;
            Yaw = 0f;
            Hp = ErData.MAX_HP;
            Stamina = ErData.MAX_STAMINA;
            State = StateKind.Ground;
            Act = default;
            Air = default;
            DeadT = 0f;
            Speed = 0f;
            MoveDir = Vec3.UnitZ;
            Sprinting = Crouching = Guarding = false;
            Load = Load.Medium;
            Weapon = ErData.DEFAULT_WEAPON;
            Left = ErData.SHIELD;
            Grip = Grip.OneHand;
            InCombat = false;
            Buffer = null;
            AirAttackState = null;
            SwapState = null;
            HitStop = 0f;
            Spawn = spawn;
            _guardT = _guardCounter = _dodgeHold = 0f;
            _dodgeArmed = _sprintSpent = _crouchQueued = false;
            _jumpBase = _peak = spawn.Y;
        }

        public Moveset Moveset()
        {
            switch (Grip)
            {
                case Grip.OneHand: return new Moveset(Weapon, false);
                case Grip.TwoHandRight: return new Moveset(Weapon, true);
                default: return new Moveset(Left, true);
            }
        }

        public bool Paired() => Grip == Grip.OneHand && !CastsRight && !CastsLeft && (Left == Weapon || Left == PairsLeft && Weapon == PairsRight || PairByType && SameType())
                                && Moveset().Has(AttackKind.PairedLight1);

        private bool SameType()
        {
            WeaponInfo[] w = ErData.Weapons;
            if (w == null || Weapon < 0 || Left < 0 || Weapon >= w.Length || Left >= w.Length || Left == ErData.SHIELD || Left == ErData.FIST)
            {
                return false;
            }
            int type = w[Weapon].Category;
            return w[Left].Category == type || Left == PairsLeft && PairsRight >= 0 && PairsRight < w.Length && w[PairsRight].Category == type;
        }

        public LeftButton LeftButtonDoes() =>
            AimsWithGuard() ? LeftButton.Aim : CastsLeft && Grip == Grip.OneHand ? LeftButton.Attack : Grip == Grip.OneHand && Left != ErData.SHIELD && !GuardsWithRight() ? LeftButton.Attack : LeftButton.Guard;

        /// <summary>
        /// The right weapon guards: one-handed with nothing in the left hand and
        /// EmptyHandGuards on, or paired weapons (PairedOnLight); a crossbow with RangedGuards on.
        /// </summary>
        public bool GuardsWithRight() => Grip == Grip.OneHand && Weapon != ErData.FIST &&
            (IsRanged(Weapon) ? RangedGuards && RangedAlone() : EmptyHandGuards && Left == ErData.FIST || PairedOnLight && Left == Weapon && !CastsLeft);

        /// <summary>What the light, heavy and guard buttons do with what is held, for the host's button hints (null: its own words, for a plain attack and a guard).</summary>
        public (string Light, string Heavy, string Left) Hints()
        {
            LeftButton left = LeftButtonDoes();
            return (Casts(Req.Light) ? "Cast" : null,
                Casts(Req.Heavy) ? "First spell" : IsRanged(Moveset().Weapon) ? "Second ammo" : null,
                left == LeftButton.Aim ? "Aim" : left == LeftButton.Guard ? null : Casts(Req.Left) ? "Cast" : "Attack");
        }

        /// <summary>A staff and a seal have no heavy attack in Elden Ring: the button's is their light one.</summary>
        private bool LightOnly() => !Casts(Req.Heavy) && !IsRanged(Moveset().Weapon) && !Moveset().Has(AttackKind.Heavy1) && Moveset().Has(AttackKind.Light1);

        private ActionId? PickLeft(AttackKind[] paired, AttackKind[] single)
        {
            if (Paired())
            {
                return Pick(paired);
            }
            var moveset = new Moveset(Left, false);
            foreach (AttackKind kind in single)
            {
                if (moveset.Has(kind))
                {
                    return ActionId.Attack(moveset, kind);
                }
            }
            return null;
        }

        /// <summary>Set by the host while the off hand's skill borrows both hands (the main hand has none of its own).</summary>
        public bool SkillFromLeft;

        private ActionId? Pick(params AttackKind[] kinds)
        {
            if (SkillFromLeft)
            {
                // An attack out of it is the main hand's again (it played the off hand's, two-handed, with the main hand's weapon).
                SkillFromLeft = false;
                Grip = Grip.OneHand;
            }
            Moveset moveset = Moveset();
            foreach (AttackKind kind in kinds)
            {
                // A roar's heavies while it lasts.
                AttackKind roared = Roared(kind);
                if (roared != kind && moveset.Has(roared))
                {
                    return ActionId.Attack(moveset, roared);
                }
                if (moveset.Has(kind))
                {
                    return ActionId.Attack(moveset, kind);
                }
            }
            return null;
        }

        /// <summary>A roar's buff (Eldenheim: Barbaric Roar's combos 1, War Cry's and Braggart's Roar's charging blows 2; 0 none) and the seconds it has left.</summary>
        public int RoarSet;
        public float RoarLeft;
        /// <summary>Whether the weapon the heavies swing is the one that roared (the host's: not with the roar on the off hand's alone).</summary>
        public bool RoarHeavies = true;
        /// <summary>The roar's damage (the host's, with the rest of it) and how many weapons have Braggart's (10% less taken each).</summary>
        public float RoarDamage = 1f;
        public int RoarBrags;

        /// <summary>A heavy as the roar plays it (else itself).</summary>
        private AttackKind Roared(AttackKind kind)
        {
            if (RoarSet == 0 || RoarLeft <= 0f || !RoarHeavies || kind < AttackKind.Heavy1Charge || kind > AttackKind.Heavy2)
            {
                return kind;
            }
            return (AttackKind)((RoarSet == 2 ? (int)AttackKind.BarbHeavy1Charge : (int)AttackKind.RoarHeavy1Charge) + (kind - AttackKind.Heavy1Charge));
        }

        /// <summary>A heavy of either roar's, as the plain heavy it stands for (else itself).</summary>
        public static AttackKind Unroared(AttackKind kind) =>
            kind >= AttackKind.RoarHeavy1Charge && kind <= AttackKind.BarbHeavy2
                ? (AttackKind)((int)AttackKind.Heavy1Charge + ((kind - AttackKind.RoarHeavy1Charge) % 4)) : kind;

        public Vec3 Facing() => SimMath.DirOf(Yaw);

        private Vec3 LeftDir()
        {
            Vec3 f = Facing();
            return new Vec3(f.Z, 0f, -f.X);
        }

        public bool IsDead => State == StateKind.Dead;

        public bool Airborne()
        {
            switch (State)
            {
                case StateKind.Air: return true;
                case StateKind.Act: return ActFalling || Act.Id.Tag == ActionTag.Jump && Act.Id.Def().UpAt(Act.F) > 0f;
                default: return false;
            }
        }

        public bool Invincible()
        {
            switch (State)
            {
                case StateKind.Act:
                    if (DodgeIframes > 0f && (Act.Id.Tag == ActionTag.Roll || Act.Id.Tag == ActionTag.CrouchRoll || Act.Id.Tag == ActionTag.Backstep))
                    {
                        return Act.F < DodgeIframes;
                    }
                    if (Act.Id.IsAttack && (Act.Id.Kind == AttackKind.Feint1 || Act.Id.Kind == AttackKind.Feint2) && Act.F < FeintIframes)
                    {
                        return true;
                    }
                    ActionDef d = Act.Id.Def();
                    // Eldenheim: a Blinkbolt played without its FP dashes unprotected (Elden Ring's; its data keeps the window).
                    if (IsSkill(Act.Id) && !FullSkill(Act.Id) && Act.Id.Skill < ErData.Skills.Length && ErData.Skills[Act.Id.Skill].Name.StartsWith("Blinkbolt"))
                    {
                        return false;
                    }
                    return Act.F >= d.IframesFrom && Act.F < d.IframesTo;
                case StateKind.Dead:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Eldenheim: taking over from the host's own running with the button held: sprinting at once, never a dodge on its release.</summary>
        public void SprintOn()
        {
            _dodgeHold = Consts.SPRINT_HOLD_FRAMES;
            _dodgeArmed = false;
            Sprinting = true;
        }

        public bool GuardUp() => Guarding && _guardT >= Consts.GUARD_RAISE_FRAMES;
        /// <summary>Guarding through an attack's own window: a blocked hit doesn't stop it.</summary>
        public bool AttackGuard()
        {
            if (State != StateKind.Act)
            {
                return false;
            }
            ActionDef def = Act.Id.Def();
            return Act.F >= def.GuardFrom && Act.F < def.GuardTo;
        }

        public bool GuardCounterReady() => _guardCounter > 0f;
        public float GuardT => _guardT;
        public float DodgeHold => _dodgeHold;

        public ActiveHit ActiveHitNow()
        {
            if (AirAttackState is AirAttack attack)
            {
                AirAttackDef def = attack.Def;
                bool live = (LandFollowUps || !attack.HitDone) && attack.F >= def.From && attack.F < def.To;
                Hit hit = attack.Moveset.Attack(LandingOf(attack))?.FirstHit;
                if (hit == null)
                {
                    return null;
                }
                var ah = new ActiveHit { Attack = attack.Moveset.Info.Attack, Mv = hit.Mv, GuardDamage = hit.GuardDamage, Stop = hit.Stop, Radius = def.Radius };
                if (!Sweep(def.Blade, def.From, attack.F, Consts.DF * def.SpeedAt(attack.F), ah))
                {
                    return null;
                }
                return live ? ah : null;
            }
            if (State != StateKind.Act || !Act.Id.IsAttack)
            {
                return null;
            }
            int i = LiveHit(Act, out Hit h);
            if (i < 0)
            {
                return null;
            }
            var result = new ActiveHit { Attack = Act.Id.Moveset.Info.Attack, Mv = h.Mv, GuardDamage = h.GuardDamage, Stop = h.Stop, Radius = h.Radius };
            return Sweep(h.Blade, h.From, Act.F, Step(Act.Id.Def(), Act.F), result) ? result : null;
        }

        /// <summary>
        /// Eldenheim: hit i of the current attack while its window is open,
        /// landed or not (a host with many targets keeps sweeping the whole
        /// window and remembers whom it struck itself).
        /// </summary>
        public ActiveHit WindowHit(int i)
        {
            if (State != StateKind.Act || !Act.Id.IsAttack)
            {
                return null;
            }
            Hit[] hits = Act.Id.Def().Hits;
            // Open for the tick that crosses the window's end too, swept up to that end, so its last frames strike.
            float step = Step(Act.Id.Def(), Act.F);
            if (i < 0 || i >= hits.Length || Act.F < hits[i].From || Act.F - step >= hits[i].To)
            {
                return null;
            }
            Hit h = hits[i];
            var result = new ActiveHit { Attack = Act.Id.Moveset.Info.Attack, Mv = h.Mv, GuardDamage = h.GuardDamage, Stop = h.Stop, Radius = h.Radius };
            return Sweep(h.Blade, h.From, F.Min(Act.F, h.To), step, result) ? result : null;
        }

        /// <summary>The blade's path over the tick that ended at frame, which advanced the animation by step frames.</summary>
        private bool Sweep(float[][] blade, float from, float frame, float step, ActiveHit into)
        {
            Vec3 forward = Facing(), left = LeftDir();
            float start = F.Max(frame - step, from);
            for (int i = 0; i < SWEEP_STEPS; i++)
            {
                float at = start + (frame - start) * i / (SWEEP_STEPS - 1);
                if (!ActionDef.BladeAt(blade, from, at, out Vec3 a, out Vec3 b))
                {
                    return false;
                }
                if (AimPitch != 0f)
                {
                    a = Pitched(a);
                    b = Pitched(b);
                }
                into.SweepA[i] = Pos + left * a.X + Vec3.UnitY * a.Y + forward * a.Z;
                into.SweepB[i] = Pos + left * b.X + Vec3.UnitY * b.Y + forward * b.Z;
            }
            return true;
        }

        /// <summary>A blade point (left, up, forward from the feet) tilted by AimPitch about the hips.</summary>
        private Vec3 Pitched(Vec3 v)
        {
            float c = F.Cos(AimPitch), sn = F.Sin(AimPitch), y = v.Y - AIM_PIVOT;
            return new Vec3(v.X, AIM_PIVOT + y * c + v.Z * sn, v.Z * c - y * sn);
        }

        /// <summary>Index of the hit whose window is open and has not connected yet, or -1.</summary>
        public static int LiveHit(Act a, out Hit hit)
        {
            Hit[] hits = a.Id.Def().Hits;
            for (int i = 0; i < hits.Length; i++)
            {
                if (a.F >= hits[i].From && a.F < hits[i].To && (a.Landed & (1u << i)) == 0)
                {
                    hit = hits[i];
                    return i;
                }
            }
            hit = null;
            return -1;
        }

        /// <summary>The hits of a jump attack's landing that start within its first hit (the air swing): as a mask.</summary>
        public static uint SwingHits(ActionDef landing)
        {
            Hit first = landing.FirstHit;
            uint mask = 0;
            for (int i = 0; i < landing.Hits.Length && i < 32; i++)
            {
                if (first != null && landing.Hits[i].From < first.To)
                {
                    mask |= 1u << i;
                }
            }
            return mask;
        }

        /// <summary>
        /// Eldenheim: the first of an air attack's landing hits that come after its air swing
        /// (a multi-hit jump attack's later blows), or -1; full is that landing.
        /// </summary>
        public static int LaterBlow(AirAttack at, out ActionDef full)
        {
            full = at.Moveset.Attack(LandingOf(at));
            if (full == null || at.Def == null)
            {
                return -1;
            }
            for (int i = 0; i < full.Hits.Length; i++)
            {
                if (full.Hits[i].From >= at.Def.To - 0.5f)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>Eldenheim: the air attack's later blow i (a landing hit, LaterBlow) while its window is open at the air frame, swept along the landing's own blade.</summary>
        public ActiveHit AirBlowHit(int i)
        {
            if (!(AirAttackState is AirAttack at))
            {
                return null;
            }
            int after = LaterBlow(at, out ActionDef full);
            if (after < 0 || i < after || i >= full.Hits.Length)
            {
                return null;
            }
            Hit h = full.Hits[i];
            float step = Consts.DF * at.Def.SpeedAt(at.F);
            if (at.F < h.From || at.F - step >= h.To)
            {
                return null;
            }
            var result = new ActiveHit { Attack = at.Moveset.Info.Attack, Mv = h.Mv, GuardDamage = h.GuardDamage, Stop = h.Stop, Radius = h.Radius };
            return Sweep(h.Blade, h.From, F.Min(at.F, h.To), step, result) ? result : null;
        }

        /// <summary>A jump attack's landing (it carries on the air swing).</summary>
        public static bool IsJumpLanding(AttackKind k) =>
            k == AttackKind.JumpLightLand || k == AttackKind.JumpLightLandShort || k == AttackKind.JumpHeavyLand || k == AttackKind.JumpHeavyLandShort
            || k == AttackKind.PairedJumpLand || k == AttackKind.PairedJumpLandShort;

        /// <summary>The landing attack an air attack ends in.</summary>
        public static AttackKind LandingOf(AirAttack attack) =>
            attack.Paired ? AttackKind.PairedJumpLand : attack.Heavy ? AttackKind.JumpHeavyLand : AttackKind.JumpLightLand;

        public void MarkHit()
        {
            if (AirAttackState is AirAttack attack)
            {
                attack.HitDone = true;
                AirAttackState = attack;
            }
            else if (State == StateKind.Act)
            {
                int i = LiveHit(Act, out _);
                if (i >= 0)
                {
                    Act.Landed |= 1u << i;
                }
            }
        }

        public void Step(Input inp, ILevel level, Vec3? target, bool inCombat)
        {
            InCombat = inCombat;
            _camYaw = inp.CamYaw;
            _stepWish = inp.Wish(out Vec3 stick) ? stick : (Vec3?)null;
            _stepLocked = target.HasValue;
            _skillHeld = inp.Skill.Held;
            _sinceDodge = F.Min(_sinceDodge + Consts.DT, 1000f);
            if (State == StateKind.Dead)
            {
                DeadT += Consts.DF;
                if (DeadT >= RESPAWN_FRAMES)
                {
                    Load load = Load;
                    Reset(Spawn);
                    Load = load;
                }
                return;
            }

            ReadButtons(inp);
            if (HitStop > 0f)
            {
                HitStop -= Consts.DT;
                return;
            }
            _guardCounter = F.Max(_guardCounter - Consts.DF, 0f);
            RoarLeft = F.Max(RoarLeft - Consts.DT, 0f);
            if (AirAttackState is AirAttack air)
            {
                air.F += Consts.DF * air.Def.SpeedAt(air.F);
                AirAttackState = air;
            }
            if (SwapState is Swap swap)
            {
                SwapDef def = ErData.Swap(swap.Kind);
                swap.F += Consts.DF;
                if (!swap.Applied && swap.F >= def.Apply)
                {
                    Grip = swap.Grip;
                    Weapon = swap.Weapon;
                    Left = swap.Left;
                    swap.Applied = true;
                }
                SwapState = swap.F < def.Total ? swap : (Swap?)null;
            }

            bool regen;
            switch (State)
            {
                case StateKind.Ground:
                    regen = Ground(inp, level, target);
                    if (State == StateKind.Act && PacesAiming(Act.Id))
                    {
                        level.Slide(ref Pos, StanceWalk * Consts.DT);
                    }
                    break;
                case StateKind.Act:
                    regen = DoAct(Act, inp, level, target);
                    break;
                case StateKind.Air:
                    DoAir(Air, inp, level, target.HasValue);
                    regen = false;
                    break;
                default:
                    regen = false;
                    break;
            }

            // (Eldenheim: a cast costs no stamina, but none comes back through all of it, as with Valheim's staffs.)
            regen &= !(State == StateKind.Act && IsCast(Act.Id));
            // (Using the Starlight Shards holds nothing back.)
            regen |= State == StateKind.Act && IsUse(Act.Id);
            Regenerating = regen;
            if (regen)
            {
                float mult = Guarding ? Consts.GUARD_REGEN_MULT : 1f;
                Stamina = F.Min(Stamina + Consts.STAMINA_REGEN * mult * Consts.DT, ErData.MAX_STAMINA);
            }
        }

        private void ReadButtons(Input inp)
        {
            bool listening = true, listeningDodge = true;
            if (State == StateKind.Act && Act.Id.Tag != ActionTag.Jump)
            {
                ActionDef def = Act.Id.Def();
                bool rolling = EarlyRollAttacks && (Act.Id.IsRollLike || Act.Id.Tag == ActionTag.Backstep);
                listening = Act.F >= def.InputFrom || rolling;
                listeningDodge = Act.F >= def.InputDodgeFrom;
            }
            if (QueueCrouch && inp.Crouch && State != StateKind.Ground)
            {
                _crouchQueued = !_crouchQueued;
            }
            bool inAir = State == StateKind.Air || State == StateKind.Act && Act.Id.Tag == ActionTag.Jump;
            _sinceHeavyUp = inp.Heavy.Released ? 0f : _sinceHeavyUp + Consts.DF;
            bool heavyPressed = inp.Heavy.Pressed && !(HeavyDebounce > 0f && _sinceHeavyUp <= HeavyDebounce);

            if (inp.Dodge.Pressed)
            {
                // A separate sprint button (Eldenheim) sprints at once; a tap (down and up together) still dodges.
                _dodgeHold = InstantSprint && !inp.Dodge.Released ? Consts.SPRINT_HOLD_FRAMES : 0f;
                _dodgeArmed = true;
            }
            if (inp.Dodge.Held)
            {
                _dodgeHold += Consts.DF;
            }
            if (inp.Dodge.Released)
            {
                if (_dodgeArmed && _dodgeHold < Consts.SPRINT_HOLD_FRAMES && listeningDodge)
                {
                    Buffer = Req.Dodge;
                }
                _dodgeArmed = false;
                _dodgeHold = 0f;
                _sprintSpent = false;
            }
            bool attacksHeard = !(NoAirAttackBuffer && AirAttackState.HasValue);
            if (listening)
            {
                if (inp.Jump.Pressed && !(NoAirJumpBuffer && inAir))
                {
                    Buffer = Req.Jump;
                }
                if (heavyPressed && attacksHeard)
                {
                    Buffer = LightOnly() ? Req.Light : Req.Heavy;
                }
                if (inp.Guard.Pressed && LeftButtonDoes() == LeftButton.Attack && attacksHeard)
                {
                    Buffer = Req.Left;
                }
                if (inp.Light.Pressed && attacksHeard)
                {
                    // (Paired: the light button's power-stance attacks, except a skill's light follow-up: Wild Strikes', a stance's.)
                    Buffer = PairedOnLight && Paired() && !SkillTakesLight() ? Req.Left : Req.Light;
                }
                // Lightning Ram rolls on while the button is held.
                if ((inp.Skill.Pressed || inp.Skill.Held && Rolling()) && !inAir && Skill >= 0)
                {
                    Buffer = Req.Skill;
                }
            }
        }

        public bool SwapBusy()
        {
            if (!(SwapState is Swap swap))
            {
                return false;
            }
            SwapDef def = ErData.Swap(swap.Kind);
            return swap.F < def.StartLen + def.FreeFrom;
        }

        private bool SprintHeld(Input inp) => inp.Dodge.Held && _dodgeHold >= Consts.SPRINT_HOLD_FRAMES;

        private bool Ground(Input inp, ILevel level, Vec3? target)
        {
            bool hasWish = inp.Wish(out Vec3 wish);
            if (_crouchQueued)
            {
                // A crouch pressed during the last action.
                _crouchQueued = false;
                Crouching = !Crouching;
            }

            if (SwapBusy())
            {
            }
            else if (AutoReloads(inp, out ActionId reload))
            {
                AltAmmo = false;
                Start(reload);
                return false;
            }
            else if (Buffer is Req req)
            {
                Buffer = null;
                if (Casts(req) && StartCast(req, null, 0f))
                {
                    return false;
                }
                if (Stamina > 0f)
                {
                    ActionId? attack;
                    switch (req)
                    {
                        case Req _ when (req == Req.Light || req == Req.Heavy || req == Req.Left) && RangedStart(req, null, out attack):
                            break;
                        case Req.Dodge when DodgeTooSoon():
                            Buffer = Req.Dodge;
                            attack = null;
                            break;
                        case Req.Dodge:
                            StartDodge(hasWish ? wish : (Vec3?)null, target);
                            return false;
                        case Req.Jump when LowCeiling:
                            attack = null;
                            break;
                        case Req.Jump:
                            StartJump(inp, target);
                            return false;
                        case Req.Left when Sprinting:
                            attack = PickLeft(new[] { AttackKind.PairedRun, AttackKind.PairedLight1 }, new[] { AttackKind.LeftLight1 });
                            break;
                        case Req.Left when Crouching && PairedCrouchAttack:
                            // ER's power-stance crouch attack is its rolling attack.
                            attack = PickLeft(new[] { AttackKind.PairedRoll, AttackKind.PairedLight1 }, new[] { AttackKind.LeftLight1 });
                            break;
                        case Req.Left:
                            attack = PickLeft(new[] { AttackKind.PairedLight1 }, new[] { AttackKind.LeftLight1 });
                            break;
                        case Req.Light when Sprinting:
                            attack = Pick(AttackKind.RunLight, AttackKind.Light1);
                            break;
                        case Req.Light when Crouching:
                            attack = Pick(AttackKind.CrouchAttack, AttackKind.RollAttack, AttackKind.Light1);
                            break;
                        case Req.Light:
                            attack = Pick(AttackKind.Light1);
                            break;
                        case Req.Heavy when Sprinting:
                            attack = Pick(AttackKind.RunHeavy, AttackKind.Heavy1Charge);
                            break;
                        case Req.Skill:
                            attack = SkillStart();
                            break;
                        case Req.Heavy when GuardCounterReady():
                            attack = Pick(AttackKind.GuardCounter, AttackKind.Heavy1Charge);
                            break;
                        default:
                            attack = Pick(AttackKind.Heavy1Charge, AttackKind.Heavy1);
                            break;
                    }
                    if (attack is ActionId id)
                    {
                        Start(id);
                        return false;
                    }
                }
            }

            if (SwapState == null)
            {
                SwapKind back = Grip == Grip.TwoHandLeft ? SwapKind.ToOneHandFromLeft : SwapKind.ToOneHandFromRight;
                bool change = true;
                SwapKind kind = default;
                Grip grip = Grip;
                int weapon = Weapon, left = Left;
                if (inp.TwoHandRight)
                {
                    if (Grip == Grip.TwoHandRight)
                    {
                        kind = back;
                        grip = Grip.OneHand;
                    }
                    else
                    {
                        kind = SwapKind.ToTwoHandRight;
                        grip = Grip.TwoHandRight;
                    }
                }
                else if (inp.TwoHandLeft)
                {
                    if (Grip == Grip.TwoHandLeft)
                    {
                        kind = back;
                        grip = Grip.OneHand;
                    }
                    else
                    {
                        kind = SwapKind.ToTwoHandLeft;
                        grip = Grip.TwoHandLeft;
                    }
                }
                else if (inp.NextWeapon)
                {
                    kind = SwapKind.NextWeapon;
                    weapon = (Weapon + 1) % ErData.SHIELD;
                }
                else if (inp.NextLeft && Grip == Grip.OneHand)
                {
                    kind = SwapKind.NextLeft;
                    left = NextLeftHand(Left);
                }
                else
                {
                    change = false;
                }
                if (change)
                {
                    SwapState = new Swap { Kind = kind, F = 0f, Grip = grip, Weapon = weapon, Left = left, Applied = false };
                }
            }

            if (inp.Crouch)
            {
                Crouching = !Crouching;
            }
            Crouching |= LowCeiling;
            if (State == StateKind.Act)
            {
                return true;
            }

            bool wasSprinting = Sprinting;
            Sprinting = SprintHeld(inp) && !LowCeiling && hasWish && !_sprintSpent && Stamina > 0f;
            if (Sprinting)
            {
                Crouching = false;
                if (InCombat)
                {
                    Stamina -= Consts.SPRINT_DRAIN * Consts.DT;
                    if (Stamina <= 0f)
                    {
                        Stamina = 0f;
                        Sprinting = false;
                        _sprintSpent = true;
                    }
                }
            }
            // Eldenheim: guarding at a sprint never brakes, so reversing (a tick with no direction between the keys) doesn't pivot.
            if (wasSprinting && !hasWish && Speed > ErData.RUN_SPEED + 0.5f && !(GuardWhileSprinting && inp.Guard.Held))
            {
                Start(ActionId.SprintStop);
                return true;
            }

            if (inp.Guard.Held && (!Sprinting || GuardWhileSprinting) && LeftButtonDoes() == LeftButton.Guard)
            {
                Guarding = true;
                _guardT += Consts.DF;
            }
            else
            {
                Guarding = false;
                _guardT = 0f;
            }

            bool strafing = target.HasValue && !Sprinting;
            bool slow = inp.Walk || inp.Tilt() < Consts.WALK_TILT;
            float targetSpeed;
            if (!hasWish)
            {
                targetSpeed = 0f;
            }
            else if (Sprinting)
            {
                targetSpeed = ErData.SPRINT_SPEED * SprintScale;
            }
            else if (Crouching && slow)
            {
                targetSpeed = ErData.CROUCH_WALK_SPEED;
            }
            else if (Crouching)
            {
                targetSpeed = ErData.CROUCH_RUN_SPEED;
            }
            else if (slow)
            {
                targetSpeed = ErData.WALK_SPEED;
            }
            else if (strafing)
            {
                float along = wish.Dot(Facing());
                float c = F.Cos(F.FRAC_PI_4);
                targetSpeed = along > c ? ErData.RUN_SPEED : along < -c ? ErData.RUN_BACK_SPEED : ErData.RUN_SIDE_SPEED;
            }
            else
            {
                targetSpeed = ErData.RUN_SPEED;
            }
            if (!Sprinting)
            {
                targetSpeed *= MoveScale;
            }
            float rate = targetSpeed > Speed ? Consts.ACCEL : Consts.DECEL;
            Speed = SimMath.Approach(Speed, targetSpeed, rate * Consts.DT);

            if (target is Vec3 t && strafing)
            {
                float? goal = YawTo(t);
                if (goal.HasValue)
                {
                    Yaw = SimMath.TurnToward(Yaw, goal.Value, F.ToRadians(Consts.TURN_LOCKED) * Consts.DT);
                }
                if (hasWish)
                {
                    MoveDir = wish;
                }
            }
            else if (hasWish)
            {
                float turn = Sprinting ? TurnSprint : TurnRun;
                // Eldenheim: guarding while sprinting (GuardWhileSprinting) turns on a dime, no pivot.
                Yaw = Sprinting && Guarding ? SimMath.YawOf(wish) : SimMath.TurnToward(Yaw, SimMath.YawOf(wish), F.ToRadians(turn) * Consts.DT);
                MoveDir = MoveAlongWish ? wish : Facing();
            }

            level.Slide(ref Pos, MoveDir * Speed * Consts.DT);
            if (!FollowGround(level, MoveDir * Speed))
            {
                return false;
            }
            return !Sprinting;
        }

        /// <summary>The frame by which a tap skill (Palm Blast) still held charges instead (ER: held past its press). ESTIMATED.</summary>
        public const float HoldFrame = 4f;

        /// <summary>The skills walked through as a held stance is (Spinning Weapon: from its spin to its end).</summary>
        public static bool Walks(ActionId id) =>
            InStance(id) && !StanceDraws(id.Skill) || WalksAiming(id) || id.Skill >= 0 && id.Skill < ErData.Skills.Length && ErData.Skills[id.Skill].Name.EndsWith("Spinning Weapon");

        private bool DoAct(Act a, Input inp, ILevel level, Vec3? target)
        {
            ActionDef def = a.Id.Def();
            bool hasWish = inp.Wish(out Vec3 wish);
            float prev = a.F;

            if (IsCast(a.Id) && CastAct(a, def, inp))
            {
                return false;
            }
            if (IsRangedAct(a.Id) && RangedAct(ref a, def, inp))
            {
                if (State == StateKind.Act && PacesAiming(Act.Id))
                {
                    level.Slide(ref Pos, StanceWalk * Consts.DT);
                }
                return false;
            }
            // A dodge in the charge window, for the classes that have one, feints.
            if (def.HasCharge && a.F >= def.ChargeFrom && a.F < def.ChargeTo && inp.Dodge.Pressed && a.Id.IsAttack
                && (a.Id.Kind == AttackKind.Heavy1Charge || a.Id.Kind == AttackKind.Heavy2Charge))
            {
                AttackKind feint = a.Id.Kind == AttackKind.Heavy2Charge ? AttackKind.Feint2 : AttackKind.Feint1;
                if (a.Id.Moveset.Has(feint))
                {
                    Start(ActionId.Attack(a.Id.Moveset, feint));
                    // The press was the feint: its release is no dodge too.
                    _dodgeArmed = false;
                    return false;
                }
            }
            // A charged skill (Charge Forth) let go in its charge window finishes.
            if (IsSkill(a.Id) && def.HasCharge && a.F >= def.ChargeFrom && a.F < def.ChargeTo && !inp.Skill.Held && HasSkill(AttackKind.SkillRelease))
            {
                bool weak = a.Id.Kind != AttackKind.Skill1 && HasSkill(AttackKind.SkillReleaseWeak);
                Start(SkillId(weak ? AttackKind.SkillReleaseWeak : AttackKind.SkillRelease));
                return false;
            }
            // Eldenheim: a tap skill (Palm Blast: a quick part with a charged one, its heavy, and no follow-ups)
            // still held at HoldFrame becomes its charged part, carrying on from the same frame.
            if (IsSkill(a.Id) && (a.Id.Kind == AttackKind.Skill1 || a.Id.Kind == AttackKind.Skill1Weak) && inp.Skill.Held
                && a.F >= HoldFrame && a.F - Consts.DF * def.SpeedAt(a.F) < HoldFrame && HasSkill(AttackKind.SkillHeavy) && !HasSkill(AttackKind.SkillLight)
                && !HasSkill(AttackKind.SkillStance))
            {
                bool weak = a.Id.Kind == AttackKind.Skill1Weak && HasSkill(AttackKind.SkillHeavyWeak);
                ActionId hold = SkillId(weak ? AttackKind.SkillHeavyWeak : AttackKind.SkillHeavy);
                float at = a.F;
                Start(hold);
                if (State == StateKind.Act && Act.Id == hold)
                {
                    Act.F = at;
                }
                return false;
            }
            // A leap (Ground Slam) lands where its root lift comes back down to the ground: its landing slam.
            // Eldenheim: only on the ground; leapt off a ledge, it slams where it comes down (Land).
            if (IsSkill(a.Id) && !def.HasCharge && (a.Id.Kind == AttackKind.Skill1 || a.Id.Kind == AttackKind.Skill1Weak) && HasSkill(AttackKind.SkillRelease))
            {
                def.MotionAt(a.F, out _, out float upWas, out _);
                def.MotionAt(a.F + Consts.DF * def.SpeedAt(a.F), out _, out float upNow, out _);
                if (upWas > 0f && upNow <= 0f || _leapRelease.HasValue)
                {
                    bool weak = a.Id.Kind == AttackKind.Skill1Weak && HasSkill(AttackKind.SkillReleaseWeak);
                    ActionId release = SkillId(weak ? AttackKind.SkillReleaseWeak : AttackKind.SkillRelease);
                    if (Pos.Y - level.Height(Pos.X, Pos.Z) > Consts.STEP_HEIGHT)
                    {
                        _leapRelease = release;
                    }
                    else
                    {
                        Start(release);
                        return false;
                    }
                }
            }
            bool charging = def.HasCharge && a.F >= def.ChargeFrom && a.F < def.ChargeTo && a.Id.IsAttack && !IsSkill(a.Id);
            if (charging && !inp.Heavy.Held && !(ChargeShare >= Full))
            {
                AttackKind release = a.Id.Kind == AttackKind.Heavy2Charge ? AttackKind.Heavy2 : AttackKind.Heavy1;
                // (A roar's charge lets go into its own heavy.)
                if (Unroared(a.Id.Kind) != a.Id.Kind)
                {
                    release = a.Id.Kind + 1;
                }
                Moveset moveset = a.Id.Moveset;
                if (moveset.Has(release))
                {
                    Start(ActionId.Attack(moveset, release));
                    return false;
                }
            }
            // The game's speed windows (TAE 608): faster through the animation's own frames.
            a.F += Step(def, a.F);
            if (ChargeShare is float share && inp.Heavy.Held && a.Id.IsAttack && !IsSkill(a.Id) && def.HasCharge && prev < def.ChargeTo)
            {
                // Held as long as the host's charge takes, and on when it is full.
                a.F = F.Max(prev, F.Min(a.F, def.ChargeFrom + (def.ChargeTo - def.ChargeFrom - 0.01f) * F.Min(share, 1f)));
            }
            if (IsRangedAct(a.Id) && IsReload(a.Id.Kind) && a.F >= ReloadedAt(a.Id))
            {
                // Now, not next tick: a step taken in between ended the reload with the bolt not in.
                SetLoaded(LeftShoots(a.Id), true);
            }

            for (int i = 0; i < def.Hits.Length; i++)
            {
                if ((a.Paid & (1u << i)) == 0 && a.F >= def.Hits[i].From)
                {
                    Spend(def.Hits[i].Stamina);
                    a.Paid |= 1u << i;
                }
            }

            // A held skill's stance: held on, it loops; let go (once entered), it ends.
            // A light or heavy press in it plays the stance's attacks instead (NextLight/NextHeavy).
            if (InStance(a.Id) && Buffer != Req.Light && Buffer != Req.Heavy)
            {
                // A loop that strikes (Wild Strikes, Spinning Strikes) goes on from the enter's
                // follow-up window: its tail (frames 19-32) is only the way out.
                bool striking = a.Id.Kind == AttackKind.SkillStance && def.CancelSkill > 0f && def.CancelSkill < def.Total
                                && ErData.Action(SkillId(AttackKind.SkillLoop)) is ActionDef loopDef && loopDef.Hits.Length > 0;
                bool over = a.F >= (striking ? def.CancelSkill : def.Total);
                if (!inp.Skill.Held && (a.Id.Kind != AttackKind.SkillStance || over) && HasSkill(AttackKind.SkillStanceEnd))
                {
                    Start(SkillId(AttackKind.SkillStanceEnd));
                    return false;
                }
                // Eldenheim: out of stamina, a loop that strikes (Wild Strikes, Spinning Strikes) can't go on: it ends as let go.
                if (inp.Skill.Held && over && Stamina <= 0f && HasSkill(AttackKind.SkillStanceEnd)
                    && ErData.Action(SkillId(AttackKind.SkillLoop)) is ActionDef striker && striker.Hits.Length > 0)
                {
                    Start(SkillId(AttackKind.SkillStanceEnd));
                    return false;
                }
                // Each turn of the loop is paid again (Wild Strikes: 2 FP a turn), or plays weaker.
                if (inp.Skill.Held && over && SkillAct(AttackKind.SkillLoop, AttackKind.SkillLoopWeak) is ActionId loop)
                {
                    Start(loop);
                    return false;
                }
            }

            // Prelate's Charge goes on by itself from its slam and each charge (they hear no button): charging again while the
            // skill is held, else its end.
            if (a.F >= def.Total && a.Id.Skill == Skill && Skill >= 0 && ErData.Skills[Skill].Name == "Prelate's Charge"
                && (ChainPart(a.Id) == 1 || ChainPart(a.Id) == 2)
                && (inp.Skill.Held ? SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak) : SkillAct(AttackKind.Skill3, AttackKind.Skill3Weak)) is ActionId charge)
            {
                Start(charge);
                return false;
            }

            bool airAimed = AttacksFaceCamera && !target.HasValue && a.Id.Tag == ActionTag.Jump && AirAttackState.HasValue;
            if (airAimed)
            {
                _jumpYaw = _jumpYaw ?? Yaw;
                TurnToAim();
            }
            // (With no blow of its own, a stance or a buff, until it can be left.)
            bool aimed = !target.HasValue && (Aims(a.Id) || AttacksFaceCamera && Strikes(a.Id) && !IsRangedAct(a.Id) && a.F < (def.Hits.Length > 0 ? def.LastHitEnd : def.CancelMove));
            float look = Aims(a.Id) ? ShotYaw ?? inp.CamYaw : inp.CamYaw;
            float? aside = AimLimit(a);
            if (Aims(a.Id))
            {
                // A bow or crossbow follows the look (or the target) all through.
                float? at = target.HasValue ? YawTo(target.Value) : look;
                Yaw = SimMath.TurnToward(Yaw, at ?? Yaw, F.ToRadians(Consts.TURN_LOCKED) * Consts.DT);
                _aimYaw = null;
            }
            else if (aimed && !aside.HasValue && a.F < (def.FirstHit?.From ?? def.CancelMove))
            {
                TurnToAim();
            }
            else if (!airAimed)
            {
                _aimYaw = null;
            }
            // (Begun facing a target that is gone by now, as the camera's way while guarding: sideways or backward it goes on as it began.)
            bool sideways = a.Id.IsRollLike && (Dir)a.Id.B != Dir.Front || a.Id.Tag == ActionTag.Jump && JumpsSideways((JumpKind)a.Id.A);
            bool fixedFacing = airAimed || sideways || target.HasValue && (a.Id.IsRollLike || a.Id.Tag == ActionTag.Backstep);
            if (a.Id.Tag == ActionTag.Jump && a.F <= JumpTurnFrames && hasWish && !target.HasValue && !sideways)
            {
                Yaw = SimMath.YawOf(wish);
            }
            // (Eldenheim: Crystal Torrent and Loretta's bows are swept from side to side as they are held, as far as Elden Ring's upper body turns with them
            // and as fast as the dragons' breaths that can be; by their motions the feet stay.)
            if ((def.CanTurn(a.F) || aside.HasValue) && !fixedFacing)
            {
                float? goal = target.HasValue ? YawTo(target.Value) : aimed ? look : hasWish ? SimMath.YawOf(wish) : (float?)null;
                if (goal.HasValue)
                {
                    goal = aside.HasValue ? BowYaw(goal.Value, aside.Value) : goal;
                    Yaw = SimMath.TurnToward(Yaw, goal.Value, F.ToRadians(aside.HasValue ? 130f : def.TurnRate(a.F)) * Consts.DT);
                }
            }

            if (!aside.HasValue && IsCast(a.Id) && a.Id.C == Launch)
            {
                (_bowFrom, _bowLook) = (Yaw, 0f);
            }

            if (a.Id.Tag == ActionTag.Backstep && a.F <= ReverseBackstepFrames && hasWish && !target.HasValue)
            {
                Yaw = SimMath.YawOf(wish);
            }
            if (BackstepAttackTurn > 0f && a.Id.IsAttack && a.Id.Kind == AttackKind.BackstepAttack && (hasWish || aimed) && !target.HasValue
                && a.F < (def.FirstHit?.From ?? 0f))
            {
                Yaw = SimMath.TurnToward(Yaw, aimed ? inp.CamYaw : SimMath.YawOf(wish), F.ToRadians(BackstepAttackTurn) * Consts.DT);
            }

            def.MotionAt(prev, out float l0, out _, out float f0);
            def.MotionAt(a.F, out float l1, out _, out float f1);
            float turned = Yaw;
            Yaw = a.Id.Tag == ActionTag.Jump ? _jumpYaw ?? Yaw : Yaw;
            Vec3 step = Facing() * (f1 - f0) + LeftDir() * (l1 - l0);
            Yaw = turned;
            // Eldenheim: a held stance walks where the stick points (ER's stand), at a slow walk,
            // turning that way unless locked on.
            bool paces = PacesAiming(a.Id);
            StanceWalk = paces ? AimPace(a.Id, inp, hasWish, wish) : Vec3.Zero;
            if (paces)
            {
                step += StanceWalk * Consts.DT;
            }
            bool walks = Walking(a);
            if (walks && aimed)
            {
                Yaw = SimMath.TurnToward(Yaw, look, F.ToRadians(StanceTurnRate) * Consts.DT);
            }
            if (walks && hasWish && !paces)
            {
                StanceWalk = wish * (ErData.WALK_SPEED * StanceWalkScale * F.Max(inp.Tilt(), 0.5f));
                step += StanceWalk * Consts.DT;
                if (!target.HasValue && !aimed)
                {
                    Yaw = SimMath.TurnToward(Yaw, SimMath.YawOf(wish), F.ToRadians(StanceTurnRate) * Consts.DT);
                }
            }
            level.Slide(ref Pos, step);

            if (a.Id.Tag == ActionTag.Jump)
            {
                if (AirSpeed > 0f && hasWish && def.UpAt(a.F) > 0f)
                {
                    // A little steering while off the ground.
                    level.Slide(ref Pos, wish * F.Min(AirSpeed, AirAccel * 0.5f) * Consts.DT);
                }
                DoJump(a, def, step, inp, level, target.HasValue);
                return false;
            }
            if (ActFalling && a.Id.C >= QuickUp && IsCast(a.Id))
            {
                level.Slide(ref Pos, _castCarry * Consts.DT);
            }
            Vec3 carry = (step / Consts.DT).ClampLengthMax(ErData.SPRINT_SPEED);
            ActFalling &= Strikes(a.Id);
            bool wasFalling = ActFalling;
            if (FallsOnInAct(a, level))
            {
                if (IsCast(a.Id) && a.Id.C >= QuickUp && a.Id.C <= QuickFall && (wasFalling && !ActFalling ? LandCast(a) : ActFalling && a.F >= def.Total && GoOn(QuickFall)))
                {
                    ActFalling = Act.Id.C == QuickFall;
                    return false;
                }
                if (ActFalling && (Buffer == Req.Light || Buffer == Req.Heavy || Buffer == Req.Left)
                    && a.F >= (Buffer == Req.Light ? def.CancelLight : Buffer == Req.Heavy ? def.CancelHeavy : def.CancelLeft))
                {
                    // Its cancel frame reached mid-fall: a fall, where the press is an air attack (DoAir).
                    FallFromAct(carry);
                    return false;
                }
            }
            else if (!FollowGround(level, carry))
            {
                ResumeAirAttack(a);
                return false;
            }

            if (!ActFalling && Buffer is Req req)
            {
                float opens;
                switch (req)
                {
                    // A skill part with light and heavy follow-ups (the Stamp) takes both from its heavy window.
                    case Req.Light: opens = ChainPart(a.Id) == 1 && HasSkill(AttackKind.SkillLight) ? def.CancelHeavy : def.CancelLight; break;
                    case Req.Heavy: opens = HeavyFollows(a.Id) && !ErFollowUps(a.Id.Skill) ? FollowUpOpens(def) : def.CancelHeavy; break;
                    case Req.Left: opens = def.CancelLeft; break;
                    case Req.Dodge: opens = def.CancelDodge; break;
                    // (Earthshaker and Waves of Darkness have no window for the skill button, and the data gives their heavy follow-up's:
                    // again only once any other attack may start.)
                    case Req.Skill: opens = HeavyFollows(a.Id) && def.CancelSkill == def.CancelHeavy ? F.Max(def.CancelSkill, def.CancelLight) : def.CancelSkill; break;
                    default: opens = def.CancelJump; break;
                }
                opens = RangedOpens(a, req, opens);
                if (IsCast(a.Id) && Casts(req) && Spells.Cast(a.Id) is CastInfo cast)
                {
                    opens = F.Min(opens, cast.Again);
                }
                if (a.F >= opens)
                {
                    Buffer = null;
                    if (Casts(req) && StartCast(req, a.Id, a.F))
                    {
                        return false;
                    }
                    if (Stamina > 0f)
                    {
                        AltAmmo = req == Req.Heavy;
                        ActionId? next;
                        switch (req)
                        {
                            case Req.Dodge when DodgeTooSoon():
                                Buffer = Req.Dodge;
                                next = null;
                                break;
                            case Req.Dodge:
                                StartDodge(hasWish ? wish : (Vec3?)null, target);
                                return false;
                            case Req.Jump when LowCeiling:
                                next = null;
                                break;
                            case Req.Jump:
                                StartJump(inp, target);
                                return false;
                            case Req.Light: next = NextLight(a.Id, a.F); break;
                            case Req.Heavy: next = NextHeavy(a.Id, a.F); break;
                            case Req.Skill: next = NextSkill(a.Id); break;
                            default: next = NextLeft(a.Id, a.F); break;
                        }
                        if (next is ActionId n)
                        {
                            Start(n);
                            return false;
                        }
                    }
                }
            }

            bool regen = a.F >= def.CancelMove;
            if (ActFalling && (hasWish && a.F >= def.CancelMove || a.F >= def.Total))
            {
                FallFromAct(carry);
                return regen;
            }
            if (inp.Guard.Held && (a.F >= def.CancelGuard || IsRangedAct(a.Id) && IsReload(a.Id.Kind)) && LeftButtonDoes() == LeftButton.Guard)
            {
                State = StateKind.Ground;
                Speed = 0f;
            }
            else if (IsRangedAct(a.Id) && (IsDraw(a.Id.Kind) || IsHold(a.Id.Kind) || IsReload(a.Id.Kind) && a.F < ReloadedAt(a.Id)))
            {
                // Left by shooting (RangedAct), or by what cuts in; a reload by its bolt, walking or not.
                State = StateKind.Act;
                Act = a;
                regen = false;
            }
            else if (hasWish && a.F >= def.CancelMove)
            {
                State = StateKind.Ground;
                MoveDir = wish;
                Speed = a.Id == ActionId.LandSprint && !SprintHeld(inp) ? ErData.RUN_SPEED : paces ? StanceWalk.Length() : a.Id.ExitSpeed();
            }
            else if (a.F >= def.Total
                     // A running landing let go of ends at its move-cancel frame (it ran on, sliding, to its end).
                     || ShortRunLandings && !hasWish && a.F >= def.CancelMove && (a.Id == ActionId.LandSprint || a.Id == ActionId.LandRun))
            {
                State = StateKind.Ground;
                Speed = 0f;
            }
            else
            {
                State = StateKind.Act;
                Act = a;
            }
            return regen;
        }

        private void DoJump(Act a, ActionDef def, Vec3 step, Input inp, ILevel level, bool locked)
        {
            float up = def.UpAt(a.F);
            float ground = level.Height(Pos.X, Pos.Z);
            if (Buffer != null && a.F >= def.CancelLight && up > 0f)
            {
                Vec3 on = step / Consts.DT;
                if (TryAirCast(new Vec3(on.X, 0f, on.Z), 1f))
                {
                    (_castJump, _castJumpAt) = (def, a.F);
                    return;
                }
            }
            TryAirAttack(a.F >= def.CancelLight);

            if (up <= 0f)
            {
                if (Pos.Y - ground <= Consts.STEP_HEIGHT)
                {
                    Pos.Y = ground;
                }
                _jumpBase = Pos.Y;
                _peak = Pos.Y;
                State = StateKind.Act;
                Act = a;
                return;
            }
            float y = _jumpBase + up * JumpScale;
            _peak = F.Max(_peak, y);
            // Eldenheim: still rising, a ledge or rock met on the way up doesn't end the jump (as in the air).
            if (y <= ground && y <= Pos.Y)
            {
                Land(ground, inp, true, locked);
                return;
            }
            Pos.Y = y;
            if (a.F < def.Total)
            {
                State = StateKind.Act;
                Act = a;
                return;
            }
            Vec3 flat = step / Consts.DT;
            State = StateKind.Air;
            Air = new Air { Vel = new Vec3(flat.X, EndSpeed(def), flat.Z), Jumped = true, F = 0f };
        }

        private void DoAir(Air a, Input inp, ILevel level, bool locked)
        {
            a.F += Consts.DF;
            a.Vel.Y = F.Max(a.Vel.Y - Consts.GRAVITY * (a.Gravity > 0f ? a.Gravity : 1f) * Consts.DT, -Consts.TERMINAL_VELOCITY);
            if (MaxFallSpeed > 0f && a.Vel.Y < -MaxFallSpeed)
            {
                // Slow fall: the drop so far doesn't count towards the landing.
                a.Vel.Y = -MaxFallSpeed;
                _peak = Pos.Y;
            }
            if (AirAccel > 0f && inp.Wish(out Vec3 steer))
            {
                var flat = new Vec3(a.Vel.X, 0f, a.Vel.Z);
                Vec3 goal = steer * F.Max(AirSpeed, F.Min(flat.Length(), ErData.SPRINT_SPEED));
                Vec3 change = (goal - flat).ClampLengthMax(AirAccel * Consts.DT);
                a.Vel.X += change.X;
                a.Vel.Z += change.Z;
                if (!(AttacksFaceCamera && !locked && AirAttackState.HasValue))
                {
                    float yaw = SimMath.YawOf(steer);
                    Yaw = SimMath.TurnToward(Yaw, yaw, F.ToRadians(Consts.TURN_RUN) * Consts.DT);
                }
            }
            if (AttacksFaceCamera && !locked && AirAttackState.HasValue)
            {
                TurnToAim();
            }
            level.Slide(ref Pos, new Vec3(a.Vel.X, 0f, a.Vel.Z) * Consts.DT);
            Pos.Y += a.Vel.Y * Consts.DT;
            _peak = F.Max(_peak, Pos.Y);
            float ground = level.Height(Pos.X, Pos.Z);
            if ((a.Jumped || Pos.Y - ground > FALL_ATTACK_HEIGHT) && !a.Thrown && TryAirCast(a.Vel, a.Gravity > 0f ? a.Gravity : 1f))
            {
                return;
            }
            // Eldenheim (FallAttacks): falling off a ledge without a jump, an air attack starts too
            // (once clear of the ground: a step down is no fall to attack from).
            TryAirAttack(a.Jumped || FallAttacks && !a.Thrown && Pos.Y - ground > FALL_ATTACK_HEIGHT);
            if (a.Vel.Y > 0f || Pos.Y > ground)
            {
                State = StateKind.Air;
                Air = a;
            }
            else
            {
                Land(ground, inp, a.Jumped && !a.Falling, locked, a.Thrown);
            }
        }

        /// <summary>
        /// AttacksOffLedges: whether this attack goes on off the ground (and its fall, or its landing,
        /// is taken care of here). Jump attacks' landings, hurts and other acts fall as before.
        /// </summary>
        private bool FallsOnInAct(Act a, ILevel level)
        {
            AttackKind k = a.Id.IsAttack ? a.Id.Kind : AttackKind.Light1;
            if (!AttacksOffLedges || !Strikes(a.Id) || k == AttackKind.JumpLightLand || k == AttackKind.JumpHeavyLand || k == AttackKind.PairedJumpLand)
            {
                return false;
            }
            float ground = level.Height(Pos.X, Pos.Z);
            if (!ActFalling)
            {
                if (Pos.Y - ground <= Consts.STEP_HEIGHT || Pos.Y - ground <= StepDown)
                {
                    Pos.Y = ground;
                    return true;
                }
                ActFalling = true;
                _actFallVel = 0f;
                _actGravity = 1f;
                Sprinting = false;
                Guarding = false;
                Crouching = false;
                _peak = Pos.Y;
            }
            if (_castJump != null && IsCast(a.Id) && !Hovers(a))
            {
                RiseOn();
            }
            else
            {
                _castJump = null;
                _actFallVel = Hovers(a) ? 0f : F.Max(_actFallVel - Consts.GRAVITY * _actGravity * Consts.DT, -Consts.TERMINAL_VELOCITY);
                Pos.Y += _actFallVel * Consts.DT;
            }
            if (Pos.Y <= ground && (_castJump == null || _actFallVel <= 0f))
            {
                Pos.Y = ground;
                ActFalling = false;
            }
            return true;
        }

        private void FallFromAct(Vec3 carry)
        {
            ActFalling = false;
            State = StateKind.Air;
            // (A jump's clip rises much faster than what falls: cut off there, no higher than it would have gone.)
            float up = _castJump == null ? _actFallVel : F.Min(_actFallVel, F.Sqrt(2f * Consts.GRAVITY * F.Max(_jumpBase + JumpPeak(_castJump) * JumpScale - Pos.Y, 0f)));
            _castJump = null;
            Air = new Air { Vel = new Vec3(carry.X, up, carry.Z), Jumped = false, F = 0f, Gravity = _actGravity };
        }

        /// <summary>ResumeAirAttacks: a jump attack's landing gone over an edge mid-swing is its air attack again, at the same frame.</summary>
        private void ResumeAirAttack(Act a)
        {
            AttackKind k = a.Id.IsAttack ? a.Id.Kind : AttackKind.Light1;
            bool heavy = k == AttackKind.JumpHeavyLand, paired = k == AttackKind.PairedJumpLand;
            if (!ResumeAirAttacks || !(heavy || paired || k == AttackKind.JumpLightLand))
            {
                return;
            }
            Moveset m = a.Id.Moveset;
            AirAttackDef air = paired ? m.AirPaired() : m.Air(heavy);
            // Past the swing too: it then lands in its short landing, not a plain fall's.
            if (air != null)
            {
                AirAttackState = new AirAttack { Heavy = heavy, Paired = paired, Moveset = m, Def = air, F = a.F, HitDone = a.Landed != 0, Resumed = true };
            }
        }

        private void TryAirAttack(bool allowed)
        {
            if (!allowed || AirAttackState.HasValue || Stamina <= 0f)
            {
                return;
            }
            bool heavy, paired;
            if (Buffer == Req.Light)
            {
                heavy = false;
                paired = false;
            }
            else if (Buffer == Req.Heavy)
            {
                heavy = true;
                paired = false;
            }
            else if (Buffer == Req.Left && Paired())
            {
                heavy = false;
                paired = true;
            }
            else
            {
                return;
            }
            Buffer = null;
            Moveset moveset = Moveset();
            if (!paired && IsRanged(moveset.Weapon))
            {
                // (Either button: the heavy one's arrow is the next kind.)
                AltAmmo = heavy;
                heavy = false;
                if (IsCrossbow(moveset.Weapon) && !Loaded(Grip == Grip.TwoHandLeft))
                {
                    return;
                }
            }
            // (A staff and a seal have the one jump attack, a heavy one.)
            heavy |= !paired && moveset.Air(false) == null;
            AirAttackDef def = paired ? moveset.AirPaired() : moveset.Air(heavy);
            if (def == null || CanAffordAir != null && !CanAffordAir(moveset, def))
            {
                return;
            }
            Spend(def.Stamina);
            _aimYaw = _camYaw;
            AirAttackState = new AirAttack { Heavy = heavy, Paired = paired, Moveset = moveset, Def = def, F = 0f, HitDone = false };
        }

        private void Land(float ground, Input inp, bool jumped, bool locked, bool thrown = false)
        {
            Pos.Y = ground;
            float fall = _peak - ground;
            AirAttack? attack = AirAttackState;
            AirAttackState = null;
            if (fall >= Consts.FALL_DEATH && !ExternalFallDamage)
            {
                Die();
                return;
            }
            if (fall >= Consts.FALL_DAMAGE_START && !ExternalFallDamage)
            {
                float t = (fall - Consts.FALL_DAMAGE_START) / (Consts.FALL_DEATH - Consts.FALL_DAMAGE_START);
                Hp -= ErData.MAX_HP * (0.3f + 0.6f * t);
                if (Hp <= 0f)
                {
                    Die();
                    return;
                }
            }

            if (_leapRelease is ActionId slam)
            {
                Start(slam);
                return;
            }
            if (attack is AirAttack at)
            {
                AttackKind landing, shortKind;
                if (at.Paired)
                {
                    landing = AttackKind.PairedJumpLand;
                    shortKind = AttackKind.PairedJumpLandShort;
                }
                else if (at.Heavy)
                {
                    landing = AttackKind.JumpHeavyLand;
                    shortKind = AttackKind.JumpHeavyLandShort;
                }
                else
                {
                    landing = AttackKind.JumpLightLand;
                    shortKind = AttackKind.JumpLightLandShort;
                }
                ActionDef full = at.Moveset.Attack(landing);
                bool finished = at.F >= at.Def.To;
                // Eldenheim: the landing's blows after the air swing (Milady's second jump-heavy
                // blow, the power stance's second chop) strike in the air as their frames come
                // (AirBlowHit): the landing is finished only once they are past too.
                int after = LandInPlace ? LaterBlow(at, out _) : -1;
                if (after >= 0)
                {
                    finished &= at.F >= full.Hits[full.Hits.Length - 1].To;
                }
                AttackKind kind = finished && at.Moveset.Has(shortKind) ? shortKind : landing;
                ActionDef def = at.Moveset.Attack(kind);
                if (def == null)
                {
                    Start(ActionId.LandLight);
                    return;
                }
                Start(ActionId.Attack(at.Moveset, kind));
                if (State == StateKind.Act)
                {
                    Act.F = finished ? 0f : LandInPlace ? at.F : F.Min(at.F, def.FirstHit?.From ?? 0f);
                    Act.Paid = uint.MaxValue;
                    Act.Landed = finished ? uint.MaxValue : at.HitDone ? (LandFollowUps ? SwingHits(def) : uint.MaxValue) : 0u;
                    Hit first = def.FirstHit;
                    // Eldenheim: an air swing that outlasts the landing's own strike (Milady's
                    // spinning jump heavy, 17-40, lands in a slam at 20-23) is a different blow:
                    // landing in place past it skipped the slam, so the landing starts at it.
                    if (after >= 0 && !finished)
                    {
                        // The later blows the air already swept to their end don't strike again.
                        for (int i = after; i < def.Hits.Length && i < 32; i++)
                        {
                            if (def.Hits[i].To <= at.F)
                            {
                                Act.Landed |= 1u << i;
                            }
                        }
                    }
                    else if (LandInPlace && !finished && first != null && at.Def.To > first.To + 2f && at.F >= first.From)
                    {
                        Act.F = at.F < first.To ? at.F : first.From;
                        Act.Landed = 0u;
                        Act.NewStrike = true;
                    }
                }
            }
            else if (fall >= HeavyLandingFall || thrown && fall >= MinLandingFall)
            {
                Start(ActionId.LandHeavy);
            }
            else if (!jumped && fall < MinLandingFall)
            {
                // A step or a small drop: walk on.
                State = StateKind.Ground;
            }
            else if (!jumped && fall >= StopLandingFall)
            {
                Start(ActionId.LandFall);
            }
            else if (BetterJumping && !thrown && inp.Wish(out Vec3 on))
            {
                // On without a landing, at the speed it came down with (Ground eases it to the stick's).
                MoveDir = on;
                Sprinting = SprintHeld(inp);
                Speed = F.Min(new Vec3(Air.Vel.X, 0f, Air.Vel.Z).Length(), ErData.SPRINT_SPEED * SprintScale);
                State = StateKind.Ground;
            }
            else if (inp.Wish(out Vec3 w))
            {
                if (locked && !SprintHeld(inp))
                {
                    Dir side = SquareUp(SimMath.YawOf(w), true);
                    bool walking = inp.Walk || inp.Tilt() < Consts.WALK_TILT;
                    Start(walking ? ActionId.LandStrafeWalk(side) : ActionId.LandStrafe(side));
                    return;
                }
                Yaw = SimMath.YawOf(w);
                Start(SprintHeld(inp) ? ActionId.LandSprint : LightLandings ? ActionId.LandLight : ActionId.LandRun);
            }
            else
            {
                Start(ActionId.LandLight);
            }
        }

        private bool FollowGround(ILevel level, Vec3 carry)
        {
            float ground = level.Height(Pos.X, Pos.Z);
            if (Pos.Y - ground > Consts.STEP_HEIGHT && Pos.Y - ground > StepDown)
            {
                Sprinting = false;
                Guarding = false;
                Crouching = false;
                _peak = Pos.Y;
                bool thrown = State == StateKind.Act && (Act.Id.Tag == ActionTag.Hurt || Act.Id.Tag == ActionTag.GuardBlow || Act.Id.Tag == ActionTag.GuardBreak);
                State = StateKind.Air;
                Air = new Air { Vel = new Vec3(carry.X, 0f, carry.Z), Jumped = false, F = 0f, Thrown = thrown };
                return false;
            }
            Pos.Y = ground;
            return true;
        }

        private float? YawTo(Vec3 point)
        {
            var to = new Vec3(point.X - Pos.X, 0f, point.Z - Pos.Z);
            return to.LengthSquared() > 1e-4f ? SimMath.YawOf(to) : (float?)null;
        }

        private void Spend(float cost)
        {
            Stamina = F.Max(Stamina - cost, 0f);
        }

        /// <summary>A leap's landing slam due as soon as it touches down (it came down over a drop).</summary>
        private ActionId? _leapRelease;

        private void Start(ActionId id)
        {
            _leapRelease = null;
            _jumpYaw = null;
            if (id.IsAttack && CanAfford != null && !CanAfford(id))
            {
                // The host's stamina can't pay for it: nothing starts.
                Buffer = null;
                return;
            }
            // A fresh attack is aimed; one that goes on from another, a roll or a backstep only turns as far as its own tracking.
            if (Strikes(id) && (State == StateKind.Ground || State == StateKind.Act && !Strikes(Act.Id) && !Act.Id.IsRollLike
                                && Act.Id.Tag != ActionTag.Backstep && Act.Id.Tag != ActionTag.Jump))
            {
                _aimYaw = _camYaw;
            }
            Spend(id.StartCost());
            // (The heavy's kind of arrow is for its own shot: a dodge after one showed it on the bow again.)
            AltAmmo &= id.IsAttack && (id.Skill < 0 || id.Kind >= AttackKind.SkillLight && id.Kind <= AttackKind.SkillHeavyWeak);
            ActFalling = false;
            if (State != StateKind.Act)
            {
                // On the move as a bow or crossbow is raised: on from that speed.
                StanceWalk = State == StateKind.Ground && PacesAiming(id) ? MoveDir * F.Min(Speed, AimWalk) : Vec3.Zero;
            }
            State = StateKind.Act;
            Act = new Act { Id = id, F = 0f, Landed = 0, Paid = 0 };
            Speed = 0f;
            Sprinting = false;
            Crouching &= id.Tag == ActionTag.CrouchRoll || IsLowRanged(id);
            Guarding = false;
            if (id != ActionId.GuardHit)
            {
                _guardT = 0f;
            }
        }

        private void StartDodge(Vec3? wish, Vec3? target)
        {
            _sinceDodge = 0f;
            if (!(wish is Vec3 dir))
            {
                Start(ActionId.Backstep);
                return;
            }
            Dir side = SquareUp(SimMath.YawOf(dir), target.HasValue);
            Start(Crouching ? ActionId.CrouchRoll(Load, side) : ActionId.Roll(Load, side));
        }

        private Dir SquareUp(float goal, bool locked)
        {
            float off = SimMath.AngleDiff(Yaw, goal);
            Dir side;
            if (!locked || F.Abs(off) <= F.FRAC_PI_4)
            {
                side = Dir.Front;
            }
            else if (F.Abs(off) >= F.PI - F.FRAC_PI_4)
            {
                side = Dir.Back;
            }
            else
            {
                side = off > 0f ? Dir.Left : Dir.Right;
            }
            switch (side)
            {
                case Dir.Front: Yaw = goal; break;
                case Dir.Back: Yaw = goal + F.PI; break;
                case Dir.Left: Yaw = goal - F.FRAC_PI_2; break;
                default: Yaw = goal + F.FRAC_PI_2; break;
            }
            return side;
        }

        private static bool JumpsSideways(JumpKind k) =>
            k == JumpKind.WalkBack || k == JumpKind.RunBack || k == JumpKind.WalkLeft || k == JumpKind.RunLeft || k == JumpKind.WalkRight || k == JumpKind.RunRight;

        private void StartJump(Input inp, Vec3? target)
        {
            JumpKind kind;
            if (!inp.Wish(out Vec3 dir))
            {
                kind = JumpKind.Stand;
            }
            else if (Sprinting)
            {
                Yaw = SimMath.YawOf(dir);
                kind = JumpKind.Sprint;
            }
            else
            {
                Dir side = SquareUp(SimMath.YawOf(dir), target.HasValue);
                bool walking = inp.Walk || inp.Tilt() < Consts.WALK_TILT;
                switch (side)
                {
                    case Dir.Front: kind = walking ? JumpKind.Walk : JumpKind.Run; break;
                    case Dir.Back: kind = walking ? JumpKind.WalkBack : JumpKind.RunBack; break;
                    case Dir.Left: kind = walking ? JumpKind.WalkLeft : JumpKind.RunLeft; break;
                    default: kind = walking ? JumpKind.WalkRight : JumpKind.RunRight; break;
                }
            }
            _jumpBase = Pos.Y;
            _peak = Pos.Y;
            AirAttackState = null;
            if (JumpHeight > 0f)
            {
                JumpScale = JumpHeight / F.Max(JumpPeak(ActionId.Jump(kind).Def()), 0.1f);
            }
            Start(ActionId.Jump(kind));
            if (BetterJumping && State == StateKind.Act)
            {
                ActionDef def = Act.Id.Def();
                float f = 0f;
                while (f < def.Total && def.UpAt(f + 1f) <= 0f)
                {
                    f += 1f;
                }
                Act.F = f;
            }
        }

        /// <summary>How high a jump's clip takes the feet at JumpScale 1: its highest frame, or the climb on after it ends rising.</summary>
        public static float JumpPeak(ActionDef def)
        {
            float most = 0f;
            for (float f = 0f; f <= def.Total; f += 0.5f)
            {
                most = F.Max(most, def.UpAt(f));
            }
            int n = def.Motion.Length;
            float rise = n >= 2 ? (def.Motion[n - 1][1] - def.Motion[n - 2][1]) * Consts.ANIM_FPS : 0f;
            return rise > 0f ? F.Max(most, def.UpAt(def.Total) + rise * rise / (2f * Consts.GRAVITY)) : most;
        }

        /// <summary>In a skill whose light follow-up a light press plays (a stance's, Wild Strikes' first part's).</summary>
        private bool SkillTakesLight() =>
            State == StateKind.Act && IsSkill(Act.Id) && (InStance(Act.Id) || ChainPart(Act.Id) == 1)
            && (HasSkill(AttackKind.SkillLight) || HasSkill(AttackKind.SkillLightWeak));

        private ActionId? NextLight(ActionId from, float f)
        {
            // After a Blinkbolt's dash a light attack is the rolling attack (Elden Ring lets it in during the last i-frames).
            // (The bows that have none draw as ever.)
            if (from.Skill >= 0 && ChainPart(from) == 1 && from.Skill < ErData.Skills.Length && ErData.Skills[from.Skill].Name.StartsWith("Blinkbolt")
                && (!IsRanged(from.A) || Moveset().Has(AttackKind.RollAttack)))
            {
                return Pick(AttackKind.RollAttack, AttackKind.Light1);
            }
            // Moon-and-Fire Stance's light goes on, light again, twice.
            if (from.Skill == Skill && Skill >= 0 && ErData.Skills[Skill].Name == "Moon-and-Fire Stance")
            {
                if (from.Kind == AttackKind.SkillLight || from.Kind == AttackKind.SkillLightWeak)
                {
                    return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
                }
                if (ChainPart(from) == 2)
                {
                    return SkillAct(AttackKind.Skill3, AttackKind.Skill3Weak);
                }
            }
            if ((InStance(from) || ChainPart(from) == 1) && SkillAct(AttackKind.SkillLight, AttackKind.SkillLightWeak) is ActionId stanceLight)
            {
                return stanceLight;
            }
            if (SkillShotAgain(from, AttackKind.SkillLight, AttackKind.SkillLightWeak) is ActionId again)
            {
                return again;
            }
            if (RangedStart(Req.Light, from, out ActionId? shot))
            {
                return shot;
            }
            // The attack's own say first (Milady's chains).
            int swing = from.Def().LightAt(f);
            if (swing != 0)
            {
                return Pick((AttackKind)((int)AttackKind.Light1 + swing - 1), AttackKind.Light1);
            }
            if (from.IsAttack)
            {
                AttackKind k = from.Kind;
                if (k == AttackKind.RunLight || k == AttackKind.RollAttack || k == AttackKind.BackstepAttack || k == AttackKind.CrouchAttack
                    || k == AttackKind.RunHeavy || Unroared(k) == AttackKind.Heavy1 || Unroared(k) == AttackKind.Heavy1Charge || k == AttackKind.GuardCounter)
                {
                    return Pick(AttackKind.Light2, AttackKind.Light1);
                }
                // A feint goes on as a backstep's attack.
                if (k == AttackKind.Feint1 || k == AttackKind.Feint2)
                {
                    return Pick(AttackKind.BackstepAttack, AttackKind.Light1);
                }
                if (JumpAttackChains && (k == AttackKind.JumpLightLand || k == AttackKind.JumpLightLandShort))
                {
                    return Pick(AttackKind.Light2, AttackKind.Light1);
                }
                AttackKind next = NextInChain(k, AttackKind.Light1, AttackKind.Light6) ?? AttackKind.Light1;
                return Pick(next, AttackKind.Light1);
            }
            switch (from.Tag)
            {
                case ActionTag.Roll:
                case ActionTag.CrouchRoll:
                    return Pick(AttackKind.RollAttack, AttackKind.Light1);
                case ActionTag.Backstep:
                    return Pick(AttackKind.BackstepAttack, AttackKind.Light1);
                case ActionTag.SprintStop:
                    return Pick(AttackKind.RunLight, AttackKind.Light1);
                default:
                    return Pick(AttackKind.Light1);
            }
        }

        /// <summary>The kind after k in a chain first..last, if k is one of its first five.</summary>
        private static AttackKind? NextInChain(AttackKind k, AttackKind first, AttackKind last) =>
            k >= first && k < last ? k + 1 : (AttackKind?)null;

        private ActionId? NextLeft(ActionId from, float f)
        {
            if (RangedStart(Req.Left, from, out ActionId? shot))
            {
                return shot;
            }
            AttackKind paired, single;
            int swing = from.Def().LightAt(f);
            if (swing != 0)
            {
                paired = (AttackKind)((int)AttackKind.PairedLight1 + swing - 1);
                single = AttackKind.LeftLight1;
            }
            else if (from.IsAttack && JumpAttackChains && (from.Kind == AttackKind.PairedJumpLand || from.Kind == AttackKind.PairedJumpLandShort))
            {
                paired = AttackKind.PairedLight2;
                single = AttackKind.LeftLight1;
            }
            else if (from.IsAttack)
            {
                paired = NextInChain(from.Kind, AttackKind.PairedLight1, AttackKind.PairedLight6) ?? AttackKind.PairedLight1;
                single = NextInChain(from.Kind, AttackKind.LeftLight1, AttackKind.LeftLight6) ?? AttackKind.LeftLight1;
            }
            else
            {
                switch (from.Tag)
                {
                    case ActionTag.Roll:
                    case ActionTag.CrouchRoll:
                        paired = AttackKind.PairedRoll;
                        break;
                    case ActionTag.Backstep:
                        paired = AttackKind.PairedBackstep;
                        break;
                    case ActionTag.SprintStop:
                        paired = AttackKind.PairedRun;
                        break;
                    default:
                        paired = AttackKind.PairedLight1;
                        break;
                }
                single = AttackKind.LeftLight1;
            }
            return PickLeft(new[] { paired, AttackKind.PairedLight1 }, new[] { single, AttackKind.LeftLight1 });
        }

        /// <summary>Eldenheim: the weapon skill in hand (an index into ErData.Skills), -1 for none. The host sets it.</summary>
        public int Skill = -1;

        /// <summary>A held stance's walk, of the walking speed; and how fast it turns to the stick (degrees a second). ESTIMATED.</summary>
        public const float StanceWalkScale = 0.98f, StanceTurnRate = 240f;

        /// <summary>A weapon skill's action.</summary>
        public static bool IsSkill(ActionId id) => id.Skill >= 0;

        /// <summary>A skill's attack paid for in full (its FP): not a weak copy, nor a stance's own moves.</summary>
        public static bool FullSkill(ActionId id) =>
            id.Skill >= 0 && (id.Kind == AttackKind.Skill1 || id.Kind == AttackKind.Skill2 || id.Kind == AttackKind.Skill3
                              || id.Kind == AttackKind.SkillLight || id.Kind == AttackKind.SkillHeavy || id.Kind == AttackKind.SkillLoop
                              || id.Kind == AttackKind.SkillRelease
                              || id.Kind == AttackKind.SkillBack || id.Kind == AttackKind.SkillLeft || id.Kind == AttackKind.SkillRight);

        /// <summary>A first part's other ways (Raging Beast's step back, left or right): Skill1's, or its weak copy's.</summary>
        public static AttackKind AsFirst(AttackKind k) =>
            k == AttackKind.SkillBack || k == AttackKind.SkillLeft || k == AttackKind.SkillRight ? AttackKind.Skill1
            : k == AttackKind.SkillBackWeak || k == AttackKind.SkillLeftWeak || k == AttackKind.SkillRightWeak ? AttackKind.Skill1Weak : k;

        /// <summary>A chain skill's part (1-3), or 0.</summary>
        public static int ChainPart(ActionId id) =>
            id.Skill < 0 ? 0 : AsFirst(id.Kind) == AttackKind.Skill1 || AsFirst(id.Kind) == AttackKind.Skill1Weak ? 1
            : id.Kind == AttackKind.Skill2 || id.Kind == AttackKind.Skill2Weak ? 2 : id.Kind == AttackKind.Skill3 || id.Kind == AttackKind.Skill3Weak ? 3 : 0;

        /// <summary>In a held skill's stance (entering it or holding it).</summary>
        public static bool InStance(ActionId id) =>
            id.Skill >= 0 && (id.Kind == AttackKind.SkillStance || id.Kind == AttackKind.SkillLoop || id.Kind == AttackKind.SkillLoopWeak);

        private bool Stance => Skill >= 0 && Skill < ErData.Skills.Length && ErData.Skills[Skill].Stance;

        // Skills are one-handed data: they play the same however the weapon is held.
        private ActionId SkillId(AttackKind k) => ActionId.SkillAction(Moveset().Weapon, Skill, k);

        private bool HasSkill(AttackKind k) => Skill >= 0 && ErData.Action(SkillId(k)) != null;

        /// <summary>The skill's action: in full if the host's FP pays (SkillPaid), else its weaker copy; null if it has none.</summary>
        private ActionId? SkillAct(AttackKind full, AttackKind weak)
        {
            if (!HasSkill(full))
            {
                return null;
            }
            ActionId id = SkillId(full);
            if (weak != full && SkillPaid != null && HasSkill(weak) && !SkillPaid(id))
            {
                id = SkillId(weak);
            }
            return id;
        }

        private ActionId? SkillStart()
        {
            if (Stance)
            {
                return SkillAct(AttackKind.SkillStance, AttackKind.SkillStance);
            }
            // Raging Beast, locked on: the step the stick's way, relative to the facing (forward without one). Not locked on, the
            // attack turns to the stick at its start and steps forward, as a roll goes the stick's way.
            if (_stepWish is Vec3 wish && _stepLocked && HasSkill(AttackKind.SkillBack))
            {
                float ahead = wish.Dot(Facing()), left = wish.Dot(LeftDir());
                if (-ahead > F.Abs(left))
                {
                    return SkillAct(AttackKind.SkillBack, AttackKind.SkillBackWeak);
                }
                if (F.Abs(left) > F.Abs(ahead))
                {
                    return left > 0f ? SkillAct(AttackKind.SkillLeft, AttackKind.SkillLeftWeak) : SkillAct(AttackKind.SkillRight, AttackKind.SkillRightWeak);
                }
            }
            return SkillAct(AttackKind.Skill1, AttackKind.Skill1Weak);
        }

        /// <summary>The stick this step (Eldenheim: Raging Beast's step goes its way).</summary>
        private Vec3? _stepWish;
        private bool _stepLocked;

        /// <summary>The skill button in an action: a chain's next part (after its last, the first again); a stance ignores it.</summary>
        private ActionId? NextSkill(ActionId from)
        {
            if (InStance(from))
            {
                return null;
            }
            // (Moon-and-Fire Stance's further lights are the light button's: the skill's is the stance again.)
            if (Stance)
            {
                return SkillStart();
            }
            int part = from.Skill == Skill ? ChainPart(from) : 0;
            // Carian Sovereignty let go early (uncharged) is its first part too.
            if (from.Skill == Skill && (from.Kind == AttackKind.SkillRelease || from.Kind == AttackKind.SkillReleaseWeak) && ErData.Skills[Skill].Name == "Carian Sovereignty")
            {
                part = 1;
            }
            if (part == 1 && TrollFollowUp(from) is ActionId slam)
            {
                return slam;
            }
            // Raptor of the Mists' escape comes from a blow landing on its crouch (Escape), not the button: pressed again, it crouches again.
            if (part == 1 && HasSkill(AttackKind.Skill2) && !HeavyFollows(from) && ErData.Skills[Skill].Name != "Raptor of the Mists")
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            if (part == 2 && HasSkill(AttackKind.Skill3) && !(HeavyFollowUps.Contains(Skill) && ErFollowUps(Skill)))
            {
                return SkillAct(AttackKind.Skill3, AttackKind.Skill3Weak);
            }
            // Storm Blade's third swing is from the first's side: it goes on alternating, the second's next.
            if (part == 3 && HasSkill(AttackKind.Skill2) && ErData.Skills[Skill].Name == "Storm Blade")
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            // Thunderbolt fires on from its quick second part, not its first's long raise again.
            if (part == 2 && ErData.Skills[Skill].Name == "Thunderbolt")
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            // Lightning Ram rolls on: its second part again.
            if (part == 2 && ErData.Skills[Skill].Name == "Lightning Ram")
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            // Weed Cutter goes on swinging, its second and third swings in turn.
            if (part == 3 && HasSkill(AttackKind.Skill2) && ErData.Skills[Skill].Name == "Weed Cutter")
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            return SkillStart();
        }

        /// <summary>In Lightning Ram's rolls (Eldenheim: held, it rolls on).</summary>
        private bool Rolling() =>
            State == StateKind.Act && Act.Id.Skill == Skill && Skill >= 0 && ErData.Skills[Skill].Name == "Lightning Ram";

        /// <summary>
        /// Eldenheim: plays the skill's follow-up at once, if its FP is there: Raptor of the Mists' escape. (Its copy without the FP leaps in
        /// the pose alone, with nothing to cut it short: the player was stuck in it.)
        /// </summary>
        public bool Escape()
        {
            if (!(SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak) is ActionId escape) || !FullSkill(escape))
            {
                return false;
            }
            Start(escape);
            return State == StateKind.Act && Act.Id == escape;
        }

        /// <summary>Eldenheim: in the air this much higher, falling from rest as after a jump (its attacks to hand).</summary>
        public void TakeToAir(float height, float upSpeed = 0f, float gravity = 1f)
        {
            Pos.Y += height;
            _peak = Pos.Y;
            State = StateKind.Air;
            Air = new Air { Vel = new Vec3(0f, upSpeed, 0f), Jumped = true, F = 0f, Gravity = gravity };
        }

        private bool HeavyFollows(ActionId from) =>
            from.Skill == Skill && HeavyFollowUps.Contains(Skill) && HasSkill(AttackKind.Skill2)
            && (ChainPart(from) == 1 || from.Kind == AttackKind.SkillRelease || from.Kind == AttackKind.SkillReleaseWeak);

        /// <summary>A skill (Red Bear Hunt on, and two before it) whose heavy follow-up opens on Elden Ring's own frame (the data's heavy window).</summary>
        private static bool ErFollowUps(int skill) => skill >= ErData.SkillIndex("Red Bear Hunt")
            || skill == ErData.SkillIndex("Earthshaker") || skill == ErData.SkillIndex("Waves of Darkness");

        private static float FollowUpOpens(ActionDef def)
        {
            float last = -1f;
            foreach (Hit h in def.Hits)
            {
                last = F.Max(last, h.To);
            }
            return last >= 0f ? F.Min(last, def.CancelSkill) : def.CancelSkill;
        }

        /// <summary>Troll's Roar's slam: paid for with the roar (in full after a full roar, weak after a weak one), on either button.</summary>
        private ActionId? TrollFollowUp(ActionId from) =>
            from.Skill == Skill && ChainPart(from) == 1 && ErData.Skills[Skill].Name == "Troll's Roar"
                ? SkillId(FullSkill(from) ? AttackKind.Skill2 : AttackKind.Skill2Weak) : (ActionId?)null;

        private ActionId? NextHeavy(ActionId from, float f)
        {
            if (TrollFollowUp(from) is ActionId slam)
            {
                return slam;
            }
            if (HeavyFollows(from))
            {
                return SkillAct(AttackKind.Skill2, AttackKind.Skill2Weak);
            }
            // A heavy follow-up's own next one, heavy again (Dynastic Sickleplay's: the weapon brought back down).
            if (from.Skill == Skill && HeavyFollowUps.Contains(Skill) && ChainPart(from) == 2 && HasSkill(AttackKind.Skill3))
            {
                return SkillAct(AttackKind.Skill3, AttackKind.Skill3Weak);
            }
            if ((InStance(from) || ChainPart(from) == 1) && SkillAct(AttackKind.SkillHeavy, AttackKind.SkillHeavyWeak) is ActionId stanceHeavy)
            {
                return stanceHeavy;
            }
            if (SkillShotAgain(from, AttackKind.SkillHeavy, AttackKind.SkillHeavyWeak) is ActionId again)
            {
                return again;
            }
            if (RangedStart(Req.Heavy, from, out ActionId? shot))
            {
                return shot;
            }
            if (GuardCounterReady())
            {
                return Pick(AttackKind.GuardCounter, AttackKind.Heavy1Charge);
            }
            if (from.Def().Heavy2At(f) || from.IsAttack && (Unroared(from.Kind) == AttackKind.Heavy1 || Unroared(from.Kind) == AttackKind.Heavy1Charge))
            {
                return Pick(AttackKind.Heavy2Charge, AttackKind.Heavy1Charge);
            }
            if (from == ActionId.SprintStop)
            {
                return Pick(AttackKind.RunHeavy, AttackKind.Heavy1Charge);
            }
            return Pick(AttackKind.Heavy1Charge, AttackKind.Heavy1);
        }

        public HitResult ReceiveHit(Incoming hit, ILevel level)
        {
            if (IsDead)
            {
                return HitResult.Ignored;
            }
            if (Invincible())
            {
                return HitResult.Dodged;
            }
            bool airborne = Airborne();
            if (hit.Low && airborne)
            {
                float clearance = Pos.Y - level.Height(Pos.X, Pos.Z);
                if (clearance > Consts.JUMP_CLEARANCE)
                {
                    return HitResult.Jumped;
                }
            }

            var toward = new Vec3(hit.From.X - Pos.X, 0f, hit.From.Z - Pos.Z);
            bool inArc = toward.NormalizeOrZero().Dot(Facing()) >= F.Cos(F.ToRadians(Consts.GUARD_ARC_DEG));
            if (AttackGuard() && inArc)
            {
                Stamina -= hit.Stamina * Consts.GUARD_STAMINA_TAKEN;
                if (Stamina <= 0f)
                {
                    Stamina = 0f;
                    Start(ActionId.GuardBreak);
                    return HitResult.GuardBroken;
                }
                return HitResult.Blocked;
            }
            if (GuardUp() && inArc)
            {
                Stamina -= hit.Stamina * Consts.GUARD_STAMINA_TAKEN;
                if (Stamina <= 0f)
                {
                    Stamina = 0f;
                    Start(ActionId.GuardBreak);
                    return HitResult.GuardBroken;
                }
                Start(ActionId.GuardHit);
                _guardCounter = Consts.GUARD_COUNTER_WINDOW;
                return HitResult.Blocked;
            }

            if (!NoFlinch)
            {
                SwapState = null;
            }
            Hp -= hit.Damage;
            if (Hp <= 0f)
            {
                Die();
                return HitResult.Killed;
            }
            if (!airborne && !NoFlinch)
            {
                Start(ActionId.Hurt(hit.Level, SideOf(toward)));
            }
            return HitResult.Hit;
        }

        /// <summary>Which side a hit coming along <paramref name="toward"/> (from the body to the attacker) lands on.</summary>
        private Dir SideOf(Vec3 toward)
        {
            float off = SimMath.AngleDiff(Yaw, SimMath.YawOf(toward));
            if (toward.LengthSquared() < 1e-6f || F.Abs(off) <= F.FRAC_PI_4)
            {
                return Dir.Front;
            }
            if (F.Abs(off) >= F.PI - F.FRAC_PI_4)
            {
                return Dir.Back;
            }
            return off > 0f ? Dir.Left : Dir.Right;
        }

        /// <summary>
        /// A reaction the host decides on, after its own damage has landed
        /// (Eldenheim: Valheim's block meter, a heavy blow's knockdown). Not in
        /// the air or dead.
        /// </summary>
        public void React(ActionId id)
        {
            if (!IsDead && !Airborne() && State != StateKind.Air)
            {
                Start(id);
            }
        }

        /// <summary>Knocked down by a blow from <paramref name="from"/>.</summary>
        public void Knockdown(Vec3 from) =>
            React(ActionId.Hurt(HurtLevel.Knockdown, SideOf(new Vec3(from.X - Pos.X, 0f, from.Z - Pos.Z))));

        private void Die()
        {
            Hp = 0f;
            Sprinting = false;
            Guarding = false;
            Crouching = false;
            Buffer = null;
            AirAttackState = null;
            SwapState = null;
            State = StateKind.Dead;
            DeadT = 0f;
        }

        public static int NextLeftHand(int left)
        {
            var order = new System.Collections.Generic.List<int> { ErData.SHIELD, ErData.FIST, ErData.TORCH };
            for (int i = 0; i < ErData.SHIELD; i++)
            {
                if (i != ErData.FIST && i != ErData.TORCH)
                {
                    order.Add(i);
                }
            }
            int at = Math.Max(order.IndexOf(left), 0);
            return order[(at + 1) % order.Count];
        }
    }
}
