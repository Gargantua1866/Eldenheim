using System.Linq;
using BepInEx.Configuration;

namespace Eldenheim
{
    public enum DodgeTrigger { Release, Press }

    /// <summary>What goes through the spells on a gamepad.</summary>
    public enum SpellSwitching { UseAndDpad, SkillButton, Dpad }

    /// <summary>Where the HUD names the held weapon's skill.</summary>
    public enum SkillNameSpot { AboveHotbar, ByForsakenPower, UnderFood, Off }

    /// <summary>Everything in the F1 menu (BepInEx Configuration Manager).</summary>
    public static class Settings
    {
        public static ConfigEntry<bool> Enabled;
        /// <summary>Enabled, with Elden Ring's data loaded: without it Valheim's own combat plays, untouched.</summary>
        public static bool On => Enabled.Value && GameData.Dir != null;
        public static ConfigEntry<string> EldenRingFolder;
        public static ConfigEntry<BepInEx.Configuration.KeyboardShortcut> ToggleKey;

        public static ConfigEntry<bool> SeparateSprint;
        public static ConfigEntry<DodgeTrigger> Dodge;

        public static readonly System.Collections.Generic.Dictionary<string, ConfigEntry<string>> Keyboard =
            new System.Collections.Generic.Dictionary<string, ConfigEntry<string>>();
        public static readonly System.Collections.Generic.Dictionary<string, ConfigEntry<string>> Gamepad =
            new System.Collections.Generic.Dictionary<string, ConfigEntry<string>>();

        public static ConfigEntry<bool> EmptyHandGuard;
        public static ConfigEntry<bool> BowBlock;
        public static ConfigEntry<bool> AutoReload;
        public static ConfigEntry<bool> BowWalkSpeed;
        public static ConfigEntry<bool> ValheimEmptyHanded;
        public static ConfigEntry<bool> GuardTowardCamera;
        public static ConfigEntry<bool> AttackTowardCamera;
        public static ConfigEntry<int> FreeAimVertical;
        public static ConfigEntry<bool> BetterJumping;
        public static ConfigEntry<bool> LeftJoystickInventory;
        public static ConfigEntry<bool> DodgeInInventory;
        public static ConfigEntry<int> LockSwitchFlick;
        public static ConfigEntry<int> LockOnRange;
        public static ConfigEntry<bool> NoLockOnRecentre;
        public static ConfigEntry<bool> CameraAutoRotation;
        public static ConfigEntry<bool> AutoLockOn;
        public static ConfigEntry<bool> AutoTarget;
        public static ConfigEntry<bool> LockOnDot;
        public static ConfigEntry<float> DamageScale;
        public static ConfigEntry<float> SkillDamageScale, SpellDamageScale;
        public static ConfigEntry<float> StartingEitr, EitrPerBoss;
        public static ConfigEntry<BepInEx.Configuration.KeyboardShortcut> BossRewardKey;
        /// <summary>For the spells carried; below 0: no limit.</summary>
        public static ConfigEntry<int> MemorySlots;
        public static ConfigEntry<bool> LockSpellSchools;
        public static ConfigEntry<SpellSwitching> SpellSwitch;
        public static ConfigEntry<float> PoiseScale;
        public static ConfigEntry<bool> SwingTrails;
        public static ConfigEntry<bool> IdleArrow;
        public static ConfigEntry<bool> WarfareBowHeavies, WarfareThrowing;
        public static ConfigEntry<bool> HitStop;
        public static ConfigEntry<int> KnockdownPercent;
        public static ConfigEntry<bool> GearPenalties;
        public static ConfigEntry<bool> WeaponPenalties;
        public static ConfigEntry<bool> FeintIframes;
        public static ConfigEntry<SkillNameSpot> SkillName;
        public static ConfigEntry<int> GuardBlowPercent;

        public static ConfigEntry<bool> ValheimIframes;
        public static ConfigEntry<bool> RemoveBlockForce;
        public static ConfigEntry<bool> SledgeAoeChargedOnly;
        public static ConfigEntry<float> WeaponKnockbackScale, SpellKnockbackScale;
        public static ConfigEntry<bool> ParrySound;
        public static ConfigEntry<int> ParryVolume;
        public static ConfigEntry<bool> IframeDebug;
        public static ConfigEntry<bool> HyperarmorDebug;
        public static ConfigEntry<bool> SkillsFree;
        public static ConfigEntry<bool> NoDamageRoll;

        /// <summary>The Weapon Skills choices beside the skills themselves.</summary>
        public const string ClassDefaultSkill = "Class default", NoSkill = "None";

        /// <summary>Bare hands' skill choices.</summary>
        public static readonly string[] BareSkills = { ClassDefaultSkill, "Kick", "Palm Blast", "Dryleaf Whirlwind" };

        /// <summary>A bare-hands class's own skill: the hand-to-hand arts' Elden Ring skills, the fists' Kick.</summary>
        public static string BareClassSkill(string dataClass) =>
            dataClass == "Dryleaf Arts" ? "Palm Blast" : dataClass == "Dane's Footwork" ? "Dryleaf Whirlwind" : "Kick";

        /// <summary>The staffs' Weapon Skills entry (they have no moveset to choose), and their skill unless another is chosen: the Carian Regal Scepter's.</summary>
        public const string Staffs = "Staffs", StaffSkill = "Carian Spinning Weapon";

        /// <summary>The weapon skills, as tools/extract.py's SKILL_ROWS names them (the data file's order is its own).</summary>
        public static readonly string[] SkillNames =
        {
            "Spinning Slash", "Double Slash", "Sword Dance", "Impaling Thrust", "Piercing Fang", "Repeating Thrust",
            "Square Off", "Unsheathe", "Overhead Stance", "Stamp", "Wild Strikes", "Spinning Strikes", "Lion's Claw",
            "Savage Lion's Claw", "Dryleaf Whirlwind", "Palm Blast", "Charge Forth", "Giant Hunt", "Storm Blade", "Storm Assault",
            "Stormcaller", "Vacuum Slice", "Phantom Slash", "Wing Stance", "Storm Stomp", "Determination", "Royal Knight's Resolve",
            "Earthshaker", "Kick", "Ground Slam", "Loretta's Slash", "Gravitas", "Waves of Darkness",
            "Flaming Strike", "Lightning Slash", "Poisonous Mist", "Chilling Mist", "Bloody Slash",
            "Raptor of the Mists", "Piercing Throw", "Scattershot Throw", "Flame of the Redmanes", "Black Flame Tornado", "Ice Spear",
            "Hoarfrost Stomp", "Thunderbolt", "Raging Beast", "Savage Claws", "Flame Skewer", "Flame Spear",
            "Weed Cutter", "Dynastic Sickleplay", "Blinkbolt", "Blinkbolt: Twinaxe", "Blinkbolt: Long-hafted Axe", "Lightning Ram",
            "Red Bear Hunt", "War Cry", "Braggart's Roar", "Barbaric Roar", "Beast's Roar", "Troll's Roar", "Hoarah Loux's Earthshaker",
            "Divine Beast Frost Stomp", "The Poison Flower Blooms Twice", "Aspects of the Crucible: Wings", "Spinning Gravity Thrust",
            "Carian Sovereignty", "Dragonwound Slash", "Moon-and-Fire Stance", "Devonia's Vortex", "White Light Charge", "Smithing Art Spears",
            "Flower Dragonbolt", "Solitary Moon Slash", "Flare, O Serpent", "Horn Calling", "Glintstone Dart", "Glintblade Phalanx",
            "Tremendous Phalanx", "Spinning Weapon", "Eruption", "Prelate's Charge", "Poison Moth Flight", "Surge of Faith",
            "Moonlight Greatsword", "Eochaid's Dancing Blade", "Night-and-Flame Stance", "Ruinous Ghostflame", "Wolf's Assault", "Storm Kick",
            "Thunderstorm", "Rosus's Summons", "Transient Moonlight", "Dynast's Finesse", "Zamor Ice Storm",
            "Ancient Lightning Spear", "Regal Beastclaw", "Ice Lightning Sword", "Onyx Lords' Repulsion", "I Command Thee, Kneel!",
            "Carian Spinning Weapon",
        };

        /// <summary>The skills that are the body's own, not a blade's: bows and crossbows have them too (extract.py's RANGED_SKILLS).</summary>
        private static readonly string[] BodySkills =
        {
            "Kick", "Storm Stomp", "Hoarfrost Stomp", "Divine Beast Frost Stomp", "Flame of the Redmanes", "Ground Slam", "Hoarah Loux's Earthshaker", "Blinkbolt", "Lightning Ram",
            "Beast's Roar", "War Cry", "Braggart's Roar", "Determination", "Royal Knight's Resolve", "Flare, O Serpent", "Raptor of the Mists",
        };

