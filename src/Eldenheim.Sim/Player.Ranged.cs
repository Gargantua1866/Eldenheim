namespace Eldenheim.Sim
{
    /// <summary>
    /// Eldenheim: bows and crossbows. Pressing attack draws a bow (Draw), holding it keeps aiming (Hold), letting go
    /// shoots (Shot); let go early, it shoots once the draw is done. A loaded crossbow is raised, held and shot the same
    /// way, and reloaded after each shot (Reload). The shots are hits flagged as throws: the host fires the arrows.
    /// </summary>
    public partial class Player
    {
        /// <summary>The crossbow in that hand has a bolt in it. The host carries it over weapon changes.</summary>
        public bool LoadedRight, LoadedLeft;
        /// <summary>Seconds a reload takes, by the weapon and the skill with it. The host sets them.</summary>
        public float ReloadRight = 3.5f, ReloadLeft = 3.5f;
        /// <summary>The shot under way was asked for with the heavy button: the next kind of arrow.</summary>
        public bool AltAmmo;
        /// <summary>Seconds it stands idle before an unloaded crossbow is reloaded by itself.</summary>
        public const float AutoReloadAfter = 0.25f;
        private float _idle;
        private bool _skillHeld;

        private static int CategoryOf(int weapon) => weapon >= 0 && weapon < ErData.Weapons.Length ? ErData.Weapons[weapon].Category : 0;

        public static bool IsBow(int weapon) => CategoryOf(weapon) == 44 || CategoryOf(weapon) == 45 || CategoryOf(weapon) == 51;
        public static bool IsCrossbow(int weapon) => CategoryOf(weapon) == 46 || CategoryOf(weapon) == 52;
        public static bool IsRanged(int weapon) => IsBow(weapon) || IsCrossbow(weapon);

        /// <summary>The left hand's own shot or reload.</summary>
        public static bool IsLeftRanged(AttackKind k) => k >= AttackKind.ShotLeft && k <= AttackKind.HoldLeftLow;

        public static bool IsReload(AttackKind k) =>
            k == AttackKind.Reload || k == AttackKind.ReloadLow || k == AttackKind.ReloadLeft || k == AttackKind.ReloadLeftLow;

        public static bool IsDraw(AttackKind k) => k == AttackKind.Draw || k == AttackKind.DrawLow || k == AttackKind.DrawLeft || k == AttackKind.DrawLeftLow;
        public static bool IsHold(AttackKind k) => k == AttackKind.Hold || k == AttackKind.HoldLow || k == AttackKind.HoldLeft || k == AttackKind.HoldLeftLow;

        /// <summary>A shot of a bow or crossbow from the ground, standing still (not the roll's or the jump's).</summary>
        public static bool IsShot(AttackKind k) =>
            k == AttackKind.Shot || k == AttackKind.ShotLow || k == AttackKind.ShotLeft || k == AttackKind.ShotLeftLow;

        private static bool IsLow(AttackKind k) =>
            k == AttackKind.DrawLow || k == AttackKind.HoldLow || k == AttackKind.ShotLow || k == AttackKind.ReloadLow
            || k == AttackKind.ShotLeftLow || k == AttackKind.ReloadLeftLow || k == AttackKind.DrawLeftLow || k == AttackKind.HoldLeftLow;

        public static bool IsLowRanged(ActionId id) => id.IsAttack && IsLow(id.Kind);

        /// <summary>A bow's or crossbow's act.</summary>
        public static bool IsRangedAct(ActionId id) => id.IsAttack && IsRanged(id.A);

        /// <summary>An act that looks where it shoots: every one of a bow or crossbow but the reload.</summary>
        public static bool Aims(ActionId id) => IsRangedAct(id) && !IsReload(id.Kind);

        /// <summary>The string is drawn or being drawn (with a skill too).</summary>
        public static bool Drawing(ActionId id) => IsRangedAct(id) && IsBow(id.A) && (IsDraw(id.Kind) || IsHold(id.Kind) || InStance(id));

        private static bool Ballista(ActionId id) => CategoryOf(id.A) == 52 && id.Moveset.TwoHand;

        /// <summary>The frames a weapon is drawn or raised in. The ballista's clip first lifts it over the head: only its way down onto the aim.</summary>
        public static (float From, float Drawn) DrawSpan(ActionId id) => Ballista(id) ? (26f, 40f) : (0f, id.Def().Total);

        /// <summary>The frames of a reload: where it starts and where the bolt is in. The ballista's is the rest of its shot's clip.</summary>
        public static (float From, float Loaded) ReloadSpan(ActionId id) =>
            Ballista(id) ? (8f, 90f) : (0f, 30f);

        /// <summary>Frames a reload's clip runs per frame of time, for it to take that many seconds.</summary>
        public static float ReloadRate(Player p, Act a)
        {
            if (!IsRangedAct(a.Id) || !IsReload(a.Id.Kind))
            {
                return 1f;
            }
            (float from, float loaded) = ReloadSpan(a.Id);
            return a.F >= loaded ? 1f : (loaded - from) / Consts.ANIM_FPS / F.Max(p.LeftShoots(a.Id) ? p.ReloadLeft : p.ReloadRight, 0.1f);
        }

        /// <summary>The left hand's weapon is what this act uses: its own shot, or held in both hands.</summary>
        public bool LeftShoots(ActionId id) => IsLeftRanged(id.Kind) || Grip == Grip.TwoHandLeft;

        private bool Loaded(bool left) => left ? LoadedLeft : LoadedRight;

        public void SetLoaded(bool left, bool loaded)
        {
            if (left)
            {
                LoadedLeft = loaded;
            }
            else
            {
                LoadedRight = loaded;
            }
        }

        /// <summary>With a bow, or a crossbow and nothing else to guard with, the guard button aims.</summary>
        public bool AimsWithGuard() => Grip != Grip.OneHand ? IsRanged(Moveset().Weapon) : IsCrossbow(Weapon) && Left == ErData.FIST;

        /// <summary>Walked through, slowly: aiming and reloading, but for the two heavy ones (greatbow, ballista).</summary>
        private static bool WalksAiming(ActionId id) =>
            IsRangedAct(id) && (IsDraw(id.Kind) || IsHold(id.Kind) || IsReload(id.Kind)) && CategoryOf(id.A) != 45
            && !Ballista(id);

        private ActionId? RangedPick(bool left, AttackKind kind, AttackKind low)
        {
            var m = left ? new Moveset(Left, false) : Moveset();
            return Crouching && m.Has(low) ? ActionId.Attack(m, low) : m.Has(kind) ? ActionId.Attack(m, kind) : (ActionId?)null;
        }

        /// <summary>Whether that button is a bow's or crossbow's, and what it does now, going on from an act (null: from standing).</summary>
        private bool RangedStart(Req req, ActionId? from, out ActionId? next)
        {
            next = null;
            bool left = req == Req.Left;
            if (left ? Grip != Grip.OneHand || !IsCrossbow(Left) : !IsRanged(Moveset().Weapon))
            {
                return false;
            }
            if (SkillFromLeft && !left)
            {
                return false;
            }
            AltAmmo = req == Req.Heavy;
            if (left || IsCrossbow(Moveset().Weapon))
            {
                next = Loaded(left || Grip == Grip.TwoHandLeft)
                    ? RangedPick(left, left ? AttackKind.DrawLeft : AttackKind.Draw, left ? AttackKind.DrawLeftLow : AttackKind.DrawLow)
                    : RangedPick(left, left ? AttackKind.ReloadLeft : AttackKind.Reload, left ? AttackKind.ReloadLeftLow : AttackKind.ReloadLow);
                return true;
            }
            Moveset m = Moveset();
            bool rolled = from is ActionId r && (r.IsRollLike || r.Tag == ActionTag.Backstep);
            bool ran = from == null ? Sprinting : from.Value.Tag == ActionTag.SprintStop;
            next = rolled && m.Has(AttackKind.RollAttack) ? ActionId.Attack(m, AttackKind.RollAttack)
                : ran && m.Has(AttackKind.RunLight) ? ActionId.Attack(m, AttackKind.RunLight)
                : RangedPick(false, AttackKind.Draw, AttackKind.DrawLow);
            return true;
        }

        /// <summary>The step of a bow's or crossbow's act before its frame advances; true: it went on to another act.</summary>
        private bool RangedAct(ref Act a, ActionDef def, Input inp)
        {
            AttackKind k = a.Id.Kind;
            bool low = IsLow(k);
            if (IsDraw(k) || IsHold(k))
            {
                bool its = IsLeftRanged(k);
                bool held = its ? inp.Guard.Held : AltAmmo ? inp.Heavy.Held : inp.Light.Held;
                if (IsDraw(k))
                {
                    a.F = F.Max(a.F, DrawSpan(a.Id).From);
                }
                if (IsDraw(k) ? a.F >= DrawSpan(a.Id).Drawn : !held)
                {
                    Start(ActionId.Attack(a.Id.Moveset, held
                        ? its ? (low ? AttackKind.HoldLeftLow : AttackKind.HoldLeft) : low ? AttackKind.HoldLow : AttackKind.Hold
                        : its ? (low ? AttackKind.ShotLeftLow : AttackKind.ShotLeft) : low ? AttackKind.ShotLow : AttackKind.Shot));
                    return true;
                }
                if (IsHold(k) && a.F >= def.Total)
                {
                    a.F -= def.Total;
                }
                return false;
            }
            bool left = LeftShoots(a.Id);
            if (IsReload(k))
            {
                float loaded = ReloadSpan(a.Id).Loaded;
                if (a.F >= loaded)
                {
                    SetLoaded(left, true);
                }
                else if (a.F < loaded - 10f && (Buffer == Req.Left ? IsLeftRanged(k) : !IsLeftRanged(k) && (Buffer == Req.Light || Buffer == Req.Heavy)))
                {
                    // Pressed long before the bolt is in: not remembered until then.
                    Buffer = null;
                }
                return false;
            }
            if (IsCrossbow(a.Id.A) && IsShot(k) && !Loaded(left))
            {
                AttackKind reload = IsLeftRanged(k) ? (low ? AttackKind.ReloadLeftLow : AttackKind.ReloadLeft) : low ? AttackKind.ReloadLow : AttackKind.Reload;
                ActionId id = ActionId.Attack(a.Id.Moveset, reload);
                float at = ReloadSpan(id).From;
                if (a.F >= F.Max(at, at > 0f ? 0f : def.CancelLight) && (Buffer == null || Buffer == Req.Light || Buffer == Req.Heavy))
                {
                    StartReload(id);
                    return true;
                }
            }
            // A skill's shot with the skill still held goes back to its stance.
            if (a.Id.Skill == Skill && Skill >= 0 && _skillHeld && Buffer == null && a.F >= def.CancelLight && HasSkill(AttackKind.SkillLoop)
                && (k == AttackKind.SkillLight || k == AttackKind.SkillLightWeak || k == AttackKind.SkillHeavy || k == AttackKind.SkillHeavyWeak)
                && !IsCrossbow(a.Id.A))
            {
                Start(SkillId(AttackKind.SkillLoop));
                return true;
            }
            return false;
        }

        /// <summary>A bow skill's shot again, straight from the last (Barrage), while the skill is held.</summary>
        private ActionId? SkillShotAgain(ActionId from, AttackKind full, AttackKind weak) =>
            IsRangedAct(from) && IsBow(from.A) && from.Skill == Skill && Skill >= 0 && _skillHeld && from.Kind >= AttackKind.SkillLight && from.Kind <= AttackKind.SkillHeavyWeak
                ? SkillAct(full, weak) : null;

        private void StartReload(ActionId id)
        {
            Start(id);
            if (State == StateKind.Act && Act.Id == id)
            {
                Act.F = ReloadSpan(id).From;
            }
        }

        /// <summary>When a button may cut into a reload: the other hand's, and what moves away, at once; its own once the bolt is in.</summary>
        private float ReloadOpens(ActionId id, Req req, float opens)
        {
            if (!IsRangedAct(id) || !IsReload(id.Kind))
            {
                return opens;
            }
            bool own = IsLeftRanged(id.Kind) ? req == Req.Left : req == Req.Light || req == Req.Heavy;
            return own ? ReloadSpan(id).Loaded : 0f;
        }

        /// <summary>Standing idle with an unloaded crossbow in hand: reloads it.</summary>
        private void AutoReload(bool idle)
        {
            _idle = idle && SwapState == null && Buffer == null && !Guarding ? _idle + Consts.DT : 0f;
            if (_idle < AutoReloadAfter)
            {
                return;
            }
            bool right = IsCrossbow(Moveset().Weapon) && !Loaded(Grip == Grip.TwoHandLeft);
            bool left = Grip == Grip.OneHand && IsCrossbow(Left) && !LoadedLeft;
            if ((right || left) && RangedPick(!right, right ? AttackKind.Reload : AttackKind.ReloadLeft, right ? AttackKind.ReloadLow : AttackKind.ReloadLeftLow) is ActionId id)
            {
                _idle = 0f;
                StartReload(id);
            }
        }
    }
}
