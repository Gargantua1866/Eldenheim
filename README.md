# Eldenheim

Eldenheim uses the Elden Ring movement and combat sandbox
([ELDEN-RING-Combat-Rewrite](https://github.com/Funny-Bones/ELDEN-RING-Combat-Rewrite))
to control Valheim's player. Melee weapons and bare fists use the
sandbox's simulation to attack, move, dodge, jump, guard, and take hits,
all with Elden Ring's frame data and animations. Ranged weapons have been added
separately.

Eldenheim adds two new radial wheel pages with support for favoriting
by pressing middle-click:

- **Eldenheim** for swapping movesets
- **Weapon Skill** for swapping skills

This is available in the config menu too.

<img src="https://raw.githubusercontent.com/Gargantua1866/Eldenheim/main/docs/wheel-movesets.gif" width="150" alt="Scrolling through the moveset wheel"> <img src="https://raw.githubusercontent.com/Gargantua1866/Eldenheim/main/docs/wheel-skills.gif" width="150" alt="Scrolling through the weapon skill wheel">

Showcase video

<a href="https://youtu.be/Zsm3BN0oWgk"><img src="https://img.youtube.com/vi/Zsm3BN0oWgk/maxresdefault.jpg" width="50%" alt="Eldenheim showcase video"></a>

> [!IMPORTANT]
> **Eldenheim looks for the Elden Ring folder on your PC and reads your own game
> files from it.** You need Elden Ring installed. The first time you start Valheim
> with the mod, it makes its animations and data from those files (see
> [Install](#install)). It changes nothing in Elden Ring, downloads or
> uploads nothing, and no Elden Ring files come with the mod.

## Required mods

- BepInEx to load the plugin
- Jotunn for multiplayer

Optional but Recommended:

- ConfigurationManager by shudnal to change the config settings in game (F1)
- Eldenheim Manager by Igao for Server Owners to decide which Movesets and Skills are available
- BetterEnemyAI by aetuss to make enemies more aggressive
- NoWeaponDust by Azumatt for cleaner weapon hits (disabled by default, don't forget to enable)
- ElementalOverhaul by Shashank for better status effect visuals

## Install

You need Elden Ring installed on the same PC (at least patch 1.12, but Shadow of the Erdtree
isn't needed), and Windows.

1. Install Eldenheim with your mod manager, or unzip it into `BepInEx\plugins`.
2. Start Valheim. Eldenheim will read your Elden Ring files and build the mod.

**Where it looks for Elden Ring:** 
1. the Steam library Valheim is in
2. every other library Steam lists
3. `Steam` and `SteamLibrary` folders and `Games` on each drive

If yours is somewhere else, paste the file directory Elden Ring
is installed in where it asks. (such as `D:\SteamLibrary\steamapps\common\ELDEN RING`) 
(In Steam: right-click ELDEN RING > Manage > Browse local files.) 
You can also set `EldenRingFolder` in F1 → 1 - General or in your mod manager's config editor.

**What it does there:** Eldenheim only reads: player animations, weapon and skill
tables, skills' texts and icons, and sounds. To unpack them it loads
Elden Ring's own decompression library, `oo2core_6_win64.dll`, from the same folder.

**Where the data goes:** `BepInEx\cache\Eldenheim` (about 190 MB). It is made again
when a new version of the mod needs other data, or when Elden Ring is patched.
Deleting the folder is safe: the next start makes it again. Don't share it: it's
made from Elden Ring.

To uninstall, remove the mod and that folder.

### Movesets

Eldenheim has 74 Elden Ring movesets: 68 melee, 3 bow and 3 crossbow. Pick one for each Valheim weapon class in F1 → 5 - Movesets. Any melee moveset fits any melee class.

| Elden Ring weapon class | Movesets |
|---|---|
| Daggers | Dagger, Erdsteel Dagger, Main-gauche |
| Throwing blades | Smithscript Dagger |
| Straight swords | Longsword, Warhawk's Talon, Carian Knight's Sword |
| Light greatswords | Milady |
| Greatswords | Claymore, Knight's Greatsword |
| Colossal swords | Greatsword, Zweihander, Godslayer's Greatsword |
| Thrusting swords | Rapier, Estoc, Rogier's Rapier |
| Heavy thrusting swords | Bloody Helice, Great Épée, Godskin Stitcher |
| Curved swords | Scimitar, Beastman's Curved Sword, Shamshir, Flowing Curved Sword |
| Curved greatswords | Dismounter, Zamor Curved Sword |
| Katanas | Uchigatana, Serpentbone Blade, Meteoric Ore Blade |
| Great katanas | Great Katana, Rakshasa's Great Katana |
| Twinblades | Twinblade, Godskin Peeler |
| Axes | Battle Axe, Hand Axe, Warped Axe, Smithscript Axe |
| Greataxes | Greataxe, Crescent Moon Axe |
| Hammers | Mace, Morning Star, Stone Club |
| Flails | Flail |
| Great hammers | Great Mace, Smithscript Hammer |
| Colossal weapons | Prelate's Inferno Crozier, Giant-Crusher, Golem's Halberd |
| Spears | Short Spear, Smithscript Spear, Cross-Naginata, Swift Spear |
| Great spears | Lance, Spear of the Impaler, Messmer Soldier's Spear |
| Halberds | Glaive, Banished Knight's Halberd, Guardian's Swordspear, Lucerne |
| Reapers | Scythe, Grave Scythe |
| Whips | Whip |
| Fists | Fist |
| Hand-to-hand arts | Dryleaf Arts, Dane's Footwork |
| Claws | Hookclaws, Raptor Talons |
| Beast claws | Beast Claw |
| Torches | Torch |
| Light bows | Light Bow |
| Bows | Bow |
| Greatbows | Greatbow |
| Crossbows | Arbalest, Pulley Crossbow, Spread Crossbow |

The Smithscript weapons (and the Spear of the Impaler) throw when Elden Ring's do, usually on heavy attacks.
- Spear: Heavy1, Running Heavy
- Spear of the Impaler: Heavy1, Running Heavy
- Axe: Heavy1, Jump Heavy
- Daggers: Every attack
- Hammer: Heavy1 (sledgehammers use their AoE if fully charged)
- ThrowSpears setting removes the spear from your inventory when thrown.
- Throws while locked on fly at the target, lifted to make up for the drop at that range.
- Two-handing the Dagger puts one in each hand and throws from both.

Feint attacks come with the classes that have them in Elden Ring and have 7 toggleable iframes.
The Carian Knight's Sword guards while its heavies charge: a blocked hit doesn't stop the attack. 
Hand-to-hand arts kick with the feet: their kicks strike where the foot is.

Attacks chain as the game's script has them: a light after a run heavy, first
heavy or guard counter is the chain's second swing, and after a feint it's the
backstep's attack. Milady's unique attack chain is included.

### Weapon skills

Eldenheim has 112 Elden Ring weapon skills (Ashes of War): 101 melee, 10 bow and 1 crossbow. Pick one for each Valheim weapon class in F1 → 5b - Weapon Skills. Any melee skill fits any melee class. The bow skills and Repeating Fire (crossbows) are the last three rows.

| Weapon skills | | | |
|---|---|---|---|
| Spinning Slash | Dryleaf Whirlwind | Kick | Black Flame Tornado |
| Double Slash | Palm Blast | Ground Slam | Ice Spear |
| Sword Dance | Charge Forth | Loretta's Slash | Hoarfrost Stomp |
| Impaling Thrust | Giant Hunt | Gravitas | Thunderbolt |
| Piercing Fang | Storm Blade | Waves of Darkness | Raging Beast |
| Repeating Thrust | Storm Assault | Flaming Strike | Savage Claws |
| Square Off | Stormcaller | Lightning Slash | Flame Skewer |
| Unsheathe | Vacuum Slice | Poisonous Mist | Flame Spear |
| Overhead Stance | Phantom Slash | Chilling Mist | Weed Cutter |
| Stamp | Wing Stance | Bloody Slash | Dynastic Sickleplay |
| Wild Strikes | Storm Stomp | Raptor of the Mists | Blinkbolt |
| Spinning Strikes | Determination | Piercing Throw | Blinkbolt: Twinaxe |
| Lion's Claw | Royal Knight's Resolve | Scattershot Throw | Blinkbolt: Long-hafted Axe |
| Savage Lion's Claw | Earthshaker | Flame of the Redmanes | Lightning Ram |
| Red Bear Hunt | War Cry | Braggart's Roar | Barbaric Roar |
| Beast's Roar | Troll's Roar | Hoarah Loux's Earthshaker | Divine Beast Frost Stomp |
| The Poison Flower Blooms Twice | Aspects of the Crucible: Wings | Spinning Gravity Thrust | Carian Sovereignty |
| Dragonwound Slash | Moon-and-Fire Stance | Devonia's Vortex | White Light Charge |
| Smithing Art Spears | Flower Dragonbolt | Solitary Moon Slash | Flare, O Serpent |
| Horn Calling | Glintstone Dart | Glintblade Phalanx | Tremendous Phalanx |
| Spinning Weapon | Eruption | Prelate's Charge | Poison Moth Flight |
| Surge of Faith | Moonlight Greatsword | Eochaid's Dancing Blade | Night-and-Flame Stance |
| Ruinous Ghostflame | Wolf's Assault | Storm Kick | Thunderstorm |
| Rosus's Summons | Transient Moonlight | Dynast's Finesse | |
| Zamor Ice Storm | Ancient Lightning Spear | Regal Beastclaw | Ice Lightning Sword |
| Onyx Lords' Repulsion | I Command Thee, Kneel! |  |  |
| Barrage | Fan Shot | Mighty Shot | Sky Shot |
| Enchanted Shot | Through and Through | Rain of Arrows | Radahn's Rain |
| Rancor Shot | Igon's Drake Hunt | Repeating Fire | |

A weapon's tooltip lists its selected moveset, skill, and adrenaline cost.
AdrenalineCostScale (F1, Combat) scales every skill's cost, and SkillDamageScale
scales skill damage only, on top of DamageScale. Bigger weapons
play Elden Ring's slower variant where it has one.

**Several targets:** as in Valheim, a swing of some weapons (maces, one-handed axes, knives, spears, atgeirs, fists...) does less
damage to each enemy it hits after the first. The first takes full damage, the second two thirds and the third under half.
Swords, greatswords, battleaxes and sledges do full damage to every enemy. So do area attacks, and so do axe and
atgeir heavies, as those weapons' specials do in Valheim.

**FP is adrenaline:** Skills spend adrenaline equivalent to their FP cost in
Elden Ring. Without enough adrenaline, skills use their weaker version: less damage,
no special effects, no hyperarmor, weaker audio.
With Eldenheim on, the adrenaline bar shows and holds up to 50 units without a
trinket. Trinkets keep their own maximum and effect.

**Hyperarmor:** for the skills that have it in Elden Ring. It's active for the same frames.
A hard hit still hurts, but you can't be knocked down whatever `KnockdownPercent` is.

**Weapon buffs:** one at a time on each weapon: a new one replaces the old.
A roar on the left hand's weapon works together with a buff on the right's.

### Bows and crossbows

- **Shooting:** press light attack to draw, hold it to keep aiming, let go to shoot. A tap shoots as soon as the draw is done. Every shot is a full draw. Heavy attack shoots the next kind of arrow or bolt in your inventory (most bows from Therzie's Warfare have their own heavy attack instead, see below).
- **Aiming and moving:** hold guard to aim over the shoulder, or to block as in Valheim with `BowBlock` on (F1 → 6b - Ranged Weapon). Scroll while aiming to change the zoom. You walk at Valheim's speed while you draw, aim, shoot and reload. With `BowWalkSpeed` off, you walk slowly instead. With Greatbow you can't move while you draw or shoot.
- **Damage:** the Bows skill raises damage instead of draw speed, so damage over time stays near Valheim's. Bow skills do the same damage with every kind of bow, based on Valheim's own shot.
- **Adrenaline:** a plain shot that hits earns 1.4 with Light Bow, 2 with Bow and 4.4 with Greatbow. Slower bows earn more per shot, so all three earn about the same over time. Skill shots earn none, even when they stagger.
- **Light Bow** Shoots quickly out of a roll, a backstep, a sprint or a jump, with less range. **Bow** is the default. **Greatbow** is slow to draw and can't shoot in the air, but its arrows fly furthest and hit hardest.
- **Locked on**, arrows fly straight at the middle of the target. They still drop, so aim by hand at long range.
- **Crossbows** can be held in either hand, dual-wielded, or two-handed.
  - Press that hand's attack button to reload: light attack for the right hand, guard for the left. With `AutoReload` on, it reloads by itself. Crossbows skill increases reload speed.
  - A crossbow stays loaded when you sheathe it or two-hand the other weapon. It unloads when you unequip it, change its crossbow type or run out of bolts.
  - **Arbalest** (the default) shoots one bolt.
  - **Pulley Crossbow** shoots three weaker bolts in a row, uses three and reloads 15% slower.
  - **Spread Crossbow** shoots ten weaker bolts at random in a cone, uses six and reloads 30% slower. Up to three of the ten can hit the same target. With fewer than six bolts left, it shoots only those.
- **Skills:** hold the skill button, then press light attack.
  - With Barrage and Rancor Shot, hold the attack to keep shooting.
  - Through and Through and Igon's Drake Hunt draw and hold the shot while you hold the skill button. Light or heavy attack shoots the arrow, and the adrenaline is spent then.
- **Which skills fit:**
  - Any bow can have any of the ten bow skills. Repeating Fire is for crossbows only.
  - Bows and crossbows can also have Kick, Storm Stomp, Hoarfrost Stomp, Divine Beast Frost Stomp, Flame of the Redmanes, Ground Slam, Hoarah Loux's Earthshaker, Blinkbolt, Lightning Ram, Beast's Roar, War Cry, Braggart's Roar, Determination, Royal Knight's Resolve and Flare, O Serpent.
  - Flare, O Serpent makes the next shot explode where it lands. Of the crossbows, only Arbalest can use it.
  - Raptor of the Mists works with every bow and crossbow except Greatbow.

### Attacks list for players new to Elden Ring

- **Light attack combo:** press light attack again as each swing ends to go
  on to the next (up to six, depending on the weapon).
- **Heavy attack:** tap heavy for a quick heavy, or hold it to charge a
  stronger one that staggers more. Let go to swing. A second heavy
  after the first does the follow-up heavy.
- **Running attacks:** light or heavy while sprinting.
- **Rolling attack:** light after a roll.
- **Backstep attack:** light after a backstep (the dodge with no
  direction held).
- **Crouch attack:** light while crouching.
- **Jump attacks:** light or heavy in the air, striking as you come down.
- **Guard counter:** heavy right after blocking a hit. Plays the Elden Ring sound effect.
- **Feints:** press dodge while charging a heavy: you move backwards after swinging.
  Classes that have them: Curved Swords, Thrusting Swords,
  Heavy Thrusting Swords, Beast Claw, Smithscript Dagger, Great Katanas
- **Left-hand attacks:** with a weapon in the left hand, the guard button
  attacks with it. With two weapons of the same class, it plays the
  power-stance combo (and its running, rolling and backstep attacks).
- **Two-handing:** hold Use and press light attack (right weapon) or guard
  (left weapon) to hold one weapon in both hands, with its two-handed
  moveset. Do it again to go back to one hand.
- **Weapon skills (Ashes of War):** press the skill button (Z / LT) to perform
  - Skills can use multiple inputs to be performed in different ways:
  - Repeating the skill button
  - Holding the skill button to charge
  - Holding the skill button and pressing Light or Heavy attack
  - Pressing Heavy attack after a skill (sometimes twice)
- **Smithscript throws:** the Smithscript Dagger throws itself on every
  attack, and the Smithscript Spear, Axe and Hammer on their heavies. The
  weapon reforms in your hand. Throws go where the camera looks, or at the
  target when locked on.

Crouching makes you a smaller target: attacks that pass over your head miss (in Valheim
your hitbox stays at full height). You can crouch or roll under 1 m gaps. Where there is
no room to stand up, you stay crouched.

After a running, rolling, backstep or heavy attack, or a guard counter, a
light attack goes on as the combo's second swing.

More settings under F1 → 2 - Controls:

- `ValheimEmptyHanded`: with nothing in either hand, Valheim's own movement,
  jumping and animations take over (as with a tool or a bow).
- `GuardTowardCamera`: while guarding unlocked, the player faces the crosshair
  and moves sideways and back as when locked on.
- `AttackTowardCamera`: attacking unlocked, attacks and weapon skills start
  toward the crosshair instead of the way the player faces or the stick points.
- `CameraAutoRotation` (on, as in Elden Ring): with a gamepad and no lock-on,
  the camera gently turns to follow the way you move; off, only the right stick
  turns it.
- `FreeAimVertical` (default 10): while unlocked, attacks aim up or down the way the
  camera looks by up to this many degrees. 0 turns it off.

And under 6 - Combat (server), `WeaponKnockbackScale` scales how far hits push what
they strike (1 = Valheim's weapon knockback, 0 = none), and `FeintIframes` makes feints
invincible for their first 7 frames (on by default). Under 7 - Stamina & Movement (server),
`WeaponPenalties` lets the weapons and shields in your hands slow you down, but not
armour. Under 8 - Visuals, `SkillName` sets where the skill's name is shown: above the
hotbar, beside the Forsaken power, under the food icons, or off.

## Controls

These are the defaults. To rebind, open F1, click "Set", then press a
button.

| Action | Keyboard / mouse | Gamepad |
|---|---|---|
| Roll / backstep (tap), sprint (hold) | Valheim's Run (Left Shift) | B |
| Jump | Valheim's Jump (Space) | A |
| Light attack | Valheim's Attack (LMB) | RB |
| Heavy attack (hold to charge) | Valheim's Secondary Attack | RT |
| Guard / left-hand attack; guard counter = heavy after a block | Valheim's Block (RMB) | LB |
| Crouch | Valheim's Crouch | L3 |
| Walk (toggle) | Valheim's ToggleWalk | — |
| Lock on (with nothing to lock: recenter the camera) | Caps Lock | R3 |
| Weapon skill (press again for its next part) | Z | LT |
| Reverse backstep (not locked on): backstep, then immediately press a direction (S goes forward, A right, D left) | — | — |
| Switch lock-on target | flick the mouse left/right | right stick left/right |
| Two-hand right / left | hold Valheim's Use + Attack / Block | hold Valheim's Use (A; X in its alternative layouts) + RB / LB |

F is Valheim's Use on some setups (and so the default two-hand modifier):
rebind one of them if you want both. In Valheim's alternative gamepad
layouts LT is the radial wheel and, tapped, sheathing: while LT is the skill
button the wheel moves to D-pad down (hold; a tap still sits,
`RadialWheelButton` in F1 → 2 - Controls) and LT no longer sheathes while
Eldenheim plays. `SkillsFree` (F1 → Debug) makes skills cost nothing, for
testing, and `NoDamageRoll` turns off Valheim's random roll on each blow (±15%
round its skill's factor), so damage buffs compare hit for hit.

Using a Forsaken power plays Valheim's own animation; the weapons stay in
the hands that hold them.

With an empty left hand, the guard button throws a left punch, as in Elden
Ring; `EmptyHandGuard` (F1 → 2 - Controls) makes it guard with the right
weapon instead, Valheim-style. The guard can be raised while sprinting.

### Weapons in the off hand

To put a melee weapon in the left hand, hold the `TwoHandModifier` button
(by default Valheim's Use: E on keyboard; A on gamepad, or X in Valheim's
alternative gamepad layouts) while you equip it
from the hotbar or the inventory (with the inventory open, hold Use and
right-click the weapon; Use closes the inventory when let go, unless it
equipped something). On a gamepad, hold Use a moment, then equip the weapon in
the inventory as usual (a quick tap of Use still equips into the right hand). It replaces a shield or torch in that hand.
Equipping without holding the button puts the weapon in the right hand, as
usual.

Valheim's two-handers also work in either hand, with a shield, torch or
weapon in the other. They are held one-handed then, and two-handed when
alone. Sheathing (R) and unsheathing keep each weapon in its hand.

- **Power stance:** with two weapons of the same Elden Ring weapon type
  (two straight swords, say a Longsword and a Warhawk's Talon), one in each
  hand, the guard button plays the power-stance moveset (the right one's). They cross on
  the back while sheathed. As in Elden Ring, a Main-gauche in the left hand also
  power-stances with a Rapier in the right (the Rapier's power stance).
- **Paired weapons:** Valheim weapons that are already a pair (knuckles/claws,
  Skoll and Hati, the dual axes) take both hands naturally. Claws are
  held two-handed; Skoll and Hati and the dual axes play their class's power
  stance.
- Two-handing one weapon puts the other hand's item on the back, with
  Valheim's equip sound.

**Stamina:** Sprinting, jumping and dodging cost what
they cost in vanilla (with the Run and Dodge skills and gear). A first light
attack costs the weapon's own attack stamina, and other attacks cost Elden
Ring's proportion of that.
Attacks follow Elden Ring's logic (F1 → 7 - Stamina & Movement → `NegativeStamina`):
any attack can start while there is stamina left, whatever it costs. One that
empties the bar keeps it empty (flashing red) until that attack ends, so the
combo can't continue; then it refills as usual. With the option off, an attack
needs its whole cost to even start like in Valheim. Stamina doesn't refill during an action until its
recovery frame. Each hit is charged to the weapon that swings it, so
each weapon in a power stance pays its own stamina cost.

**Fall damage** Falls do Valheim's damage (100 at most). A fall
that does more than 50 damage ends in Elden Ring's heavy landing animation.

**Separate dodge and sprint buttons.** By default one button does both: tap
to dodge, hold to sprint. To give each its own button:

1. Open F1 → *2 - Controls* and turn on `SeparateSprint`.
2. Rebind one of the two, because both start on the same button. Under
   *3 - Keyboard & Mouse*, `Dodge` and `Sprint` are both Left Shift; under
   *4 - Gamepad*, `Dodge` is B and `Sprint` is L3, which is also `Crouch`.
   Click "Set" next to `Dodge` or `Sprint` (or `Crouch`) and press the new
   button.

`DodgeTrigger` (also under *2 - Controls*) sets
whether the dodge comes out on Release (as in Elden Ring) or on Press.
Press fits separate buttons best, since with `SeparateSprint` off it leaves no way
to sprint.
If using a gamepad, `LeftJoystickInventory` lets the left
stick walk while the inventory is open (only the D-pad moves the selection) and `DodgeInInventory` makes B
dodge and sprint instead of closing it (Y closes it). A gamepad button still
held when a menu closes or the game unpauses does nothing until it is let go
(held keys carry on, so a sprint goes on past the inventory).

**Jumping over attacks:** as in Elden Ring, your legs can't be hit in a
  jump. Once you're more than 0.35 m off the ground, a blow that lands below
  your hips misses, with no hit at all.

**Weapon class moveset defaults:** 
- BareHands → Fist
- OneHandedSwords → Longsword
- TwoHandedSwords → Claymore
- Knives → Dagger
- OneHandedClubs → Morning Star (Mace for dual maces)
- TwoHandedClubs → Great Mace
- OneHandedAxes → Hand Axe (Warped Axe for Jotun Bane and Warfare's Dwarven Axe)
- TwoHandedAxes → Greataxe
- Polearms → Glaive
- Spears → Smithscript Spear
- Knuckles → Hookclaws
- Bows → Bow (Greatbow for Warfare's greatbows)
- Crossbows → Arbalest

Sledgehammer AoE comes with fully charged heavies, guard counters, 
and the Smithscript Hammer's fully charged throws (F1 → 6 - Combat → `SledgeAoeChargedOnly`;
if off, uncharged heavies slam too, which is overpowered).

Therzie's Warfare:
- PairedSwords → Power stanced straight swords (curved swords for the blackmetal and flametal pairs)
- Scythes → Scythe
- ThrowingAxes → Smithscript Axe
- Claymores → Claymore
- Bastard swords → Knight's Greatsword
- Atgeirs → Glaive
- Lances → Lance
- War pikes → Guardian's Swordspear
- Tridents → Spear of the Impaler
- Battlehammers → Crescent Moon Axe
- Greatclubs → Great Mace

Therzie's weapons follow their Valheim type above.
Each weapon's special (its secondary attack: the dwarven lightning, Doombringer's
meteor, the Hellblade Cleavers' fire, the fists' roars) comes with the heavies.
Some only activate on a fully charged heavy: the big ones (a lightning strike,
anything spawned or shot) and the war pikes' dust burst (also on guard
counters). Its sledges slam as vanilla's do, and its on-hit effects
(Vampirism, Bleeding...) count Eldenheim's hits.

Warfare 2.0's own features work on Eldenheim's attacks too. These include its gems and its chance effects on
a hit, such as the crystal weapons' shatter. The boss weapons' meteor, green fire, root storm and poison cloud
come with fully charged heavies. The rest:

- **Quivers:** you shoot the arrows in a worn quiver first. Normal, heavy and skill shots all get the quiver's chance
  to keep each arrow.
- **Bows:** hold heavy attack for a zoomed shot that steadies as you hold it. Let go once it is steady, and the arrow
  does more damage and goes through enemies. During a skill, heavy attack still shoots the next kind of arrow.
- **Greatbows:** heavy attack uses 3 arrows to call down a rain of them. Hold guard while drawing it to aim from above.
  A light attack let go at the right moment is a perfect shot.
- **Crossbows:** hold guard to aim and lock on, whether `BowBlock` is on or off. A bolt hits the locked target harder
  and pushes it further.
- **Dual knives with the Shadowstab:** hold heavy attack, then aim the ring on the ground or point the camera at an enemy.
  Let go to appear at the ring or behind the enemy. Heavy armor lowers the damage.
- **Dual maces:** the first blow of a charged heavy hits everything around where it lands.
- **Dwarven fists:** heavies strike with lightning, which is stronger when fully charged.
- **Flametal fists:** heavies leave a trail of fire.
- **Runeforge:** infusions, resonances, gems and essences all work. Attack speed bonuses apply to light, heavy, running
  and rolling attacks, but not to skills, jump attacks, throws or shots. The charge effects of scythes and bastard
  swords come with the charged heavy.
- **Javelins and throwing axes** lose durability with each throw, as in Warfare.
- **Adrenaline:** Warfare's fists, dual weapons, tridents and throwing weapons earn as much per hit as its two-handed swords.
  Dual axes and dual maces earn half more than that, and so do the power stance attacks of two axes or two maces held
  one in each hand. Eldenheim sets these amounts itself. With Warfare's own, some fists would earn three times as much
  as they do now, and dual swords, dual maces and tridents would earn half of what its two-handed swords do.

Two settings in F1 → 6b - Ranged Weapon change this. With `WarfareBowHeavies` off, heavy attack with Warfare's bows shoots
your next kind of arrow. With `WarfareThrowing` off, Eldenheim turns off while you hold a javelin or throwing axe, and
you fight with Warfare's own attacks.

Valheim's own on-hit powers work on Eldenheim's hits too, as on vanilla's: the
Berserkir axes' chain lightning (Thundering), rooting (Nature) and more damage
the more health you're missing (Blood), the Thunderblood Atgeir's, a weapon's
status effect by its chance, health and eitr back on a hit.

## Sound

Attacks, footsteps, rolls, jumps and landings use Valheim's own sounds and dust.
These sounds come from Elden Ring:

- the guard counter (F1 → 9 - Sound; quieter than the game's mix by default);
- the guard break;
- being parried (`ParrySound`, in place of Valheim's);
- the Stamp's stomp and the effects of most weapon skills paid in full (the
  storms, Vacuum Slice, Gravitas, Waves of Darkness, Phantom Slash, Palm
  Blast, Ground Slam, Loretta's Slash, the buffs);
- the bow and crossbow skills' shots, from draw to release.

The first three are the recordings that the matching Elden Ring animation plays on its first
frame (`a000_019500` for the guard break, `a000_005800` for being parried).
The skills' are what the game plays from their effects and bullets, by sound id
(`EFFECT_SOUNDS` in `sandbox/tools/bake_sounds.py`, baked as clips `s<id>`).

The F1 sections marked *(server)* (6 - Combat, 6b - Ranged Weapon, 7 - Stamina & Movement) follow
the server's values in multiplayer.

### EldenheimSetup.exe (old installer)

The installer does the same outside the game, for a plain BepInEx install or a mod
manager's profile: unzip `EldenheimSetup-<version>.zip` anywhere, close Valheim and your mod
manager, run `EldenheimSetup\EldenheimSetup.exe`, check the two folders it found and press
Install. It takes longer (several minutes), puts everything in
`plugins\Eldenheim`, and adds Eldenheim to the manager's mod list (Gale's database
is backed up first, to `data.sqlite3.before-eldenheim`). It also updates, repairs and
uninstalls (with your settings). Use it or a mod manager's download, not both in one
profile.

## How it is built

| Part | What it is |
|---|---|
| `sandbox/` | The sandbox itself (MIT, Funny-Bones and contributors), at the version Eldenheim's data is built from. Its tools read your game files. |
| `src/Eldenheim.Sim` | The sandbox's `src/sim`, ported line for line to C#. Matches the Rust sim exactly over the whole 502 s demo (`tests/Eldenheim.Sim.Replay`). |
| `src/Eldenheim` | The BepInEx plugin. It ticks the sim at 60 Hz inside Valheim's motion step, moves the body through PhysX, and plays the animations through a playable output that writes the whole pose. |
| `src/Eldenheim.Maker` | Makes the mod's data from the player's Elden Ring, in game: the Python tools below in C#, giving the same files (`tests/Eldenheim.Maker.Check`). `GameData.cs` in the plugin finds the folder and runs it. |
| `tools/maker_tables.py` | Writes the maker's `Tables.cs` from the Python tools' tables. Run it after changing any of them. |
| `tools/export_data.py` | Exports the extracted data (`eldenheim_data.bin`) from the sandbox's generated `extracted.rs`, without Rust. |
| `tools/simtrace` | A Rust harness that compiles the sandbox's own `sim` and `demo`. It records the demo, tick by tick, for the replay check (and exports the same data file as `export_data.py`). |
| `tools/bake_unity.py` | Bakes every clip the sandbox plays as bone rotations, from your own game files. |

## Build from source

```bash
dotnet build src/Eldenheim -c Release
```

This needs the .NET SDK and Valheim with BepInEx. It copies the plugin to
`C:\Program Files (x86)\Steam\steamapps\common\Valheim\BepInEx\plugins\Eldenheim`
(`-p:ValheimDir=...` for elsewhere); Valheim must be closed. `python tools/package.py
[VALHEIM_DIR]` builds the package for mod managers,
`build/package/Gargantua1866-Eldenheim-<version>.zip`, and `python installer/build.py
[VALHEIM_DIR]` the installer, `build/package/EldenheimSetup-<version>.zip` (needs `python -m
pip install pyinstaller zstandard pillow`). Neither holds anything from Elden Ring.

## The data tools (Python)

The plugin makes its own data, so playing or building doesn't need these. They are
where a new weapon class, skill or sound is worked out first, and what the C# maker
is checked against.

This repository contains no files from Elden Ring or Valheim, and none are
shipped. The mod's data is generated from your own installed copy of Elden Ring.
Shadow of the Erdtree is not needed. Its weapon styles are in the base game's own
Data3 archive since patch 1.12, so every up-to-date copy has them.

You need Python 3.10+ (`python -m pip install zstandard`; outside Windows also
`pycryptodome`) and the .NET SDK. Run everything from this folder. Rust is only needed for the replay check
below.

1. Point the tools at the game's `Game` folder (the one holding
   `eldenring.exe`):

   ```powershell
   $env:ER_GAME_DIR = "C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING\Game"
   ```

2. Unpack the few files the tools read into `er-files/` (or wherever
   `ER_FILES` points):

   ```bash
   python sandbox/tools/unpack_game_files.py
   ```

3. Generate the sandbox's data (action table, animations, sounds):

   ```bash
   python sandbox/tools/setup.py
   ```

4. Bake the mod's animations and export its data:

   ```bash
   python tools/bake_unity.py --all build/eldenheim_anims_all.bin
   ```

   ```bash
   python tools/export_data.py build/eldenheim_data.bin
   ```

   ```bash
   python tools/pick_sounds.py
   ```

   ```bash
   python tools/skill_text.py
   ```

   (The skills' descriptions for the radial wheel, from the game's English
   item texts: `build/skill_text.txt`.)

   ```bash
   python tools/hyperarmor.py
   ```

   (The frames each skill holds hyperarmor, from the game's animation events:
   `build/hyperarmor.txt`. Without it, a hard blow knocks you down in any skill.)

   ```bash
   python tools/skill_icons.py
   ```

   (The skills' icons and the Ash of War symbol for the radial wheel, from
   the game's menu textures: `build/skill_icons/`. Needs Pillow:
   `pip install pillow`.)

5. Give the C# maker any table you changed, and check that it makes the same files:

   ```bash
   python tools/maker_tables.py
   ```

   ```bash
   dotnet run --project tests/Eldenheim.Maker.Check -c Release -- "C:/Program Files (x86)/Steam/steamapps/common/ELDEN RING" build/made build sandbox/assets/player_sounds.bin
   ```

   Never share the generated files: they are derived from Elden Ring.

To check the C# sim against the sandbox, record the sandbox's demo, then
replay it through the C# sim:

```bash
cargo run --release --manifest-path tools/simtrace/Cargo.toml -- demo build/demo_trace.bin
```

```bash
dotnet run --project tests/Eldenheim.Sim.Replay -c Release -- build/eldenheim_data.bin build/demo_trace.bin
```

## Adding an Elden Ring weapon class

1. Find the weapon's EquipParamWeapon row: Smithbox's
   `Assets/PARAM/ER/Param Row Names/English/EquipParamWeapon.json` names them
   (the plain weapon is the row ending in `0000`).
2. In `sandbox/`, make three additions, in the same order in each list:
   - `(name, row)` to `WEAPONS` in `tools/extract.py`, before the shield;
   - its striking line to `BLADES` in the same file;
   - a stand-in shape to `WEAPON_PARTS` in `src/rig.rs`.

   The row's category and style (byte 0xEE) pick the animations. A style
   with no animations in the game files plays its category's.
3. Rebuild the data in the order under The data tools (setup.py,
   bake_unity, export_data, maker_tables, simtrace demo) and run both checks.
4. Add the menu name to `Settings.ErClasses` (and a note to a Movesets entry
   if it suits a Valheim weapon type).

## Testing aids

- **Commands:** `commands.txt` beside the DLL (one command per line) drives
  scripted tests, and `results.log` records what happened. See `Commands.cs`:
  `status`, `press`/`hold`/`stick`, `equip PREFAB [left]`, `hide`/`show`,
  `spawn`, `clear`, `shot NAME` (the game's own screenshot),
  `smooth start|stop`, `noon`, `camdist`, `deform`, `timescale X`,
  `cam X Y Z` (camera held beside the body), `turn DEG`, and
  `probe start|stop` (how deep the left forearm and hand sink into the drawn
  torso and armour meshes per action frame, with a screenshot of the worst).
- Use Valheim's own training dummies.
- **F1 → Debug → EventLog** (off by default): writes every swing, hit,
  stamina use and reaction to the BepInEx log and `results.log`. Scripts that
  read those lines turn it on first with `setting EventLog true`.
- **F1 → Debug → CombatLog:** an on-screen list of recent stamina use and
  damage dealt, with totals.
- **F1 → Debug → IframeDebug:** a pale blue capsule round the player while
  invincible, and the action's frame and i-frame window on screen.
- **F1 → Debug → HyperarmorDebug:** a red bubble round the player while
  hyperarmor holds (no blow knocks them down).

## License

MIT (`LICENSE`). `sandbox/` and the sim port are under the sandbox's MIT
license, Copyright (c) 2026 Funny-Bones and contributors. The sound conversion
(`sandbox/tools/wem.py`, `src/Eldenheim.Maker/Wem.cs`) is a port of ww2ogg,
Copyright (c) 2002 Xiph.org Foundation, (c) 2009-2016 Adam Gashlin, BSD-3-Clause
(`sandbox/tools/ww2ogg/COPYING`; `LICENSE-ww2ogg.txt` in the package).
