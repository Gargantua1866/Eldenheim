namespace Eldenheim.Sim
{
    /// <summary>
    /// Eldenheim: bows and crossbows. Pressing attack draws a bow (Draw), holding it keeps aiming (Hold), letting go
    /// shoots (Shot); let go early, it shoots once the draw is done. A loaded crossbow is raised, held and shot the same
    /// way, and reloaded by its button (Reload). The shots are hits flagged as throws: the host fires the arrows.
    /// </summary>
    public partial class Player
    {
        /// <summary>The crossbow in that hand has a bolt in it. The host carries it over weapon changes.</summary>
        public bool LoadedRight, LoadedLeft;
        /// <summary>Seconds a reload takes, by the weapon and the skill with it. The host sets them.</summary>
        public float ReloadRight = 3.5f, ReloadLeft = 3.5f;
        /// <summary>The shot under way was asked for with the heavy button: the next kind of arrow.</summary>
        public bool AltAmmo;
        /// <summary>Set by the host: frames a draw runs per frame of time (a long, steadied draw's: slower).</summary>
        public float DrawPace = 1f;
        /// <summary>Eldenheim: how fast the host has weapon attacks play (other mods' attack speed), 1 as Elden Ring's.</summary>
        public float AttackPace = 1f;
        /// <summary>How fast sorceries are cast, of their own speed (Azur's Glintstone Staff).</summary>
        public float SorceryPace = 1f;

        /// <summary>The frames the attack under way moves on in a tick, at this frame.</summary>
        private float Step(ActionDef def, float frame) => Consts.DF * def.SpeedAt(frame) * RangedRate(this, Act);
        /// <summary>Set by the host: this shot goes up in the air (Warfare's greatbows' rain), with Rain of Arrows' clip.</summary>
        public bool Lobs;
        /// <summary>Set by the host: this shot is a fan of arrows (Warfare's bows' Multi-Shot), with Fan Shot's clip.</summary>
        public bool Fans;
        /// <summary>Set by the host while a charge of its own fills (0..1): the held heavy's charge goes with it. Null: Elden Ring's.</summary>
        public float? ChargeShare;
        private const float Full = 0.999f;
        private bool _skillHeld;

        private static int CategoryOf(int weapon) => weapon >= 0 && weapon < ErData.Weapons.Length ? ErData.Weapons[weapon].Category : 0;

        public static bool IsBow(int weapon) => CategoryOf(weapon) == 44 || CategoryOf(weapon) == 45 || CategoryOf(weapon) == 51;
        public static bool IsGreatbow(int weapon) => CategoryOf(weapon) == 45;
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

        /// <summary>A bow's or crossbow's act: its own, or a skill that shoots (those are stances; the body's own, as Kick, aren't).</summary>
        public static bool IsRangedAct(ActionId id) =>
            id.IsAttack && IsRanged(id.A) && ChainPart(id) == 0 && id.Kind != AttackKind.SkillRelease && id.Kind != AttackKind.SkillReleaseWeak;

        /// <summary>An act that looks where it shoots: every one of a bow or crossbow but the reload.</summary>
        public static bool Aims(ActionId id) => IsRangedAct(id) && !IsReload(id.Kind);

        /// <summary>The string is drawn or being drawn (with a skill too).</summary>
        public static bool Drawing(ActionId id) => IsRangedAct(id) && IsBow(id.A) && (IsDraw(id.Kind) || IsHold(id.Kind) || InStance(id));

        /// <summary>The frame of a reload the bolt is in by: where moving ends it.</summary>
        public static float ReloadedAt(ActionId id) => id.Def().CancelMove;

        /// <summary>How far a reload is (0..1); null when none is under way.</summary>
        public float? Reloading() =>
            State == StateKind.Act && IsRangedAct(Act.Id) && IsReload(Act.Id.Kind) && Act.F < ReloadedAt(Act.Id) ? Act.F / ReloadedAt(Act.Id) : (float?)null;

        /// <summary>The frame Through and Through's and Igon's Drake Hunt's shot is fully drawn at, where their stance holds it.</summary>
        public const float FullyDrawn = 50f;

        /// <summary>The skills whose stance, standing still, is the whole draw (ErData gives its loop the shot's clip): light or heavy looses it.</summary>
        public static bool StanceDraws(int skill) =>
            skill >= 0 && skill < ErData.Skills.Length && (ErData.Skills[skill].Name == "Through and Through" || ErData.Skills[skill].Name == "Igon's Drake Hunt");

        /// <summary>The act is such a stance's draw.</summary>
        public static bool StanceDraw(ActionId id) => id.Kind == AttackKind.SkillLoop && StanceDraws(id.Skill);

        /// <summary>The bow skills held with no arrow on the string yet (all but those whose stance draws): light or heavy draws, then shoots.</summary>
        public static bool DrawsLate(ActionId id) =>
            id.Skill >= 0 && IsRangedAct(id) && IsBow(id.A) && !StanceDraws(id.Skill);

        /// <summary>Frames an act's clip runs per frame of time: a reload's, for it to take its seconds; none while a drawn skill is held.</summary>
        public static float RangedRate(Player p, Act a)
        {
            if (StanceDraw(a.Id) && a.F >= FullyDrawn)
            {
                return 0f;
            }
            if (IsCast(a.Id))
            {
                // (Not one held on: its turns are its own.)
                return a.Id.C != Held && Spells.Get(p.Casting)?.Sorcery == true ? p.SorceryPace : 1f;
            }
            if (!IsRangedAct(a.Id))
            {
                return a.Id.IsAttack && !IsSkill(a.Id) ? p.AttackPace : 1f;
            }
            if (!IsReload(a.Id.Kind))
            {
                return IsDraw(a.Id.Kind) ? p.DrawPace : 1f;
            }
            return a.F >= ReloadedAt(a.Id) ? 1f : 30f / Consts.ANIM_FPS / F.Max(p.LeftShoots(a.Id) ? p.ReloadLeft : p.ReloadRight, 0.1f) / ReloadShare(a.Id.A);
        }

        /// <summary>How long a crossbow takes to reload, of the Arbalest's time (the Spread Crossbow's is Elden Ring's, 39 frames to 30).</summary>
        private static float ReloadShare(int weapon) =>
            ErData.Weapons[weapon].Name == "Pulley Crossbow" ? 1.15f : ErData.Weapons[weapon].Name == "Spread Crossbow" ? 1.3f : 1f;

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

        /// <summary>Set by the host: the guard button guards with a bow or crossbow too, instead of aiming.</summary>
        public bool RangedGuards;

        /// <summary>With a bow, or a crossbow and nothing else to guard with, the guard button aims.</summary>
        public bool AimsWithGuard() => !RangedGuards && RangedAlone();

        /// <summary>Guarding with a bow or crossbow (RangedGuards), a blocked hit's recoil too.</summary>
        public bool GuardsRanged() => RangedGuards && RangedAlone() && (Guarding || State == StateKind.Act && Act.Id == ActionId.GuardHit);

        private bool RangedAlone() => Grip != Grip.OneHand ? IsRanged(Moveset().Weapon) : IsCrossbow(Weapon) && Left == ErData.FIST;

        /// <summary>Walked through, slowly: aiming, shooting and reloading, but for the greatbow.</summary>
        private static bool WalksAiming(ActionId id) =>
            IsRangedAct(id) && (IsDraw(id.Kind) || IsHold(id.Kind) || IsShot(id.Kind) || IsReload(id.Kind)) && !IsGreatbow(id.A);

        /// <summary>Upright with a bow or crossbow up, where the walk's legs are the host's own. (Crouched, or reloading: Elden Ring's walk.)</summary>
        public static bool WalksAimed(Player p) => p.State == StateKind.Act && IsRangedAct(p.Act.Id) && Walks(p.Act.Id) && !IsLow(p.Act.Id.Kind) && !IsReload(p.Act.Id.Kind);

        /// <summary>Set by the host: how fast one walks with a bow or crossbow up, standing and crouched (m/s); 0: Elden Ring's slow walk.</summary>
        public float AimWalk, AimWalkLow;

        /// <summary>Walked at the host's speed: aiming, shooting and reloading.</summary>
        private bool PacesAiming(ActionId id) => AimWalk > 0f && WalksAiming(id);

        private Vec3 AimPace(ActionId id, Input inp, bool hasWish, Vec3 wish)
        {
            float pace = IsLow(id.Kind) ? AimWalkLow : AimWalk;
            Vec3 goal = hasWish ? wish * (F.Max(inp.Tilt(), 0.5f) * (inp.Walk ? F.Min(pace, ErData.WALK_SPEED) : pace)) : Vec3.Zero, by = goal - StanceWalk;
            float most = (goal.Length() > StanceWalk.Length() ? Consts.ACCEL : Consts.DECEL) * Consts.DT;
            return by.Length() <= most ? goal : StanceWalk + by * (most / by.Length());
        }

        /// <summary>Set by the host: that hand's crossbow reloads by itself when it is empty (it has bolts).</summary>
        public bool AutoReloadRight, AutoReloadLeft;

        /// <summary>The reload a crossbow starts by itself, unless something else is wanted.</summary>
        private bool AutoReloads(Input inp, out ActionId reload)
        {
            reload = default;
            if (!(AutoReloadRight || AutoReloadLeft) || Buffer != null || Stamina <= 0f || Sprinting || inp.Guard.Held && LeftButtonDoes() == LeftButton.Guard || inp.Dodge.Held || inp.Skill.Held || SkillFromLeft)
            {
                return false;
            }
            ActionId? next = null;
            if (Grip == Grip.OneHand)
            {
                next = AutoReloadRight && IsCrossbow(Weapon) && !LoadedRight ? RangedPick(false, AttackKind.Reload, AttackKind.ReloadLow)
                    : AutoReloadLeft && IsCrossbow(Left) && !LoadedLeft ? RangedPick(true, AttackKind.ReloadLeft, AttackKind.ReloadLeftLow) : null;
            }
            else if (IsCrossbow(Moveset().Weapon) && (Grip == Grip.TwoHandLeft ? AutoReloadLeft && !LoadedLeft : AutoReloadRight && !LoadedRight))
            {
                next = RangedPick(false, AttackKind.Reload, AttackKind.ReloadLow);
            }
            reload = next ?? default;
            return next.HasValue;
        }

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
            if ((Buffer == Req.Light || Buffer == Req.Heavy) && IsBow(a.Id.A) && (IsDraw(k) || IsHold(k)
                // A greatbow's shot is slow: pressed long before it is done, and let go, isn't a wish for another.
                || IsGreatbow(a.Id.A) && !ShootsOn() && (IsShot(k) || k >= AttackKind.SkillLight && k <= AttackKind.SkillHeavyWeak)
                    && a.F < def.CancelLight - 10f && !(Buffer == Req.Light ? inp.Light.Held : inp.Heavy.Held)))
            {
                // (Pressed again while the arrow is being drawn: this shot is already on its way.)
                Buffer = null;
            }
            if (IsDraw(k) || IsHold(k))
            {
                bool its = IsLeftRanged(k);
                bool held = its ? inp.Guard.Held : AltAmmo ? inp.Heavy.Held : inp.Light.Held;
                if (IsDraw(k) ? a.F >= def.Total : !held)
                {
                    if (!GoOn(ActionId.Attack(a.Id.Moveset, held
                        ? its ? (low ? AttackKind.HoldLeftLow : AttackKind.HoldLeft) : low ? AttackKind.HoldLow : AttackKind.Hold
                        : its ? (low ? AttackKind.ShotLeftLow : AttackKind.ShotLeft) : low ? AttackKind.ShotLow : AttackKind.Shot)))
                    {
                        State = StateKind.Ground;
                    }
                    return true;
                }
                if (IsHold(k) && a.F >= def.Total)
                {
                    a.F -= def.Total;
                }
                return false;
            }
            bool left = LeftShoots(a.Id);
            if (IsShot(k) && IsCrossbow(a.Id.A) && a.F >= def.CancelLight && AutoReloads(inp, out ActionId reload))
            {
                AltAmmo = false;
                return GoOn(reload);
            }
            if (IsReload(k))
            {
                if ((AutoReloadRight || AutoReloadLeft) && _stepWish.HasValue && inp.Dodge.Held && _dodgeHold >= Consts.SPRINT_HOLD_FRAMES)
                {
                    // (Nobody asked for it: running off comes first.)
                    State = StateKind.Ground;
                    return true;
                }
                if (a.F < ReloadedAt(a.Id) - 10f && (Buffer == Req.Left ? IsLeftRanged(k) : !IsLeftRanged(k) && (Buffer == Req.Light || Buffer == Req.Heavy)))
                {
                    // Pressed long before the bolt is in: not remembered until then.
                    Buffer = null;
                }
                return false;
            }
            bool shoots = Buffer == Req.Light || Buffer == Req.Heavy;
            if (StanceDraws(a.Id.Skill) && InStance(a.Id))
            {
                // A press before it is drawn waits for it; the shot (and its cost) starts there.
                // (On its last tick: past it, the act is over and the press a plain shot's.)
                if (shoots && k == AttackKind.SkillStance && a.F >= def.Total - Consts.DF)
                {
                    return GoOn(SkillId(AttackKind.SkillLoop));
                }
                if (shoots && k == AttackKind.SkillLoop && a.F >= FullyDrawn)
                {
                    AltAmmo = Buffer == Req.Heavy;
                    Buffer = null;
                    if (SkillAct(AttackKind.SkillLight, AttackKind.SkillLightWeak) is ActionId loose && GoOn(loose))
                    {
                        Act.F = a.F;
                        return true;
                    }
                }
                return false;
            }
            bool light = k == AttackKind.SkillLight, heavy = k == AttackKind.SkillHeavy;
            // Barrage and Rancor Shot shoot on while the button is held (paid for: not their plain shots without the adrenaline).
            if ((light && inp.Light.Held || heavy && inp.Heavy.Held) && Buffer == null && a.F >= def.CancelLight && a.Id.Skill == Skill && ShootsOn()
                && SkillAct(k, light ? AttackKind.SkillLightWeak : AttackKind.SkillHeavyWeak) is ActionId on && on == a.Id && GoOn(on))
            {
                return true;
            }
            // A skill's shot with the skill still held goes back to its stance.
            if (a.Id.Skill == Skill && Skill >= 0 && _skillHeld && (Buffer == null || shoots && StanceDraws(Skill)) && a.F >= def.CancelLight && HasSkill(AttackKind.SkillLoop)
                && (light || heavy || k == AttackKind.SkillLightWeak || k == AttackKind.SkillHeavyWeak)
                && !IsCrossbow(a.Id.A))
            {
                return GoOn(SkillId(AttackKind.SkillLoop));
            }
            return false;
        }

        private bool ShootsOn() => Skill >= 0 && (ErData.Skills[Skill].Name == "Barrage" || ErData.Skills[Skill].Name == "Rancor Shot");

        /// <summary>Goes on to an act; false: the host wouldn't have it (out of arrows).</summary>
        private bool GoOn(ActionId id)
        {
            Start(id);
            return Act.Id == id && Act.F == 0f;
        }

        /// <summary>A bow skill's shot again, straight from the last (Barrage), while the skill is held.</summary>
        private ActionId? SkillShotAgain(ActionId from, AttackKind full, AttackKind weak) =>
            IsRangedAct(from) && IsBow(from.A) && from.Skill == Skill && Skill >= 0 && _skillHeld && from.Kind >= AttackKind.SkillLight && from.Kind <= AttackKind.SkillHeavyWeak
                ? SkillAct(full, weak) : null;

        /// <summary>When a button may cut into a stance that draws (its shots: RangedAct) or a reload: the other hand's, and what moves away, at once; its own once the bolt is in.</summary>
        private float RangedOpens(Act a, Req req, float opens)
        {
            ActionId id = a.Id;
            if (StanceDraws(id.Skill) && InStance(id) && (req == Req.Light || req == Req.Heavy))
            {
                return float.MaxValue;
            }
            if (!IsRangedAct(id) || !IsReload(id.Kind))
            {
                return opens;
            }
            bool own = IsLeftRanged(id.Kind) ? req == Req.Left : req == Req.Light || req == Req.Heavy;
            return own ? ReloadedAt(id) : 0f;
        }
    }
}
