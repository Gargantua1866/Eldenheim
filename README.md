# Eldenheim

Eldenheim uses the Elden Ring movement and combat sandbox
([ELDEN-RING-Combat-Rewrite](https://github.com/Funny-Bones/ELDEN-RING-Combat-Rewrite))
to control Valheim's player. Melee weapons and bare fists use the
sandbox's simulation to attack, move, dodge, jump, guard, and take hits,
all with Elden Ring's frame data and animations.

Showcase video

[![Eldenheim showcase video](https://img.youtube.com/vi/2Gdm8KkQkZU/maxresdefault.jpg)](https://youtu.be/2Gdm8KkQkZU)

> [!IMPORTANT]
> A copy of Elden Ring is required to install Eldenheim. The mod's animations
> and data are made from your own installed game files; none are shipped.

## Required mods

- BepInEx, to load the plugin.
- ConfigurationManager and ConditionalConfigSync, both by shudnal, to change
  the mod's settings in game (F1).
- Jotunn, for multiplayer.

The NoWeaponDust mod by Azumatt is highly recommended.

## Easy install (EldenheimSetup.exe)

1. Install BepInEx and the required mods above
2. Close your mod manager if using one
3. Unzip `EldenheimSetup-<version>.zip` anywhere and run
   `EldenheimSetup\EldenheimSetup.exe`.
4. Check the two folders it found (Elden Ring's `Game` folder, and Valheim's
   `BepInEx\plugins`, or a Gale or r2modman profile), then press Install.

The installer reads your copy of Elden Ring to make the mod's data (a few minutes), and
installs everything into `plugins\Eldenheim` (or updates an Eldenheim already
there). In a Gale, r2modman or Thunderstore Mod Manager profile it also adds
Eldenheim to the manager's mod list (Gale's database is backed up first,
to `data.sqlite3.before-eldenheim`). Nothing is downloaded.

The same installer updates, repairs and uninstalls, for the plugins folder chosen:

- **Update** (Install, once installed): installs this Setup's version and
  keeps your settings. The data is made again only when it is missing, when
  this Setup makes different data, or after a game patch; otherwise it takes a
  second.
- **Repair**: checks every installed file against what Setup installed,
  replaces the plugin's files, makes the data again if any of it changed, removes
  anything else from the mod's folder, and re-adds the mod manager's entry.
- **Uninstall**: deletes the mod's folder (with any test files in it), its config
  (`BepInEx\config\com.gargantua.eldenheim.cfg`, so your settings too), its
  entry in the mod manager's list, and Setup's own work folder and backup.

To build the exe: `python installer/build.py [VALHEIM_DIR]` (needs the .NET SDK
and `python -m pip install pyinstaller zstandard`). It writes
`build/package/EldenheimSetup-<version>.zip`, which holds the plugin and the
tools but nothing from Elden Ring, so it can be shared.

### Movesets

Eldenheim has 68 Elden Ring movesets. Any can be picked for any Valheim weapon class in F1 → 5 - Movesets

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
| Curved swords | Scimitar, Beastman's Scimitar, Shamshir, Flowing Curved Sword |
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

The Smithscript weapons (and the Spear of the Impaler) throw when Elden Ring's do, usually on heavy attacks.
- Spear: Heavy1, Running Heavy
- Spear of the Impaler: Heavy1, Running Heavy
- Axe: Heavy1, Jump Heavy
- Daggers: Every attack
- Hammer: Heavy1 (sledgehammers use their AoE if fully charged)
- ThrowSpears setting removes the spear from your inventory when thrown.
- Throws while locked on fly at the target, lifted to make up for the drop at that range.
- Two-handing the Dagger puts one in each hand and throws from both.

Feint attacks come with the classes that have them in Elden Ring.
The Carian Knight's Sword guards while its heavies charge: a blocked hit doesn't stop the attack. 
Hand-to-hand arts kick with the feet: their kicks strike where the foot is.

Attacks chain as the game's script has them: a light after a run heavy, first
heavy or guard counter is the chain's second swing, and after a feint it's the
backstep's attack. Milady's unique attack chain is included.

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
- **Weapon skills (Ashes of War):** the skill button (F / LT) plays the
  weapon's skill. 55 so far:
  - one press, again for the next part: Spinning Slash, Double Slash,
    Sword Dance, Impaling Thrust, Piercing Fang, Repeating Thrust, Lion's
    Claw, Savage Lion's Claw, Dryleaf Whirlwind, Palm Blast, Giant Hunt,
    Storm Blade (it goes on alternating sides), Storm Assault, Stormcaller,
    Vacuum Slice, Phantom Slash, Storm Stomp, Earthshaker, Kick, Loretta's
    Slash, Gravitas, Waves of Darkness, Flaming Strike, Lightning Slash,
    Poisonous Mist, Chilling Mist, Bloody Slash, Piercing Throw, Scattershot
    Throw, Flame of the Redmanes, Ice Spear, Hoarfrost Stomp, Thunderbolt,
    Savage Claws, Weed Cutter (swinging on as long as you press, the
    Rakshasa class's own), Blinkbolt, Lightning Ram (a boar's bleat, then
    rolls forward, the body clad in lightning, for as long as you hold the button,
    without the weapon's swing sounds);
  - heavy attack for the follow-up: Flaming Strike, Flame Skewer, Raging Beast,
    Dynastic Sickleplay (heavy twice; the Scythe class's own), Blinkbolt:
    Twinaxe and Blinkbolt: Long-hafted Axe. Raging Beast's step and Dynastic
    Sickleplay's backstep go the stick's way when locked on;
  - the Blinkbolts: a dash as a bolt of lightning, invisible through its
    i-frames (frames 14-30, the weapons' own effects hidden too), forward
    when locked on, through enemies when not; a light attack after it is the
    rolling attack. Twinaxe's follow-up is a spinning slash with lightning
    (paired axes, a power stance, or a copy of the axe in the left hand),
    the blades trailing sparks and blue swing trails (none while invisible), 10% under its data's
    damage; Long-hafted Axe's a leaping slash that bursts with lightning
    (and thunder) where it lands. The Thundering Berserkir Axes play
    Twinaxe unless another skill is chosen for them;
  - Raptor of the Mists: a crouch; a blow landing on it is escaped (no damage),
    in a burst of feathers, up into the air as a jump does, from the start of
    its lift (light or heavy, even pressed at once: a jump attack);
    its 6 FP are spent only then;
  - Black Flame Tornado and Flame Spear: hold to charge on, let go early for
    the quick one;
  - Ground Slam: a leap, slamming down where it lands;
  - held stances, then light or heavy attack for their two attacks: Square
    Off, Unsheathe, Overhead Stance, Wing Stance (you can walk while
    holding them);
  - held strikes, light or heavy to finish: Wild Strikes, Spinning Strikes
    (walkable too; each turn of the loop spends FP);
  - Stamp: a stomp, then light for the sweep or heavy for the upward cut;
    paid in full, the stomp braces you (40% less damage for a moment, white
    smoke off the body);
  - Charge Forth: hold to charge on, let go to finish;
  - Palm Blast: tap for the quick blast, hold for the charged one;
  - Determination and Royal Knight's Resolve: your next attack within 10 s
    hits 1.5x / 1.8x harder, the weapon glowing white till then (nothing
    without FP; another weapon in hand ends it).

  Paid in full: Storm Blade fires a ring of wind that leaves its own
  spiral, Vacuum Slice an upright white crescent with a thin wake (both
  fly through enemies and aim up or down with the camera); Palm Blast (a golden shockwave), Stormcaller's and Storm Assault's winds and Storm
  Stomp's gust strike their area once (Storm Stomp barely hurts but
  staggers hard; the storms stagger hard too); Storm Assault and Wing
  Stance's heavy leap about 2 m; Giant Hunt and the Stamp's upward cut
  throw what they strike about 3 m up (not bosses or anything as big as a
  troll); Earthshaker's slam bursts rock and dust on its second blow,
  striking all round it (Ground Slam's landing too); Phantom Slash sends a
  see-through white phantom of you, with your weapon and a trail, that
  leaps ahead the way you aimed and strikes first, your own swing after it; Gravitas lays a glowing violet circle that hurts a
  little and pulls enemies in; Waves of Darkness three violet circles,
  each wider, where the weapon went in; Loretta's Slash leaps high with a
  glowing glintstone-blue trail; the leaps (Storm Assault, Wing Stance's heavy,
  Ground Slam, Loretta's Slash) carry your legs over low blows as a jump
  does; Spinning Strikes' held spin blocks arrows from any side (Valheim's
  block, with that weapon); a Kick at a raised guard breaks it; the
  elemental skills hit for all of the weapon's damage plus 10% more as their
  element, and leave the weapon coated for 40 s (Elden Ring's), its blows
  doing the same (frost slowing for at least a second), glowing with the Forge of Potential's glow in the
  element's colour (Flaming Strike: fire from the left hand, its follow-up on
  heavy attack setting the weapon aflame; Lightning Slash: a bolt onto the
  raised blade and one where it meets the ground; Poisonous Mist: a poison
  Blob's splash and its fog lingering 6 s, poisoning whoever is in it for
  10 s; Chilling Mist: the Frost
  Blob's splash and its cold fog, slowing whoever is in it; the mists do no
  damage themselves; Bloody Slash: a blade of blood 1.5 m past the tip, costing 5%
  of your health (never the last of it), and a bleed of 5% of the target's
  health a second for 5 s (a boss's or miniboss's 0.5%), red mist bursting off it as Valheim's blood weapons'
  hits do). Piercing Throw throws a copy of the weapon, level,
  through every enemy in its path (24 m; an axe spins end over end, as the
  Smithscript Axe's throw); Scattershot Throw a fan of eight from both hands, a
  copy appearing in the left hand first (a target meets four at most; any
  weapon but a knife does half damage with it); Flame of the Redmanes a wide
  burst of fire, burning each enemy as it reaches it (5.7 m); Black Flame
  Tornado a swirling column of black flame 1 m in front of you, as far round
  as the weapon is long and 1.5 m wider, while held, then the slam's,
  standing 2 s with its top rising and throwing what it burns up 1.5 m, once
  (its fire, and the weapon's, white, a ring of white fire round each
  tornado's foot);
  the quick finish raises a short, low one round you as the weapon ignites,
  gone before the slam's (a longer
  weapon makes larger tornadoes; the weapon
  coated in black flame once it spins, its trails black); Ice Spear Moder's ice thrown as a spear,
  slowing for 3 s; Hoarfrost Stomp Moder's ice crystals breaking out of the
  ground in a fan ahead, each enemy struck as they reach it (slowing 5 s);
  Thunderbolt Himminafl's bolt onto the lock-on target (7 m ahead without
  one), striking one enemy, the same two flashes as Lightning Slash, chaining on from its quick
  second part, the weapon crackling with lightning while it plays; Flame
  Skewer's follow-up fire from the left hand, only while it sweeps (Flaming
  Strike's too); Flame Spear a spear of flame (14 m charged, 8 m quick).
  Chilling Mist's coat drifts Frostner's snow and cold off the blade,
  Poisonous Mist's Jotun Bane's poison glow and drips.
  Black metal atgeirs play Black Flame Tornado, Himminafl Thunderbolt and
  Frostner Hoarfrost Stomp unless another skill is chosen for them.
  Valheim's fire only burns, over time, so every fire skill (and fire coat)
  hits for all of the weapon's damage plus 5%, and adds 5% as fire, setting
  the target ablaze. Hoarfrost Stomp and Thunderbolt are all element (frost,
  lightning), as are Ice Spear's spear and Blinkbolt's dash; the other
  skills' blows are physical plus 10% as their element. Piercing Throw loses
  30% of its damage in each enemy it passes through, as Vacuum Slice does.
  The Blinkbolts without adrenaline dash with no i-frames, as in Elden Ring. Flame Skewer
  coats the weapon in fire for 15 s, Flame Spear for 40 s. Without FP,
  none of these: the swing alone, and the adrenaline bar flashes red. The held strikes (Wild Strikes, Spinning
  Strikes) stop when stamina runs out; the held stances (Square Off,
  Unsheathe, Overhead Stance, Wing Stance) let stamina come back slowly, as
  a raised guard does.
  Bare hands Kick by default, Palm Blast with Dryleaf Arts and Dryleaf
  Whirlwind with Dane's Footwork (F1 → BareHands or the wheel picks any of
  the three). The Kick does Valheim's own kick's damage, with enough stagger to stagger a Greyling in
  one and a Greydwarf in two. Two-handing bare hands kicks too, with an
  off-hand item kept through a sheathe.
  The HUD shows the held weapon's skill beside the Forsaken power, and the
  combat log (Debug) lists adrenaline gained and spent.
  Each weapon type plays its Elden Ring class's own skill (Curved Swords:
  Spinning Slash, Straight Swords: Square Off, Greatswords: Stamp, Axes:
  Wild Strikes, Halberds: Charge Forth, ...); the radial wheel's Weapon
  Skill page (beside Weapons & Tools) or F1 → 5b - Weapon Skills picks
  another, or none, for the held weapon's type. The wheel's page shows each
  skill's Elden Ring icon, its adrenaline cost (then each follow-up's in
  brackets) and Elden Ring's own description, in Elden Ring's order. The
  wheel's Eldenheim page picks the held weapon's moveset the same way.
  A main hand with no skill (No Skill, a class without one, or empty) plays
  the off-hand weapon's skill, with the off-hand weapon (held in both hands
  for it), as Elden Ring does; held in both hands itself, it has none.
  With PerWeaponSkills / PerWeaponMovesets on (F1, or the first element of
  each page), a pick is that one weapon's own instead of its type's: two
  swords can play different classes and skills. A weapon's tooltip lists
  the moveset and skill it plays, and the skill's adrenaline cost. AdrenalineCostScale (F1, Combat) scales
  every skill's cost. Bigger weapons
  play Elden Ring's slower variant where it has one.
- **FP is adrenaline:** each attack of a skill spends what Elden Ring's FP
  costs (Spinning Slash 6, then 12; Square Off's stance nothing, its light 6,
  its heavy 8). Without enough, it plays Elden Ring's weaker version: about
  two thirds of the damage, normal sound and trail, no extra effects. Paid
  in full it swings louder, with a whiter trail and a sharp line at the tip;
  Spinning Slash raises a ring of wind round your feet on each hit. With
  something in the off hand (a weapon, shield or torch), it shows on your
  back while a skill plays. Adrenaline comes from hitting enemies (a
  charged heavy or guard counter earns what Valheim's best attack of that
  weapon does, an uncharged heavy 0.7 of it, a light 0.4; a multi-hit or
  power-stance attack shares one swing's worth) and Valheim's blocks and
  dodges. With Eldenheim on, the bar shows and holds up to 50 without a
  trinket; a trinket keeps its own maximum and effect.
- **Smithscript throws:** the Smithscript Dagger throws itself on every
  attack, and the Smithscript Spear, Axe and Hammer on their heavies. The
  weapon reforms in your hand. Throws go where the camera looks, or at the
  target when locked on.

After a running, rolling, backstep or heavy attack, or a guard counter, a
light attack goes on as the combo's second swing.

More settings under F1 → 2 - Controls:

- `ValheimEmptyHanded`: with nothing in either hand, Valheim's own movement,
  jumping and animations take over (as with a tool or a bow).
- `GuardTowardCamera`: while guarding unlocked, the player faces the crosshair
  and moves sideways and back as when locked on.
- `CameraAutoRotation` (on, as in Elden Ring): with a gamepad and no lock-on,
  the camera gently turns to follow the way you move; off, only the right stick
  turns it.
- `FreeAimVertical` (default 10): while unlocked, attacks aim up or down the way the
  camera looks by up to this many degrees. 0 turns it off.

And under 6 - Combat (server), `WeaponKnockbackScale` scales how far hits push what
they strike (1 = Valheim's weapon knockback, 0 = none).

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
| Weapon skill (press again for its next part) | F | LT |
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
- OneHandedClubs → Morning Star
- TwoHandedClubs → Great Mace
- OneHandedAxes → Hand Axe
- TwoHandedAxes → Greataxe
- Polearms → Glaive
- Spears → Smithscript Spear
- Knuckles → Hookclaws

Sledgehammer AoE comes with fully charged heavies, guard counters, 
and the Smithscript Hammer's fully charged throws (F1 → 6 - Combat → `SledgeAoeChargedOnly`;
if off, uncharged heavies slam too, which is overpowered).

Therzie's Warfare:
- PairedSwords → Power stanced curved swords
- Scythes → Scythe
- ThrowingAxes → Smithscript Axe

Therzie's weapons follow their Valheim type above.
Each weapon's special (its secondary attack: the dwarven lightning, Doombringer's
meteor, the Hellblade Cleavers' fire, the fists' roars) comes with the heavies.
Some only activate on a fully charged heavy: the big ones (a lightning strike,
anything spawned or shot) and the war pikes' dust burst (also on guard
counters). Its sledges slam as vanilla's do, and its on-hit effects
(Vampirism, Bleeding...) count Eldenheim's hits.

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
  Blast, Ground Slam, Loretta's Slash, the buffs).

The first three are the recordings that the matching Elden Ring animation plays on its first
frame (`a000_019500` for the guard break, `a000_005800` for being parried).
The skills' are what the game plays from their effects and bullets, by sound id
(`EFFECT_SOUNDS` in `sandbox/tools/bake_sounds.py`, baked as clips `s<id>`).
`tools/pick_sounds.py` copies those recordings from the sandbox's
`assets/sounds/` into `build/sounds/`, and the build copies them and
`assets/player_sounds.bin` to the plugin. Without those files, these moments play only Valheim's
sounds.

The F1 sections marked *(server)* (6 - Combat, 7 - Stamina & Movement) follow
the server's values in multiplayer.

## How it is built

| Part | What it is |
|---|---|
| `sandbox/` | The sandbox itself (MIT, Funny-Bones and contributors), at the version Eldenheim's data is built from. Its tools read your game files. |
| `src/Eldenheim.Sim` | The sandbox's `src/sim`, ported line for line to C#. Matches the Rust sim exactly over the whole 502 s demo (`tests/Eldenheim.Sim.Replay`). |
| `src/Eldenheim` | The BepInEx plugin. It ticks the sim at 60 Hz inside Valheim's motion step, moves the body through PhysX, and plays the animations through a playable output that writes the whole pose. |
| `tools/export_data.py` | Exports the extracted data (`eldenheim_data.bin`) from the sandbox's generated `extracted.rs`, without Rust. |
| `tools/simtrace` | A Rust harness that compiles the sandbox's own `sim` and `demo`. It records the demo, tick by tick, for the replay check (and exports the same data file as `export_data.py`). |
| `tools/bake_unity.py` | Bakes every clip the sandbox plays as bone rotations, from your own game files. |

## Manual setup (your own copy of Elden Ring)

This repository contains no files from Elden Ring or Valheim, and none are
shipped. The mod's data is generated from your own installed copy of Elden Ring.
Shadow of the Erdtree is not needed. Its weapon styles are in the base game's own
Data3 archive since patch 1.12, so every up-to-date copy has them.

You need Python 3.10+ (`python -m pip install zstandard`; outside Windows also
`pycryptodome`), the
.NET SDK, and Valheim with BepInEx. Run everything from this folder. Rust is only needed for the replay check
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
   python tools/skill_icons.py
   ```

   (The skills' icons and the Ash of War symbol for the radial wheel, from
   the game's menu textures: `build/skill_icons/`. Needs Pillow:
   `pip install pillow`.)

5. Build the plugin:

   ```bash
   dotnet build src/Eldenheim -c Release
   ```

The build copies the plugin and the generated files to
`C:\Program Files (x86)\Steam\steamapps\common\Valheim\BepInEx\plugins\Eldenheim` (`-p:ValheimDir=...` for
elsewhere). Valheim must be closed.

That folder is also a Gale package: select everything inside it (not the
folder itself, so `manifest.json` sits at the zip's root), zip it, and use
Gale's "Import local mod". `python tools/package.py` does this for you: it
builds into a clean folder and writes
`build/package/Gargantua1866-Eldenheim-<version>.zip`. Never share the
generated files: they are derived from Elden Ring.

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
3. Rebuild the data in the order under Manual setup (setup.py,
   bake_unity, export_data, simtrace demo) and run the replay check.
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

## License

MIT (`LICENSE`). `sandbox/` and the sim port are under the sandbox's MIT
license, Copyright (c) 2026 Funny-Bones and contributors.
