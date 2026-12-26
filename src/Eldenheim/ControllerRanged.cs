using System.Collections.Generic;
using System.Linq;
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

        // Kept by the weapon itself, with the class it was loaded as: sheathed, or put on the back for the other hand's, it stays loaded;
        // unequipped, given another class, or with no bolts left, it isn't.
        private static readonly Dictionary<ItemDrop.ItemData, string> LoadedItems = new Dictionary<ItemDrop.ItemData, string>();

        private ItemDrop.ItemData _reloads;

        private static bool IsReloading(SimPlayer p) => p.State == StateKind.Act && SimPlayer.IsRangedAct(p.Act.Id) && SimPlayer.IsReload(p.Act.Id.Kind);

        private void LoadsIn()
        {
            if (IsReloading(Sim) && _reloads != null && (Sim.LeftShoots(Sim.Act.Id) ? Left : Right) != _reloads)
            {
                // Put away meanwhile.
                Sim.State = StateKind.Ground;
            }
            foreach (ItemDrop.ItemData i in LoadedItems.Keys.ToList())
            {
                if (i != Right && i != Left && !Hands.Sheathed(_vp, i) || MovesetClass(i) != LoadedItems[i] || Combat.AmmoFor(_vp, i, false) == null)
                {
                    LoadedItems.Remove(i);
                }
            }
            // (Flare, O Serpent is the Arbalest's alone: given another class, it goes out.)
            if (_combat.CoatItem is ItemDrop.ItemData coated && IsCrossbow(coated) && MovesetClass(coated) != "Arbalest")
            {
                _combat.ClearBuffs(coated);
            }
            // (Sheathed too: its bolt is seen on the back, by others as well.)
            Sim.LoadedRight = (Right ?? Hands.Sheathed(_vp, false)) is ItemDrop.ItemData right && LoadedItems.ContainsKey(right);
            Sim.LoadedLeft = (Left ?? Hands.Sheathed(_vp, true)) is ItemDrop.ItemData left && LoadedItems.ContainsKey(left);
            Sim.ReloadRight = IsCrossbow(Right) ? Right.GetWeaponLoadingTime() : 1f;
            Sim.ReloadLeft = IsCrossbow(Left) ? Left.GetWeaponLoadingTime() : 1f;
            // (Only with bolts for it: asked for without, it says so each time.)
            bool Reloads(ItemDrop.ItemData i) => Settings.AutoReload.Value && !Picking && IsCrossbow(i) && Combat.AmmoFor(_vp, i, false) != null;
            Sim.AutoReloadRight = Reloads(Right);
            Sim.AutoReloadLeft = Reloads(Left);
        }

        private void LoadsOut()
        {
            Store(Right, Sim.LoadedRight);
            Store(Left, Sim.LoadedLeft);
            _reloads = null;
            if (IsReloading(Sim))
            {
                ItemDrop.ItemData item = _reloads = Sim.LeftShoots(Sim.Act.Id) ? Left : Right;
                if (item != null && Sim.Act.F < SimPlayer.ReloadedAt(Sim.Act.Id))
                {
                    _vp.UseStamina(item.m_shared.m_attack.m_reloadStaminaDrain * Consts.DT);
                }
            }
        }

        /// <summary>The crossbow being reloaded and how far (0..1).</summary>
        public bool Reloading(out string name, out float progress)
        {
            float? at = Sim?.Reloading();
            progress = at ?? 0f;
            name = at.HasValue ? (Sim.LeftShoots(Sim.Act.Id) ? Left : Right)?.m_shared.m_name : null;
            return name != null;
        }

        private static readonly int LeftAmmoKey = "eh_ammo_left".GetStableHashCode(), RightAmmoKey = "eh_ammo_right".GetStableHashCode(), DryKey = "eh_dry".GetStableHashCode();
        private int _sentLeftAmmo, _sentRightAmmo;
        private bool _sentDry;

        /// <summary>The owner: what its bow or crossbows hold, and whether its skill has no adrenaline behind it, for the others to show.</summary>
        private void PublishLook(ZDO zdo, bool on)
        {
            void Send(int key, bool left, ref int sent)
            {
                int now = on && ShotModel(left) is string model ? model.GetStableHashCode() : 0;
                if (now != sent)
                {
                    sent = now;
                    zdo.Set(key, now);
                }
            }
            Send(LeftAmmoKey, true, ref _sentLeftAmmo);
            Send(RightAmmoKey, false, ref _sentRightAmmo);
            if (Fx.Dry != _sentDry)
            {
                _sentDry = Fx.Dry;
                zdo.Set(DryKey, _sentDry);
            }
        }

        /// <summary>The projectile prefab of the arrow or bolt that hand's bow or crossbow (held or sheathed) shoots next, or null.</summary>
        public string ShotModel(bool left)
        {
            if (Remote)
            {
                return ZNetScene.instance?.GetPrefab(_nview.GetZDO().GetInt(left ? LeftAmmoKey : RightAmmoKey))?.name;
            }
            ItemDrop.ItemData weapon = (left ? Left : Right) ?? Hands.Sheathed(_vp, left);
            GameObject model = IsBow(weapon) || IsCrossbow(weapon) ? AmmoOn(weapon)?.m_shared.m_attack.m_attackProjectile : null;
            return model != null ? model.name : null;
        }

        private ItemDrop.ItemData AmmoOn(ItemDrop.ItemData weapon) =>
            Combat.AmmoFor(_vp, weapon, Sim != null && Sim.State == StateKind.Act && SimPlayer.IsRangedAct(Sim.Act.Id) && Combat.NextAmmo(Sim, weapon));

        /// <summary>The share of a draw by which its own clip has the hand on the string.</summary>
        internal const float DrawNocked = 0.35f;

        /// <summary>How far into a draw the hand at rest stays on the string: with the arrow already there, not for the clip's reach for one, till it draws.</summary>
        private float HandStays(SimPlayer p) =>
            !SimPlayer.IsDraw(p.Act.Id.Kind) || !(Settings.IdleArrow.Value || TipCoated(true)) ? DrawNocked : SimPlayer.IsGreatbow(p.Act.Id.A) ? 0.69f : ErData.Weapons[p.Act.Id.A].Category == 51 ? 0.43f : 0.55f;

        private float _nocked, _loose;
        private GameObject _strungBow;
        private Vector3 _onString;

        /// <summary>A bow at rest, standing or on the move, and on into its draw: the free hand is on the string (with the next arrow along it, with IdleArrow on). Crouched, till the bow is back up, it hangs at the side as the clip has it, the arrow in it.</summary>
        private void NockIdle(SimPlayer p, Vector3 hips, float dt)
        {
            bool rests = (p.State == StateKind.Ground || p.State == StateKind.Air && !p.AirAttackState.HasValue
                         || p.State == StateKind.Act && (p.Act.Id.Tag == ActionTag.SprintStop || IsJumpAct(p.Act.Id.Tag) && !p.AirAttackState.HasValue))
                    && !p.Guarding && !_chooser.Resting && _chooser.PickupAt < 0f;
            bool drawing = p.State == StateKind.Act && SimPlayer.Drawing(p.Act.Id), idle = rests && !_chooser.Low || _nocked > 0f && drawing && p.Act.F < p.Act.Id.Def().Total * HandStays(p);
            GameObject bow = LeftInstance(_vis);
            bool ready = BowHeld(p) && !p.SwapState.HasValue && bow != null && ShotModel(true) != null;
            _nocked = Mathf.MoveTowards(_nocked, idle && ready ? 1f : 0f, dt / 0.2f);
            // (Into a draw, the arrow turns to the bow as the hand comes to the string.)
            float hangs = !ready ? 0f : rests && _chooser.Low ? 1f : _loose > 0f && drawing ? Mathf.Clamp01(1f - p.Act.F / (p.Act.Id.Def().Total * DrawNocked)) : 0f;
            _loose = Mathf.MoveTowards(_loose, hangs, dt / 0.2f);
            Fx.Nocked = _nocked;
            Fx.Loose = _loose;
            Fx.LooseWay = transform.rotation * _retarget.RightWeaponAxis(_chooser.Shown);
            if (_nocked <= 0f || bow == null || !(BowRotation(p) is Quaternion held))
            {
                return;
            }
            _retarget.HandToString(_local, hips, held, _onString, Mathf.SmoothStep(0f, 1f, _nocked));
        }

        /// <summary>How far over the grip Elden Ring's idle (a014_000000) has the hand on the string (a bow's top is its attach point's -Z).</summary>
        private static readonly Vector3 HandOver = new Vector3(0f, 0f, -0.15f);

        /// <summary>
        /// Where the hand at rest is on a held bow's string, in its attach point's space, and the way down the string.
        /// (Valheim's bows lean in the hand, by up to 13 degrees: the string is found on the model.)
        /// </summary>
        private Vector3 OnString(GameObject bow, out Vector3 down)
        {
            const float apart = 0.2f;
            Vector3 top = Vector3.back * apart, bottom = Vector3.forward * apart;
            foreach (MeshFilter mf in bow.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = mf.sharedMesh != null ? SkillFx.Readable(mf.sharedMesh) : null;
                if (mesh == null)
                {
                    continue;
                }
                Vector3[] v = mesh.vertices.Select(x => _retarget.LeftAttach.InverseTransformPoint(mf.transform.TransformPoint(x))).ToArray();
                int[] t = mesh.triangles;
                if (mesh != mf.sharedMesh)
                {
                    Destroy(mesh);
                }
                // (The string has corners only at the limbs' tips: the furthest back any side of the model crosses those two levels.)
                void Back(ref Vector3 at)
                {
                    for (int i = 0; i < t.Length; i++)
                    {
                        Vector3 a = v[t[i]], b = v[t[i % 3 == 2 ? i - 2 : i + 1]];
                        if (a.z < at.z != b.z < at.z)
                        {
                            Vector3 q = Vector3.Lerp(a, b, (a.z - at.z) / (a.z - b.z));
                            at = q.x < at.x ? new Vector3(q.x, q.y, at.z) : at;
                        }
                    }
                }
                Back(ref top);
                Back(ref bottom);
            }
            down = (bottom - top).normalized;
            Vector3 at = top + Vector3.Project(HandOver - top, down);
            Plugin.Trace($"bow string: from {top:F2} to {bottom:F2}, held at {at:F2}");
            return at;
        }

        private static void Store(ItemDrop.ItemData item, bool loaded)
        {
            if (IsCrossbow(item))
            {
                if (loaded && !LoadedItems.ContainsKey(item))
                {
                    LoadedItems.Add(item, MovesetClass(item));
                }
                else if (!loaded)
                {
                    LoadedItems.Remove(item);
                }
            }
        }

        /// <summary>Whether a crossbow's model, in the hand or on the back, shows its bolt (WeaponLoadState): null where Eldenheim doesn't play it.</summary>
        public static bool? ShowsLoaded(WeaponLoadState state)
        {
            Controller c = state.GetComponentInParent<Controller>();
            if (c == null || !c.Active || c.Sim == null || c._vis == null)
            {
                return null;
            }
            bool In(GameObject model) => model != null && state.transform.IsChildOf(model.transform);
            bool left = In(LeftInstance(c._vis)) || In(LeftBack(c._vis));
            if (!(left ? c.Sim.LoadedLeft : c.Sim.LoadedRight) || !(c.ShotModel(left) is string bolt))
            {
                return false;
            }
            (state.GetComponent<LoadedBolt>() ?? state.gameObject.AddComponent<LoadedBolt>()).Show(state.m_loaded.transform, bolt, c.TipBurns(left));
            return true;
        }

        /// <summary>That hand's next arrow has its tip alight: a fire arrow (by its projectile, all other clients know of it), or Flare, O Serpent burns on the bow or crossbow.</summary>
        internal bool TipBurns(bool left) => FireArrow(left) || TipCoated(left);

        internal bool FireArrow(bool left) => ShotModel(left)?.IndexOf("fire", System.StringComparison.OrdinalIgnoreCase) >= 0;

        internal bool TipCoated(bool left) => Fx.Coat != Combat.Element.None && Fx.CoatItem != null && Fx.CoatItem == (left ? Left : Right);

        /// <summary>The bolt on a crossbow's model: the kind it shoots.</summary>
        private class LoadedBolt : MonoBehaviour
        {
            /// <summary>The middle of the drawn string in the attach point's space: the same on each of Valheim's crossbows, which point along its Z.</summary>
            private static readonly Vector3 OnString = new Vector3(0f, 0.065f, -0.27f);

            private string _of;
            private GameObject _bolt, _flame;
            private float _head;

            public void Show(Transform loaded, string projectile, bool burns)
            {
                Model(loaded, projectile);
                if (_bolt != null)
                {
                    SkillFx.TipFlame(ref _flame, burns, _bolt.transform, _bolt.transform.position + _bolt.transform.forward * _head);
                }
            }

            private void Model(Transform loaded, string projectile)
            {
                if (projectile == _of)
                {
                    return;
                }
                _of = projectile;
                Destroy(_bolt);
                _bolt = SkillFx.Kept(projectile);
                if (_bolt == null)
                {
                    return;
                }
                foreach (ParticleSystem ps in _bolt.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.gameObject.SetActive(false);
                }
                // By its tail. (Its model's own place in the projectile is off to a side.)
                _bolt.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Vector3 tail = Vector3.zero;
                foreach (Renderer r in _bolt.GetComponentsInChildren<MeshRenderer>())
                {
                    tail = new Vector3(r.bounds.center.x, r.bounds.center.y, r.bounds.min.z);
                    _head = r.bounds.max.z;
                }
                _bolt.transform.SetParent(loaded, false);
                _bolt.transform.SetPositionAndRotation(transform.TransformPoint(OnString - tail), transform.rotation);
            }
        }

        // --- The sounds of the draw and the reload (every client its own) ------------------

        private ActionId _rangedAct;
        private float _rangedF;
        /// <summary>The frames of stance before a drawn skill's loop (0: gone back to from its shot).</summary>
        private float _stanceLead;

        private static bool LooseKind(AttackKind k) =>
            k == AttackKind.SkillLight || k == AttackKind.SkillLightWeak || k == AttackKind.SkillHeavy || k == AttackKind.SkillHeavyWeak;

        /// <summary>Elden Ring's greatbow letting go (a character sound, from its shot's clip).</summary>
        private const int GreatbowRelease = -104560001;

        /// <summary>The skills whose own clip has the greatbow's release among the sounds it plays (SkillFx.RangedLook).</summary>
        private static bool OwnRelease(string skill) => skill == "Through and Through" || skill == "Igon's Drake Hunt" || skill == "Radahn's Rain";

        private void RangedSounds()
        {
            bool acting = Sim.State == StateKind.Act && SimPlayer.IsRangedAct(Sim.Act.Id);
            ActionId id = acting ? Sim.Act.Id : default;
            bool began = acting && (id != _rangedAct || Sim.Act.F < _rangedF && !SimPlayer.IsHold(id.Kind));
            bool onward = began && _rangedF >= 0f && SkillFx.ShotsInARow(id.Skill) && LooseKind(id.Kind) && LooseKind(_rangedAct.Kind);
            float was = began ? -1f : _rangedF;
            // (Moving ends a reload on the very tick its bolt is in.)
            if (_rangedF >= 0f && (began || !acting) && SimPlayer.IsReload(_rangedAct.Kind) && _rangedF < SimPlayer.ReloadedAt(_rangedAct)
                && (Sim.LeftShoots(_rangedAct) ? Sim.LoadedLeft : Sim.LoadedRight))
            {
                SkillFx.Sound(transform.position + Vector3.up * 1.3f, 2f, "sfx_reload_done");
            }
            if (began && id.Kind == AttackKind.SkillLoop)
            {
                _stanceLead = _rangedF >= 0f && _rangedAct.Kind == AttackKind.SkillStance ? _rangedAct.Def().Total : 0f;
            }
            _rangedAct = id;
            _rangedF = acting ? Sim.Act.F : -1f;
            if (!acting)
            {
                return;
            }
            Vector3 at = transform.position + Vector3.up * 1.3f;
            // (One shot straight after another, as Barrage's, has it once.)
            if (began && !onward && SimPlayer.IsBow(id.A) && (SimPlayer.IsDraw(id.Kind) || (SimPlayer.DrawsLate(id) ? LooseKind(id.Kind) : id.Kind == AttackKind.SkillStance)))
            {
                SkillFx.Sound(at, 2f, "sfx_bow_draw");
            }
            if (SimPlayer.IsGreatbow(id.A) && !(SimPlayer.FullSkill(id) && OwnRelease(ErData.Skills[id.Skill].Name)))
            {
                foreach (Hit hit in id.Def().Hits)
                {
                    // (Warfare's rain has a sound of its own.)
                    if (!Sim.Lobs && was < hit.From && Sim.Act.F >= hit.From)
                    {
                        ErSounds.PlayEffect(_vp, GreatbowRelease, 0f, 2.5f, null, SkillFx.IgonGain);
                    }
                }
            }
            if (SimPlayer.IsReload(id.Kind))
            {
                if (began)
                {
                    SkillFx.Sound(at, 3f, "sfx_reload_start");
                }
                if (was < SimPlayer.ReloadedAt(id) && Sim.Act.F >= SimPlayer.ReloadedAt(id) && !began)
                {
                    SkillFx.Sound(at, 2f, "sfx_reload_done");
                }
            }
        }

        // --- Costs ------------------------------------------------------------------------

        /// <summary>A shot's stamina: a bow's by its kind (Combat.ShotStamina), a crossbow's (weaponClass -1) Valheim's own.</summary>
        internal void PayShot(ItemDrop.ItemData weapon, int weaponClass, float? own = null) =>
            UseAttack($"shot ({weapon.m_shared.m_name})", own ?? (weaponClass >= 0 ? Combat.ShotStamina(_vp, weapon, weaponClass) : WeaponStamina(weapon)));

        /// <summary>A bow's draw, a shot or a reload without an arrow for it: Valheim's message, and nothing starts.</summary>
        private bool HasAmmo(ActionId id)
        {
            ItemDrop.ItemData weapon = Sim.LeftShoots(id) ? Left : Right;
            if (id.Kind == AttackKind.SkillStanceEnd || SimPlayer.IsJumpLanding(id.Kind) || weapon == null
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

        private void AimInput(ref Input inp)
        {
            LooksDown = inp.Guard.Held && Echo.Charging && Sim.Lobs;
            AimingIn = inp.Guard.Held && !LooksDown && Sim.AimsWithGuard() && Sim.State != StateKind.Dead && !Sim.Sprinting;
            _lightHeld = inp.Light.Held;
            _heavyHeld = inp.Heavy.Held;
            if (inp.Heavy.Held && Right == null && Echo.Recalls)
            {
                // (The button calls a thrown weapon back: no kick.)
                inp.Heavy = default;
            }
            if (_aimT > 0f)
            {
                // Warfare's code sees the string let go first (FeedAim, a step later): the arrow flew before it had made it a perfect one.
                // (It lets go by itself too, out of stamina.)
                (_aimHeavy ? ref inp.Heavy : ref inp.Light).Held = !_aimLoosed;
            }
        }

        // --- Warfare's own ways to aim ------------------------------------------------------
        //
        // Its code runs on the player's attack buttons and draw time, which Eldenheim leaves alone: for a bow drawn here
        // they are set as Valheim's own draw would have them, while Player.PlayerAttackInput's patches run, and put back.

        private static readonly AccessTools.FieldRef<Character, bool> AttackHold = AccessTools.FieldRefAccess<Character, bool>("m_attackHold");
        private static readonly AccessTools.FieldRef<Character, bool> SecondaryHold = AccessTools.FieldRefAccess<Character, bool>("m_secondaryAttackHold");
        private static readonly AccessTools.FieldRef<Humanoid, float> DrawTime = AccessTools.FieldRefAccess<Humanoid, float>("m_attackDrawTime");

        private bool _lightHeld, _heavyHeld, _aimLoosed, _aimHeavy;
        internal bool HeavyHeld => _heavyHeld;
        private float _aimT;
        private Attack _rain;
        private float? _aimDrawn;

        /// <summary>Warfare's code is running for the bow in hand (as Valheim sees it, not in an attack).</summary>
        public bool AimFeeds { get; private set; }

        /// <summary>Warfare's Multi-Shot is being drawn.</summary>
        internal bool Fanning => Active && Sim != null && Sim.Fans;

        /// <summary>The guard button held while Warfare's greatbow charges its rain: its view from above.</summary>
        public bool LooksDown { get; private set; }

        /// <summary>What Warfare slows the walk to while its charge or sight is on (a share).</summary>
        private float _aimSlow = 1f;

        /// <summary>The guard button takes aim with Warfare's crossbow in hand, and its bolt is in.</summary>
        public bool Sighting => AimingIn && Echo.Sights(_vp.GetCurrentWeapon()) && (_vp.GetCurrentWeapon() == Right ? Sim.LoadedRight : Sim.LoadedLeft);

        /// <summary>The fan or rain a bow's heavy was let go for, once.</summary>
        internal Attack TakeRain()
        {
            Attack rain = _rain;
            _rain = null;
            return rain;
        }

        /// <summary>Before Player.PlayerAttackInput's patches.</summary>
        internal void FeedAim(float dt)
        {
            if (FeedStab())
            {
                return;
            }
            ItemDrop.ItemData bow = Active && Sim != null ? _vp.GetCurrentWeapon() : null;
            AttackKind kind = bow != null && Sim.State == StateKind.Act && Sim.Act.Id.IsAttack && IsBow(bow) ? Sim.Act.Id.Kind : AttackKind.Light1;
            bool draws = SimPlayer.IsDraw(kind) || SimPlayer.IsHold(kind);
            if (Sim != null)
            {
                Sim.DrawPace = Echo.DrawPace(_vp);
                Sim.Lobs &= draws || SimPlayer.IsShot(kind);
                Sim.Fans &= draws || SimPlayer.IsShot(kind);
            }
            if (_aimT <= 0f)
            {
                _aimLoosed = false;
                _aimHeavy = draws && Sim.AltAmmo;
                if (!draws || !(_aimHeavy ? Echo.Charges(bow) : Echo.SweetSpot(bow)))
                {
                    return;
                }
                _rain = null;
                Sim.Fans = _aimHeavy && Echo.Fans(bow);
                Sim.Lobs = _aimHeavy && !Sim.Fans;
            }
            else if (!draws && !(SimPlayer.IsShot(kind) && (!_aimLoosed || Echo.Charging)))
            {
                // Shot, or broken off (a dodge, a blow): the string goes slack.
                _aimT = 0f;
                _aimDrawn = null;
                if (Echo.Charging)
                {
                    Echo.CancelCharge(_vp);
                }
                return;
            }
            // (A fan's reach and damage grow with the charge: that goes on till the draw, which is never cut short, is done.)
            bool held = draws && !_aimLoosed && (_aimT <= 0f || (_aimHeavy ? _rain == null && (_heavyHeld || Sim.Fans && SimPlayer.IsDraw(kind)) : _lightHeld));
            AimFeeds = true;
            AttackHold(_vp) = held && !_aimHeavy;
            SecondaryHold(_vp) = held && _aimHeavy;
            // (Nothing drawn on the first step, nor once it has been let go: each is seen once.)
            DrawTime(_vp) = _aimLoosed || _aimHeavy ? 0f : _aimT;
            _aimLoosed |= !held;
            _aimT += dt;
            Echo.Released = () => _rain = Combat.Borne(_vp, bow, bow.m_shared.m_secondaryAttack);
        }

        /// <summary>In place of Player.PlayerAttackInput itself.</summary>
        internal void AimFed(float dt)
        {
            if (!_aimHeavy)
            {
                Echo.Drawn(Combat.ShotStamina(_vp, _vp.GetCurrentWeapon(), Sim.Act.Id.Moveset.Weapon));
                Echo.Run(_vp, "UpdateAttackBowDraw", null, _vp.GetCurrentWeapon(), dt);
            }
        }

        /// <summary>After them all.</summary>
        internal void AimDone()
        {
            if (!AimFeeds)
            {
                _aimSlow = Sighting ? WarfarePace() : 1f;
            }
            else
            {
                _aimSlow = WarfarePace();
                _aimDrawn = Fanning && Echo.Charging ? Echo.Charge : DrawTime(_vp) > 0f ? _vp.GetAttackDrawPercentage() : _aimDrawn;
                AimFeeds = AttackHold(_vp) = SecondaryHold(_vp) = false;
                DrawTime(_vp) = 0f;
                Echo.Released = null;
                if (Sim.Fans)
                {
                    _steps?.PlainWalk();
                }
                if (_stabs)
                {
                    Sim.ChargeShare = Echo.Charge;
                }
            }
        }

        private static readonly System.Func<Humanoid, float> AttackPace =
            AccessTools.MethodDelegate<System.Func<Humanoid, float>>(AccessTools.Method(typeof(Humanoid), "GetAttackSpeedFactorMovement"));

        private float WarfarePace()
        {
            AimFeeds = true;
            float pace = AttackPace(_vp);
            AimFeeds = false;
            return pace;
        }

        /// <summary>How far the bow is drawn (0..1), for Valheim's crosshair.</summary>
        public float Drawn()
        {
            if (_aimDrawn.HasValue)
            {
                return _aimDrawn.Value;
            }
            if (!Active || Sim == null || Sim.State != StateKind.Act)
            {
                return 0f;
            }
            ActionId id = Sim.Act.Id;
            if (SimPlayer.IsRangedAct(id) && SimPlayer.StanceDraws(id.Skill))
            {
                // Closed when a press shoots at once: fully drawn, well into the loop.
                return id.Kind == AttackKind.SkillStance ? Mathf.Clamp01(Sim.Act.F / (id.Def().Total + SimPlayer.FullyDrawn))
                    : id.Kind == AttackKind.SkillLoop ? Mathf.Clamp01((_stanceLead + Sim.Act.F) / (_stanceLead + SimPlayer.FullyDrawn)) : 0f;
            }
            if (SimPlayer.DrawsLate(id))
            {
                if (SkillFx.ShotsInARow(id.Skill))
                {
                    // Too quick to draw for each shot: the stance's start closes it, till a press shoots, and it stays so.
                    return id.Kind == AttackKind.SkillStance ? Mathf.Clamp01(Sim.Act.F / id.Def().CancelLight) : id.Kind == AttackKind.SkillStanceEnd ? 0f : 1f;
                }
                Hit[] hits = id.Def().Hits;
                return hits.Length > 0 && Sim.Act.F < hits[0].From ? Mathf.Clamp01(Sim.Act.F / hits[0].From) : 0f;
            }
            if (!SimPlayer.Drawing(Sim.Act.Id))
            {
                return 0f;
            }
            return SimPlayer.IsDraw(Sim.Act.Id.Kind) || Sim.Act.Id.Kind == AttackKind.SkillStance ? Mathf.Clamp01(Sim.Act.F / Sim.Act.Id.Def().Total) : 1f;
        }

        private static bool ShootsUp(int skill) =>
            skill >= 0 && ErData.Skills[skill].Name is string name && (name == "Sky Shot" || name == "Rain of Arrows" || name == "Radahn's Rain");

        private float _shotOff;

        /// <summary>The upper body leans up or down to where a bow or crossbow shoots (lock-on or not), and the body faces it.</summary>
        private float? RangedPitch(float camYaw)
        {
            bool air = Sim.AirAttackState is AirAttack a && SimPlayer.IsRanged(a.Moveset.Weapon);
            if (!air && !(Sim.State == StateKind.Act && SimPlayer.Aims(Sim.Act.Id)))
            {
                Sim.ShotYaw = null;
                return null;
            }
            Vector3 aim = Combat.ShotAim(_vp);
            // The camera looks past the shoulder: what its middle is on isn't quite the way it faces. (Eased: from a tree's edge to what is behind it, that leaps.)
            float off = Mathf.Clamp(SimMath.AngleDiff(camYaw, SimMath.YawOf(Space.ToSim(aim) - Sim.Pos)), -0.35f, 0.35f);
            _shotOff = Sim.ShotYaw.HasValue ? Mathf.Lerp(off, _shotOff, Mathf.Exp(-Consts.DT / 0.06f)) : off;
            Sim.ShotYaw = camYaw + _shotOff;
            if (!air && (Sim.Lobs || ShootsUp(Sim.Act.Id.Skill)))
            {
                // Its clip shoots up already.
                return 0f;
            }
            Vector3 from = Combat.ShotOrigin(_vp, ShotFrom(false)), to = aim - from;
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

        // Of the field of view, by the scroll wheel: as it is, and as it is going to be.
        private const float ClosestAim = 0.25f;
        private static float _aimFov = 0.62f, _aimFovTo = 0.62f;
        private static float? _cameraStays;

        /// <summary>Before the camera reads the wheel (or the gamepad's zoom): aiming in, that is the aim's zoom, and the camera's own distance stays.</summary>
        public static void AimScroll(float dt, float distance)
        {
            _cameraStays = null;
            if (AimIn <= 0f || Local == null || !Local.AimingIn || Hud.InRadial())
            {
                return;
            }
            _cameraStays = distance;
            float by = Mathf.Clamp(ZInput.GetMouseScrollWheel(), -0.05f, 0.05f) * 10f;
            if (ZInput.GetButton("JoyAltKeys"))
            {
                by += ((ZInput.GetButton("JoyCamZoomIn") ? 1f : 0f) - (ZInput.GetButton("JoyCamZoomOut") ? 1f : 0f)) * dt * 3f;
            }
            _aimFovTo = Mathf.Clamp(_aimFovTo * Mathf.Exp(-0.35f * by), ClosestAim, 1f);
        }

        public static void KeepDistance(ref float distance) => distance = _cameraStays ?? distance;

        private static readonly Vector3 AimOffset = new Vector3(0.55f, 0.12f, -1.5f);

        public static void AimCamera(float dt, ref Vector3 pos, Quaternion rot)
        {
            Controller c = Local;
            _aimFov = Mathf.Lerp(_aimFovTo, _aimFov, Mathf.Exp(-dt / 0.06f));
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
                camera.fieldOfView = Mathf.Lerp(fov, fov * _aimFov, Mathf.SmoothStep(0f, 1f, AimIn));
                if (sky != null)
                {
                    sky.fieldOfView = camera.fieldOfView;
                }
            }
        }

        // --- Blocking (BowBlock) ----------------------------------------------------------

        private static readonly int StateI = ZSyncAnimation.GetHash("statei");
        private float _onLeft;

        /// <summary>
        /// Blocking with a bow or crossbow, Valheim's own block shows (its animator is blocking already: IsBlocking). Not while that
        /// stands for another weapon, as with a sword put away in the left hand: then Eldenheim's own guard.
        /// </summary>
        private bool ValheimBlocks(SimPlayer p)
        {
            if (p == null || _animator == null || !_animator.isInitialized)
            {
                return false;
            }
            // Warfare's twin weapons too, crossed in front as they are there.
            if (Hands.IsPair(Right) && Right.m_shared.m_skillType != Skills.SkillType.Unarmed && Right.m_dropPrefab?.name.EndsWith("_TW") == true)
            {
                return p.Guarding || p.State == StateKind.Act && p.Act.Id == ActionId.GuardHit;
            }
            if (!p.GuardsRanged())
            {
                return false;
            }
            int state = _animator.GetInteger(StateI);
            return state == (int)ItemDrop.ItemData.AnimationState.Bow || state == (int)ItemDrop.ItemData.AnimationState.Crossbow;
        }

        /// <summary>Valheim holds a crossbow in the left hand, under its bow: there while its block shows.</summary>
        private void BlockHold(SimPlayer p, bool blocks, float dt)
        {
            _onLeft = Mathf.MoveTowards(_onLeft, blocks && p.GuardsRanged() && !BowHeld(p) ? 1f : 0f, dt / 0.15f);
            Transform held = _retarget.RightAttach, hand = _retarget.LeftAttach;
            _pose.Held = held;
            _pose.Hand = hand;
            _pose.InHand = held != null && hand != null ? _onLeft : 0f;
            if (_pose.InHand <= 0f)
            {
                return;
            }
            // (Less how far SlidePole moved it.)
            GameObject model = p.Grip == Grip.TwoHandLeft ? LeftInstance(_vis) : RightInstance(_vis);
            _pose.HeldSlid = model != null && _poleRest.TryGetValue(model, out Vector3 rest)
                ? held.InverseTransformVector(model.transform.parent.TransformVector(model.transform.localPosition - rest)) : Vector3.zero;
        }

        // --- How they sit in the hands ---------------------------------------------------

        // In Valheim's attach points a bow's limbs run along Z and its arrow along X; a crossbow's bolt runs along Z, its top Y (measured over
        // the prefabs). Elden Ring's weapon bones: the bow's arrow is the left one's X, its limbs down its Y; a crossbow's bolt the right
        // one's Y (the left one's -Y), its underside X. (The baked bones' X and Z are turned round: bake_unity.py.)
        private Quaternion? BowRotation(SimPlayer p)
        {
            if (!BowHeld(p))
            {
                return null;
            }
            GameObject bow = LeftInstance(_vis);
            if (bow != null && _strungBow != bow)
            {
                _strungBow = bow;
                _onString = Fx.StringAt = OnString(bow, out Fx.AlongString);
            }
            // By its string, upright as Elden Ring's is: the models lean in the hand.
            Vector3 up = -Fx.AlongString, ahead = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
            return _retarget.LeftToward(_retarget.HeldRotation(_chooser.Shown, true, ahead, up, Vector3.left, Vector3.down), ahead, ShotWay, _straight);
        }

        private Quaternion _straighten = Quaternion.identity;
        private float _straight;

        /// <summary>Where the shot aims, in character space.</summary>
        private Vector3 ShotWay => new Vector3(0f, Mathf.Sin(_chooser.AimShown), Mathf.Cos(_chooser.AimShown));

        /// <summary>
        /// A drawn bow's arrow lies between the hands, and neither Elden Ring's clips (the greatbow's least) nor Valheim's arms have those quite in
        /// line with the aim: the upper body turns so they are, and the bow with the arrow. From late in the draw till the shot. True: Shown changed.
        /// </summary>
        private bool StraightenBow(SimPlayer p, Vector3 hips, float dt)
        {
            float drawn = BowHeld(p) && _retarget.LeftAttach != null && _retarget.RightAttach != null ? DrawnShare(p) : 0f;
            Quaternion turn = Quaternion.identity;
            if (drawn > 0f)
            {
                // (The most it may turn: an odd frame of a skill's clip isn't an aim.)
                turn = Quaternion.RotateTowards(turn, Quaternion.FromToRotation(_retarget.HandsLine(hips), ShotWay), 15f * drawn);
            }
            float ease = 1f - Mathf.Exp(-dt / 0.05f);
            _straighten = Quaternion.Slerp(_straighten, turn, ease);
            _straight = Mathf.Lerp(_straight, drawn, ease);
            if (Quaternion.Angle(_straighten, Quaternion.identity) < 0.05f)
            {
                return false;
            }
            _chooser.TurnUpper(_straighten);
            return true;
        }

        /// <summary>The bow in hand's model, or null.</summary>
        internal GameObject HeldBow() => BowHeld(Sim) && _vis != null ? LeftInstance(_vis) : null;

        /// <summary>The clip has the hand on the string, drawing it.</summary>
        internal static bool Draws(SimPlayer p) =>
            DrawnShare(p) > 0f || p.State == StateKind.Act && SimPlayer.IsDraw(p.Act.Id.Kind) && p.Act.F > p.Act.Id.Def().Total * DrawNocked;

        /// <summary>How near an arrow on the string is to being shot at the aim (0..1): 1 while it is held drawn, 0 once away.</summary>
        private static float DrawnShare(SimPlayer p)
        {
            float By(float f, float full) => f < full ? Mathf.InverseLerp(0.6f, 0.95f, f / full) : 0f;
            if (p.AirAttackState is AirAttack air)
            {
                return SimPlayer.IsBow(air.Moveset.Weapon) ? By(air.F, air.Def.From) : 0f;
            }
            ActionId id = p.Act.Id;
            if (p.State != StateKind.Act || !SimPlayer.Aims(id) || p.Lobs || ShootsUp(id.Skill))
            {
                return 0f;
            }
            if (SimPlayer.IsHold(id.Kind) || SimPlayer.StanceDraw(id) && p.Act.F >= SimPlayer.FullyDrawn)
            {
                return 1f;
            }
            if (SimPlayer.IsDraw(id.Kind) || SimPlayer.StanceDraw(id))
            {
                return By(p.Act.F, SimPlayer.StanceDraw(id) ? SimPlayer.FullyDrawn : id.Def().Total);
            }
            Hit[] hits = id.Def().Hits;
            return hits.Length == 0 ? 0f : !SimPlayer.IsShot(id.Kind) && !SimPlayer.StanceDraws(id.Skill) ? By(p.Act.F, hits[0].From) : p.Act.F < hits[0].From ? 1f : 0f;
        }

        private Quaternion? CrossbowRotation(SimPlayer p, bool leftHand)
        {
            ItemDrop.ItemData item = leftHand ? Left : p.Grip == Grip.TwoHandLeft ? Left : Right;
            if (!IsCrossbow(item) || leftHand && p.Grip == Grip.TwoHandLeft)
            {
                return null;
            }
            return _retarget.HeldRotation(_chooser.Shown, leftHand, Vector3.forward, Vector3.up, leftHand ? Vector3.down : Vector3.up, Vector3.right);
        }
    }
}