        /// <summary>The bows' skills, and the crossbows': the only ones they have (its own body's, not a blade's, beside those that shoot), and the ones that shoot theirs alone. (Raptor of the Mists: not the Greatbow's, which can't shoot in the air.)</summary>
        public static readonly string[] BowSkills = new[]
        {
            "Barrage", "Fan Shot", "Mighty Shot", "Sky Shot", "Enchanted Shot", "Through and Through", "Rain of Arrows", "Radahn's Rain", "Rancor Shot", "Igon's Drake Hunt",
        }.Concat(BodySkills).ToArray();
        public static readonly string[] CrossbowSkills = new[] { "Repeating Fire" }.Concat(BodySkills).ToArray();

        /// <summary>Those that shoot.</summary>
        public static readonly string[] ShotSkills = BowSkills.Concat(CrossbowSkills).Except(SkillNames).ToArray();

        /// <summary>The skills a weapon type (a Movesets key) can have.</summary>
        public static string[] SkillsFor(string key) => key == "Bows" ? BowSkills : key == "Crossbows" ? CrossbowSkills : SkillNames;

        /// <summary>Every skill, whichever weapons have it.</summary>
        public static System.Collections.Generic.IEnumerable<string> AllSkills => SkillNames.Concat(ShotSkills);

        private static readonly System.Collections.Generic.Dictionary<string, ConfigEntry<string>> Skills =
            new System.Collections.Generic.Dictionary<string, ConfigEntry<string>>();

        /// <summary>The skill chosen for a Valheim weapon type (a Movesets key).</summary>
        public static string SkillChoice(string key) =>
            Skills.TryGetValue(key, out ConfigEntry<string> e) ? ByCommaless.TryGetValue(e.Value, out string full) ? full : e.Value : ClassDefaultSkill;

        private static readonly System.Collections.Generic.Dictionary<string, string> ByCommaless = AllSkills.Distinct().ToDictionary(Commaless);

        /// <summary>A skill's name as the config file has it: mod managers' editors split a setting's choices at commas ("Flare, O Serpent").</summary>
        private static string Commaless(string skill) => skill.Replace(",", "");

        /// <summary>Test harness: a weapon type's Weapon Skills choice.</summary>
        public static void SetSkill(string key, string value)
        {
            if (Skills.TryGetValue(key, out ConfigEntry<string> e))
            {
                e.Value = Commaless(value);
            }
        }
        public static ConfigEntry<string> RadialWheelButton;
        public static ConfigEntry<bool> GuardCounterSound;
        public static ConfigEntry<int> GuardCounterVolume;
        public static ConfigEntry<int> GuardBreakVolume;
        public static ConfigEntry<int> SkillVolume;
        public static ConfigEntry<int> SpellVolume;

        public static ConfigEntry<bool> CombatLog;
        public static ConfigEntry<bool> EventLog;
        public static ConfigEntry<bool> HitboxDebug;
        /// <summary>The Elden Ring class each Valheim weapon type plays, by setting key (see <see cref="Movesets"/>).</summary>
        public static readonly System.Collections.Generic.Dictionary<string, ConfigEntry<string>> Moveset =
            new System.Collections.Generic.Dictionary<string, ConfigEntry<string>>();
        public static ConfigEntry<bool> ThrowSpears;
        public static ConfigEntry<bool> NegativeStamina;
        public static ConfigEntry<int> StaminaRegenRate;
        public static ConfigEntry<float> EitrRegenScale;
        public static ConfigEntry<bool> SneakStamina;
        public static ConfigEntry<int> SprintLean;

