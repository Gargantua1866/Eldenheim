using System;

namespace Eldenheim.Sim
{
    // Eldenheim: spells, by the game's own rules (its action script, c0000.hks: ExecMagic and the Magic… functions).
    public partial class Player
    {
        // A cast's parts (SpellFiles.Parts in Eldenheim.Maker).
        public const byte Launch = 0, Fire = 10, Tap = 11, Held = 12, AfterRight = 13, AfterLeft = 14, HeldEnd = 21, AfterSprint = 40, AfterRoll = 45, AfterBackstep = 50,
            FireInAir = 60, QuickUp = 70, QuickOn = 71, QuickFall = 73, QuickLand = 74, QuickLanded = 75, RollAway = 90, Low = 100;

        /// <summary>Whether the right and the left weapon is a staff or a seal: its buttons cast.</summary>
        public bool CastsRight, CastsLeft;
        /// <summary>The spell picked (the light button's, and the guard's for the left hand) and the first of the order (the heavy's); 0 none.</summary>
        public int Spell, FirstSpell;
        /// <summary>Asked of a spell and the hand (left: true) before it starts, and (the last: true) before its stronger version or another turn of one held on.</summary>
        public Func<int, bool, bool, bool> CanCast;
        /// <summary>The spell being cast, or the last one.</summary>
        public int Casting;
        private Req _castWith;
        /// <summary>Which cast this is, of those that wear the catalyst: all of a rapid spell's that go on from one another are one.</summary>
        private int _castNo, _woreFor;

        /// <summary>Asked as a cast takes its price: whether that wears the catalyst. Once for each, however long it is held on and however often it is paid for.</summary>
        public bool WearsNow()
        {
            if (_woreFor == _castNo || !IsCast(Act.Id) || IsUse(Act.Id))
            {
                return false;
            }
            _woreFor = _castNo;
            return true;
        }

