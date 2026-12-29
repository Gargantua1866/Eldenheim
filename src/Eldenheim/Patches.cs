using HarmonyLib;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// The hooks. Each one only acts for the local player while Eldenheim owns
    /// it, and each is applied on its own, so a game update that renames one
    /// method costs that one feature, not the mod.
    /// </summary>
    internal static class Patches
    {
        private static Controller Owning(Character c)
        {
            Controller ctl = Controller.Local;
            return ctl != null && ctl.Active && (object)c == Player.m_localPlayer && c != null ? ctl : null;
        }

        /// <summary>Braggart's Roar's stamina recovery.</summary>
        private static void StaminaRegen(SEMan __instance, ref float __0)
        {
            if (Controller.Local != null && Controller.Local.RoarRegen > 1f && Player.m_localPlayer != null && Player.m_localPlayer.GetSEMan() == __instance)
            {
                __0 *= Controller.Local.RoarRegen;
            }
        }

        public static void Apply(Harmony h)
        {
            Try(h, typeof(Character), "UpdateMotion", prefix: nameof(UpdateMotion));
            Try(h, typeof(Player), nameof(Player.SetControls), prefix: nameof(SetControls));
            Try(h, typeof(Player), nameof(Player.SetControls), prefix: nameof(ControlsTaken));
            Try(h, typeof(Player), nameof(Player.IsWeaponLoaded), postfix: nameof(IsWeaponLoaded));
            Try(h, typeof(Player), "PlayerAttackInput", prefix: nameof(AimFeed));
            Try(h, typeof(Player), "PlayerAttackInput", prefix: nameof(AimFed), finalizer: nameof(AimDone));
            Try(h, typeof(CharacterAnimEvent), "OnAnimatorIK", prefix: nameof(AnimatorIK));
            Try(h, typeof(Character), "RPC_Damage", prefix: nameof(RpcDamage), postfix: nameof(RpcDamaged));
            Try(h, typeof(Humanoid), "BlockAttack", prefix: nameof(BlockStart), postfix: nameof(BlockEnd));
            Try(h, typeof(EffectList), nameof(EffectList.Create), prefix: nameof(EffectCreate));
            Try(h, typeof(Character), nameof(Character.Damage), prefix: nameof(Push));
            Try(h, typeof(Character), "RPC_Stagger", prefix: nameof(Stagger));
            Try(h, typeof(InventoryGui), "Update", prefix: nameof(InventoryStart));
            Try(h, typeof(Humanoid), nameof(Humanoid.IsBlocking), postfix: nameof(IsBlocking));
            Try(h, typeof(Humanoid), "GetCurrentBlocker", postfix: nameof(CurrentBlocker));
            Try(h, typeof(Player), nameof(Player.IsDodgeInvincible), postfix: nameof(DodgeInvincible));
            Try(h, typeof(Skills), nameof(Skills.GetRandomSkillFactor), prefix: nameof(NoDamageRoll));
            Try(h, typeof(Player), "Awake", postfix: nameof(PlayerAwake));
            Try(h, typeof(Player), nameof(Player.InAttack), postfix: nameof(InAttack));
            Try(h, typeof(Player), nameof(Player.IsCrouching), postfix: nameof(IsCrouching));
            Try(h, typeof(Player), "SetCrouch", prefix: nameof(SetCrouch));
            Try(h, typeof(Character), nameof(Character.IsSneaking), postfix: nameof(IsSneaking));
            // On the dodger's own client: other clients' attacks call it once per collider too.
            Try(h, typeof(Player), "RPC_HitWhileDodging", prefix: nameof(HitWhileDodging));
            Try(h, typeof(Character), nameof(Character.OnAutoJump), prefix: nameof(AutoJump));
            Try(h, typeof(Character), nameof(Character.SetTempParent), postfix: nameof(TempParent));
            Try(h, typeof(Projectile), "Awake", postfix: nameof(ProjectileAwake));
            Try(h, typeof(Projectile), "UpdateVisual", prefix: nameof(ProjectileVisual));
            Try(h, typeof(Projectile), "OnHit", prefix: nameof(ArrowHit), postfix: nameof(ProjectileHit));
            Try(h, typeof(Player), "UpdateWeaponLoading", prefix: nameof(WeaponLoading));
            Try(h, typeof(WeaponLoadState), "Update", prefix: nameof(LoadShown));
            Try(h, typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage), postfix: nameof(BowDrawn));
            Try(h, typeof(Hud), "UpdateActionProgress", postfix: nameof(ReloadBar));
            Try(h, typeof(GameCamera), "GetCameraPosition", prefix: nameof(CameraStays), postfix: nameof(CameraAims));
            Try(h, typeof(GameCamera), "UpdateCamera", prefix: nameof(CameraScrolls), postfix: nameof(CameraZooms));
            Try(h, typeof(Projectile), "IsValidTarget", postfix: nameof(ProjectileTarget));
            Try(h, typeof(MonoUpdaters), "FixedUpdate", prefix: nameof(PhysicsStep));
            Try(h, typeof(Attack), "AddHitPoint", prefix: nameof(AttackHitPoint));
            Try(h, typeof(MeleeWeaponTrail), nameof(MeleeWeaponTrail.CustomFixedUpdate), prefix: nameof(TrailStep));
            Try(h, typeof(Player), nameof(Player.GetMaxAdrenaline), postfix: nameof(MaxAdrenaline));
            Try(h, typeof(SEMan), nameof(SEMan.ModifyStaminaRegen), postfix: nameof(StaminaRegen));
            Try(h, typeof(Hud), "UpdateAdrenaline", postfix: nameof(AdrenalineFlash));
            Try(h, typeof(Player), nameof(Player.AddAdrenaline), prefix: nameof(AdrenalineBefore), postfix: nameof(AdrenalineAfter));
            Try(h, typeof(Character), "UpdateGroundContact", prefix: nameof(GroundContact));
            Try(h, typeof(Character), nameof(Character.CustomFixedUpdate), postfix: nameof(LaunchStep));
            Try(h, typeof(Player), "HandleRadialInput", prefix: nameof(RadialInput));
            Try(h, typeof(ZNetScene), "Awake", postfix: nameof(SceneAwake));
            Try(h, typeof(Humanoid), "DoInteractAnimation", prefix: nameof(InteractTurn), postfix: nameof(InteractAnimation));
            try
            {
                h.Patch(AccessTools.Method(typeof(Player), "UpdateStats", new[] { typeof(float) }),
                    prefix: new HarmonyMethod(typeof(Patches), nameof(StatsStart)),
                    finalizer: new HarmonyMethod(typeof(Patches), nameof(StatsEnd)));
            }
            catch (System.Exception e)
            {
                Plugin.Report("patch: Player.UpdateStats failed: " + e.Message);
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static void SceneAwake(System.Collections.Generic.Dictionary<int, GameObject> ___m_namedPrefabs) => BurnsBlack.List(___m_namedPrefabs);

        private static void InteractTurn(Humanoid __instance, out Quaternion __state) => __state = __instance.transform.rotation;

        /// <summary>
        /// Picking an item (or a berry, a mushroom...) off the ground: ER's pickup plays instead of Valheim's interact,
        /// and the body doesn't turn to it (Valheim's turn, undone by the sim the next frame, was a one-frame jitter).
        /// Feeding a fire, kiln, smelter or cooking station: Valheim's own interact shows, facing it as Valheim does.
        /// </summary>
        private static void InteractAnimation(Humanoid __instance, GameObject obj, Quaternion __state)
        {
            if (__instance != Player.m_localPlayer || obj == null || !(Controller.Local is Controller c) || !c.Active || c.Sim == null)
            {
                return;
            }
            if (obj.GetComponentInParent<Fireplace>() != null || obj.GetComponentInParent<Smelter>() != null || obj.GetComponentInParent<CookingStation>() != null)
            {
                c.Fed(__instance.transform.eulerAngles.y);
                return;
            }
            __instance.transform.rotation = __state;
            Physics.SyncTransforms();
            if (obj.GetComponent<ItemDrop>() != null || obj.GetComponentInParent<Pickable>() != null)
            {
                c.PickedUp();
            }
        }

        // How long the radial wheel's gamepad button has been held, kept through its release frame.
        private static float _radialHeld;

        /// <summary>
        /// Valheim sits on the gamepad sit button's release. With the radial wheel moved onto that button
        /// (Bindings.MoveValheimButtons: D-pad down), a hold that opened the wheel must not also sit when
        /// it lets go (the wheel may already be closed on that frame); a tap still sits.
        /// </summary>
        private static bool RadialInput()
        {
            if (ZInput.GetButton("JoyRadial"))
            {
                _radialHeld = ZInput.GetButtonPressedTimer("JoyRadial");
                return true;
            }
            bool held = _radialHeld > 0.33f;
            if (!ZInput.GetButtonUp("JoyRadial"))
            {
                _radialHeld = 0f;
            }
            return !(held && ZInput.GetButtonUp("JoySit"));
        }

        // Inside Player.UpdateStats, whose regeneration stops for InAttack().
        private static bool _inStats;

        private static void StatsStart() => _inStats = true;

        private static System.Exception StatsEnd(System.Exception __exception)
        {
            _inStats = false;
            return __exception;
        }

        private static void Try(Harmony h, System.Type type, string method, string prefix = null, string postfix = null, string finalizer = null)
        {
            try
            {
                var original = AccessTools.Method(type, method);
                if (original == null)
                {
                    Plugin.Report($"patch: {type.Name}.{method} not found");
                    return;
                }
                h.Patch(original,
                    prefix: prefix != null ? new HarmonyMethod(typeof(Patches), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(Patches), postfix) : null,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(Patches), finalizer) : null);
            }
            catch (System.Exception e)
            {
                Plugin.Report($"patch: {type.Name}.{method} failed: {e.Message}");
            }
        }

        /// <summary>
        /// Eldenheim's attacks count as Valheim's: it then refuses to equip,
        /// unequip or sheathe mid-swing, as it does in its own attacks. Not
        /// for stamina regeneration, which would then wait for the attack's
        /// last frame: Eldenheim holds it itself until the recovery frame.
        /// </summary>
        private static void InAttack(Player __instance, ref bool __result)
        {
            if (!__result && !_inStats && Owning(__instance) is Controller ctl && ctl.Attacking && !ctl.AimFeeds)
            {
                __result = true;
            }
        }

        /// <summary>No standing up where there is no room (Valheim's own crouch, with Eldenheim not moving the player).</summary>
        private static void SetCrouch(Player __instance, ref bool crouch) => crouch |= LowCeiling(__instance);

        private static bool LowCeiling(Player p) => p == Player.m_localPlayer && Controller.Local is Controller ctl && ctl != null && ctl.LowCeiling && !p.IsDead();

        /// <summary>Valheim's crouch is its animator state, which Eldenheim's pose replaces: the sim's crouch instead (stealth).</summary>
        private static void IsCrouching(Player __instance, ref bool __result)
        {
            if (Owning(__instance) is Controller ctl && ctl.Sim != null)
            {
                __result = ctl.Sim.Crouching;
            }
        }

        private static void IsSneaking(Character __instance, ref bool __result)
        {
            if (Owning(__instance) is Controller ctl)
            {
                __result = ctl.Sneaking;
            }
        }

        /// <summary>Valheim's ladder steps hop the character up (AutoJumpLedge): Eldenheim walks up ladders instead.</summary>
        private static bool AutoJump(Character __instance) => Owning(__instance) == null;

        /// <summary>Every client: a weapon thrown on a borrowed spear projectile shows its own model (Combat.ThrownModel).</summary>
        private static void ProjectileVisual(Projectile __instance)
        {
            Combat.ShowThrownModel(__instance);
            Combat.ShowArrow(__instance);
        }

        private static bool ArrowHit(Projectile __instance, Collider collider, Vector3 hitPoint, Character ___m_owner) => Combat.ArrowStrikes(__instance, ___m_owner, collider, hitPoint);

        /// <summary>Valheim's own reload: not while Eldenheim plays the crossbow (the sim reloads it).</summary>
        private static bool WeaponLoading(Player __instance) => !(__instance == Player.m_localPlayer && Controller.Local != null && Controller.Local.Active);

        private static bool LoadShown(WeaponLoadState __instance)
        {
            if (!(Controller.ShowsLoaded(__instance) is bool loaded))
            {
                return true;
            }
            __instance.m_unloaded.SetActive(!loaded);
            __instance.m_loaded.SetActive(loaded);
            return false;
        }

        /// <summary>Valheim's action bar (its own reload's) shows a crossbow's reload.</summary>
        private static void ReloadBar(Hud __instance, Player player)
        {
            if (player == Player.m_localPlayer && Controller.Local != null && Controller.Local.Active && Controller.Local.Reloading(out string name, out float progress))
            {
                __instance.m_actionBarRoot.SetActive(true);
                __instance.m_actionProgress.SetValue(progress);
                __instance.m_actionName.text = Localization.instance.Localize("$hud_reloading " + name);
            }
        }

        private static void BowDrawn(Humanoid __instance, ref float __result)
        {
            if (__instance == Player.m_localPlayer && Controller.Local != null && Controller.Local.Active && !Controller.Local.AimFeeds)
            {
                __result = Controller.Local.Drawn();
            }
        }

        private static void CameraScrolls(float dt, float ___m_distance) => Controller.AimScroll(dt, ___m_distance);

        private static void CameraStays(ref float ___m_distance) => Controller.KeepDistance(ref ___m_distance);

        private static void CameraAims(float dt, ref Vector3 pos, Quaternion rot) => Controller.AimCamera(dt, ref pos, rot);

        private static void CameraZooms(GameCamera __instance, Camera ___m_camera, Camera ___m_skyCamera) => Controller.AimZoom(___m_camera, ___m_skyCamera, __instance.m_fov);

        /// <summary>A thrown sledge (Smithscript Hammer) slams where it struck.</summary>
        private static readonly AccessTools.FieldRef<Projectile, bool> DidHit = AccessTools.FieldRefAccess<Projectile, bool>("m_didHit");
        private static readonly AccessTools.FieldRef<Projectile, bool> DidBounce = AccessTools.FieldRefAccess<Projectile, bool>("m_didBounce");

        private static void ProjectileAwake(Projectile __instance) => Magic.InFlight.Add(__instance);

        // Only where it struck: OnHit is also called for what it passes (the thrower's own body, skipped).
        private static void ProjectileHit(Projectile __instance, Collider collider, Vector3 hitPoint)
        {
            if (DidHit(__instance) || DidBounce(__instance))
            {
                Combat.ThrownImpact(__instance, collider, hitPoint);
            }
        }

        /// <summary>A thrown butcher knife strikes only tamed creatures, as its swing does.</summary>
        private static void ProjectileTarget(Projectile __instance, IDestructible destr, ref bool __result) =>
            __result = Combat.ThrownTarget(__instance, destr) ?? __result;

        /// <summary>A catapult holds the player (Catapult.CollectLaunchCharacters) and throws it: Valheim's physics until a move.</summary>
        private static void TempParent(Character __instance)
        {
            if ((object)__instance == Player.m_localPlayer)
            {
                Controller.Local?.Catapulted();
            }
        }

        /// <summary>NoDamageRoll: Skills.GetRandomSkillFactor without its roll (the middle of its +-0.15 range).</summary>
        private static bool NoDamageRoll(Skills __instance, Skills.SkillType skillType, ref float __result)
        {
            if (!Settings.NoDamageRoll.Value)
            {
                return true;
            }
            __result = Mathf.Lerp(0.4f, 1f, __instance.GetSkillFactor(skillType));
            return false;
        }

        private static bool HitWhileDodging(Player __instance)
        {
            return !(Owning(__instance) is Controller ctl) || ctl.Sim == null || ctl.FirstDodgeThisRoll();
        }

        private static void PlayerAwake(Player __instance)
        {
            Controller.For(__instance);
        }

        private static void PhysicsStep() => Controller.BeforePhysicsStep();

        /// <summary>A posed player's swing trails sample every rendered frame from the drawn pose (Controller.DriveTrails), not each physics step.</summary>
        private static bool TrailStep(MeleeWeaponTrail __instance) => !Controller.TrailDrivenHere(__instance);

        /// <summary>
        /// A melee blow passing under a jump's legs (Controller.Incoming's Jumped)
        /// is no hit at all where the attack runs: no sparks or hit sound, as a
        /// dodge's i-frames (Attack.DoMeleeAttack skips IsDodgeInvincible targets).
        /// </summary>
        private static bool AttackHitPoint(Attack __instance, Humanoid ___m_character, GameObject go, Vector3 point) =>
            !((object)go == (Player.m_localPlayer != null ? Player.m_localPlayer.gameObject : null) && Controller.Local is Controller ctl && ctl.PassesUnder(point, ___m_character, __instance));

        private static bool UpdateMotion(Character __instance, float dt)
        {
            Controller ctl = Owning(__instance);
            if (ctl == null)
            {
                return true;
            }
            ctl.FixedTick(dt);
            return false;
        }

        // Warfare's bows' and crossbows' own aiming (Controller.FeedAim, Sighting): its patches come between these.
        private static bool _sighting;

        [HarmonyPriority(Priority.First + 100)]
        private static void AimFeed(Player __instance, float dt)
        {
            if (Echo.On && Owning(__instance) is Controller ctl && ctl == Controller.Local)
            {
                ctl.FeedAim(dt);
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static bool AimFed(Player __instance, float dt)
        {
            if (__instance != Player.m_localPlayer || Controller.Local == null || !Controller.Local.AimFeeds)
            {
                return true;
            }
            Controller.Local.AimFed(dt);
            return false;
        }

        private static void AimDone(Player __instance)
        {
            if (__instance == Player.m_localPlayer)
            {
                Controller.Local?.AimDone();
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static void ControlsTaken(ref bool block, ref bool blockHold)
        {
            if (_sighting)
            {
                _sighting = block = blockHold = false;
            }
        }

        private static void IsWeaponLoaded(ref bool __result) => __result |= _sighting;

        [HarmonyPriority(Priority.First)]
        private static void SetControls(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack,
            ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool crouch, ref bool run, ref bool autoRun, ref bool dodge)
        {
            if (Owning(__instance) == null)
            {
                if (Commands.VDrive.HasValue && __instance == Player.m_localPlayer)
                {
                    // Test harness (vdrive): Valheim's own movement, driven.
                    movedir = Commands.VDrive.Value;
                    run = Commands.VDriveRun;
                }
                if (Commands.VDodge && __instance == Player.m_localPlayer)
                {
                    dodge = true;
                    if (movedir == Vector3.zero)
                    {
                        movedir = Vector3.forward;
                    }
                }
                run &= !LowCeiling(__instance);
                return;
            }
            // An emote (sitting too) plays Valheim's own animation (Controller.Emoting): moving or any button ends
            // it, as in Valheim, whose own check never sees them (they are Eldenheim's, zeroed below).
            if (__instance.InEmote() && (movedir != Vector3.zero || attack || secondaryAttack || block || blockHold || jump || crouch || dodge))
            {
                StopEmote(__instance);
            }
            // Every combat and movement button is Eldenheim's while it owns the player.
            movedir = Vector3.zero;
            attack = attackHold = secondaryAttack = secondaryAttackHold = false;
            block = blockHold = jump = crouch = run = autoRun = dodge = false;
            // (But for the guard button Warfare's crossbows aim with, whose patches read it here.)
            _sighting = blockHold = Echo.On && __instance == Player.m_localPlayer && Controller.Local.Sighting;
            if (_sighting)
            {
                Echo.KeepSight();
            }
        }

        private static readonly System.Action<Character> StopEmote = AccessTools.MethodDelegate<System.Action<Character>>(AccessTools.Method(typeof(Character), "StopEmote"));

        private static readonly AccessTools.FieldRef<Character, bool> GroundContactField = AccessTools.FieldRefAccess<Character, bool>("m_groundContact");

        // A creature just launched (Combat.Launch) isn't put back on the ground by the touch it had before.
        private static bool GroundContact(Character __instance)
        {
            if (Combat.Launched.Count == 0 || Combat.LaunchSpeed(__instance) == null)
            {
                return true;
            }
            GroundContactField(__instance) = false;
            return false;
        }

        // ...and rises at the throw's own speed till its top, whatever Valheim's movement did this step.
        private static void LaunchStep(Character __instance)
        {
            if (Combat.Launched.Count == 0 || !(Combat.LaunchSpeed(__instance) is float up) || !__instance.TryGetComponent(out Rigidbody body))
            {
                return;
            }
            Vector3 v = body.linearVelocity;
            body.linearVelocity = new Vector3(v.x, up, v.z);
        }

        private static readonly AccessTools.FieldRef<CharacterAnimEvent, Character> AnimCharacter = AccessTools.FieldRefAccess<CharacterAnimEvent, Character>("m_character");

        private static bool AnimatorIK(CharacterAnimEvent __instance) => !Controller.Posing(AnimCharacter(__instance));

        private static bool RpcDamage(Character __instance, HitData hit, out float __state)
        {
            __state = __instance.GetHealth();
            Controller ctl = Owning(__instance);
            return ctl == null || ctl.Incoming(hit);
        }

        private static readonly System.Reflection.MethodInfo AddStagger = AccessTools.Method(typeof(Character), "AddStaggerDamage");

        // After Valheim's own damage (armour, block, i-frames), so a knockdown's i-frames never cancel the blow that caused it.
        private static void RpcDamaged(Character __instance, HitData hit, float __state)
        {
            // Combat.ShoulderBash: a push with no damage (Valheim adds no stagger for one), its stagger in its multiplier.
            if (hit != null && !hit.m_blockable && !hit.m_dodgeable && hit.m_pushForce >= 0f && hit.m_staggerMultiplier >= 1f && hit.m_hitType == HitData.HitType.PlayerHit
                && hit.GetTotalDamage() <= 0f && !__instance.IsPlayer() && !__instance.IsDead() && __instance.IsOwner() && hit.GetAttacker() is Player)
            {
                AddStagger.Invoke(__instance, new object[] { hit.m_staggerMultiplier, hit.m_dir, hit });
            }
            Owning(__instance)?.Damaged(__state - __instance.GetHealth());
        }

        // Valheim's stagger turns the body to the blow and plays under the ER pose; the sim's own
        // reactions (GuardBreak from the block meter, knockdowns) stand in for it.
        private static bool Stagger(Character __instance) => Owning(__instance) == null;

        private static void BlockStart(Humanoid __instance, out (ItemDrop.ItemData With, float Had) __state)
        {
            ItemDrop.ItemData with = (object)__instance == Player.m_localPlayer ? Owning(__instance)?.Blocker ?? __instance.GetCurrentWeapon() : null;
            __state = (with, with?.m_durability ?? 0f);
            Owning(__instance)?.BlockStarting(__instance.GetStaggerPercentage());
            if ((object)__instance == Player.m_localPlayer)
            {
                Controller.Local?.QuietParry();
                _blocking = true;
            }
        }

        private static bool _blocking;

        /// <summary>
        /// The end of a successful block pushes the attacker back by the shield's
        /// Block Force (Humanoid.BlockAttack: attacker.Damage with no damage and
        /// that push). RemoveBlockForce drops that hit.
        /// </summary>
        private static bool Push(Character __instance, HitData hit) =>
            !(_blocking && Settings.On && Settings.RemoveBlockForce.Value && (object)__instance != Player.m_localPlayer
              && hit.GetTotalDamage() <= 0f && hit.m_pushForce > 0f);

        private static void BlockEnd(Humanoid __instance, (ItemDrop.ItemData With, float Had) __state)
        {
            if (Catalysts.Of(__state.With) is Catalysts.Kind kind && __state.With.m_durability < __state.Had)
            {
                __state.With.m_durability = __state.Had - (__state.Had - __state.With.m_durability) * kind.BlockWear;
            }
            if ((object)__instance == Player.m_localPlayer)
            {
                Controller.Local?.LoudParry();
                _blocking = false;
            }
        }

        private static void EffectCreate(EffectList __instance) => Controller.Parried(__instance);

        private static readonly string[] StickDirections = { "JoyLStickLeft", "JoyLStickRight", "JoyLStickUp", "JoyLStickDown" };

        /// <summary>
        /// Before the inventory reads the gamepad: with LeftJoystickInventory the
        /// left stick's directions, and with DodgeInInventory B, read as not
        /// pressed this frame, so the stick walks instead of moving the selection
        /// (the D-pad does) and B dodges instead of closing it (Y does). B still
        /// closes the dialogs opened from it. (Patching ZInput.GetButtonDown did
        /// nothing: the one-line method is inlined into its callers.) And on a
        /// keyboard, Use closes it when let go (UseInInventory).
        /// </summary>
        private static void InventoryStart(InventoryGui __instance)
        {
            if (!Settings.On || !InventoryGui.IsVisible())
            {
                _useInInventory = false;
                return;
            }
            UseInInventory(__instance);
            if (!ZInput.IsGamepadActive())
            {
                return;
            }
            if (Settings.LeftJoystickInventory.Value)
            {
                foreach (string name in StickDirections)
                {
                    ZInput.ResetButtonStatus(name);
                }
            }
            InventoryGui gui = __instance;
            if (Settings.DodgeInInventory.Value && !gui.m_trophiesPanel.activeSelf && !gui.m_achievementsPanel.gameObject.activeSelf
                && !gui.m_skillsDialog.gameObject.activeSelf && !gui.m_textsDialog.gameObject.activeSelf && !gui.m_splitDialog.IsActive
                && !gui.m_variantDialog.gameObject.activeSelf)
            {
                ZInput.ResetButtonStatus("JoyButtonB");
            }
        }

        private static readonly AccessTools.FieldRef<InventoryGui, int> ShownFrames = AccessTools.FieldRefAccess<InventoryGui, int>("m_shownFrames");
        private static bool _useInInventory;

        /// <summary>Set when an item goes to the left hand (Hands.EquipPrefix): the Use held for it doesn't close the inventory.</summary>
        public static bool UseEquipped;

        /// <summary>
        /// With Use as the two-hand modifier, Use closes the inventory when let go
        /// instead of when pressed, so Use held + right-click equips into the left
        /// hand; a Use that equipped something leaves the inventory open.
        /// </summary>
        private static void UseInInventory(InventoryGui gui)
        {
            // Typing isn't Use: closing under a focused text field (VNEI's search) leaves the input blocked for good.
            if (Settings.Keyboard["TwoHandModifier"].Value != "Valheim:Use" || TextInput.IsVisible() || Console.IsVisible()
                || Chat.instance != null && Chat.instance.HasFocus())
            {
                _useInInventory = false;
                return;
            }
            // Not the Use that opened it (a chest's): Update ignores that one too.
            if (ZInput.GetButtonDown("Use") && ShownFrames(gui) >= 1)
            {
                // Read as just shown: Update skips its close check this frame.
                ShownFrames(gui) = 0;
                _useInInventory = true;
                UseEquipped = false;
            }
            else if (_useInInventory && !ZInput.GetButton("Use"))
            {
                _useInInventory = false;
                if (!UseEquipped)
                {
                    gui.Hide();
                }
            }
        }

        /// <summary>
        /// Weapon skills spend adrenaline as Elden Ring's FP: with Eldenheim on, the local player has
        /// a bar of 50 without a trinket (Valheim's is 0 then, so it neither fills nor shows). A
        /// trinket's own maximum, and its effect when the bar fills, are left as they are.
        /// </summary>
        private static void MaxAdrenaline(Player __instance, ref float __result)
        {
            if (__result <= 0f && Settings.On && (object)__instance == Player.m_localPlayer)
            {
                __result = 50f;
            }
        }

        private static float _shortAt = -10f;
        private const float ShortFlash = 0.7f;
        private static readonly System.Collections.Generic.Dictionary<UnityEngine.UI.Image, Color> BarColours = new System.Collections.Generic.Dictionary<UnityEngine.UI.Image, Color>();

        /// <summary>A skill played without enough adrenaline: the bar shows (even empty) and flashes red.</summary>
        public static void AdrenalineShort() => _shortAt = Time.time;

        private static void AdrenalineFlash(Hud __instance)
        {
            float t = Time.time - _shortAt;
            bool on = t < ShortFlash;
            if (!on && BarColours.Count == 0 || __instance.m_adrenalineBarRoot == null)
            {
                return;
            }
            if (on)
            {
                __instance.m_adrenalineAnimator.SetBool("Visible", true);
                // (Empty, Valheim leaves the bar as it last drew it: its number and fill from before.)
                Player me = Player.m_localPlayer;
                if (me != null && me.GetAdrenaline() <= 0f)
                {
                    __instance.m_adrenalineText.text = "0";
                    __instance.m_adrenalineBarFast.SetValue(0f);
                    __instance.m_adrenalineBarSlow.SetValue(0f);
                }
                foreach (var image in __instance.m_adrenalineBarRoot.GetComponentsInChildren<UnityEngine.UI.Image>())
                {
                    if (!BarColours.ContainsKey(image))
                    {
                        BarColours[image] = image.color;
                    }
                    // Two pulses to red and back.
                    float k = Mathf.Abs(Mathf.Sin(t / ShortFlash * Mathf.PI * 2f));
                    Color was = BarColours[image];
                    image.color = Color.Lerp(was, new Color(1f, 0.1f, 0.05f, Mathf.Max(was.a, 0.8f)), k);
                }
                return;
            }
            foreach (var kv in BarColours)
            {
                if (kv.Key != null)
                {
                    kv.Key.color = kv.Value;
                }
            }
            BarColours.Clear();
        }

        // The combat log's adrenaline column: what each AddAdrenaline changed for the local player.
        private static bool AdrenalineBefore(Player __instance, float v, out float __state)
        {
            __state = __instance.GetAdrenaline();
            // A skill spends adrenaline and earns none: not Valheim's reward for staggering with it either (+5 a stagger,
            // from the enemy's Damage, or its owner's RPC a moment later).
            return !(v > 0f && CombatLog.AdrenalineReason == null && (object)__instance == Player.m_localPlayer
                     && Time.time - Combat.LastSkillBlow < 0.5f);
        }

        private static void AdrenalineAfter(Player __instance, float __state)
        {
            if ((object)__instance == Player.m_localPlayer)
            {
                float change = __instance.GetAdrenaline() - __state;
                if (Mathf.Abs(change) >= 0.05f)
                {
                    Plugin.Trace($"adrenaline: {change:+0.0;-0.0} ({CombatLog.AdrenalineReason ?? "Valheim"}) now {__instance.GetAdrenaline():0.0}");
                }
                CombatLog.AdrenalineChanged(__instance.GetAdrenaline() - __state);
            }
        }

                private static void IsBlocking(Humanoid __instance, ref bool __result)
        {
            Controller ctl = Owning(__instance);
            if (ctl != null)
            {
                __result = ctl.Blocking;
            }
        }

        private static void CurrentBlocker(Humanoid __instance, ref ItemDrop.ItemData __result)
        {
            Controller ctl = Owning(__instance);
            if (ctl != null)
            {
                __result = ctl.Blocker ?? __result;
            }
        }

        private static void DodgeInvincible(Player __instance, ref bool __result)
        {
            Controller ctl = Owning(__instance);
            if (ctl != null && ctl.Sim != null)
            {
                __result = ctl.Sim.Invincible();
            }
        }
    }
}