        // Action, keyboard default, gamepad default, description.
        private static readonly string[][] Actions =
        {
            new[] { "Dodge", "Valheim:Run", "<Gamepad>/buttonEast", "Roll or backstep. With SeparateSprint off, hold to sprint." },
            new[] { "Sprint", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress", "Hold to sprint. Only used when SeparateSprint is on." },
            new[] { "Jump", "Valheim:Jump", "<Gamepad>/buttonSouth", "Jump." },
            new[] { "LightAttack", "Valheim:Attack", "<Gamepad>/rightShoulder", "Light attack." },
            new[] { "HeavyAttack", "Valheim:SecondaryAttack", "<Gamepad>/rightTrigger", "Heavy attack. Hold to charge it." },
            new[] { "Guard", "Valheim:Block", "<Gamepad>/leftShoulder", "Guard, or attack with the left hand." },
            new[] { "Crouch", "Valheim:Crouch", "<Gamepad>/leftStickPress", "Crouch or stand up." },
            new[] { "Walk", "Valheim:ToggleWalk", "", "Switch between walking and running." },
            new[] { "Skill", "<Keyboard>/z", "<Gamepad>/leftTrigger", "Use the weapon's skill (Elden Ring's Ash of War). Choose skills under 5b - Weapon Skills. Some skills have a next part: press again for it. " +
                                                                  "Stance skills are held, then followed by a light or heavy attack. Skills cost adrenaline, and play weaker when you don't have enough. " +
                                                                  "With a staff or a seal in hand and SpellSwitching on SkillButton, the weapon skill happens when you let go of the button, not when you press it. " +
                                                                  "If Valheim's radial wheel is on the same gamepad button, it moves to RadialWheelButton. If sheathing is on it, that button won't sheathe while Eldenheim is active." },
            new[] { "LockOn", "<Keyboard>/capsLock", "<Gamepad>/rightStickPress", "Lock on to an enemy. With no enemy to lock on to, it recentres the camera if NoLockOnRecentre is off." },
            new[] { "TwoHandModifier", "Valheim:Use", "Valheim:JoyUse", "Hold this and press light attack to two-hand the right weapon, or guard to two-hand the left one. Hold it while equipping an item to put the item in the left hand. " +
                                                                       "On a gamepad, hold it for a moment before equipping. A quick tap equips to the right hand." },
            new[] { "SpellSwitch", "<Keyboard>/q", "<Gamepad>/dpad/up", "With a staff or a seal in hand: tap for the next spell, or hold to go back to the first, like up on the D-pad in Elden Ring. On a gamepad, see SpellSwitching." },
            new[] { "FirstSpell", "", "", "With a staff or a seal in hand: back to the first spell at once. Holding SpellSwitch does the same. On a gamepad, see SpellSwitching." },
            new[] { "NextSpell", "<Keyboard>/rightArrow", "<Gamepad>/dpad/right", "With a staff or a seal in hand: the next spell. Hold it to go on. On a gamepad, see SpellSwitching." },
            new[] { "PreviousSpell", "<Keyboard>/leftArrow", "<Gamepad>/dpad/left", "With a staff or a seal in hand: the previous spell. Hold it to go on. On a gamepad, see SpellSwitching." },
        };

        /// <summary>
        /// The weapon classes a Valheim weapon can play, by their menu names
        /// (see <see cref="Shown"/> for those the sandbox calls otherwise).
        /// </summary>
        /// <summary>
        /// The classes by Elden Ring weapon type, in the order the game lists
        /// them (a type's own styles after its plain class): each group's first
        /// entry is its divider line in the F1 dropdown (MovesetChoices).
        /// </summary>
        public static readonly string[][] ErClassGroups =
        {
            new[] { "Daggers", "Dagger", "Erdsteel Dagger", "Main-gauche" },
            new[] { "Throwing Blades", "Smithscript Dagger" },
            new[] { "Straight Swords", "Longsword", "Warhawk's Talon", "Carian Knight's Sword" },
            new[] { "Light Greatswords", "Milady" },
            new[] { "Greatswords", "Claymore", "Knight's Greatsword" },
            new[] { "Colossal Swords", "Greatsword", "Zweihander", "Godslayer's Greatsword" },
            new[] { "Thrusting Swords", "Rapier", "Estoc", "Rogier's Rapier" },
            new[] { "Heavy Thrusting Swords", "Bloody Helice", "Great Épée", "Godskin Stitcher" },
            new[] { "Curved Swords", "Scimitar", "Beastman's Curved Sword", "Shamshir", "Flowing Curved Sword" },
            new[] { "Curved Greatswords", "Dismounter", "Zamor Curved Sword" },
            new[] { "Katanas", "Uchigatana", "Serpentbone Blade", "Meteoric Ore Blade" },
            new[] { "Great Katanas", "Great Katana", "Rakshasa's Great Katana" },
            new[] { "Twinblades", "Twinblade", "Godskin Peeler" },
            new[] { "Axes", "Battle Axe", "Hand Axe", "Warped Axe", "Smithscript Axe" },
            new[] { "Greataxes", "Greataxe", "Crescent Moon Axe" },
            new[] { "Hammers", "Mace", "Morning Star", "Stone Club" },
            new[] { "Flails", "Flail" },
            new[] { "Great Hammers", "Great Mace", "Smithscript Hammer" },
            new[] { "Colossal Weapons", "Prelate's Inferno Crozier", "Giant-Crusher", "Golem's Halberd" },
            new[] { "Spears", "Short Spear", "Smithscript Spear", "Cross-Naginata", "Swift Spear" },
            new[] { "Great Spears", "Lance", "Spear of the Impaler", "Messmer Soldier's Spear" },
            new[] { "Halberds", "Glaive", "Banished Knight's Halberd", "Guardian's Swordspear", "Lucerne" },
            new[] { "Reapers", "Scythe", "Grave Scythe" },
            new[] { "Whips", "Whip" },
            new[] { "Fists", "Fist" },
            new[] { "Hand-to-Hand Arts", "Dryleaf Arts", "Dane's Footwork" },
            new[] { "Claws", "Hookclaws", "Raptor Talons" },
            new[] { "Beast Claws", "Beast Claw" },
            new[] { "Torches", "Torch" },
        };

        /// <summary>
        /// The weapon classes a Valheim weapon can play, by their menu names
        /// (see <see cref="Shown"/> for those the sandbox calls otherwise).
        /// </summary>
        public static readonly string[] ErClasses = ErClassGroups.SelectMany(g => g.Skip(1)).ToArray();

        /// <summary>The bows' classes, and the crossbows'.</summary>
        private static readonly string[] BowClasses = { "Light Bow", "Bow", "Greatbow" }, CrossbowClasses = { "Arbalest", "Pulley Crossbow", "Spread Crossbow" };

        /// <summary>The classes a weapon type (a Movesets key) can play.</summary>
        public static string[] ClassesFor(string key) => key == "Bows" ? BowClasses : key == "Crossbows" ? CrossbowClasses : ErClasses;

        /// <summary>
        /// The F1 dropdown's entries: each type's divider ("---Straight Swords---", bold light blue:
        /// InputDrawer.PatchDropdowns turns on rich text in the list), then its classes.
        /// </summary>
        private static readonly string[] MovesetChoices =
            ErClassGroups.SelectMany(g => g.Skip(1).Prepend("<b><color=#6EC6FF>---" + g[0] + "---</color></b>")).ToArray();

        private static bool IsDivider(string value) => value != null && value.Contains("---");

        /// <summary>MovesetChoices, with the dividers left out of the config file's list: mod managers' editors read that, and show their tags.</summary>
        private sealed class MovesetList : AcceptableValueList<string>
        {
            public MovesetList(string[] choices) : base(choices)
            {
            }

            public override string ToDescriptionString() => "# Acceptable values: " + string.Join(", ", AcceptableValues.Where(v => !IsDivider(v)));
        }

        // Setting key, default class, what it covers and the notable choices. Listed in this order.
        private static readonly string[][] Movesets =
        {
            new[] { "BareHands", "Fist", "Used with nothing in your hands. Fist is the Caestus's moveset. Dryleaf Arts and Dane's Footwork punch and kick, " +
                                        "and Dane's Footwork kicks more." },
            new[] { "OneHandedSwords", "Longsword", "Valheim's one-handed swords. Longsword is Elden Ring's standard straight sword. Warhawk's Talon and Carian Knight's Sword are straight swords with their own attacks. " +
                                                    "Shamshir is a curved sword with sweeping slashes. Flowing Curved Sword has its own charged heavies." },
            new[] { "TwoHandedSwords", ClassDefault, "Valheim's two-handed swords, such as Krom. Class default is Claymore, and Knight's Greatsword for the bastard swords in Therzie's Warfare. Claymore and Knight's Greatsword are greatswords with different attacks. " +
                                                   "Milady is a light greatsword. Zamor Curved Sword is a curved greatsword with its own attacks." },
            new[] { "Knives", "Dagger", "Valheim's knives. Paired knives, such as Skoll and Hati, use the class's power stance. " +
                                        "Smithscript Dagger throws the knife with every attack, and the knife reforms in your hand. " +
                                        "Main-gauche in the left hand power-stances with a Rapier in the right." },
            new[] { "OneHandedClubs", ClassDefault, "Valheim's one-handed clubs and maces. Class default is Morning Star, and Mace for dual maces, which use the class's power stance. Mace is Elden Ring's standard hammer. Morning Star and Stone Club have some attacks of their own." },
            new[] { "TwoHandedClubs", ClassDefault, "Valheim's sledges. Class default is Giant-Crusher for the Demolisher and the Nord, Thunderblood and Frostfire sledges, Crescent Moon Axe for the battlehammers in Therzie's Warfare, and Great Mace for the others. Smithscript Hammer's heavy attacks spin and throw the sledge. It makes its area attack where it lands, " +
                                                      "then reforms in your hand." },
            new[] { "OneHandedAxes", ClassDefault, "Valheim's one-handed axes. Class default is Hand Axe, and Warped Axe for Jotun Bane and the Dwarven Axe in Therzie's Warfare. Dual axes use the class's power stance. Battle Axe is Elden Ring's standard axe. Hand Axe and Warped Axe have some attacks of their own. " +
                                                  "Smithscript Axe's heavy attacks throw the axe, which reforms in your hand." },
            new[] { "TwoHandedAxes", "Greataxe", "Valheim's battleaxes." },
            new[] { "Polearms", ClassDefault, "Valheim's atgeirs. Class default is Glaive, and Lance for the lances in Therzie's Warfare. Glaive is Elden Ring's standard halberd. Lucerne has its own heavy attacks. Banished Knight's Halberd swings like a great spear. Guardian's Swordspear has its own attacks." },
            new[] { "Spears", ClassDefault, "Valheim's spears. Class default is Smithscript Spear. In Therzie's Warfare, war pikes default to Guardian's Swordspear and tridents to Spear of the Impaler. Smithscript Spear's heavy attacks throw the spear, which reforms in your hand unless ThrowSpears is on. " +
                                                   "Spear of the Impaler's charged heavy throws it too. The other classes don't. Cross-Naginata is a spear with its own attacks." },
            new[] { "Knuckles", "Hookclaws", "Valheim's knuckles and claws, worn on both hands. Hookclaws is Elden Ring's standard claw. Raptor Talons has some attacks of its own. " +
                                        "Beast Claw is from Shadow of the Erdtree. Fist is the Caestus's moveset." },
            new[] { "PairedSwords", ClassDefault, "Paired swords from other mods, such as Therzie's Warfare. They use the class's power stance. Class default is Longsword, and Scimitar for Warfare's blackmetal and flametal pairs." },
            new[] { "Scythes", "Scythe", "Scythes from other mods, such as Therzie's Warfare. Dual scythes use the class's power stance. Grave Scythe is Elden Ring's standard reaper. Scythe has some attacks of its own." },
            new[] { "Bows", ClassDefault, "Valheim's bows. Class default is Bow, and Greatbow for the greatbows in Therzie's Warfare. Bow shoots as far as Valheim's bows do. Light Bow shoots quickly out of a roll, a backstep, a sprint or a jump, but not as far. " +
                                   "Greatbow is slow to draw, and its arrows fly furthest and hit hardest." },
            new[] { "Crossbows", "Arbalest", "Valheim's crossbows. They can be held in either hand, or one in each hand. Arbalest shoots one bolt. Pulley Crossbow shoots three weaker bolts in a row, uses three bolts and reloads 15% slower. Spread Crossbow shoots ten weaker bolts in a cone, uses six bolts and reloads 30% slower. Up to three of the ten can hit the same target." },
            new[] { "ThrowingAxes", "Smithscript Axe", "Throwing axes from other mods, such as Therzie's Warfare. A pair uses the class's power stance. Smithscript Axe's heavy attacks throw one axe from the stack each time." },
        };

        /// <summary>Menu names that differ from the sandbox class they play.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> Shown =
            new System.Collections.Generic.Dictionary<string, string> {
                { "Knight's Greatsword", "Inseparable Sword" }, { "Great Épée", "Great Epee" }, { "Bloody Helice", "Heavy Thrusting Sword" },
                { "Scimitar", "Curved Sword" }, { "Dismounter", "Curved Greatsword" }, { "Mace", "Club" }, { "Great Mace", "Great Hammer" },
                { "Lance", "Great Spear" }, { "Glaive", "Halberd" }, { "Scythe", "Reaper" }, { "Hookclaws", "Claw" }, { "Prelate's Inferno Crozier", "Colossal Weapon" },
            };

        /// <summary>Earlier saved values, and what they are called now.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> Renamed = new System.Collections.Generic.Dictionary<string, string>
        {
            { "InseparableSword", "Knight's Greatsword" }, { "Inseparable Sword", "Knight's Greatsword" }, { "Colossal Sword", "Greatsword" },
            { "Heavy Thrusting Sword", "Bloody Helice" }, { "Curved Sword", "Scimitar" }, { "Curved Greatsword", "Dismounter" }, { "Club", "Mace" },
            { "Great Hammer", "Great Mace" }, { "Great Spear", "Lance" }, { "Halberd", "Glaive" }, { "Reaper", "Scythe" }, { "Claw", "Hookclaws" }, { "Colossal Weapon", "Prelate's Inferno Crozier" },
            { "Crossbow", "Arbalest" },
        };

        public static ConfigEntry<bool> PerWeaponMovesets, PerWeaponSkills;
        /// <summary>The wheel pages' starred entries, in the order starred ('|' between them).</summary>
        public static ConfigEntry<string> FavoriteSkills, FavoriteMovesets, FavoriteSpells;
        public static ConfigEntry<float> AdrenalineCostScale;

        /// <summary>An item's own moveset and skill (PerWeaponMovesets, PerWeaponSkills): kept in its custom data, saved with it.</summary>
        public const string ItemMoveset = "eldenheim.moveset", ItemSkill = "eldenheim.skill";

        /// <summary>An item's own choice (ItemMoveset, ItemSkill), or null.</summary>
        public static string ItemChoice(ItemDrop.ItemData item, string what) =>
            item?.m_customData != null && item.m_customData.TryGetValue(what, out string v) && !string.IsNullOrEmpty(v)
                ? (what == ItemMoveset && Renamed.TryGetValue(v, out string now) ? now : v) : null;

        /// <summary>Sets (null: clears) an item's own choice; the held weapons are mapped again.</summary>
        public static void SetItemChoice(ItemDrop.ItemData item, string what, string value)
        {
            if (item == null)
            {
                return;
            }
            if (item.m_customData == null)
            {
                item.m_customData = new System.Collections.Generic.Dictionary<string, string>();
            }
            if (value == null)
            {
                item.m_customData.Remove(what);
            }
            else
            {
                item.m_customData[what] = value;
            }
            MovesetVersion++;
        }

        /// <summary>The moveset choice that leaves each weapon its own default (Controller.UniqueMoveset), else its type's (ClassDefaults).</summary>
        public const string ClassDefault = "Class default";

        /// <summary>The types with the choice ClassDefault: what it plays, and the default (written in every config file) before the version that brought it.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, (string Class, string Was, System.Version Since)> ClassDefaults =
            new System.Collections.Generic.Dictionary<string, (string, string, System.Version)>
            {
                { "TwoHandedClubs", ("Great Mace", "Great Mace", new System.Version(1, 0, 3)) },
                { "OneHandedClubs", ("Morning Star", "Morning Star", new System.Version(1, 0, 4)) },
                { "OneHandedAxes", ("Hand Axe", "Hand Axe", new System.Version(1, 0, 4)) },
                { "PairedSwords", ("Longsword", "Scimitar", new System.Version(1, 0, 4)) },
                { "Bows", ("Bow", "Bow", new System.Version(1, 0, 4)) },
                { "TwoHandedSwords", ("Claymore", "Claymore", new System.Version(1, 0, 5)) },
                { "Polearms", ("Glaive", "Glaive", new System.Version(1, 0, 5)) },
                { "Spears", ("Smithscript Spear", "Smithscript Spear", new System.Version(1, 0, 5)) },
            };

        /// <summary>Whether a weapon type's movesets have the choice ClassDefault.</summary>
        public static bool HasClassDefault(string key) => key != null && ClassDefaults.ContainsKey(key);

        /// <summary>What ClassDefault plays for a type's weapons that have no default of their own (a menu name).</summary>
        public static string TypeDefault(string key) => ClassDefaults[key].Class;

        /// <summary>The menu name of the class chosen for a weapon type (as F1 lists it).</summary>
        public static string MovesetChoice(string key) => Moveset.TryGetValue(key, out ConfigEntry<string> e) ? e.Value : null;

        /// <summary>Sets a weapon type's class (a menu name), as F1 does.</summary>
        public static void SetMoveset(string key, string menuName)
        {
            if (Moveset.TryGetValue(key, out ConfigEntry<string> e) && (ClassesFor(key).Contains(menuName) || menuName == ClassDefault && HasClassDefault(key)))
            {
                e.Value = menuName;
            }
        }

        /// <summary>The sandbox class a menu name plays (most are the same).</summary>
        /// <summary>The menu name of a sandbox class (most are the same).</summary>
        public static string MenuName(string dataClass)
        {
            foreach (var e in Shown)
            {
                if (e.Value == dataClass)
                {
                    return e.Key;
                }
            }
            return dataClass;
        }

        public static string DataClass(string menuName) =>
            menuName != null && Shown.TryGetValue(menuName, out string data) ? data : menuName;

        /// <summary>A class's line for the wheel: its Elden Ring weapon type.</summary>
        public static string MovesetDescription(string menuName)
        {
            switch (menuName)
            {
                case "Light Bow": return "Elden Ring's light bows.\n\nShoots quickly out of a roll, a backstep, a sprint or a jump. Arrows fly slower and drop sooner. Each shot does less damage and costs less stamina.";
                case "Bow": return "Elden Ring's bows.\n\nArrows fly as fast and as far as in Valheim.";
                case "Greatbow": return "Elden Ring's greatbows.\n\nSlow to draw. You can't walk or jump while you draw or shoot. Arrows fly furthest and straightest. Each shot does the most damage and costs the most stamina.";
                // (After Elden Ring's own text: SkillWheel.)
                case "Arbalest": return "Shoots one bolt.";
                case "Pulley Crossbow": return "Shoots three bolts one after another. Each does 45% of a normal shot's damage. A shot uses three bolts from your inventory, and reloading takes 15% longer than with Arbalest.";
                case "Spread Crossbow": return "Shoots ten bolts in a cone. Each does 50% of a normal shot's damage, and up to three can hit the same target. A shot uses six bolts from your inventory. With fewer than six left, it shoots only those. Reloading takes 30% longer than with Arbalest.";
            }
            string[] group = ErClassGroups.FirstOrDefault(g => g.Skip(1).Contains(menuName));
            return group == null ? "" : $"Elden Ring's {menuName} moveset ({group[0]}).\n\nThe held weapon plays its attacks, guard and power stance.";
        }

        /// <summary>The ER class chosen for a Valheim weapon type (a Movesets key).</summary>
        public static string ClassFor(string key) => Moveset.TryGetValue(key, out ConfigEntry<string> e) ? DataClass(e.Value == ClassDefault ? TypeDefault(key) : e.Value) : null;

        /// <summary>Bumped whenever a moveset choice changes, so the held weapon is mapped again.</summary>
        public static int MovesetVersion;

        /// <summary>Test switch (the setting command): elbows and wrists kept out of the torso.</summary>
        public static bool ArmsOutOfTorso = true;

        // The F1 menu's sections, numbered so they list in this order. Those
        // marked (server) follow the server's values in multiplayer (BalanceSync).
        public const string GENERAL = "1 - General", CONTROLS = "2 - Controls", KEYBOARD = "3 - Keyboard & Mouse", GAMEPAD = "4 - Gamepad",
            MOVESETS = "5 - Movesets", SKILLS = "5b - Weapon Skills", COMBAT = "6 - Combat (server)", RANGED = "6b - Ranged Weapon (server)", STAMINA = "7 - Stamina & Movement (server)", VISUALS = "8 - Visuals",
            SOUND = "9 - Sound", DEBUG = "Debug";

        private static System.Collections.Generic.Dictionary<ConfigDefinition, string> _orphans;

        /// <summary>c.Bind, keeping a value saved under the setting's earlier section.</summary>
        private static ConfigEntry<T> Bind<T>(ConfigFile c, string section, string key, T value, ConfigDescription description, params string[] was)
        {
            foreach (string old in was)
            {
                if (_orphans != null && _orphans.TryGetValue(new ConfigDefinition(old, key), out string saved))
                {
                    _orphans[new ConfigDefinition(section, key)] = saved;
                    _orphans.Remove(new ConfigDefinition(old, key));
                }
            }
            return c.Bind(section, key, value, description);
        }

        /// <summary>Whether the config file was last saved by an earlier version (BepInEx's first line: "... by plugin Eldenheim v1.0.1").</summary>
        private static bool SavedBefore(ConfigFile c, System.Version version)
        {
            string head = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.ReadLines(c.ConfigFilePath).FirstOrDefault() ?? "" : "";
            return System.Version.TryParse(head.Substring(head.LastIndexOf('v') + 1), out System.Version by) && by < version;
        }

        private static ConfigEntry<T> Bind<T>(ConfigFile c, string section, string key, T value, string description, params string[] was) =>
            Bind(c, section, key, value, new ConfigDescription(description), was);

        public static void Bind(ConfigFile c)
        {
            _orphans = HarmonyLib.Traverse.Create(c).Property("OrphanedEntries").GetValue<System.Collections.Generic.Dictionary<ConfigDefinition, string>>();
            // Where each setting was before the sections were numbered.
            const string behaviour = "Input - Behaviour", balance = "Balance", visuals = "Visuals", sound = "Sound", weapons = "Weapons";
            // Settings that are gone (renamed with no carry-over, or replaced): out of the file.
            foreach (ConfigDefinition gone in new[] { new ConfigDefinition(balance, "KnockdownShare"), new ConfigDefinition(balance, "GuardBlowAt"), new ConfigDefinition(CONTROLS, "Auto-Target"),
                         new ConfigDefinition(MOVESETS, "CrudeBow"), new ConfigDefinition(SKILLS, "CrudeBow"), new ConfigDefinition(COMBAT, "BaseEitr") })
            {
                _orphans?.Remove(gone);
            }

            // What was 20 and 10 at first and never changed goes to the new defaults.
            string[] file = System.IO.File.Exists(c.ConfigFilePath) ? System.IO.File.ReadAllLines(c.ConfigFilePath) : new string[0];
            foreach ((string key, float was) in new[] { ("StartingEitr", 20f), ("EitrPerBoss", 10f) })
            {
                if (Sim.SettingsFile.AtOldDefault(file, key, was))
                {
                    _orphans?.Remove(new ConfigDefinition(COMBAT, key));
                }
            }

            // (Read before the first Bind saves the file with this version in its head.)
            var toClassDefault = ClassDefaults.Where(d => SavedBefore(c, d.Value.Since)).ToDictionary(d => d.Key, d => d.Value.Was);

            Enabled = Bind(c, GENERAL, "Enabled", true, "Turns Eldenheim on. When off, you play with Valheim's own combat.", "General");
            EldenRingFolder = Bind(c, GENERAL, "EldenRingFolder", "", "The folder Elden Ring is installed in, such as D:\\SteamLibrary\\steamapps\\common\\ELDEN RING. "
                + "Eldenheim makes its animations and data from your own Elden Ring files there (it only reads them). Empty: Steam's usual folders are searched.");
            // (Empty, not new(): reading the type's static field is what teaches BepInEx to save it. Without that, and with no mod
            // loaded before that had done so (the Configuration Manager does), this threw and nothing of Eldenheim loaded.)
            ToggleKey = Bind(c, GENERAL, "ToggleKey", BepInEx.Configuration.KeyboardShortcut.Empty, "Key that turns Eldenheim on and off. Not set by default.", "General");

            // Listed in this order (F1 sorts by name otherwise).
            int order = 100;
            ConfigDescription Controls(string text, AcceptableValueBase range = null) =>
                new ConfigDescription(text, range, new ConfigurationManagerAttributes { Order = order-- });
            SeparateSprint = Bind(c, CONTROLS, "SeparateSprint", false, Controls(
                "Off (Elden Ring): one button does both. Tap Dodge to dodge, hold it to sprint. On: Dodge only dodges, and Sprint has its own button."), behaviour);
            Dodge = Bind(c, CONTROLS, "DodgeTrigger", DodgeTrigger.Release, Controls(
                "Release (Elden Ring): you dodge when you let go of the button. Press: you dodge as soon as you press it. " +
                "With Press, turn SeparateSprint on as well, or you can't sprint."), behaviour);
            EmptyHandGuard = Bind(c, CONTROLS, "EmptyHandGuard", false, Controls(
                "What the guard button does when your left hand is empty. Off (Elden Ring): it throws a left punch. " +
                "On (Valheim): you guard with the right-hand weapon, held in both hands."), behaviour);
            ValheimEmptyHanded = Bind(c, CONTROLS, "ValheimEmptyHanded", false, Controls(
                "On: with both hands empty, you move, jump and fight as in Valheim. " +
                "Off: you fight with Elden Ring's fists, using the BareHands moveset."));
            GuardTowardCamera = Bind(c, CONTROLS, "GuardTowardCamera", false, Controls(
                "Which way you face while guarding without lock-on. Off (Elden Ring): the way you move. On (Valheim): the way the camera looks, " +
                "so you step sideways and backward. EmptyHandGuard's guard follows this too."));
            AttackTowardCamera = Bind(c, CONTROLS, "AttackTowardCamera", false, Controls(
                "Which way attacks and skills go without lock-on. Off (Elden Ring): the way you face or move. On (Valheim): the way the camera looks when you attack. " +
                "During the attack you can only turn as far as that attack allows. With UnlockedAimAssist on, its target comes first."));
            SpellSwitch = Bind(c, CONTROLS, "SpellSwitching", SpellSwitching.UseAndDpad, Controls(
                "How you change spells with a staff or a seal in hand. " +
                "UseAndDpad: hold TwoHandModifier (Use) and press the D-pad. Right is the next spell and left the previous one. Up is SpellSwitch: tap it for the next spell, hold it for the first. " +
                "SkillButton: hold the skill button and press light attack for the next spell, guard for the previous one, or heavy attack for the first. A weapon in your other hand uses its skill when you let go of the skill button. " +
                "Dpad: right and left on the D-pad change spells on their own and no longer move through the hotbar. Up still needs TwoHandModifier. " +
                "A spell button you move off the D-pad works on its own with every setting, and so do the keyboard's spell keys. " +
                "Choose the spells you carry on the radial wheel's Spells page."));
            // Was InstantJump (its jump part): a saved choice carries over.
            if (_orphans != null && _orphans.TryGetValue(new ConfigDefinition(CONTROLS, "InstantJump"), out string instant))
            {
                _orphans.Remove(new ConfigDefinition(CONTROLS, "InstantJump"));
                _orphans[new ConfigDefinition(CONTROLS, "BetterJumping")] = instant;
            }
            BetterJumping = Bind(c, CONTROLS, "BetterJumping", true, Controls(
                "On (Valheim): you leave the ground as soon as you jump, and keep running or sprinting when you land with a direction held. " +
                "Off (Elden Ring): you crouch before each jump and stop for each landing. " +
                "Long falls and jump attacks land the same way with either setting."));
            FreeAimVertical = Bind(c, CONTROLS, "FreeAimVertical", 10, Controls(
                "Without lock-on, attacks tilt up or down with the camera by up to this many degrees, as in Elden Ring. 0 turns it off.", new AcceptableValueRange<int>(0, 30)));
            LockOnRange = Bind(c, CONTROLS, "LockOnRange", 30, Controls(
                "How close an enemy must be to lock on, in metres. The lock breaks at 1.5 times this distance.",
                new AcceptableValueRange<int>(10, 60)));
            NoLockOnRecentre = Bind(c, CONTROLS, "NoLockOnRecentre", true, Controls(
                "What the lock-on button does when there is no enemy to lock on to. On: nothing. Off (Elden Ring): it recentres the camera behind you."));
            CameraAutoRotation = Bind(c, CONTROLS, "CameraAutoRotation", true, Controls(
                "Gamepad only. On (Elden Ring): without lock-on, the camera slowly turns to follow the way you move. " +
                "It waits 3 seconds after you use the right stick. Off: only the right stick turns the camera."));
            LockSwitchFlick = Bind(c, CONTROLS, "LockOnSwitchFlick", 45,
                Controls("How far to flick the mouse left or right to switch lock-on targets, in pixels within about 0.2 seconds. Higher values need a bigger flick. " +
                         "On a gamepad, push the right stick instead.",
                    new AcceptableValueRange<int>(10, 400)), behaviour);
            AutoLockOn = Bind(c, CONTROLS, "ToggleAutoLock-On", false, Controls(
                "On: when your locked-on target dies, you lock on to the enemy nearest the crosshair, as with Elden Ring's Auto Lock-On. Off: the lock ends."));
            AutoTarget = Bind(c, CONTROLS, "UnlockedAimAssist", false, Controls(
                "On: attacks without lock-on turn toward the nearest enemy within 6 metres in the direction you push or face. " +
                "They turn only as far as the attack allows. This is Elden Ring's Auto Target."));
            LeftJoystickInventory = Bind(c, CONTROLS, "LeftJoystickInventory", true, Controls(
                "Gamepad, with the inventory open. On: the left stick walks and the D-pad moves the selection. " +
                "Off (Valheim): both move the selection and you stand still."));
            DodgeInInventory = Bind(c, CONTROLS, "DodgeInInventory", true, Controls(
                "Gamepad, with the inventory open. On: B dodges and sprints, and Y closes the inventory. B still closes windows opened from the inventory, " +
                "such as the split and skills windows. Off (Valheim): B closes the inventory."));

            // Listed in the table's order, with the wheel's button after Skill.
            int input = 1000;
            foreach (string[] a in Actions)
            {
                input -= 2;
                Keyboard[a[0]] = Bind(c, KEYBOARD, a[0], a[1], new ConfigDescription(
                    a[3] + " To rebind, click Set and press a key or mouse button. 'Valheim:Name' uses whatever that button is bound to in Valheim. " +
                    "You can also type an input path such as <Keyboard>/capsLock.", null, InputDrawer.For(gamepad: false, input)), "Input - Keyboard & Mouse");
                Gamepad[a[0]] = Bind(c, GAMEPAD, a[0], a[2], new ConfigDescription(
                    a[3] + " To rebind, click Set and press a gamepad button. 'Valheim:Name' uses whatever that button is bound to in Valheim (JoyUse is its Use button). " +
                    "You can also type an input path such as <Gamepad>/buttonEast. Leave empty for no button.", null, InputDrawer.For(gamepad: true, input)),
                    "Input - Gamepad");
                if (a[0] == "Skill")
                {
                    RadialWheelButton = Bind(c, GAMEPAD, "RadialWheelButton", "<Gamepad>/dpad/down", new ConfigDescription(
                        "The button you hold for Valheim's radial wheel when the Skill button has taken the wheel's own button. That happens in Valheim's " +
                        "alternative gamepad layouts, which have the wheel on the left trigger. On D-pad down, a tap still sits. Leave empty to keep the wheel where it is.",
                        null, InputDrawer.For(gamepad: true, input - 1)), CONTROLS);
                }
            }
            // FirstSpell's old buttons, SpellSwitch's now.
            foreach (var buttons in new[] { Keyboard, Gamepad })
            {
                if (buttons["FirstSpell"].Value == buttons["SpellSwitch"].Value)
                {
                    buttons["FirstSpell"].Value = "";
                }
            }
            // The modifier's old gamepad default (Y, which also opens the inventory): Valheim's Use button now.
            if (Gamepad["TwoHandModifier"].Value == "<Gamepad>/buttonNorth")
            {
                Gamepad["TwoHandModifier"].Value = "Valheim:JoyUse";
            }

            int movesetOrder = Movesets.Length;
            foreach (string[] m in Movesets)
            {
                // A saved choice under an earlier name keeps its moveset.
                foreach (string section in new[] { weapons, MOVESETS })
                {
                    var def = new ConfigDefinition(section, m[0]);
                    if (_orphans != null && _orphans.TryGetValue(def, out string old) && Renamed.TryGetValue(old, out string now))
                    {
                        _orphans[def] = now;
                    }
                    // The type's old default, written in every config file: the class default now.
                    if (toClassDefault.TryGetValue(m[0], out string was) && _orphans != null && _orphans.TryGetValue(def, out string saved) && saved == was)
                    {
                        _orphans[def] = ClassDefault;
                    }
                }
                // In Elden Ring's order (renamed saved values are mapped above).
                ConfigEntry<string> entry = Bind(c, MOVESETS, m[0], m[1],
                    new ConfigDescription(m[2] + (ClassesFor(m[0]) == ErClasses ? " You can pick any class for any weapon type." : ""), new MovesetList((ClassesFor(m[0]) == ErClasses ? MovesetChoices : ClassesFor(m[0])).Prepend(ClassDefault).Skip(HasClassDefault(m[0]) ? 0 : 1).ToArray()),
                        new ConfigurationManagerAttributes { Order = movesetOrder-- }), weapons);
                // A divider line in the dropdown is no moveset: picking one keeps the last.
                string kept = IsDivider(entry.Value) ? m[1] : entry.Value;
                if (entry.Value != kept)
                {
                    entry.Value = kept;
                }
                entry.SettingChanged += (_, __) =>
                {
                    if (IsDivider(entry.Value))
                    {
                        entry.Value = kept;
                        return;
                    }
                    kept = entry.Value;
                    MovesetVersion++;
                };
                Moveset[m[0]] = entry;
            }
            int skillOrder = Movesets.Length;
            // Bare hands: their own short list (below).
            foreach (string[] m in Movesets.Where(m => m[0] != "BareHands"))
            {
                // Saved before the commas were dropped.
                var def = new ConfigDefinition(SKILLS, m[0]);
                if (_orphans != null && _orphans.TryGetValue(def, out string old))
                {
                    _orphans[def] = Commaless(old);
                }
                var skillChoices = new[] { ClassDefaultSkill, NoSkill }.Concat(SkillsFor(m[0]).Select(Commaless)).ToArray();
                if (SkillsFor(m[0]) != SkillNames)
                {
                    Skills[m[0]] = Bind(c, SKILLS, m[0], ClassDefaultSkill, new ConfigDescription(
                        (m[0] == "Crossbows" ? "The skill crossbows use. Class default is Repeating Fire for the Ripper and none for the others. Flare O Serpent only works with Arbalest."
                            : "The skill these bows use. Class default is Barrage for Light Bow, Mighty Shot for Bow and Through and Through for Greatbow. Raptor of the Mists doesn't work with Greatbow.") +
                        " To shoot with a skill, hold the skill button, then press light attack. A heavy attack shoots the next kind of arrow or bolt in your inventory.",
                        new AcceptableValueList<string>(skillChoices), new ConfigurationManagerAttributes { Order = skillOrder-- }));
                    continue;
                }
                Skills[m[0]] = Bind(c, SKILLS, m[0], ClassDefaultSkill, new ConfigDescription(
                    "The skill these weapons use. Class default is the skill listed here for the weapon's class, or none if the class isn't listed. " +
                    "Curved Swords: Spinning Slash. Straight Swords: Square Off. Thrusting Swords: Impaling Thrust. Katanas: Unsheathe. " +
                    "Great Katanas: Overhead Stance. Greatswords: Stamp. Axes: Wild Strikes. Halberds: Charge Forth. Clubs and maces: Kick. " +
                    "Any skill works on any weapon. Some have different animations for different weapon sizes.", new AcceptableValueList<string>(skillChoices), new ConfigurationManagerAttributes { Order = skillOrder-- }));
            }
            Skills["BareHands"] = Bind(c, SKILLS, "BareHands", ClassDefaultSkill, new ConfigDescription(
                "The skill you use with nothing in your hands. Class default is Kick for Fist, Palm Blast for Dryleaf Arts and Dryleaf Whirlwind " +
                "for Dane's Footwork.", new AcceptableValueList<string>(BareSkills), new ConfigurationManagerAttributes { Order = skillOrder-- }));
            PerWeaponMovesets = Bind(c, MOVESETS, "PerWeaponMovesets", false,
                new ConfigDescription("On: you can give each weapon its own moveset. Hold the weapon and pick one on the radial wheel's Eldenheim page. " +
                                      "The choice stays with that item, so two swords of the same type can have different movesets. Weapons without their own use the one set for their type below. " +
                                      "Off: every weapon uses the one set for its type.",
                    null, new ConfigurationManagerAttributes { Order = 1000 }), weapons);
            PerWeaponMovesets.SettingChanged += (_, __) => MovesetVersion++;
            PerWeaponSkills = Bind(c, SKILLS, "PerWeaponSkills", false,
                new ConfigDescription("On: you can give each weapon its own skill. Hold the weapon and pick one on the radial wheel's Weapon Skill page. " +
                                      "The choice stays with that item. Weapons without their own use the one set for their type below. Off: every weapon uses the one set for its type.",
                    null, new ConfigurationManagerAttributes { Order = 1000 }));
            FavoriteSkills = Bind(c, SKILLS, "FavoriteSkills", "", new ConfigDescription(
                "The skills you starred on the Weapon Skill wheel page with middle click, in the order you starred them.", null,
                new ConfigurationManagerAttributes { Browsable = false }));
            FavoriteMovesets = Bind(c, MOVESETS, "FavoriteMovesets", "", new ConfigDescription(
                "The movesets you starred on the Eldenheim wheel page with middle click, in the order you starred them.", null,
                new ConfigurationManagerAttributes { Browsable = false }));
            FavoriteSpells = Bind(c, CONTROLS, "FavoriteSpells", "", new ConfigDescription(
                "The spells you starred on the Spells wheel page with middle click, in the order you starred them.", null,
                new ConfigurationManagerAttributes { Browsable = false }));
            ThrowSpears = Bind(c, MOVESETS, "ThrowSpears", false,
                "What Smithscript Spear's heavy attacks throw. Off (Elden Ring): a copy, so your spear stays in your hand. " +
                "On (Valheim): the spear itself. It leaves your inventory and you pick it up where it lands.", weapons);

            // Listed in this order: the sliders, then the checkboxes.
            int combat = 100;
            ConfigDescription Combat(string text, AcceptableValueBase range = null) =>
                new ConfigDescription(text, range, new ConfigurationManagerAttributes { Order = combat-- });
            DamageScale = Bind(c, COMBAT, "DamageScale", 1f, Combat("Multiplies the damage of every Eldenheim attack. At 1, a first light attack does the weapon's normal damage."), balance);
            SkillDamageScale = Bind(c, COMBAT, "SkillDamageScale", 1f, Combat("Multiplies the damage of weapon skills only, on top of DamageScale. This includes a skill's projectiles, explosions, " +
                "poison clouds and bleeding. Normal attacks don't change, not even those a skill has buffed or the jump attacks out of Raptor of the Mists."), balance);
            SpellDamageScale = Bind(c, COMBAT, "SpellDamageScale", 1f, Combat("Multiplies the damage of sorceries and incantations only, on top of DamageScale; SkillDamageScale doesn't change them. This includes " +
                "their explosions, poison, bleeding and burning, and the damage a spell adds to your weapon. The health a spell costs you and what it heals don't change."));
            StartingEitr = Bind(c, COMBAT, "StartingEitr", 15f, Combat("Eitr everyone has without eating for it, for casting spells."));
            EitrPerBoss = Bind(c, COMBAT, "EitrPerBoss", 5f, Combat("Eitr added to StartingEitr for each boss, the first time your character beats it. Hildir's three minibosses and Lord Reto count as bosses. Everyone near the boss when it dies gets it. Bosses beaten earlier count too."));
            MemorySlots = Bind(c, COMBAT, "MemorySlots", 12, Combat("How many memory slots you have for the spells you carry. Most spells take one slot, some take two or three. " +
                "12 is the most Elden Ring gives. 0: you carry no spells. -1: no limit."));
            LockSpellSchools = Bind(c, COMBAT, "LockSpellSchools", false, Combat("On: the spells a staff or seal strengthens are locked until your character has had that staff or seal in the inventory. " +
                "For example, Bestial Incantations need the Clawmark Seal. They then stay unlocked, even without it. Never locked: spells no staff or seal strengthens, and those Elden Ring's classes start with."));
            AdrenalineCostScale = Bind(c, COMBAT, "AdrenalineCostScale", 1f,
                Combat("Multiplies the adrenaline cost of weapon skills. At 1, a skill costs as much adrenaline as it costs FP in Elden Ring. 0 makes skills free.", new AcceptableValueRange<float>(0f, 2f)), balance);
            AdrenalineCostScale.SettingChanged += (_, __) =>
            {
                float tenths = UnityEngine.Mathf.Round(AdrenalineCostScale.Value * 10f) / 10f;
                if (tenths != AdrenalineCostScale.Value)
                {
                    AdrenalineCostScale.Value = tenths;
                }
            };
            GuardBlowPercent = Bind(c, COMBAT, "GuardBlowPercent", 85,
                Combat("Blocking a hit that fills at least this percent of the block meter by itself throws you into a backward roll. " +
                       "A hit that fills the meter breaks your guard instead, so 100 turns this off.",
                    new AcceptableValueRange<int>(0, 100)), balance);
            KnockdownPercent = Bind(c, COMBAT, "KnockdownPercent", 50,
                Combat("A single hit that takes at least this percent of your maximum health, after armour, knocks you down. Smaller hits don't stagger you.",
                    new AcceptableValueRange<int>(0, 100)), balance);
            PoiseScale = Bind(c, COMBAT, "StaggerScale", 1f, Combat("Multiplies how much your attacks and skills stagger. 1 is Eldenheim's normal amount and 0 is none.",
                new AcceptableValueRange<float>(0f, 3f)), balance);
            // Kept to one decimal (the slider gives any value).
            PoiseScale.SettingChanged += (_, __) =>
            {
                float tenth = (float)System.Math.Round(PoiseScale.Value, 1);
                if (PoiseScale.Value != tenth)
                {
                    PoiseScale.Value = tenth;
                }
            };
            WeaponKnockbackScale = Bind(c, COMBAT, "WeaponKnockbackScale", 1f,
                Combat("Multiplies how far your weapons' and weapon skills' hits push enemies. 1 is Valheim's knockback and 0 is none. " +
                       "Lower it if weapons such as maces push enemies too far away.", new AcceptableValueRange<float>(0f, 2f)));
            SpellKnockbackScale = Bind(c, COMBAT, "SpellKnockbackScale", 1f,
                Combat("Multiplies how far sorceries and incantations push enemies, such as Rejection and Wrath of Gold. 1 is Eldenheim's normal amount and 0 is none. " +
                       "WeaponKnockbackScale doesn't change them.", new AcceptableValueRange<float>(0f, 2f)));
            // Kept to one decimal (the slider gives any value).
            foreach (ConfigEntry<float> knockback in new[] { WeaponKnockbackScale, SpellKnockbackScale })
            {
                knockback.SettingChanged += (_, __) =>
                {
                    float tenth = (float)System.Math.Round(knockback.Value, 1);
                    if (knockback.Value != tenth)
                    {
                        knockback.Value = tenth;
                    }
                };
            }
            FeintIframes = Bind(c, COMBAT, "FeintIframes", true,
                Combat("On: you are invincible for the first 7 frames (0.23 seconds) of a feint. Off (Elden Ring): feints have no invincibility. " +
                       "To feint, press Dodge while charging a heavy attack. Only some classes can."));
            HitStop = Bind(c, COMBAT, "HitStop", false,
                Combat("On (Elden Ring): you and the target freeze for a moment when your hit lands. Off: your swing carries straight through."), visuals);
            RemoveBlockForce = Bind(c, COMBAT, "RemoveBlockForce", true,
                Combat("On (Elden Ring): blocking a melee hit doesn't push the attacker back. Off (Valheim): it does, by the Block Force of the item you block with."));
            SledgeAoeChargedOnly = Bind(c, COMBAT, "SledgeAoeChargedOnly", true,
                Combat("On: sledges make their area attack only with fully charged heavy attacks, fully charged Smithscript Hammer throws and guard counters. " +
                       "Off: uncharged heavy attacks and throws make it too, which is overpowered."));
            ValheimIframes = Bind(c, COMBAT, "ValheimIframes", false,
                Combat("How long dodges are invincible. Off (Elden Ring): 0.43 seconds for a roll, slightly less when heavily loaded, and 0.23 seconds for a backstep. " +
                       "On (Valheim): 0.44 seconds for both, and you must wait 0.92 seconds between dodges."));

            // (After Combat's: the F1 menu lists the sections as they are bound.)
            int ranged = 100;
            const string own = "6b - Ranged Weapon";
            ConfigDescription Ranged(string text) => new ConfigDescription(text, null, new ConfigurationManagerAttributes { Order = ranged-- });
            AutoReload = Bind(c, RANGED, "AutoReload", false, Ranged(
                "Off: press attack to reload a crossbow. On (Valheim): a crossbow in your hands reloads by itself after each shot. " +
                "Blocking, sprinting, dodging or attacking with your other hand stops the reload. It starts over once you finish."), own);
            BowBlock = Bind(c, RANGED, "BowBlock", false, Ranged(
                "What the guard button does with a bow, or with a crossbow and nothing else to guard with. Off: it aims over your shoulder. " +
                "On: you block with the bow or crossbow, as in Valheim."), CONTROLS, own);
            BowWalkSpeed = Bind(c, RANGED, "BowWalkSpeed", true, Ranged(
                "How fast you move while you draw, aim, shoot and reload a bow or crossbow. Off (Elden Ring): a slow walk. " +
                "On (Valheim): your normal jogging speed. You can't move while you draw or shoot Greatbow, and skills keep their own speed."), CONTROLS, own);
            IdleArrow = Bind(c, RANGED, "IdleArrow", false, Ranged(
                "With a bow out, characters hold the next arrow in their free hand while they aren't shooting. Off, the arrow appears as the bow is drawn."), VISUALS, visuals, own);
            WarfareBowHeavies = Bind(c, RANGED, "WarfareBowHeavies", true, Ranged(
                "Needs Therzie's Warfare. What the heavy attack button does with Warfare's bows. On: Warfare's own heavy attack, " +
                "which is a fan of arrows with bows from the Bronze tier up, and a rain of arrows with greatbows. Off: it shoots your next kind of arrow, as with any other bow."), own);
            WarfareThrowing = Bind(c, RANGED, "WarfareThrowing", true, Ranged(
                "Needs Therzie's Warfare. On: Warfare's javelins and throwing axes use Eldenheim's movesets. " +
                "Off: Eldenheim turns off while you hold one, and you fight with Warfare's own attacks."), own);

            // Listed in this order.
            int stamina = 100;
            ConfigDescription Stamina(string text, AcceptableValueBase range = null) =>
                new ConfigDescription(text, range, new ConfigurationManagerAttributes { Order = stamina-- });
            GearPenalties = Bind(c, STAMINA, "GearPenalties", false, Stamina(
                "On (Valheim): heavy armour, shields and weapons slow you down and make sprinting and jumping cost more stamina. " +
                "Both hands count. While you two-hand a weapon, the item on your back doesn't. Off: gear does neither. Gear that makes you faster, such as Fenris armour, works either way."), balance);
            WeaponPenalties = Bind(c, STAMINA, "WeaponPenalties", false, Stamina(
                "As GearPenalties, but only for the weapons and shields in your hands. Armour doesn't count. " +
                "This has no effect when GearPenalties is on."));
            NegativeStamina = Bind(c, STAMINA, "NegativeStamina", true, Stamina(
                "On (Elden Ring): you can start an attack with any stamina left, whatever it costs. If it empties the bar, you can't continue the combo, " +
                "and stamina starts to refill when the attack ends. Off (Valheim): you need enough stamina for the attack."), balance);
            SneakStamina = Bind(c, STAMINA, "SneakStamina", true, Stamina(
                "On (Valheim): sneaking costs stamina. Off (Elden Ring): it doesn't. Your Sneak skill goes up either way."), balance);
            StaminaRegenRate = Bind(c, STAMINA, "StaminaRegenRate", 100, Stamina(
                "How fast stamina refills, in percent. 100 is Valheim's normal rate. While Eldenheim is on, this replaces the world's own setting (staminaregenrate).",
                    new AcceptableValueRange<int>(25, 400)), balance);
            EitrRegenScale = Bind(c, STAMINA, "EitrRegenScale", 1f, Stamina(
                "Multiplies how fast Eitr refills by itself, with all that gear, meads and the Rested effect add. 1 is Valheim's normal rate.",
                    new AcceptableValueRange<float>(0.25f, 4f)));

            LockOnDot = Bind(c, VISUALS, "LockOnDot", true, "Shows a dot on the enemy you are locked on to, as in Elden Ring.", visuals);
            // Was a checkbox, ShowSkillName: off stays off.
            var showSkillName = new ConfigDefinition(VISUALS, "ShowSkillName");
            if (_orphans != null && _orphans.TryGetValue(showSkillName, out string shown))
            {
                _orphans.Remove(showSkillName);
                if (shown == "false")
                {
                    _orphans[new ConfigDefinition(VISUALS, "SkillName")] = nameof(SkillNameSpot.Off);
                }
            }
            SkillName = Bind(c, VISUALS, "SkillName", SkillNameSpot.AboveHotbar,
                "Where the name and symbol of your weapon's skill are shown. AboveHotbar: above the first hotbar slot. ByForsakenPower: to the right of the Forsaken power. " +
                "UnderFood: in the bottom left corner, under the food icons. Off: hidden.");
            SwingTrails = Bind(c, VISUALS, "SwingTrails", true, "Shows a white trail behind your weapon while its swing can hit.", visuals);
            // Was a share (0-1) named SprintLean: carried over as a percent.
            if (_orphans != null && _orphans.TryGetValue(new ConfigDefinition(VISUALS, "SprintLean"), out string lean)
                && float.TryParse(lean, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float share))
            {
                _orphans.Remove(new ConfigDefinition(VISUALS, "SprintLean"));
                _orphans[new ConfigDefinition(VISUALS, "SprintLeanPercent")] = ((int)System.Math.Round(share * 100f)).ToString();
            }
            SprintLean = Bind(c, VISUALS, "SprintLeanPercent", 65,
                new ConfigDescription("How far you lean forward while sprinting, in percent. 100 is Elden Ring's full lean. The default is lower because Valheim's character already stoops.",
                    new AcceptableValueRange<int>(0, 100)), visuals);

            const string needsSounds = "Needs the Elden Ring sound files (see the README).";
            GuardCounterSound = Bind(c, SOUND, "GuardCounterSound", true,
                "Plays Elden Ring's guard counter sound along with Valheim's swing sound. " + needsSounds, sound);
            // The levels were shares (0-1) under names without "Percent": an old "1" would read as 1 %.
            foreach (string old in new[] { "GuardCounterVolume", "GuardBreakVolume", "ParryVolume" })
            {
                _orphans?.Remove(new ConfigDefinition(SOUND, old));
                _orphans?.Remove(new ConfigDefinition(sound, old));
            }
            GuardCounterVolume = Bind(c, SOUND, "GuardCounterVolumePercent", 30,
                new ConfigDescription("How loud the guard counter sound is. 100 is its volume in Elden Ring.", new AcceptableValueRange<int>(0, 100)));
            GuardBreakVolume = Bind(c, SOUND, "GuardBreakVolumePercent", 40,
                new ConfigDescription("How loud Elden Ring's guard break sound is. It plays along with Valheim's block sound when your guard breaks. " +
                                      "100 is its volume in Elden Ring and 0 turns it off. " + needsSounds,
                    new AcceptableValueRange<int>(0, 100)));
            // 0.6.2 had these two defaults the wrong way round: saved as they were, they take the right ones.
            if (GuardCounterVolume.Value == 40 && GuardBreakVolume.Value == 30)
            {
                GuardCounterVolume.Value = 30;
                GuardBreakVolume.Value = 40;
            }
            ParrySound = Bind(c, SOUND, "ParrySound", true,
                "On: a parry (Valheim's perfect block) plays Elden Ring's parry sound instead of Valheim's. Off: it plays Valheim's. " + needsSounds);
            ParryVolume = Bind(c, SOUND, "ParryVolumePercent", 40,
                new ConfigDescription("How loud the parry sound is. 100 is its volume in Elden Ring.", new AcceptableValueRange<int>(0, 100)));
            SkillVolume = Bind(c, SOUND, "SkillVolumePercent", 60,
                new ConfigDescription("How loud weapon skills are. At 100, their volume in Elden Ring, they stand out over Valheim's sounds. 0 turns them off. " +
                                      needsSounds, new AcceptableValueRange<int>(0, 100)));
            SpellVolume = Bind(c, SOUND, "SpellVolumePercent", 60,
                new ConfigDescription("How loud sorceries and incantations are. 100 is their volume in Elden Ring and 0 turns them off. SkillVolumePercent doesn't change them. " +
                                      needsSounds, new AcceptableValueRange<int>(0, 100)));

            IframeDebug = Bind(c, DEBUG, "IframeDebug", false,
                "Shows when you are invincible, with a pale blue capsule around you. The top of the screen shows the current action's frame " +
                "and which of its frames are invincible.");
            HyperarmorDebug = Bind(c, DEBUG, "HyperarmorDebug", false,
                "Shows when you have hyperarmor (no blow can knock you down), with a red bubble around you.");
            SkillsFree = Bind(c, DEBUG, "SkillsFree", false,
                "For testing. Weapon skills cost no adrenaline and always play at full strength.");
            NoDamageRoll = Bind(c, DEBUG, "NoDamageRoll", false,
                "For testing. Valheim normally varies each hit's damage at random by up to 15% either way. With this on, every hit does the middle value, " +
                "so you can compare damage.");
            HitboxDebug = Bind(c, DEBUG, "HitboxDebug", false,
                "Shows weapon hitboxes. Green is your weapon, which turns red while it can hit. Yellow is the path of Elden Ring's blade during the swing. " +
                "A hit lands where either one touches.");
            BossRewardKey = Bind(c, DEBUG, "BossRewardKey", BepInEx.Configuration.KeyboardShortcut.Empty,
                "For testing. Key that plays the reward for a boss beaten the first time (EitrPerBoss). The Eitr it adds is gone when you log out. Not set by default.");
            CombatLog = Bind(c, DEBUG, "CombatLog", false,
                "Lists recent stamina use and damage dealt on screen, with totals. Turning it off clears the list.");
            EventLog = Bind(c, DEBUG, "EventLog", false,
                "Writes every swing, hit, stamina use and reaction to the BepInEx log and results.log. It writes to disk for each line, so leave it off for normal play.");
        }
    }
}