        /// <summary>Held on, or its button tapped as fast (Divine Bird Feathers; Surge, O Flame!): from its tap the next may follow almost at once, by the game's motion. The others' next is a cast of its own.</summary>
        public static bool IsRapid(Spell spell)
        {
            const float atOnce = 5f;
            for (int hand = 0; hand < 3; hand++)
            {
                if (ErData.Action(Spells.CastId(spell.Motion, hand, Held)) != null && Spells.Cast(Spells.CastId(spell.Motion, hand, Tap)) is CastInfo tap && tap.Again <= atOnce)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsCast(ActionId id) => id.Tag == ActionTag.Cast;
        public static bool IsFailedCast(ActionId id) => IsCast(id) && id.A == Spells.CantCast;
        /// <summary>The Starlight Shards being used.</summary>
        public static bool IsUse(ActionId id) => IsCast(id) && id.A == Spells.Uses;
        /// <summary>One of Loretta's bows, being drawn, held, or let go: till its arrows are off (frame 12 of either end).</summary>
        public bool DrawsSpellBow => IsSpellBow(Casting) && IsCast(Act.Id) && (Act.Id.C != Tap && Act.Id.C != HeldEnd || Act.F < 12f);

        public static bool IsSpellBow(int spell) => spell == 4380 || spell == 4381;

        /// <summary>
        /// How far (degrees) they are aimed to either side of where the body stood once the bow was drawn, and up or down: Elden Ring's, by which its
        /// upper body turns there (event 700 of the cast's motions, a405).
        /// </summary>
        public const float BowAside = 45f, BowUp = 60f;
        /// <summary>Crystal Torrent, and how far it is swept to either side: Elden Ring's in both hands (a407; in one it has none), as long as it is held.</summary>
        private const int Torrent = 4520;
        public const float TorrentAside = 55f;

        /// <summary>How far (degrees) a cast may turn from where the body stood, from the frame on that its own motion turns it no more; null: as its motion does.</summary>
        private float? AimLimit(Act a)
        {
            if (Casting == Torrent && IsCast(a.Id))
            {
                return (a.Id.C == Launch ? a.F >= 43f : a.Id.C != Tap || a.F < 26f) ? TorrentAside : (float?)null;
            }
            return DrawsSpellBow && (a.Id.C != Launch || a.F >= 50f) ? BowAside : (float?)null;
        }

        private float _bowFrom, _bowLook;

        /// <summary>
        /// Where the body turns to for a look that way: no further than the bow (or Crystal Torrent) goes. Past that it stays at the side it went out on till the look is within
        /// reach again (else, looked behind, it would swing from one side to the other).
        /// </summary>
        private float BowYaw(float look, float aside)
        {
            float off = SimMath.AngleDiff(_bowFrom, look), most = F.ToRadians(aside);
            _bowLook = F.Abs(off) <= most ? off : _bowLook + SimMath.AngleDiff(_bowFrom + _bowLook, look);
            return _bowFrom + F.Clamp(_bowLook, -most, most);
        }

        /// <summary>A way for its arrows: to the side no further than the bow goes, else as the body stands; nor further up or down.</summary>
        public Vec3 BowWay(Vec3 way)
        {
            float yaw = SimMath.YawOf(way), flat = new Vec3(way.X, 0f, way.Z).Length(), high = flat * F.Sin(F.ToRadians(BowUp)) / F.Cos(F.ToRadians(BowUp));
            yaw = F.Abs(SimMath.AngleDiff(_bowFrom, yaw)) <= F.ToRadians(BowAside) ? yaw : Yaw;
            return new Vec3(F.Sin(yaw) * flat, F.Clamp(way.Y, -high, high), F.Cos(yaw) * flat);
        }

        /// <summary>Attacks and spells: what is aimed.</summary>
        private static bool Strikes(ActionId id) => id.IsAttack || IsCast(id) && !IsUse(id);

        /// <summary>The left hand's catalyst casts it.</summary>
        public bool CastsWithLeft => IsCast(Act.Id) && (Act.Id.B == 1 || Act.Id.B == 2 && Grip == Grip.TwoHandLeft);

        /// <summary>Whether the button casts, with what is held as it is. (With no spells equipped it strikes with the staff or the seal.)</summary>
        private bool Casts(Req req)
        {
            if (Spell == 0 && FirstSpell == 0)
            {
                return false;
            }
            switch (Grip)
            {
                case Grip.OneHand: return req == Req.Left ? CastsLeft : (req == Req.Light || req == Req.Heavy) && CastsRight;
                case Grip.TwoHandRight: return CastsRight && (req == Req.Light || req == Req.Heavy);
                default: return CastsLeft && (req == Req.Light || req == Req.Heavy);
            }
        }

        /// <summary>A part of a motion as it can be cast with this hand (both hands' is the right one's where it has none of its own), or null.</summary>
        private static ActionId? Part(byte motion, int hand, int part)
        {
            foreach (int h in hand == 2 ? new[] { 2, 0 } : new[] { hand })
            {
                ActionId id = Spells.CastId(motion, h, part);
                if (ErData.Action(id) != null)
                {
                    return id;
                }
            }
            return null;
        }

        /// <summary>Starts the button's spell, or the gesture of one that can't be cast. False: there is no spell.</summary>
        private bool StartCast(Req req, ActionId? from, float f)
        {
            int id = req == Req.Heavy ? FirstSpell : Spell;
            if (!(Spells.Get(id) is Spell spell))
            {
                return false;
            }
            int hand = Grip == Grip.OneHand ? req == Req.Left ? 1 : 0 : 2;
            bool left = hand == 1 || Grip == Grip.TwoHandLeft;
            ActionId? next = null;
            if ((CanCast == null || CanCast(id, left, false)) && (Part(spell.Motion, hand, Launch) ?? Part(spell.Motion, hand, Fire)) is ActionId plain)
            {
                next = plain;
                if (from is ActionId last)
                {
                    int again = IsCast(last) && Casting == id && last.A == spell.Motion && ErData.Action(last) is ActionDef def ? def.LightAt(f) : 0;
                    int quick = last.IsRollLike ? AfterRoll : last.Tag == ActionTag.Backstep ? AfterBackstep : last.IsAttack ? LastSwing(last) ? AfterLeft : AfterRight : -1;
                    next = again > 0 ? Part(spell.Motion, hand, again * 10) ?? next : quick >= 0 ? Part(spell.Motion, hand, quick) ?? next : next;
                }
                else if (Sprinting)
                {
                    next = Part(spell.Motion, hand, AfterSprint) ?? next;
                }
                else if (Crouching)
                {
                    next = Part(spell.Motion, hand, Low) ?? next;
                }
            }
            if (next is ActionId to && !(from is ActionId was && IsCast(was) && Casting == id && was.A == to.A && was.B == to.B && IsRapid(spell)))
            {
                _castNo++;
            }
            bool low = Crouching && next is ActionId n && n.C >= Low;
            Start(next ?? Spells.CastId(Spells.CantCast, hand, 0));
            Crouching = low;
            Casting = id;
            _castWith = req;
            return true;
        }

        /// <summary>Begins to use the Starlight Shards. False: not now, it is doing something else (or there is no such motion).</summary>
        public bool UseShards()
        {
            ActionId use = Spells.CastId(Spells.Uses, 0, 0);
            if (State != StateKind.Ground || SwapBusy() || ErData.Action(use) == null)
            {
                return false;
            }
            Start(use);
            Casting = Spells.Shards;
            return true;
        }

        /// <summary>An attack that ended on the left: every second one of a chain.</summary>
        private static bool LastSwing(ActionId attack) => attack.Kind == AttackKind.Light2 || attack.Kind == AttackKind.Light4 || attack.Kind == AttackKind.Heavy2;

        /// <summary>Goes on to another part of the cast.</summary>
        private bool GoOn(int part)
        {
            if (!(Part(Act.Id.A, Act.Id.B, part) is ActionId next))
            {
                return false;
            }
            bool low = Crouching;
            Start(next);
            Crouching = low && part >= Low;
            return true;
        }

        private bool CastHeld(Input inp) => _castWith == Req.Heavy ? inp.Heavy.Held : _castWith == Req.Left ? inp.Guard.Held : inp.Light.Held;

        /// <summary>A cast's own way on, by its button: true if it went on to another part.</summary>
        private bool CastAct(Act a, ActionDef def, Input inp)
        {
            CastInfo cast = Spells.Cast(a.Id);
            if (cast == null || a.Id.A == Spells.CantCast)
            {
                return false;
            }
            bool more = CastHeld(inp) && (CanCast == null || CanCast(Casting, CastsWithLeft, true));
            bool holds = Part(a.Id.A, a.Id.B, Held) != null;
            int part = a.Id.C;
            if (def.HasCharge && a.F >= def.ChargeFrom && a.F < def.ChargeTo && !more && GoOn(part + 1))
            {
                return true;
            }
            if (part == Held && !more)
            {
                return GoOn(HeldEnd) || GoOn(Tap);
            }
            if (a.F < cast.Next)
            {
                return false;
            }
            switch (part)
            {
                case Launch:
                    // (Miriam's Vanishing rolls the stick's way.)
                    return _stepWish is Vec3 wish && GoOn(RollAway + RollSide(wish)) || GoOn(Fire);
                case Low:
                    return GoOn(Low + Fire);
                case Fire when holds:
                    return GoOn(more ? Held : Tap);
                case Held:
                    return GoOn(Held);
                default:
                    return false;
            }
        }

        /// <summary>The stick's way from the facing: 0 forward, 1 back, 2 left, 3 right.</summary>
        private int RollSide(Vec3 wish)
        {
            float ahead = wish.Dot(Facing()), left = wish.Dot(LeftDir());
            return F.Abs(ahead) >= F.Abs(left) ? ahead >= 0f ? 0 : 1 : left > 0f ? 2 : 3;
        }

        /// <summary>Whether the legs walk on under it as it is cast.</summary>
        public static bool WalksCasting(Act a) =>
            IsCast(a.Id) && (IsFailedCast(a.Id) || Spells.Cast(a.Id) is CastInfo c && a.Id.C < FireInAir && (a.F < c.StandFrom || a.F >= c.StandTo));

        /// <summary>Walks now: a stance, or a spell that lets the legs go.</summary>
        public static bool Walking(Act a) => Walks(a.Id) || WalksCasting(a);

        // ---- in the air ----

        /// <summary>The body's own speed as a cast began in the air.</summary>
        private Vec3 _castCarry;

        /// <summary>A spell cast in the air: a dragon's breath, or a quick one; others wait for the ground.</summary>
        private bool TryAirCast(Vec3 velocity, float gravity)
        {
            if (!(Buffer is Req req) || !Casts(req) || AirAttackState.HasValue)
            {
                return false;
            }
            int id = req == Req.Heavy ? FirstSpell : Spell, hand = Grip == Grip.OneHand ? req == Req.Left ? 1 : 0 : 2;
            Buffer = null;
            if (!(Spells.Get(id) is Spell spell) || CanCast != null && !CanCast(id, hand == 1 || Grip == Grip.TwoHandLeft, false))
            {
                return false;
            }
            var flat = new Vec3(velocity.X, 0f, velocity.Z);
            if (!((Part(spell.Motion, hand, FireInAir) ?? Part(spell.Motion, hand, flat.Length() > 1f ? QuickOn : QuickUp)) is ActionId cast))
            {
                return false;
            }
            Start(cast);
            _castNo++;
            Casting = id;
            _castWith = req;
            ActFalling = true;
            _actFallVel = velocity.Y;
            _actGravity = gravity;
            _castCarry = flat;
            _castJump = null;
            return true;
        }

        /// <summary>The jump a cast began in, and how far into it: the cast rises and falls as that would have, not slower.</summary>
        private ActionDef _castJump;
        private float _castJumpAt;

        /// <summary>A tick of that jump's way; its clip over, on at the speed it ends with (as DoJump's).</summary>
        private void RiseOn()
        {
            _castJumpAt += Consts.DF;
            float y = _jumpBase + _castJump.UpAt(_castJumpAt) * JumpScale;
            _actFallVel = (y - Pos.Y) / Consts.DT;
            Pos.Y = y;
            _peak = F.Max(_peak, y);
            if (_castJumpAt >= _castJump.Total)
            {
                _actFallVel = EndSpeed(_castJump);
                _castJump = null;
            }
        }

        /// <summary>How fast a jump's clip ends. (Speed goes with the root of the height: the climb after the clip grows by JumpScale too.)</summary>
        private float EndSpeed(ActionDef jump) => (jump.Motion[jump.Motion.Length - 1][1] - jump.Motion[jump.Motion.Length - 2][1]) * Consts.ANIM_FPS * F.Sqrt(JumpScale);

        /// <summary>A quick cast comes down: before its shot, the landing that goes on with it from the same frame; after it, one that shoots no more.</summary>
        private bool LandCast(Act a)
        {
            bool shot = a.Id.C == QuickFall || Array.Exists(Spells.Cast(a.Id).Events, e => e.Type == 64 && e.From <= a.F);
            if (!GoOn(shot ? QuickLanded : QuickLand))
            {
                return false;
            }
            if (!shot)
            {
                Act.F = a.F;
            }
            return true;
        }

        /// <summary>Whether gravity leaves a cast be now: a dragon's breath in the air holds its caster there until it lets go of them.</summary>
        private static bool Hovers(Act a) => IsCast(a.Id) && a.Id.C >= FireInAir && a.Id.C < QuickUp && Spells.Cast(a.Id) is CastInfo c && a.F < (c.Hovers > 0f ? c.Hovers : a.Id.Def().CancelMove);
    }
}
