using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// The weapon skills' own effects beyond the swing (all only for a part paid in full):
    /// the Stamp's brace, the leaps' extra sounds, Storm Blade's and Vacuum Slice's shots,
    /// Storm Stomp's gust, the buffs' glow, Gravitas' and Waves of Darkness' circles and
    /// Phantom Slash's phantom. Runs for every player (from its sim, synced for others):
    /// sounds and visuals are made on each client; only the owner's shots and phantom strike.
    /// </summary>
    public partial class SkillFx
    {
        private readonly Transform _body;
        private readonly GameObject _visual;
        private ActionId _act;
        private float _f = -1f;
        private bool _acting;
        // The stance was entered without enough for its light. (Others' adrenaline isn't known here: theirs always shows.)
        private bool _dry;

        /// <summary>The stance was entered with too little adrenaline for its attack: no glow. Its player knows and tells the others.</summary>
        public bool Dry { get => _dry; set => _dry = value; }

        /// <summary>The stances lit up while they are held.</summary>
        private static bool Lit(string skill) => skill == "Moon-and-Fire Stance" || skill == "Night-and-Flame Stance" || DraughtOf(skill).HasValue;

        public SkillFx(Transform body, GameObject visual)
        {
            _body = body;
            _visual = visual;
        }

        /// <summary>The phantom's pose: the act's clip at a frame, retargeted (local rotations for PoseBones, hips in the body's space, the attach points').</summary>
        public delegate bool PoseAt(float frame, Quaternion[] local, out Vector3 hips, out Quaternion right, out Quaternion left);

        private List<Transform> _poseBones;
        private Transform _rightAttach, _leftAttach, _hips;
        private PoseAt _pose;

        /// <summary>The posed bone of that name (by name alone under the visual there may be others: skinned items bring bones of their own).</summary>
        private Transform PosedBone(string name) => _poseBones?.FirstOrDefault(t => t != null && t.name == name);

        /// <summary>The owner's retarget, once it has one: what the phantom is posed with.</summary>
        public void Bind(List<Transform> bones, Transform rightAttach, Transform leftAttach, Transform hips, PoseAt pose)
        {
            _poseBones = bones;
            _rightAttach = rightAttach;
            _leftAttach = leftAttach;
            _hips = hips;
            _pose = pose;
        }

        /// <summary>Damage taken now, as a multiplier: the Stamp's brace (0.6), else 1.</summary>
        public float DamageTaken { get; private set; } = 1f;

        private static string SkillOf(ActionId id) => id.Skill >= 0 && id.Skill < ErData.Skills.Length ? ErData.Skills[id.Skill].Name : null;

        // The Stamp's brace: from its 6th frame to its 30th (at 30 a second, whatever follows it), 40% less
        // damage taken (ESTIMATED: ER's stamps take less damage as they stomp), white smoke clinging to the body.
        private const float BraceFrom = 6f, BraceTo = 30f, BraceTaken = 0.6f;
        private float _braceFrom = -1f, _braceTo = -1f;

        /// <summary>
        /// Elden Ring's own sounds for the skills' effects (ErSounds.PlayEffect: what the game plays from their
        /// FFX and bullets), at their frames in a part paid in full: (skill, part, frame, sound id, seconds kept).
        /// Kept short where the game's is a loop its effect stops.
        /// </summary>
        /// <summary>One of Elden Ring's own whooshes plays with this blow (the weapon's own swing sound plays else).</summary>
        public static bool Whooshes(string skill, AttackKind kind, float opens)
        {
            // (Red Bear Hunt's claws' are too faint to hear as a weapon's, and so are Moon-and-Fire's first light's.)
            AttackKind part = SimPlayer.AsFirst(kind);
            return skill != "Red Bear Hunt" && !(skill == "Moon-and-Fire Stance" && part == AttackKind.SkillLight) && System.Array.Exists(ErSkillSounds, s => s.Id < -100000000 && s.Skill == skill && s.Part == part
                // (x900: the weapon handled; x5000: the ground struck.)
                && -s.Id % 1000 / 100 != 9 && -s.Id % 10000 != 5000 && Mathf.Abs(s.Frame - opens) <= 8f);
        }

        private static readonly (string Skill, AttackKind Part, float Frame, int Id, float Keep)[] ErSkillSounds =
        {
            // (Determination: its effect's own, which holds 440001 too; with 440001 at frame 7 as well it sounded twice.)
            ("Determination", AttackKind.Skill1, 12f, 440011, 1.5f),
            ("Royal Knight's Resolve", AttackKind.Skill1, 7f, 440001, 1.5f), ("Royal Knight's Resolve", AttackKind.Skill1, 12f, 4512, 3f),
            ("Vacuum Slice", AttackKind.Skill1, 16f, 440561, 3f), ("Vacuum Slice", AttackKind.Skill1, 16f, 440562, 2.6f),
            ("Vacuum Slice", AttackKind.Skill1, 19f, 440560, 0.8f), ("Vacuum Slice", AttackKind.Skill1, 45f, 440563, 0.7f),
            ("Gravitas", AttackKind.Skill1, 28f, 440070, 3.2f), ("Gravitas", AttackKind.Skill1, 51f, 440071, 1.2f),
            ("Waves of Darkness", AttackKind.Skill1, 13f, 440630, 2.6f), ("Waves of Darkness", AttackKind.Skill1, 39f, 440634, 1.2f),
            ("Ground Slam", AttackKind.SkillRelease, 3f, 440470, 2.6f),
            ("Phantom Slash", AttackKind.Skill1, 1f, 440400, 3.5f), ("Phantom Slash", AttackKind.Skill2, 1f, 440402, 3.5f),
            ("Loretta's Slash", AttackKind.Skill1, 15f, 4500, 2f), ("Loretta's Slash", AttackKind.Skill1, 41f, 4912, 3f),
            ("Loretta's Slash", AttackKind.Skill1, 41f, 4500, 2f),
            // Its slash's own two (character sounds from its clip: negative ids, ErSounds.PlayEffect).
            ("Loretta's Slash", AttackKind.Skill1, 41f, -103863100, 3f), ("Loretta's Slash", AttackKind.Skill1, 46f, -103861100, 3f),
            // The thrusts' wind-ups (character sounds from their clips) and Impaling Thrust's flash.
            ("Repeating Thrust", AttackKind.Skill1, 0f, -102363100, 2f), ("Repeating Thrust", AttackKind.Skill1, 0f, -102760900, 2f),
            ("Impaling Thrust", AttackKind.Skill1, 20f, -102763000, 2f), ("Impaling Thrust", AttackKind.Skill1, 29f, 6400, 1.5f),
            ("Piercing Fang", AttackKind.Skill1, 30f, -102963100, 2f), ("Piercing Fang", AttackKind.Skill1, 38f, -102962000, 2f),
            // The elemental skills (their effects' and bullets' sounds).
            ("Flaming Strike", AttackKind.Skill1, 2f, 440670, 2f), ("Flaming Strike", AttackKind.Skill1, 3f, 440671, 2f),
            ("Flaming Strike", AttackKind.Skill1, 16f, 440672, 2f),
            ("Flaming Strike", AttackKind.Skill2, 15f, -103763100, 2.5f), ("Flaming Strike", AttackKind.Skill2, 18f, 440672, 2f),
            ("Lightning Slash", AttackKind.Skill1, 23f, 440696, 2f), ("Lightning Slash", AttackKind.Skill1, 23f, 440690, 2f),
            ("Lightning Slash", AttackKind.Skill1, 47f, 440695, 2f), ("Lightning Slash", AttackKind.Skill1, 47f, -102960200, 2f),
            ("Lightning Slash", AttackKind.Skill1, 59f, 440693, 2.5f),
            ("Poisonous Mist", AttackKind.Skill1, 15f, 440663, 2f), ("Poisonous Mist", AttackKind.Skill1, 49f, 440662, 2f),
            ("Poisonous Mist", AttackKind.Skill1, 49f, -102360100, 2f), ("Poisonous Mist", AttackKind.Skill1, 52f, 440661, 3f),
            ("Chilling Mist", AttackKind.Skill1, 15f, 440653, 2f), ("Chilling Mist", AttackKind.Skill1, 49f, 440652, 2f),
            ("Chilling Mist", AttackKind.Skill1, 49f, -102360100, 2f), ("Chilling Mist", AttackKind.Skill1, 52f, 440651, 3f),
            ("Bloody Slash", AttackKind.Skill1, 13f, 440540, 2f), ("Bloody Slash", AttackKind.Skill1, 25f, -102963100, 2f),
            ("Bloody Slash", AttackKind.Skill1, 28f, 440541, 2f),
            ("Earthshaker", AttackKind.Skill1, 50f, 440150, 2.5f), ("Earthshaker", AttackKind.Skill1, 53f, 440101, 2.5f),
            ("Earthshaker", AttackKind.Skill1, 53f, 440151, 2f),
            // Stormcaller: the wind rising, each spin's whoosh and each tornado's (its bullets', 440181/2).
            ("Stormcaller", AttackKind.Skill1, 23f, 440180, 1.2f),
            ("Stormcaller", AttackKind.Skill1, 23f, 440183, 2.4f), ("Stormcaller", AttackKind.Skill1, 46f, 440183, 2.4f),
            ("Stormcaller", AttackKind.Skill1, 71f, 440183, 2.4f),
            ("Stormcaller", AttackKind.Skill1, 26f, 440181, 1f), ("Stormcaller", AttackKind.Skill1, 49f, 440181, 1f),
            ("Stormcaller", AttackKind.Skill1, 74f, 440182, 2.2f),
            ("Stormcaller", AttackKind.Skill2, 0f, 440180, 1.2f), ("Stormcaller", AttackKind.Skill2, 37f, 440183, 2.4f),
            ("Stormcaller", AttackKind.Skill2, 27f, 440181, 1f), ("Stormcaller", AttackKind.Skill2, 41f, 440182, 2.2f),
            ("Storm Stomp", AttackKind.Skill1, 15f, 440150, 2.5f), ("Storm Stomp", AttackKind.Skill1, 22f, 449990, 1.5f),
            ("Storm Assault", AttackKind.Skill1, 4f, 440183, 2.4f), ("Storm Assault", AttackKind.Skill1, 4f, 440180, 1.2f),
            ("Storm Assault", AttackKind.Skill1, 20f, 440181, 1f), ("Storm Assault", AttackKind.Skill1, 53f, 440182, 2.2f),
            ("Storm Assault", AttackKind.Skill1, 53f, 440183, 2.4f),
            // Palm Blast: the quick one's push and blast; held, the charge rising to its blast.
            // (A quarter smaller than they were: 0.9, 2.5, 2.1, 2.5.)
            ("Palm Blast", AttackKind.Skill1, 0f, 451100, 0.68f), ("Palm Blast", AttackKind.Skill1, 16f, 451103, 1.9f),
            ("Palm Blast", AttackKind.SkillHeavy, 9f, 451100, 1.6f), ("Palm Blast", AttackKind.SkillHeavy, 69f, 451101, 1.9f),
            // Round 19's and 20's skills (their clips' and effects' own; character sounds negative).
            ("Blinkbolt", AttackKind.Skill1, 5f, 441052, 1.5f), ("Blinkbolt", AttackKind.Skill1, 16f, 441050, 2f), ("Blinkbolt", AttackKind.Skill1, 18f, 441051, 2f),
            ("Blinkbolt: Twinaxe", AttackKind.Skill1, 5f, 441052, 1.5f), ("Blinkbolt: Twinaxe", AttackKind.Skill1, 16f, 441050, 2f), ("Blinkbolt: Twinaxe", AttackKind.Skill1, 18f, 441051, 2f),
            ("Blinkbolt: Long-hafted Axe", AttackKind.Skill1, 5f, 441052, 1.5f), ("Blinkbolt: Long-hafted Axe", AttackKind.Skill1, 16f, 441050, 2f), ("Blinkbolt: Long-hafted Axe", AttackKind.Skill1, 18f, 441051, 2f),
            ("Blinkbolt: Twinaxe", AttackKind.Skill2, 5f, 451060, 2f), ("Blinkbolt: Twinaxe", AttackKind.Skill2, 11f, 440060, 2f), ("Blinkbolt: Twinaxe", AttackKind.Skill2, 15f, 450584, 1.5f),
            ("Blinkbolt: Twinaxe", AttackKind.Skill2, 23f, 450584, 1.5f), ("Blinkbolt: Twinaxe", AttackKind.Skill2, 30f, 450584, 1.5f), ("Blinkbolt: Long-hafted Axe", AttackKind.Skill2, 4f, -102563100, 2f),
            ("Blinkbolt: Long-hafted Axe", AttackKind.Skill2, 9f, 451140, 2.5f), ("Blinkbolt: Long-hafted Axe", AttackKind.Skill2, 24f, 450584, 2f), ("Weed Cutter", AttackKind.Skill1, 15f, -6800, 1.5f),
            ("Weed Cutter", AttackKind.Skill1, 24f, -106160900, 1.5f), ("Weed Cutter", AttackKind.Skill1, 26f, -106163100, 1.5f), ("Weed Cutter", AttackKind.Skill1, 50f, -6800, 1.5f),
            ("Weed Cutter", AttackKind.Skill2, 7f, -106163100, 1.5f), ("Weed Cutter", AttackKind.Skill2, 7f, -106160900, 1.5f), ("Weed Cutter", AttackKind.Skill3, 7f, -106163100, 1.5f),
            ("Weed Cutter", AttackKind.Skill3, 7f, -106160900, 1.5f), ("Weed Cutter", AttackKind.Skill3, 32f, -6800, 1.5f), ("Dynastic Sickleplay", AttackKind.Skill1, 0f, 440310, 1.5f),
            ("Dynastic Sickleplay", AttackKind.Skill1, 12f, -105060900, 1.5f), ("Dynastic Sickleplay", AttackKind.Skill2, 6f, -105063100, 1.5f), ("Dynastic Sickleplay", AttackKind.Skill2, 15f, -105061000, 1.5f),
            ("Dynastic Sickleplay", AttackKind.Skill3, 9f, -105063100, 1.5f), ("Dynastic Sickleplay", AttackKind.Skill3, 15f, -105061000, 1.5f), ("Dynastic Sickleplay", AttackKind.Skill3, 28f, -105061000, 1.5f),
            ("Dynastic Sickleplay", AttackKind.Skill3, 52f, -105061000, 1.5f),
            ("Raptor of the Mists", AttackKind.Skill1, 6f, 440705, 1.5f), ("Raptor of the Mists", AttackKind.Skill2, 6f, 440700, 2f), ("Raptor of the Mists", AttackKind.Skill2, 6f, -102563100, 2f),
            ("Piercing Throw", AttackKind.Skill1, 7f, 451400, 2f), ("Piercing Throw", AttackKind.Skill1, 32f, -102061000, 1.5f), ("Scattershot Throw", AttackKind.Skill1, 8f, 451135, 2f),
            ("Scattershot Throw", AttackKind.Skill1, 10f, 451130, 2f), ("Scattershot Throw", AttackKind.Skill1, 23f, -102061100, 1.5f), ("Scattershot Throw", AttackKind.Skill2, 0f, 451135, 2f),
            ("Scattershot Throw", AttackKind.Skill2, 0f, 451130, 2f), ("Scattershot Throw", AttackKind.Skill2, 24f, -102061100, 1.5f), ("Flame of the Redmanes", AttackKind.Skill1, 10f, 440170, 2f),
            ("Flame of the Redmanes", AttackKind.Skill1, 26f, 440172, 2.5f), ("Black Flame Tornado", AttackKind.Skill1, 39f, 440683, 2.2f), ("Black Flame Tornado", AttackKind.Skill1, 39f, 440680, 2.2f),
            ("Black Flame Tornado", AttackKind.Skill1, 126f, 440681, 2f), ("Black Flame Tornado", AttackKind.Skill1, 130f, 440682, 3f), ("Black Flame Tornado", AttackKind.SkillRelease, 0f, 440683, 1.5f),
            ("Black Flame Tornado", AttackKind.SkillRelease, 24f, 440680, 1.5f), ("Black Flame Tornado", AttackKind.SkillRelease, 29f, 440681, 2f), ("Black Flame Tornado", AttackKind.SkillRelease, 33f, 440682, 3f),
           
           
           
            ("Ice Spear", AttackKind.Skill1, 6f, -103760900, 0.6f), ("Ice Spear", AttackKind.Skill1, 12f, -103760900, 0.6f), ("Ice Spear", AttackKind.Skill1, 18f, -103760900, 0.6f),
            ("Ice Spear", AttackKind.Skill1, 10f, 440530, 2f), ("Ice Spear", AttackKind.Skill1, 27f, 440533, 2f), ("Ice Spear", AttackKind.Skill1, 32f, 440532, 2f),
            ("Hoarfrost Stomp", AttackKind.Skill1, 15f, 440150, 2.5f), ("Hoarfrost Stomp", AttackKind.Skill1, 21f, -6800, 2f), ("Thunderbolt", AttackKind.Skill1, 12f, 450040, 2f),
            ("Thunderbolt", AttackKind.Skill1, 26f, 450041, 2.5f), ("Thunderbolt", AttackKind.Skill1, 29f, -103660101, 2f), ("Thunderbolt", AttackKind.Skill2, 0f, 450040, 2f),
            ("Thunderbolt", AttackKind.Skill2, 11f, 450041, 2.5f), ("Thunderbolt", AttackKind.Skill2, 14f, -103660101, 2f), ("Raging Beast", AttackKind.Skill1, 4f, 440310, 1.5f),
            ("Raging Beast", AttackKind.Skill1, 13f, -106261302, 1.5f), ("Raging Beast", AttackKind.Skill1, 26f, -106261102, 1.5f), ("Raging Beast", AttackKind.Skill2, 4f, 440310, 1.5f),
            ("Raging Beast", AttackKind.Skill2, 22f, -106260302, 1.5f), ("Raging Beast", AttackKind.Skill2, 35f, -106261102, 1.5f), ("Savage Claws", AttackKind.Skill1, 16f, -106261100, 1f),
            ("Savage Claws", AttackKind.Skill1, 22f, -106261100, 1f), ("Savage Claws", AttackKind.Skill1, 31f, -106261100, 1f), ("Savage Claws", AttackKind.Skill1, 39f, -106261100, 1f),
            ("Savage Claws", AttackKind.Skill1, 49f, -106261100, 1f), ("Savage Claws", AttackKind.Skill1, 68f, -106261100, 1f), ("Flame Skewer", AttackKind.Skill1, 4f, 451041, 2f),
            ("Flame Skewer", AttackKind.Skill1, 5f, 451045, 2f), ("Flame Skewer", AttackKind.Skill1, 25f, 451041, 2f), ("Flame Skewer", AttackKind.Skill1, 25f, -103962000, 1.5f),
            ("Flame Skewer", AttackKind.Skill1, 30f, 451044, 2f), ("Flame Skewer", AttackKind.Skill2, 1f, 451040, 2f), ("Flame Skewer", AttackKind.Skill2, 1f, 451043, 2f),
            ("Flame Skewer", AttackKind.Skill2, 14f, 451041, 2f), ("Flame Skewer", AttackKind.Skill2, 19f, 451042, 2f), ("Flame Spear", AttackKind.Skill1, 6f, 441149, 2f),
            ("Flame Spear", AttackKind.Skill1, 6f, 524030, 2f), ("Flame Spear", AttackKind.Skill1, 7f, 441144, 2f), ("Flame Spear", AttackKind.Skill1, 34f, 524035, 2f),
            ("Flame Spear", AttackKind.Skill1, 44f, -102763000, 2f), ("Flame Spear", AttackKind.Skill1, 51f, 440672, 2f), ("Flame Spear", AttackKind.Skill1, 52f, -102762000, 2f),
            ("Flame Spear", AttackKind.SkillRelease, 0f, 441149, 2f), ("Flame Spear", AttackKind.SkillRelease, 1f, -102763000, 2f), ("Flame Spear", AttackKind.SkillRelease, 8f, 440672, 2f),
            ("Flame Spear", AttackKind.SkillRelease, 9f, -102762000, 2f),
            // Round 33's (generated from their TAE and FFX: their own effect sounds, then their character sounds).
            ("Ancient Lightning Spear", AttackKind.Skill1, 32f, 450838, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 65f, 450831, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 92f, 450839, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 125f, 450836, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 28f, 450839, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 54f, 450836, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 0f, 441060, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 0f, 441062, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 0f, 441061, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 22f, 441062, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 45f, 441063, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 45f, 441062, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 67f, 441064, 2.5f),
            ("Barbaric Roar", AttackKind.Skill1, 8f, 440150, 2.5f),
            ("Beast's Roar", AttackKind.Skill1, 12f, 440150, 2.5f),
            // (440421 left out: a squeal. A bear's roar instead, SkillFx34's Voices; so too for Troll's Roar's 440430.)
            ("Braggart's Roar", AttackKind.Skill1, 39f, 440150, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 2f, 523000, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 9f, 450030, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 14f, 523004, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 30f, 450031, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 50f, 450032, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 81f, 450026, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill2, 0f, 523000, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill2, 9f, 450032, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill2, 30f, 450026, 2.5f),
            ("Carian Sovereignty", AttackKind.SkillRelease, 0f, 523000, 2.5f),
            ("Carian Sovereignty", AttackKind.SkillRelease, 14f, 450024, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 22f, 450323, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 23f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 34f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 43f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 51f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 59f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 67f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 75f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 83f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 91f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 101f, 450321, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 105f, 450322, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 0f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 0f, 450323, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 7f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 13f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 21f, 450320, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 31f, 450321, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 35f, 450322, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.Skill1, 9f, 441090, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.Skill1, 36f, 440150, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.Skill1, 45f, 441098, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.SkillRelease, 0f, 441090, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.SkillRelease, 4f, 441098, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 9f, 450960, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 38f, 450962, 2.5f),
            ("Dragonwound Slash", AttackKind.SkillRelease, 0f, 450960, 2.5f),
            ("Dragonwound Slash", AttackKind.SkillRelease, 5f, 450962, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 9f, 450743, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 10f, 450744, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 18f, 450740, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 0f, 450743, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 0f, 450740, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 0f, 450744, 2.5f),
            ("Eruption", AttackKind.Skill1, 0f, 450010, 2.5f),
            ("Eruption", AttackKind.Skill1, 34f, 524503, 2.5f),
            ("Eruption", AttackKind.Skill1, 60f, 450001, 2.5f),
            ("Eruption", AttackKind.Skill1, 60f, 524503, 2.5f),
            ("Flare, O Serpent", AttackKind.Skill1, 10f, 524000, 2.5f),
            ("Flower Dragonbolt", AttackKind.Skill1, 9f, 451220, 2.5f),
            ("Flower Dragonbolt", AttackKind.Skill1, 39f, 451221, 2.5f),
            ("Flower Dragonbolt", AttackKind.Skill1, 40f, 451223, 2.5f),
            ("Flower Dragonbolt", AttackKind.SkillRelease, 0f, 451220, 2.5f),
            ("Flower Dragonbolt", AttackKind.SkillRelease, 3f, 451223, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill1, 9f, 523000, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill1, 32f, 523001, 2.5f),
            ("Glintstone Dart", AttackKind.Skill1, 9f, 523000, 2.5f),
            ("Glintstone Dart", AttackKind.Skill1, 10f, 450195, 2.5f),
            ("Glintstone Dart", AttackKind.Skill1, 39f, 523064, 2.5f),
            ("Glintstone Dart", AttackKind.Skill1, 59f, 450194, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 0f, 523000, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 0f, 523064, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 18f, 450193, 2.5f),
            ("Glintstone Dart", AttackKind.SkillRelease, 0f, 523000, 2.5f),
            ("Glintstone Dart", AttackKind.SkillRelease, 0f, 450195, 2.5f),
            ("Glintstone Dart", AttackKind.SkillRelease, 19f, 523001, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 110f, 440150, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 113f, 440101, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 34f, 440150, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 37f, 440101, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 9f, 451330, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 28f, 451335, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 51f, 451335, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 41f, 440150, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 47f, 450370, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 70f, 440150, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 76f, 450370, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 47f, 440150, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 53f, 450370, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 23f, 450310, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 23f, 450316, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 47f, 450315, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 16f, 451450, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 5f, 451432, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 5f, 451433, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 18f, 451431, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 29f, 451431, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 42f, 450461, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 42f, 450463, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 9f, 523760, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 9f, 526250, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 9f, 526254, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 45f, 526257, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 19f, 450923, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 20f, 450920, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 51f, 450920, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 51f, 450921, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 80f, 450920, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 80f, 450922, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 80f, 450921, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 81f, 450921, 2.5f),
            ("Poison Moth Flight", AttackKind.Skill1, 19f, 440600, 2.5f),
            ("Poison Moth Flight", AttackKind.Skill1, 20f, 440600, 2.5f),
            ("Poison Moth Flight", AttackKind.Skill1, 54f, 440601, 2.5f),
            ("Poison Moth Flight", AttackKind.Skill1, 56f, 440606, 2.5f),
            ("Poison Moth Flight", AttackKind.Skill1, 57f, 440601, 2.5f),
            ("Prelate's Charge", AttackKind.Skill1, 19f, 440590, 2.5f),
            ("Prelate's Charge", AttackKind.Skill1, 34f, 440593, 2.5f),
            ("Prelate's Charge", AttackKind.Skill2, 0f, 440590, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 0f, 440590, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 19f, 440592, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill1, 20f, 441000, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill2, 9f, 441000, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill3, 13f, 441000, 2.5f),
            ("Rosus's Summons", AttackKind.Skill1, 12f, 450335, 2.5f),
            ("Ruinous Ghostflame", AttackKind.Skill1, 9f, 303120, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 0f, 451070, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 35f, 450001, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 60f, 451071, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 60f, 450001, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 14f, 451021, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 32f, 451022, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 0f, 441080, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 0f, 441081, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 0f, 441084, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 12f, 441083, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 39f, 441082, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 62f, 441085, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 74f, 441081, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 0f, 441080, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 0f, 441081, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 0f, 441083, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 5f, 441082, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 11f, 441084, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 27f, 441085, 2.5f),
            (Settings.StaffSkill, AttackKind.Skill1, 9f, 450412, 2.2f),
            (Settings.StaffSkill, AttackKind.Skill1, 9f, 450415, 2.2f),
            (Settings.StaffSkill, AttackKind.Skill1, 19f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 22f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 25f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 28f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 31f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 34f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 37f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 40f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 43f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 46f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 49f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 52f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 55f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 58f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 61f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 64f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 67f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 70f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1Weak, 73f, 450413, 0.6f),
            (Settings.StaffSkill, AttackKind.Skill1, 76f, 450414, 2.5f),
            ("Spinning Weapon", AttackKind.Skill1, 16f, 450412, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 19f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 22f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 22f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 25f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 25f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 28f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 28f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 31f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 31f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 34f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 34f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 37f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 37f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 40f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 40f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 43f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 43f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 46f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 46f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 49f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 49f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 52f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 52f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 55f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 55f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 58f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 58f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 61f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 61f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 64f, 450413, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 64f, 440450, 0.6f),
            ("Spinning Weapon", AttackKind.Skill1, 67f, 450413, 0.6f),
            ("Storm Kick", AttackKind.Skill1, 4f, 450721, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 21f, 450722, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 24f, 440182, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 9f, 450721, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 9f, 450724, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 38f, 450725, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 41f, 450722, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 44f, 450726, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 44f, 450725, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 9f, 450721, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 9f, 450724, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 38f, 450725, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 41f, 450722, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 44f, 450725, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 44f, 450726, 2.5f),
            ("Surge of Faith", AttackKind.Skill1, 24f, 450400, 2.5f),
            ("Surge of Faith", AttackKind.Skill1, 61f, 450401, 2.5f),
            ("Surge of Faith", AttackKind.Skill2, 0f, 450400, 2.5f),
            ("Surge of Faith", AttackKind.Skill2, 23f, 450401, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 17f, 441040, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 40f, 441043, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 9f, 450580, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 9f, 450583, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 20f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 42f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 68f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 0f, 450583, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 20f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 36f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 0f, 450583, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 20f, 450584, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 35f, 450584, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 4f, 450870, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 15f, 450871, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 4f, 450870, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 10f, 450871, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill1, 10f, 523040, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill1, 33f, 523051, 2.5f),
            ("Troll's Roar", AttackKind.Skill1, 29f, 440150, 2.5f),
            ("War Cry", AttackKind.Skill1, 8f, 440150, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 4f, 451030, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 16f, 451031, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 27f, 451031, 2.5f),
            ("White Light Charge", AttackKind.Skill2, 0f, 451030, 2.5f),
            ("White Light Charge", AttackKind.Skill2, 0f, 451033, 2.5f),
            ("White Light Charge", AttackKind.Skill2, 13f, 451034, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 0f, 450520, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 0f, 450525, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 21f, 450521, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 50f, 450521, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 54f, 450523, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 54f, 450521, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 73f, 450526, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 85f, 450522, 2.5f),
            ("Zamor Ice Storm", AttackKind.Skill1, 4f, 523871, 2.5f),
            // (Held in their effects and bullets, not the animations.)
            ("Moonlight Greatsword", AttackKind.Skill1, 35f, 450066, 2.5f),
            ("Zamor Ice Storm", AttackKind.Skill1, 45f, 523877, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 15f, 450891, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 15f, 450892, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 53f, 450890, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 51f, 451332, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 20f, 440560, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 34f, 451020, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 17f, 451032, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 60f, 451072, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 59f, 450313, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 30f, 450830, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 94f, 450833, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 30f, 450832, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 49f, 450472, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 5f, 450460, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 46f, 450462, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 13f, 450872, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 16f, 450873, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 42f, 450968, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillStance, 10f, 451440, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillStance, 10f, 451441, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 0f, 451440, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 19f, 451430, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 30f, 451430, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill2, 0f, 451433, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill2, 11f, 451431, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill2, 12f, 451430, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill2, 25f, 451431, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill2, 27f, 451430, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill3, 0f, 451433, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill3, 20f, 451431, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.Skill3, 22f, 451430, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 5f, 451441, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 17f, 451455, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 12f, -102363100, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 28f, -102660900, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 53f, -102660900, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 89f, -103763012, 2.5f),
            ("Ancient Lightning Spear", AttackKind.Skill1, 93f, -6800, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 0f, -102660900, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 25f, -103763012, 2.5f),
            ("Ancient Lightning Spear", AttackKind.SkillRelease, 29f, -6800, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 11f, -102763100, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 45f, -102763000, 2.5f),
            ("Aspects of the Crucible: Wings", AttackKind.Skill1, 63f, -6800, 2.5f),
            ("Barbaric Roar", AttackKind.Skill1, 14f, -6800, 2.5f),
            ("Beast's Roar", AttackKind.Skill1, 19f, -6800, 2.5f),
            ("Braggart's Roar", AttackKind.Skill1, 43f, -102660900, 2.5f),
            ("Braggart's Roar", AttackKind.Skill1, 45f, -6800, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill1, 83f, -102361100, 2.5f),
            ("Carian Sovereignty", AttackKind.Skill2, 33f, -102361100, 2.5f),
            ("Carian Sovereignty", AttackKind.SkillRelease, 14f, -102361100, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 23f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 30f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 36f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 45f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 52f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 59f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 62f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 65f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 69f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 72f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 75f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 78f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 81f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 84f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 87f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 90f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 93f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 96f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 98f, -103560300, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 99f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 99f, -103560000, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 103f, -6800, 2.5f),
            ("Devonia's Vortex", AttackKind.Skill1, 139f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 0f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 4f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 8f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 11f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 14f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 17f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 20f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 23f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 26f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 28f, -103560300, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 29f, -103560000, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 29f, -103560900, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 33f, -6800, 2.5f),
            ("Devonia's Vortex", AttackKind.SkillRelease, 69f, -103560900, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.Skill1, 45f, -6800, 2.5f),
            ("Divine Beast Frost Stomp", AttackKind.SkillRelease, 4f, -6800, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 25f, -102563100, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 35f, -102563000, 2.5f),
            ("Dragonwound Slash", AttackKind.Skill1, 38f, -102560300, 2.5f),
            ("Dragonwound Slash", AttackKind.SkillRelease, 3f, -102560300, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill1, 0f, -102363100, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill1, 10f, -103960100, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill1, 42f, -102860900, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill2, 8f, -102363400, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill2, 9f, -102860900, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill2, 10f, -103961100, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill2, 13f, -103962000, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill2, 42f, -102860900, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill3, 9f, -102860900, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill3, 14f, -103960300, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill3, 15f, -103962000, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill3, 29f, -103961100, 2.5f),
            ("Dynast's Finesse", AttackKind.Skill3, 42f, -102860900, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 3f, -102560900, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 99f, -102560300, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 100f, -102560000, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.Skill1, 132f, -102560900, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 57f, -102560300, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 58f, -102560000, 2.5f),
            ("Eochaid's Dancing Blade", AttackKind.SkillRelease, 90f, -102560900, 2.5f),
            ("Eruption", AttackKind.Skill1, 29f, -103563000, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill1, 7f, -102360900, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill1, 27f, -102360900, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill2, 8f, -102063100, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill2, 17f, -102363400, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill2, 17f, -102060200, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill2, 17f, -102363300, 2.5f),
            ("Glintblade Phalanx", AttackKind.Skill2, 21f, -6800, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 15f, -102063100, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 18f, -102060200, 2.5f),
            ("Glintstone Dart", AttackKind.Skill2, 25f, -6800, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 27f, -103560906, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 106f, -103563006, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 107f, -104260001, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill1, 109f, -6800, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 30f, -103563006, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 34f, -104260001, 2.5f),
            ("Hoarah Loux's Earthshaker", AttackKind.Skill2, 37f, -6800, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 25f, -6800, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 25f, -104063300, 2.5f),
            ("Horn Calling", AttackKind.Skill1, 48f, -104063200, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 13f, -103260900, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 33f, -103263100, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 44f, -103260000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 44f, -103263000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 47f, -103265000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 73f, -103260000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 73f, -103263000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 76f, -103265000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill1, 126f, -103260900, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 13f, -103260900, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 50f, -103260000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 50f, -103263000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 53f, -103265000, 2.5f),
            ("I Command Thee, Kneel!", AttackKind.Skill2, 115f, -103260900, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 18f, -102960900, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 47f, -102960200, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 48f, -102960000, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 52f, -102965000, 2.5f),
            ("Ice Lightning Sword", AttackKind.Skill1, 81f, -102960900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 1f, -102860900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 15f, -102860900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 15f, -102863100, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 21f, -102862000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 21f, -102860900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 21f, -102861000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 32f, -102860900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 32f, -102863100, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 40f, -102862000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 40f, -102861000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 40f, -102860900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 55f, -102861000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 55f, -102862000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 60f, -102861000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillHeavy, 60f, -102862000, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 5f, -102960900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 18f, -102360200, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillLight, 29f, -102360200, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillStance, 0f, -102960900, 2.5f),
            ("Moon-and-Fire Stance", AttackKind.SkillStanceEnd, 2f, -102960900, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 12f, -102360900, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 43f, -102360000, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillHeavy, 80f, -102360900, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 3f, -102360900, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillLight, 43f, -102360100, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillStance, 3f, -102360900, 2.5f),
            ("Night-and-Flame Stance", AttackKind.SkillStanceEnd, 3f, -102360900, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 48f, -6800, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 48f, -104063300, 2.5f),
            ("Onyx Lords' Repulsion", AttackKind.Skill1, 77f, -104063200, 2.5f),
            ("Prelate's Charge", AttackKind.Skill1, 34f, -103160000, 2.5f),
            ("Prelate's Charge", AttackKind.Skill1, 39f, -103167100, 2.5f),
            ("Prelate's Charge", AttackKind.Skill1, 39f, -103165000, 2.5f),
            ("Prelate's Charge", AttackKind.Skill2, 0f, -103167100, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 0f, -103167100, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 19f, -103160000, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 19f, -103165000, 2.5f),
            ("Prelate's Charge", AttackKind.Skill3, 80f, -103160900, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill1, 22f, -106261100, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill1, 23f, -106260100, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill2, 11f, -106261100, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill2, 12f, -106260100, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill3, 15f, -106261100, 2.5f),
            ("Red Bear Hunt", AttackKind.Skill3, 16f, -106260100, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 0f, -103560900, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 11f, -6800, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 22f, -103560900, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 41f, -103560900, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 46f, -103560300, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 47f, -103560000, 2.5f),
            ("Regal Beastclaw", AttackKind.Skill1, 96f, -103560900, 2.5f),
            ("Rosus's Summons", AttackKind.Skill1, 58f, -103061000, 2.5f),
            ("Rosus's Summons", AttackKind.Skill1, 59f, -103060000, 2.5f),
            ("Rosus's Summons", AttackKind.Skill1, 62f, -103065000, 2.5f),
            ("Rosus's Summons", AttackKind.Skill1, 110f, -103060900, 2.5f),
            ("Ruinous Ghostflame", AttackKind.Skill1, 20f, -102563100, 2.5f),
            ("Ruinous Ghostflame", AttackKind.Skill1, 64f, -102560900, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 29f, -103563000, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 35f, -103565000, 2.5f),
            ("Smithing Art Spears", AttackKind.Skill1, 60f, -103565000, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 12f, -102960900, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 32f, -102560300, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 36f, -102565000, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill1, 69f, -102960900, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill2, 1f, -102860900, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill2, 12f, -102863100, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill2, 30f, -104062000, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill2, 30f, -104060300, 2.5f),
            ("Solitary Moon Slash", AttackKind.Skill2, 74f, -102860900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 12f, -102363100, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 43f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 43f, -102363300, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 46f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 49f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 52f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 55f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 58f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 58f, -102363100, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 61f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 64f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 67f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 70f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill1, 73f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 11f, -102363300, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 14f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 17f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 20f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 23f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 26f, -103760900, 2.5f),
            ("Spinning Gravity Thrust", AttackKind.Skill2, 30f, -6800, 2.5f),
            (Settings.StaffSkill, AttackKind.Skill1, 73f, -102360900, 2.5f),
            (Settings.StaffSkill, AttackKind.Skill1, 81f, -102360900, 2.5f),
            ("Spinning Weapon", AttackKind.Skill1, 73f, -102360900, 2.5f),
            ("Spinning Weapon", AttackKind.Skill1, 81f, -102360900, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 18f, -104261500, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 21f, -104260000, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 24f, -104265000, 2.5f),
            ("Storm Kick", AttackKind.Skill1, 24f, -6800, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 14f, -102363100, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 38f, -104261500, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 41f, -104260000, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 43f, -6800, 2.5f),
            ("Storm Kick", AttackKind.Skill2, 44f, -104265000, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 14f, -102363100, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 38f, -104261500, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 41f, -104260000, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 43f, -6800, 2.5f),
            ("Storm Kick", AttackKind.Skill3, 44f, -104265000, 2.5f),
            ("Surge of Faith", AttackKind.Skill1, 26f, -103565000, 2.5f),
            ("Surge of Faith", AttackKind.Skill1, 142f, -102960900, 2.5f),
            ("Surge of Faith", AttackKind.Skill2, 91f, -102960900, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 12f, -102763100, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 31f, -102361000, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 31f, -103760900, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 34f, -103760900, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 37f, -103760900, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 38f, -103962000, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 40f, -103965000, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 40f, -103760900, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 40f, -6800, 2.5f),
            ("The Poison Flower Blooms Twice", AttackKind.Skill1, 43f, -103760900, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 20f, -103061100, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 36f, -103060900, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 42f, -103061100, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 55f, -103060900, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 68f, -103061100, 2.5f),
            ("Thunderstorm", AttackKind.Skill1, 68f, -103060000, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 4f, -103060900, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 21f, -103061100, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 36f, -103061300, 2.5f),
            ("Thunderstorm", AttackKind.Skill2, 37f, -103060000, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 4f, -103060900, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 21f, -103061100, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 22f, -103060000, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 35f, -103060000, 2.5f),
            ("Thunderstorm", AttackKind.Skill3, 35f, -103061300, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 7f, -102950200, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 13f, -102963200, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 15f, -102960000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 16f, -102962000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 18f, -102965000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 41f, -102960900, 2.5f),
            ("Transient Moonlight", AttackKind.SkillHeavy, 52f, -102960900, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 2f, -102950200, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 8f, -102963200, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 10f, -102960000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 11f, -102962000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 30f, -102960900, 2.5f),
            ("Transient Moonlight", AttackKind.SkillLight, 43f, -102960900, 2.5f),
            ("Transient Moonlight", AttackKind.SkillStance, 0f, -102960900, 2.5f),
            ("Transient Moonlight", AttackKind.SkillStance, 2f, -102950000, 2.5f),
            ("Transient Moonlight", AttackKind.SkillStance, 5f, -102950100, 2.5f),
            ("Transient Moonlight", AttackKind.SkillStanceEnd, 0f, -102950200, 2.5f),
            ("Transient Moonlight", AttackKind.SkillStanceEnd, 4f, -102960900, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill1, 7f, -102360900, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill1, 27f, -102360900, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill2, 8f, -102063100, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill2, 17f, -102363400, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill2, 17f, -102060200, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill2, 17f, -102363300, 2.5f),
            ("Tremendous Phalanx", AttackKind.Skill2, 21f, -6800, 2.5f),
            ("Troll's Roar", AttackKind.Skill1, 36f, -6800, 2.5f),
            ("Troll's Roar", AttackKind.Skill2, 55f, -102361000, 2.5f),
            ("Troll's Roar", AttackKind.Skill2, 60f, -102660000, 2.5f),
            ("Troll's Roar", AttackKind.Skill2, 65f, -6800, 2.5f),
            ("Troll's Roar", AttackKind.Skill2, 106f, -102660900, 2.5f),
            ("Troll's Roar", AttackKind.Skill2, 123f, -102660900, 2.5f),
            ("War Cry", AttackKind.Skill1, 15f, -6800, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 27f, -102763000, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 28f, -6800, 2.5f),
            ("White Light Charge", AttackKind.Skill1, 30f, -102762000, 2.5f),
            ("White Light Charge", AttackKind.Skill2, 12f, -102660200, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 19f, -102563100, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 42f, -102563000, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 50f, -102560300, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 54f, -102565000, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 85f, -102565000, 2.5f),
            ("Wolf's Assault", AttackKind.Skill1, 85f, -102560300, 2.5f),
            ("Zamor Ice Storm", AttackKind.Skill1, 25f, -104063300, 2.5f),
            ("Zamor Ice Storm", AttackKind.Skill1, 25f, -6800, 2.5f),
            ("Zamor Ice Storm", AttackKind.Skill1, 48f, -104063200, 2.5f),
        };

        private bool _local;

        /// <summary>A prefab Valheim itself shows to every player (it has a ZNetView): made by the skill's owner alone, or each client would add one.</summary>
        private void Shared(Vector3 at, string name)
        {
            if (_local)
            {
                Fx(at, name);
            }
        }

        private readonly Dictionary<int, (AttackKind Part, float Frame, float At)> _heard = new Dictionary<int, (AttackKind, float, float)>();

        /// <summary>
        /// Each frame, after the sim ticked. shoot makes strikes for the owner (null for others); boost is the
        /// owner's pending damage boost (null for others: then from the sim, a buff's part till the next attack);
        /// aim the way the owner looks (shots go up or down with it: only its height counts).
        /// </summary>
        public void Update(SimPlayer p, Combat.Blade right, Combat.Blade left, bool local,
                           System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot, float? boost, Vector3? aim)
        {
            _sim = p;
            _local = local;
            bool acting = p != null && p.State == StateKind.Act && p.Act.Id.IsAttack;
            bool fresh = acting && (!_acting || p.Act.Id != _act || p.Act.F < _f);
            float from = fresh ? -1f : _f;
            float f = acting ? p.Act.F : -1f;
            if (!acting && _acting || fresh)
            {
                EndPhantom();
            }
            if (fresh)
            {
                Started(p.Act.Id);
            }
            _acting = acting;
            _act = acting ? p.Act.Id : default;
            _f = f;

            DamageTaken = 1f;
            // Braggart's Roar: 10% less taken while it lasts, for each weapon that roared.
            if (p != null && p.RoarLeft > 0f)
            {
                DamageTaken = 1f - 0.1f * p.RoarBrags;
            }
            string skill = acting ? SkillOf(p.Act.Id) : null;
            if (local && fresh && (p.Act.Id.Kind == AttackKind.SkillStance || p.Act.Id.Kind == AttackKind.SkillLoop))
            {
                // A stance entered (or gone back to) with too little for its light: only the pose, till it ends.
                ActionId light = p.Act.Id;
                light.C = (byte)AttackKind.SkillLight;
                _dry = Lit(skill) && !Settings.SkillsFree.Value && _body.GetComponent<VPlayer>() is VPlayer owner && owner.GetAdrenaline() < Controller.SkillFp(light);
            }
            bool dry = _dry && acting && Lit(skill)
                       && (p.Act.Id.Kind == AttackKind.SkillStance || p.Act.Id.Kind == AttackKind.SkillLoop || p.Act.Id.Kind == AttackKind.SkillStanceEnd);
            bool full = acting && SimPlayer.FullSkill(p.Act.Id) && !dry;
            if (fresh && full && skill == "Stamp" && p.Act.Id.Kind == AttackKind.Skill1)
            {
                _braceFrom = Time.time + (BraceFrom - f) / 30f;
                _braceTo = Time.time + (BraceTo - f) / 30f;
            }
            if (acting && p.Act.Id.Skill >= 0 && SimPlayer.IsRangedAct(p.Act.Id))
            {
                bool held = SimPlayer.InStance(p.Act.Id);
                RangedLook(p, skill, held ? !_dry : full, from, f);
            }
            else
            {
                EndDraught();
            }
            // Its own time, a follow-up or not.
            bool bracing = Time.time >= _braceFrom && Time.time < _braceTo;
            if (bracing)
            {
                DamageTaken = BraceTaken;
            }
            if (full)
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (from < hits[i].From && f >= hits[i].From)
                    {
                        Window(p, skill, hits, i, shoot, right, aim);
                    }
                    // Gravitas' circle with its pull (the wind's moment, 4 frames before the bullet; drawn 4 more ahead, as it grows in).
                    if (skill == "Gravitas" && hits[i].Throw == 3 && System.Array.FindIndex(hits, o => o.Throw == 3) == i
                        && from < hits[i].From - 8f && f >= hits[i].From - 8f)
                    {
                        GroundRing.Make(Tip(right) + Vector3.up * RingLift, 7f, Purple, 0f, 1.75f, true, motes: true);
                        // Its three rings (Elden Ring's 3.2, 5.2 and 7 m) as Waves of Darkness' waves, one on the other.
                        Vector3 ground = Tip(right) + Vector3.up * RingLift;
                        foreach ((float wide, float after) in new[] { (3.2f, 0.13f), (5.2f, 0.26f), (7f, 0.4f) })
                        {
                            Repeat.Make(at => DarkWave(at, wide), ground, 1f, 1, after);
                        }
                        Plugin.Trace($"skill fx: gravitas ring at frame {f:0.0} (bullet {hits[i].From})");
                    }
                }
                // The blasts the data has no hit for (Combat.FrameBullets), drawn at their frames.
                if (fresh)
                {
                    _bulletsShown = 0;
                }
                for (int k = 0; k < Combat.FrameBullets.Length; k++)
                {
                    var b = Combat.FrameBullets[k];
                    if (b.Skill == skill && b.Part == p.Act.Id.Kind && (_bulletsShown & 1 << k) == 0 && Combat.BulletDue(b, from, f, right))
                    {
                        _bulletsShown |= 1 << k;
                        Window(p, skill, new[] { new Hit { From = b.Frame, To = b.Frame + 2f, Throw = 3 } }, 0, null, right, aim);
                    }
                }
                // Thunderbolt: Himminafl's burst onto the lock-on target (else ahead), its bolt coming down at the bullet's frame
                // (BoltDelay after), where Combat strikes.
                if (skill == "Thunderbolt")
                {
                    foreach (Hit h in p.Act.Id.Def().Hits)
                    {
                        float lead = h.From - Combat.BoltDelay * 30f;
                        if (h.Throw == 3 && from < lead && f >= lead)
                        {
                            Vector3 at = Combat.GroundAt(Target != null && !Target.IsDead() ? Target.GetCenterPoint()
                                                         : _body.position + _body.forward * Combat.ThunderboltAhead + Vector3.up);
                            GameObject burst = Copy("fx_himminafl_aoe", at, false, null, "sfx_shockwave (1)");
                            OneBolt(burst, true);
                        }
                    }
                }
                // Lightning Slash: as the blade is raised (its first sound), a bolt out of the sky onto its tip.
                if (skill == "Lightning Slash" && p.Act.Id.Kind == AttackKind.Skill1 && from < RaiseBolt && f >= RaiseBolt && right != null && right.Valid)
                {
                    SkyBolt(right.B);
                }
            }
            // (A stance's own moves cost nothing: never "paid in full", but as loud.)
            bool stance = acting && !dry && (p.Act.Id.Kind == AttackKind.SkillStance || p.Act.Id.Kind == AttackKind.SkillStanceEnd);
            // (Without its FP, Elden Ring's scepter spins as loud: a799_040005, all but the two of its magic.)
            bool plain = acting && skill == Settings.StaffSkill && p.Act.Id.Kind == AttackKind.Skill1Weak;
            if (full || stance || plain)
            {
                Character who = _body.GetComponent<Character>();
                foreach (var s in ErSkillSounds)
                {
                    // The weapon glows violet as it goes into the ground, with that sound: lit a little ahead of it (the
                    // glow takes a moment to come up; lit on the sound's frame it showed after it).
                    if ((s.Id == 440070 || s.Id == 440630) && s.Skill == skill && s.Part == p.Act.Id.Kind
                        && from < s.Frame - PurpleLead && f >= s.Frame - PurpleLead)
                    {
                        _purpleUntil = Time.time + PurpleGlowFor + PurpleLead / 30f;
                        Plugin.Trace($"skill fx: violet at frame {f:0.0} (sound {s.Id} at {s.Frame})");
                    }
                    if (s.Skill == skill && (s.Part == SimPlayer.AsFirst(p.Act.Id.Kind) || plain && s.Part == AttackKind.Skill1 && s.Id != 450412 && s.Id != 450415) && from < s.Frame && f >= s.Frame)
                    {
                        // Once: Elden Ring's data names some twice a frame or two apart (the animation and its effect), and a charge let go starts
                        // its release with the sounds its wind-up has just played.
                        bool release = s.Part == AttackKind.SkillRelease && s.Frame <= 3f;
                        bool doubled = _heard.TryGetValue(s.Id, out var last)
                                       && (last.Part == s.Part ? s.Frame >= last.Frame && s.Frame - last.Frame <= 2f && Time.time - last.At < 0.5f : release && Time.time - last.At < 1.5f);
                        if (!doubled)
                        {
                            _heard[s.Id] = (s.Part, s.Frame, Time.time);
                            ErSounds.PlayEffect(who, s.Id, 0f, s.Keep);
                            Plugin.Trace($"skill sound: {s.Id} at {s.Part} {f:0.0}");
                        }
                    }
                }
            }
            Smoke(bracing);
            // Lightning Ram: the body clad in the lightning coat, not the weapon.
            BodyCoat(full && skill == "Lightning Ram");
            float glow = GlowStrength(p, skill, full, fresh, boost);
            // Fire and lightning wear Dyrnwyn's flames and Himminafl's sparks (CoatFx); the others glow in their colour.
            // The coat is the coated item's: on whichever blade holds it (both hands' for a pair).
            // (A pair's halves are one instance, or a skinned mesh on the body with none: their coats hang off the hands.)
            // Thunderbolt's lightning and Black Flame Tornado's black flame coat the weapon while they play.
            Combat.Element coat = Coat;
            ItemDrop.ItemData coatItem = CoatItem;
            bool charged = full && skill != null && skill.StartsWith("Blinkbolt:") && p.Act.Id.Kind == AttackKind.Skill2;
            // (Black Flame Tornado's once the weapon spins, its 33rd frame; its quick finish from its start.)
            bool blackFlame = full && skill == "Black Flame Tornado" && (p.Act.Id.Kind != AttackKind.Skill1 || f >= BlackFlameFrom);
            if ((full && skill == "Thunderbolt" || blackFlame || charged) && right?.Item != null)
            {
                coat = skill == "Black Flame Tornado" ? Combat.Element.BlackFire : Combat.Element.Lightning;
                coatItem = right.Item;
            }
            Combat.Element coat33 = full || stance ? Coat33(skill, p.Act.Id.Kind, f) : Combat.Element.None;
            // Ruinous Ghostflame's fire takes as the weapon starts to swing, not as the skill begins.
            // Ice Lightning Sword's lightning as the bolt strikes the raised blade.
            if (skill == "Ruinous Ghostflame" && SimPlayer.ChainPart(p.Act.Id) == 1 && f < GhostflameFrom
                || skill == "Ice Lightning Sword" && SimPlayer.ChainPart(p.Act.Id) == 1 && f < IceBoltFrame)
            {
                coat = Combat.Element.None;
            }
            if (coat33 != Combat.Element.None && right?.Item != null)
            {
                coat = coat33;
                coatItem = right.Item;
            }
            // Scattershot Throw: the left hand's copy, till its throw. Blinkbolt: Twinaxe's follow-up: through it. (Not for a pair:
            // its left hand holds its own.)
            bool copying = false;
            if (full && skill == "Scattershot Throw")
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                int throwAt = System.Array.FindIndex(hits, h => h.Throw == 3);
                copying = throwAt >= 0 && f < hits[throwAt].From;
            }
            bool twinCopy = full && skill == "Blinkbolt: Twinaxe" && SimPlayer.AsFirst(p.Act.Id.Kind) == AttackKind.Skill2;
            // Moon-and-Fire's is gone (its lights with it) once the player could walk off, though they stand there to the animation's end.
            bool moonFire = skill == "Moon-and-Fire Stance" && f < p.Act.Id.Def().CancelMove;
            copying = (copying || twinCopy || Doubles(skill) && (moonFire || skill != "Moon-and-Fire Stance")) && !Hands.IsPair(right?.Item);
            LeftCopy(copying ? right?.Item : null);
            bool copySwings = twinCopy;
            if (moonFire && full)
            {
                copySwings = p.Act.Id.Def().Hits.Any(h => h.Throw == 0 && f >= h.From && f <= h.To + 4f);
            }
            CopyBlade(right, copySwings, Combat.ElementColour(twinCopy ? Combat.Element.Lightning : moonFire && p.Act.Id.Kind == AttackKind.SkillHeavy ? Combat.Element.Fire : Combat.Element.Glint));
            Combat.Element coatCopy = coat;
            if (moonFire)
            {
                // The right hand's weapon in moonlight, the left's in fire.
                MoonFire(dry ? AttackKind.SkillLoopWeak : p.Act.Id.Kind, out coat, out coatCopy);
                coatItem = right?.Item;
            }
            if (coatItem?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow)
            {
                // A bow's or crossbow's fire is its arrow's tip's (TipFlame).
                coat = coatCopy = Combat.Element.None;
            }
            HeldLeft(left, right);
            bool rightHand = right != null && right.Item != null && right.Instance == null;
            Combat.Blade rightEdge = Edged(right, _edgeRight);
            _coatRight.Show(right != null && (right.Item == coatItem || coatItem == null) ? coat : Combat.Element.None, rightEdge, rightHand ? _rightAttach : null);
            // (A pair's left blade may carry no item: the pair's, the right's.)
            ItemDrop.ItemData leftItem = left?.Item ?? (right != null && Hands.IsPair(right.Item) ? right.Item : null);
            bool leftHand = left != null && leftItem != null && (left.Instance == null || left.Instance == right?.Instance);
            if (_copyBlade.Valid)
            {
                // The left hand's copy wears the right's coat.
                _coatLeft.Show(right.Item == coatItem ? coatCopy : Combat.Element.None, Edged(_copyBlade, _edgeLeft));
            }
            else
            {
                _coatLeft.Show(left != null && leftItem != null && leftItem == coatItem ? coatCopy : Combat.Element.None, Edged(left, _edgeLeft), leftHand ? _leftAttach : null);
            }
            // (No glow of the coat's colour here: a coat not worn by the right hand's blade is another weapon's, put away or in the left hand,
            // and Scholar's Armament's blue sparks came off whatever was two-handed instead of it.)
            bool purple = Time.time < _purpleUntil;
            // Vacuum Slice: Royal Knight's Resolve's white glow rising up the blade from its charge's sound, from the hands to the
            // tip as it comes down to loose the crescent; gone as it flies.
            float charge = -1f;
            if (full && skill == "Vacuum Slice" && p.Act.Id.Kind == AttackKind.Skill1 && right != null && right.Valid)
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                float fire = hits.Length > 0 ? hits[0].From : 45f;
                charge = f >= VacuumChargeFrom && f < fire ? Mathf.InverseLerp(VacuumChargeFrom, fire, f) : -1f;
            }
            if (full && skill == "Solitary Moon Slash" && p.Act.Id.Kind == AttackKind.Skill1 && right != null && right.Valid)
            {
                // As Vacuum Slice's.
                float fire = p.Act.Id.Def().Hits[0].From;
                charge = f >= SolitaryFrom && f < fire ? Mathf.InverseLerp(SolitaryFrom, fire, f) : -1f;
            }
            if (charge >= 0f)
            {
                _rising.Item = right.Item;
                _rising.Instance = right.Instance;
                _rising.Move(rightEdge.A, Vector3.Lerp(rightEdge.A, rightEdge.B, Mathf.Max(charge, 0.08f)));
                Glow(1f, _rising, null, WhiteGlow);
            }
            else if (full && GlowTint33(skill) is Color tint33)
            {
                Glow(1f, rightEdge, left, tint33);
            }
            else
            {
                Glow(purple ? 1f : glow, rightEdge, left, purple ? PurpleGlow : WhiteGlow);
            }
            Phantom(p, skill, full, f, from, right, shoot);
            // Blinkbolt: through its i-frames the body is a bolt of lightning (gone from sight, a streak of sparks), a burst
            // where it goes and where it comes back.
            ActionDef blinkDef = acting ? p.Act.Id.Def() : null;
            Blink(full && skill != null && skill.StartsWith("Blinkbolt") && SimPlayer.ChainPart(p.Act.Id) == 1
                  && f >= blinkDef.IframesFrom && f < blinkDef.IframesTo);
            bool cutting = false;
            if (full && skill == "Bloody Slash")
            {
                foreach (Hit h in p.Act.Id.Def().Hits)
                {
                    cutting |= h.Throw != 3 && f >= h.From - 1f && f <= h.To + 2f;
                }
            }
            // (Both hands' blades for a pair: knuckles, paired axes.)
            BloodBlade(0, cutting, right);
            BloodBlade(1, cutting && left != null && left.Valid && (left.Item != null && left.Item == right?.Item || right != null && Hands.IsPair(right.Item)), left);
            bool flaming = false;
            if (full && skill == "Flaming Strike" && p.Act.Id.Kind == AttackKind.Skill1)
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                int blast = System.Array.FindIndex(hits, h => h.Throw == 3);
                float at = blast >= 0 ? hits[blast].From : 18f;
                flaming = f >= at - FlameBefore && f <= at + FlameAfter;
            }
            // Flame Skewer's follow-up spreads flame from the left hand in front, through its bullets' frames.
            if (full && skill == "Flame Skewer" && p.Act.Id.Kind == AttackKind.Skill2)
            {
                Hit[] hits = p.Act.Id.Def().Hits.Where(h => h.Throw == 3).ToArray();
                flaming = hits.Length > 0 && f >= hits[0].From - 4f && f <= hits[hits.Length - 1].To + 10f;
            }
            FlameHand(flaming, full && skill == "Flame Skewer" ? SkewerRate : FlameRate, f);
            Update33(p, skill, full, f, from, right, shoot);
        }

        /// <summary>Every particle system under it white (its alpha kept): start colours and colour over lifetime.</summary>
        public static void Whiten(GameObject root)
        {
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule m = ps.main;
                ParticleSystem.MinMaxGradient c = m.startColor;
                float alpha = Mathf.Max(c.color.a, c.colorMax.a);
                m.startColor = new Color(1f, 1f, 1f, alpha > 0f ? alpha : 1f);
                ParticleSystem.ColorOverLifetimeModule over = ps.colorOverLifetime;
                if (over.enabled && over.color.gradient != null)
                {
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, over.color.gradient.alphaKeys);
                    over.color = g;
                }
                // (The fire's colour is its texture's own: a grey copy, so white tints it white.)
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (r != null)
                {
                    r.sharedMaterial = Grey(r.sharedMaterial);
                }
            }
        }

        /// <summary>A whitened fire's flames: each wholly black or wholly white, this share of them black.</summary>
        public static void HalfBlack(ParticleSystem ps, float black = 0.6f, float alpha = 1f)
        {
            var g = new Gradient { mode = GradientMode.Fixed };
            g.SetKeys(new[] { new GradientColorKey(new Color(0.015f, 0.008f, 0.01f), black), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha, 1f) });
            ParticleSystem.MainModule m = ps.main;
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        private static readonly Dictionary<Material, Material> Greys = new Dictionary<Material, Material>();

        /// <summary>A copy of the material with its texture in greys (each pixel its brightest channel), its tints white; kept.</summary>
        private static Material Grey(Material m)
        {
            if (m == null)
            {
                return null;
            }
            if (Greys.TryGetValue(m, out Material grey) && grey != null)
            {
                return grey;
            }
            // Valheim's flames (Custom/Gradient Mapped Particle) colour a grey flipbook through a gradient of the shader's own: drawn
            // instead as plain alpha-blended sprites, the texture white with its brightness as alpha.
            bool mapped = m.shader != null && m.shader.name.Contains("Gradient Mapped");
            // (Sprites/Default: texture times the particle's colour, alpha blended; the legacy particle shaders aren't findable in the build.)
            grey = mapped ? new Material(_unlit ? _unlit : (_unlit = Shader.Find("Sprites/Default"))) : new Material(m);
            if (m.mainTexture is Texture tex)
            {
                // (Not readable: drawn into a render texture and read back.)
                RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(tex, rt);
                RenderTexture was = RenderTexture.active;
                RenderTexture.active = rt;
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, true);
                copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                Color32[] px = copy.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    byte v = System.Math.Max(px[i].r, System.Math.Max(px[i].g, px[i].b));
                    px[i] = mapped ? new Color32(255, 255, 255, (byte)(v * px[i].a / 255)) : new Color32(v, v, v, px[i].a);
                }
                copy.SetPixels32(px);
                copy.Apply(true);
                copy.wrapMode = tex.wrapMode;
                grey.mainTexture = copy;
                grey.mainTextureScale = m.mainTextureScale;
                grey.mainTextureOffset = m.mainTextureOffset;
            }
            if (mapped)
            {
                grey.renderQueue = m.renderQueue;
            }
            foreach (string tint in new[] { "_TintColor", "_Color" })
            {
                if (grey.HasProperty(tint))
                {
                    Color c = grey.GetColor(tint);
                    float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    grey.SetColor(tint, new Color(v, v, v, c.a));
                }
            }
            Greys[m] = grey;
            return grey;
        }

        /// <summary>Eldenheim off mid-skill: the body shown again, the left hand's copy, the coats and the arrow in hand gone.</summary>
        public void End()
        {
            // (LateUpdate goes on while Eldenheim is off, and would nock the arrow again.)
            _sim = null;
            Nocked = Loose = 0f;
            Object.Destroy(_nocked);
            EndDraught();
            Blink(false);
            LeftCopy(null);
            _copyBlade.Clear();
            _copyTrailed = false;
            _coatRight.Clear();
            _coatLeft.Clear();
            BodyCoat(false);
        }

        /// <summary>The left hand's copy's blade: the right's, as it sits on the copy (both made from the item's attach).</summary>
        private readonly Combat.Blade _copyBlade = new Combat.Blade();
        private bool _copyTrailed;

        /// <summary>Measures the copy's blade; Blinkbolt: Twinaxe's (trails) draws its lightning-blue trail all through.</summary>
        private void CopyBlade(Combat.Blade right, bool trails, Color tint)
        {
            if (_leftCopy == null || right == null || !right.Valid || right.Instance == null)
            {
                _copyBlade.Clear();
                _copyTrailed = false;
                return;
            }
            Transform from = right.Instance.transform, to = _leftCopy.transform;
            _copyBlade.Item = right.Item;
            _copyBlade.Instance = _leftCopy;
            _copyBlade.Move(to.TransformPoint(from.InverseTransformPoint(right.A)), to.TransformPoint(from.InverseTransformPoint(right.B)));
            if (trails != _copyTrailed)
            {
                _copyTrailed = trails;
                Combat.CopyTrails(_copyBlade, trails, tint);
            }
        }

        private const float BlackFlameFrom = 33f, GhostflameFrom = 19f, SolitaryFrom = 10f;
        private readonly HashSet<Renderer> _hidden = new HashSet<Renderer>();
        private readonly HashSet<Behaviour> _hiddenLights = new HashSet<Behaviour>();
        /// <summary>Whether the owner (Controller) keeps this hidden itself: a Blinkbolt's end leaves it so.</summary>
        public System.Func<Transform, bool> HiddenByOwner;
        private ParticleSystem _bolt;
        private Light _boltLight;

        private void Blink(bool on)
        {
            bool was = _hidden.Count > 0;
            if (on == was)
            {
                if (on)
                {
                    // Every tick: a twin weapon's meshes are shown anew each one (Controller.HandVisuals), and a glow may start midway.
                    HideBody();
                    BoltAlong();
                }
                return;
            }
            Vector3 at = _body.position + Vector3.up * 1f;
            GameObject burst = Visual("fx_himminafl_hit", at);
            LightFlash.On(burst, 0f);
            if (on)
            {
                HideBody();
                BoltAlong();
            }
            else
            {
                foreach (Renderer r in _hidden)
                {
                    // (Not what the owner has hidden meanwhile: a weapon put away.)
                    if (r != null && !(HiddenByOwner?.Invoke(r.transform) ?? false))
                    {
                        r.enabled = true;
                    }
                }
                _hidden.Clear();
                foreach (Behaviour l in _hiddenLights)
                {
                    if (l != null && !(HiddenByOwner?.Invoke(l.transform) ?? false))
                    {
                        l.enabled = true;
                    }
                }
                _hiddenLights.Clear();
                if (_boltLight != null)
                {
                    _boltLight.intensity = 0f;
                }
            }
        }

        /// <summary>Every drawn part of the body and its gear, the held and sheathed weapons' own effects and lights too.</summary>
        private void HideBody()
        {
            foreach (Renderer r in _body.GetComponentsInChildren<Renderer>())
            {
                if (r.enabled)
                {
                    r.enabled = false;
                    _hidden.Add(r);
                }
            }
            foreach (Light l in _body.GetComponentsInChildren<Light>())
            {
                // (Valheim's LightLod turns lights back on by distance: paused with them.)
                LightLod lod = l.GetComponent<LightLod>();
                if (lod != null && lod.enabled)
                {
                    lod.enabled = false;
                    _hiddenLights.Add(lod);
                }
                if (l.enabled)
                {
                    l.enabled = false;
                    _hiddenLights.Add(l);
                }
            }
        }

        /// <summary>The bolt the body is: a thick streak of blue sparks left along its way, lit.</summary>
        private void BoltAlong()
        {
            if (_bolt == null)
            {
                _bolt = Particles(null, "EldenheimBlinkbolt", new Color(0.55f, 0.85f, 1f, 1f), 0.12f, 0.35f, 1.5f);
                ParticleSystem.MainModule main = _bolt.main;
                main.maxParticles = 2000;
                _boltLight = new GameObject("Light").AddComponent<Light>();
                _boltLight.transform.SetParent(_bolt.transform, false);
                _boltLight.type = LightType.Point;
                _boltLight.color = new Color(0.5f, 0.8f, 1f);
                _boltLight.range = 6f;
            }
            Vector3 at = _body.position + Vector3.up * 1f;
            _bolt.transform.position = at;
            _boltLight.intensity = 3f;
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < 40; i++)
            {
                emit.position = at + Random.insideUnitSphere * 0.5f + Vector3.up * Random.Range(-0.6f, 0.6f);
                emit.velocity = Random.insideUnitSphere * 1.5f;
                emit.startSize = Random.Range(0.04f, 0.14f);
                _bolt.Emit(emit, 1);
            }
        }

        /// <summary>Vacuum Slice's charge sound's frame (440561).</summary>
        private const float VacuumChargeFrom = 16f;
        /// <summary>Vacuum Slice's blade as far up as its charge has risen.</summary>
        private readonly Combat.Blade _rising = new Combat.Blade();

        /// <summary>Flaming Strike's fire leaves the left hand this many frames before its blast's frame and stops this many after.</summary>
        private const float FlameBefore = 8f, FlameAfter = 12f;
        /// <summary>
        /// The hand's fire pours out only while the left hand sweeps faster than this (m/s), within its window: it starts and
        /// stops with the sweep itself. Flaming Strike's fire this thick (a second), Flame Skewer's thicker. ESTIMATED.
        /// </summary>
        private const float FlameSweep = 2.5f, FlameRate = 600f, SkewerRate = 650f;
        private ParticleSystem _flame;
        private Light _flameLight;
        private Vector3 _handWas;
        private bool _handKnown;

        /// <summary>
        /// Flaming Strike's first part: fire pouring forward out of the left palm (Dyrnwyn's torch fire, its own flames,
        /// thrown on), left behind in the air as the hand sweeps across, right to left.
        /// </summary>
        private void FlameHand(bool window, float rate, float frame)
        {
            // The hand's speed since the last frame (in the body's space: walking isn't sweeping).
            Vector3 hand = _leftAttach != null ? _body.InverseTransformPoint(_leftAttach.position) : Vector3.zero;
            float speed = _handKnown && Time.deltaTime > 0f ? (hand - _handWas).magnitude / Time.deltaTime : 0f;
            _handWas = hand;
            _handKnown = _leftAttach != null;
            bool on = window && speed >= FlameSweep;
            if (window)
            {
                Plugin.Trace($"skill fx: flame hand frame {frame:0.0} speed {speed:0.0} m/s {(on ? "on" : "off")}");
            }
            if (_flame == null)
            {
                if (!on || _leftAttach == null)
                {
                    return;
                }
                _flame = TorchFire("EldenheimFlameHand");
                if (_flame == null)
                {
                    _leftAttach = null;
                    return;
                }
                // Quicker and shorter-lived than the torch's: as far (4 m), gone sooner after the sweep.
                ParticleSystem.MainModule hm = _flame.main;
                hm.startSpeed = new ParticleSystem.MinMaxCurve(9f, 11.5f);
                hm.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.4f);
                _flameLight = new GameObject("Light").AddComponent<Light>();
                _flameLight.transform.SetParent(_flame.transform, false);
                _flameLight.transform.localPosition = Vector3.forward * 2f;
                _flameLight.type = LightType.Point;
                _flameLight.color = new Color(1f, 0.55f, 0.15f);
                _flameLight.range = 4f;
                _flameLight.intensity = 0f;
            }
            if (_leftAttach != null)
            {
                // From the palm, along the body's facing (the hand's own turn would aim it at the ground).
                _flame.transform.SetPositionAndRotation(_leftAttach.position + _body.forward * 0.15f, Quaternion.LookRotation(_body.forward + Vector3.up * 0.05f));
            }
            ParticleSystem.EmissionModule emission = _flame.emission;
            emission.enabled = on;
            emission.rateOverTime = rate;
            if (on && !_flame.isPlaying)
            {
                _flame.Play(true);
            }
            _flameLight.intensity = Mathf.MoveTowards(_flameLight.intensity, on ? 3f : 0f, Time.deltaTime * 12f);
        }

        /// <summary>
        /// Dyrnwyn's torch fire, thrown on: out about 4 m (Flaming Strike's strike's reach), fanning in a cone, left in the
        /// air where it was made (the torch's own drag, which held it to a few centimetres whatever its speed, off). Not
        /// playing; null without Dyrnwyn. Flaming Strike's, Flame Skewer's, the Redmanes', Flame Spear's.
        /// </summary>
        public static ParticleSystem TorchFire(string name)
        {
            Transform torch = ObjectDB.instance?.GetItemPrefab("SwordDyrnwyn")?.transform.Find("attach/Burny vfx/fx_Torch_Basic");
            if (torch == null)
            {
                Plugin.Report("skill fx: no Dyrnwyn torch fire");
                return null;
            }
            GameObject copy = Object.Instantiate(torch.gameObject);
            copy.name = name;
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.SetActive(true);
            }
            ParticleSystem fire = copy.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = fire.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 8.8f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.55f);
            ParticleSystem.LimitVelocityOverLifetimeModule drag = fire.limitVelocityOverLifetime;
            drag.enabled = false;
            ParticleSystem.VelocityOverLifetimeModule drift = fire.velocityOverLifetime;
            drift.enabled = false;
            ParticleSystem.InheritVelocityModule inherit = fire.inheritVelocity;
            inherit.enabled = false;
            main.startSizeMultiplier *= 2f;
            main.maxParticles = 2000;
            main.gravityModifier = -0.15f;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.08f;
            shape.scale = Vector3.one;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 260f;
            e.rateOverDistance = 0f;
            ParticleSystem.SizeOverLifetimeModule size = fire.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
            return fire;
        }

        /// <summary>
        /// Flame of the Redmanes: Flaming Strike's fire, far more of it, bigger and faster, out of the chest in a wide arc
        /// ahead (some 6.5 m, as far as Combat strikes), for a moment, with its light.
        /// </summary>
        private void RedmaneFlames()
        {
            ParticleSystem fire = TorchFire("EldenheimRedmanes");
            if (fire == null)
            {
                return;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 13f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.6f);
            main.startSizeMultiplier *= 2.5f;
            main.maxParticles = 4000;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.angle = 38f;
            shape.radius = 0.3f;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 1400f;
            fire.transform.SetPositionAndRotation(_body.position + Vector3.up * 1.1f + _body.forward * 0.5f,
                                                   Quaternion.LookRotation(_body.forward - Vector3.up * 0.05f));
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(fire.transform, false);
            light.transform.localPosition = Vector3.forward * 3f;
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.range = 9f;
            light.intensity = 4f;
            fire.Play(true);
            Flare.Make(fire, light, 0.35f, 1f);
        }

        /// <summary>
        /// Hoarfrost Stomp: Moder's ice (IceBlocker, the crystals its ice leaves where it lands), a third of its size, breaking
        /// out of the ground in a fan ahead, row after row (Combat strikes a 1.8 m wide lane 6 m long), each row's middle with
        /// its burst of frost.
        /// </summary>
        /// <summary>Hoarfrost's rows: the first this far out, each this much further, this long after the last; a crystal up this long after.</summary>
        public const float IceFirst = 1.2f, IceRow = 1.25f, IceRowEvery = 0.07f, IceRise = 0.12f;
        /// <summary>The Redmanes' fire's speed (its particles' 9-13 m/s), for when it reaches what it burns.</summary>
        public const float RedmaneSpeed = 11f;

        private static readonly int Creatures = LayerMask.GetMask("character", "character_net", "character_ghost", "character_noenv", "hitbox");

        private void IceFan()
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, ahead);
            for (int row = 0; row < 5; row++)
            {
                float out1 = IceFirst + row * IceRow, half = 0.3f + row * 0.35f;
                int count = 1 + row;
                for (int k = 0; k < count; k++)
                {
                    float x = count == 1 ? 0f : Mathf.Lerp(-half, half, k / (count - 1f)) + Random.Range(-0.15f, 0.15f);
                    // On the ground itself (the ground probe met creatures' parts), and not where a creature stands.
                    Vector3 at = Combat.TerrainAt(_body.position + ahead * (out1 + Random.Range(-0.2f, 0.2f)) + side * x + Vector3.up);
                    if (Physics.CheckSphere(at + Vector3.up * 0.5f, 0.5f, Creatures, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }
                    IceCrystal.Make(at, row * IceRowEvery, Random.Range(0.28f, 0.4f), k == count / 2);
                }
            }
        }

        private int _bulletsShown;
        /// <summary>Lightning Slash's raised blade is struck at this frame (its first sound's).</summary>
        private const float RaiseBolt = 25f;

        /// <summary>
        /// A copy of an effect prefab with only its particles and lights, all of them on (the Shaman's big cloud,
        /// "flames_world", waits inactive for the projectile's code to start it), inactive itself until set active.
        /// </summary>
        public static GameObject Stripped(string prefabName)
        {
            GameObject prefab = ZNetScene.instance?.GetPrefab(prefabName);
            if (prefab == null)
            {
                Plugin.Report("skill fx: no " + prefabName);
                return null;
            }
            var holder = new GameObject("EldenheimStrippedHolder");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, holder.transform, false);
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is ParticleSystem || c is ParticleSystemRenderer || c is Light)
                {
                    continue;
                }
                Object.DestroyImmediate(c);
            }
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.gameObject.SetActive(true);
            }
            copy.SetActive(false);
            copy.transform.SetParent(null, false);
            Object.Destroy(holder);
            return copy;
        }

        /// <summary>A Blob's burst's lingering fog ("ooz (1)") without its splash, thicker, spread 30% less. Seconds: one steady cloud for so long (a burst each 1.5 s was seen to begin again and again).</summary>
        private static GameObject Fog(string prefab, Vector3 at, float seconds = 0f)
        {
            GameObject fog = Stripped(prefab);
            if (fog == null)
            {
                return null;
            }
            fog.name = "EldenheimFog";
            fog.transform.position = at;
            foreach (ParticleSystem ps in fog.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.EmissionModule e = ps.emission;
                if (ps.name != "ooz (1)")
                {
                    e.enabled = false;
                    continue;
                }
                var bursts = new ParticleSystem.Burst[e.burstCount];
                e.GetBursts(bursts);
                for (int k = 0; k < bursts.Length; k++)
                {
                    bursts[k].count = new ParticleSystem.MinMaxCurve(bursts[k].count.constantMax * 1.8f);
                }
                e.SetBursts(bursts);
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.radius *= 0.7f;
                ParticleSystem.MainModule m = ps.main;
                m.maxParticles = Mathf.Max(m.maxParticles, 1) * 3;
                Color c = m.startColor.color;
                m.startColor = new Color(c.r, c.g, c.b, Mathf.Min(1f, c.a * 1.3f));
                if (seconds > 0f)
                {
                    float each = bursts.Sum(b => b.count.constantMax) / 1.5f, lives = m.startLifetime.constantMax;
                    m.duration = Mathf.Max(1f, seconds - lives * 0.75f);  // (the last of it thins out as the cloud ends)
                    m.maxParticles = Mathf.Max(m.maxParticles, Mathf.CeilToInt(each * (lives + 2f)));
                    e.rateOverTime = each;
                }
            }
            fog.SetActive(true);
            Object.Destroy(fog, 6f + seconds);
            return fog;
        }

        /// <summary>
        /// Himminafl's bolts (its burst's "lightning": a cone of upright bolts, 2.6 m round its origin) as one, straight
        /// up out of its origin: its own spread them round, two bolts off to the sides of the blade.
        /// </summary>
        private static void OneBolt(GameObject burst, bool keepDelay = false)
        {
            // Its smoke ring (poff_ring) sits 1.2 m up in the prefab: on the ground here.
            Transform ring = burst != null ? burst.transform.Find("poff_ring") : null;
            if (ring != null)
            {
                ring.localPosition = new Vector3(0f, 0.1f, 0f);
            }
            Transform arcs = burst != null ? burst.transform.Find("lightning") : null;
            if (arcs == null || !(arcs.GetComponent<ParticleSystem>() is ParticleSystem ps))
            {
                LightFlash.On(burst, 0f);
                return;
            }
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.radius = 0.05f;
            shape.angle = 0f;
            // A strike, not 1.2 s of bolt (the raised blade's was still there when the ground's came).
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 0.35f;
            ParticleSystem.EmissionModule e = ps.emission;
            var bursts = new ParticleSystem.Burst[e.burstCount];
            e.GetBursts(bursts);
            // Kept (the ground's): the bolt half a second on, with the burst's own smoke and crackle, timed to it. Else at once.
            float delay = main.startDelay.constant + (bursts.Length > 0 ? bursts[0].time : 0f);
            if (keepDelay)
            {
                Plugin.Trace($"skill fx: bolt after {delay:0.00} s");
            }
            if (bursts.Length > 0)
            {
                bursts[0].count = 1;
                bursts[0].time = 0f;
                e.SetBursts(new[] { bursts[0] });
            }
            main.startDelay = keepDelay ? Combat.BoltDelay : 0f;
            if (!keepDelay && delay > 0f)
            {
                // The bolt at once: its smoke, rings and thunder as soon (they waited as long as it did, and came after it).
                foreach (ParticleSystem other in burst.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (other == ps)
                    {
                        continue;
                    }
                    ParticleSystem.MainModule om = other.main;
                    om.startDelay = Mathf.Max(0f, om.startDelay.constant - delay);
                    ParticleSystem.EmissionModule oe = other.emission;
                    var ob = new ParticleSystem.Burst[oe.burstCount];
                    oe.GetBursts(ob);
                    for (int k = 0; k < ob.Length; k++)
                    {
                        ob[k].time = Mathf.Max(0f, ob[k].time - delay);
                    }
                    oe.SetBursts(ob);
                }
                foreach (ZSFX sfx in burst.GetComponentsInChildren<ZSFX>(true))
                {
                    var t = HarmonyLib.Traverse.Create(sfx).Field("m_delay");
                    Plugin.Trace($"skill fx: bolt sound {sfx.name} delay {t.GetValue<float>():0.00} less {delay:0.00}");
                    t.SetValue(Mathf.Max(0f, t.GetValue<float>() - delay));
                }
            }
            // Its light two quick flashes with the bolt (Himminafl's stays lit a long while after it).
            LightFlash.On(burst, keepDelay ? Combat.BoltDelay : 0f);
        }

        /// <summary>
        /// A bolt onto a point in the air (the raised blade's tip): Himminafl's own bolt (OneBolt) with its light and
        /// crackle, without its ground dust and rings (the point is in the air), its blast stripped.
        /// </summary>
        private static GameObject SkyBolt(Vector3 at)
        {
            GameObject bolt = Visual("fx_himminafl_aoe", at, "lightning", "Point light (1)", "sfx_shockwave (1)");
            OneBolt(bolt);
            Plugin.Trace($"skill fx: sky bolt at {at:F1} ({(bolt != null ? bolt.GetComponentsInChildren<ParticleSystem>().Length + " particle systems" : "none")})");
            if (bolt != null)
            {
                Object.Destroy(bolt, 6f);
            }
            return bolt;
        }

        /// <summary>
        /// A prefab copied for its look and sound alone: made under an inactive holder, everything but particles, lights and
        /// sounds stripped (no blasts, projectiles or networking wake), only the named children kept (all, for none).
        /// </summary>
        public static GameObject Visual(string prefabName, Vector3 at, params string[] keep) => Copy(prefabName, at, false, keep);

        /// <summary>As Visual, its meshes kept too (Moder's ice crystals) but these children left out.</summary>
        public static GameObject Solid(string prefabName, Vector3 at, params string[] drop) => Copy(prefabName, at, true, null, drop);

        /// <summary>A Visual (meshes too, or not), only the children in keep (all, for none) and not those in drop; gone after 10 s.</summary>
        public static GameObject Copy(string prefabName, Vector3 at, bool meshes, string[] keep, params string[] drop)
        {
            // Stripped once and kept (inactive): copying the prefab and destroying its parts each time cost a frame's worth
            // (Hoarfrost Stomp makes some fifteen).
            string key = prefabName + "|" + meshes + "|" + (keep != null ? string.Join(",", keep) : "") + "|" + string.Join(",", drop);
            if (!Templates.TryGetValue(key, out GameObject template) || template == null)
            {
                template = Strip(prefabName, meshes, keep, drop);
                if (template == null)
                {
                    return null;
                }
                Templates[key] = template;
            }
            GameObject copy = Object.Instantiate(template, at, template.transform.rotation);
            copy.name = "EldenheimVisual";
            // (The prefab's own timed end is stripped with its scripts.)
            Object.Destroy(copy, 10f);
            return copy;
        }

        /// <summary>As Solid (meshes kept), but left to whoever holds it (no timed end): a phalanx's blade, a shot's look.</summary>
        public static GameObject Kept(string prefabName)
        {
            string key = prefabName + "|True||";
            if (!Templates.TryGetValue(key, out GameObject template) || template == null)
            {
                template = Strip(prefabName, true, null, new string[0]);
                if (template == null)
                {
                    return null;
                }
                Templates[key] = template;
            }
            GameObject copy = Object.Instantiate(template);
            copy.name = "EldenheimKept";
            return copy;
        }

        /// <summary>Himminafl's burst as one bolt at once (OneBolt), for the shots.</summary>
        public static void BoltAt(GameObject burst) => OneBolt(burst);

        private static readonly Dictionary<string, GameObject> Templates = new Dictionary<string, GameObject>();
        private static GameObject _templateHolder;

        /// <summary>The prefab's look alone (Copy), active under an inactive holder kept for the session.</summary>
        private static GameObject Strip(string prefabName, bool meshes, string[] keep, string[] drop)
        {
            GameObject prefab = ZNetScene.instance?.GetPrefab(prefabName);
            if (prefab == null)
            {
                Plugin.Report("skill fx: no " + prefabName);
                return null;
            }
            if (_templateHolder == null)
            {
                _templateHolder = new GameObject("EldenheimVisualTemplates");
                _templateHolder.SetActive(false);
                Object.DontDestroyOnLoad(_templateHolder);
            }
            GameObject copy = Object.Instantiate(prefab, _templateHolder.transform, false);
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is ParticleSystem || c is ParticleSystemRenderer || c is Light || c is AudioSource || c is ZSFX
                    || meshes && (c is MeshFilter || c is MeshRenderer))
                {
                    continue;
                }
                // (Its scripts gone, a burst's light stood there till Copy's ten seconds were over.)
                if (c is LightFlicker flicker && flicker.m_ttl > 0f)
                {
                    SpentLight spent = c.gameObject.AddComponent<SpentLight>();
                    (spent.Lasts, spent.Fades) = (flicker.m_ttl, flicker.m_fadeDuration);
                }
                Object.DestroyImmediate(c);
            }
            foreach (Transform t in copy.transform)
            {
                if (keep != null && keep.Length > 0 && System.Array.IndexOf(keep, t.name) < 0 || System.Array.IndexOf(drop, t.name) >= 0)
                {
                    t.gameObject.SetActive(false);
                }
            }
            copy.name = prefabName;
            copy.SetActive(true);
            return copy;
        }

        private readonly Ribbon[] _bloodSlash = new Ribbon[2];
        private ParticleSystem _blood;

        /// <summary>
        /// Bloody Slash's blade of blood: a red slash from mid-blade to Combat.BloodReach past the tip, spraying drops of
        /// blood all along it as it swings.
        /// </summary>
        private void BloodBlade(int hand, bool on, Combat.Blade b)
        {
            if (!on || b == null || !b.Valid)
            {
                if (_bloodSlash[hand] != null)
                {
                    _bloodSlash[hand].DieAfter(0.3f);
                    _bloodSlash[hand] = null;
                }
                return;
            }
            Vector3 along = (b.B - b.A).normalized;
            Vector3 start = Vector3.Lerp(b.A, b.B, 0.35f), end = b.B + along * Combat.BloodReach;
            if (_bloodSlash[hand] == null)
            {
                _bloodSlash[hand] = new GameObject("EldenheimBloodSlash").AddComponent<Ribbon>();
                _bloodSlash[hand].Life = 0.22f;
                // As dark as the blood (see-through, the scene behind lightened it): opaque, and a shade darker.
                _bloodSlash[hand].Alpha = 1f;
                _bloodSlash[hand].Tint(new Color(0.3f, 0f, 0.01f, 1f));
            }
            _bloodSlash[hand].Add(start, end);
            if (_blood == null)
            {
                _blood = Particles(null, "EldenheimBlood", new Color(0.38f, 0.01f, 0.01f, 1f), 0.12f, 0.9f, 0f);
                ParticleSystem.MainModule main = _blood.main;
                main.gravityModifier = 1.6f;
                main.maxParticles = 1500;
            }
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < 30; i++)
            {
                emit.position = Vector3.Lerp(start, end, Random.value);
                emit.velocity = Random.insideUnitSphere * 1.8f + Vector3.up * 0.8f;
                emit.startSize = Random.Range(0.06f, 0.18f);
                _blood.Emit(emit, 1);
            }
        }

        private void Started(ActionId id)
        {
            if (!SimPlayer.FullSkill(id))
            {
                return;
            }
            string skill = SkillOf(id);
            Vector3 at = _body.position + Vector3.up;
            Started33(id, skill);
            switch (skill)
            {
                // The leaps (Lion's Claws, Giant Hunt): Valheim's heavy whooshes as they go.
                // (Savage Lion's Claw's follow-up another wolf's: the same roar twice in a row repeated.)
                case "Savage Lion's Claw" when SimPlayer.ChainPart(id) == 2:
                    Sound(at, 2f, "sfx_wolf_attack", "sfx_fenring_claw_attack", "sfx_fenring_jump_start");
                    break;
                case "Lion's Claw":
                case "Savage Lion's Claw":
                    Sound(at, 2f, "sfx_fenring_jump_start", "sfx_battleaxe_swing_wosh");
                    break;
                case "Giant Hunt":
                    Sound(at, 2f, "sfx_frozenking_attackmelee_double_whoosh_lead", "sfx_battleaxe_swing_wosh");
                    break;
                // Lightning Ram's bleat: a boar's (Valheim has no ram), as its first roll begins.
                case "Lightning Ram" when id.Kind == AttackKind.Skill1:
                    Sound(at, 2f, "sfx_boar_alerted", "sfx_boar_idle");
                    break;
                // The stomp's own Elden Ring sounds (its brace's among them).
                case "Stamp" when id.Kind == AttackKind.Skill1:
                    ErSounds.PlayAll(_body.GetComponent<Character>(), "a607_040000", BraceTo + 10f);
                    break;
                case "Phantom Slash":
                    StartPhantom(id);
                    break;
                // Raptor of the Mists' escape: a burst of feathers where the blow met it (a crow's end, silent: its cry is a splat).
                case "Raptor of the Mists" when SimPlayer.ChainPart(id) == 2:
                    GameObject feathers = Solid("vfx_crow_death", _body.position + Vector3.up);
                    if (feathers != null)
                    {
                        feathers.transform.localScale = Vector3.one * 1.5f;
                    }
                    break;
            }
        }

        /// <summary>A hit window opening in a part paid in full.</summary>
        private void Window(SimPlayer p, string skill, Hit[] hits, int i, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot,
                            Combat.Blade right, Vector3? aim)
        {
            Vector3 at = _body.position + Vector3.up;
            Hit h = hits[i];
            if (Combat.Round33(skill))
            {
                Window33(p, skill, hits, i, shoot, right, aim);
                return;
            }
            if (h.Throw != 3)
            {
                // A part's last blow: the leaps' landing (Savage Lion's Claw's third hit, its follow-up's second).
                if (hits.Skip(i + 1).Any(o => o.Throw != 3))
                {
                    return;
                }
                if (skill == "Lion's Claw" || skill == "Savage Lion's Claw")
                {
                    Sound(at + _body.forward * 1.5f, 3f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
                }
                else if (skill == "Giant Hunt")
                {
                    Sound(at + _body.forward, 3f, "sfx_frozenking_attackmelee_single_impact", "sfx_sledge_iron_hit");
                }
                return;
            }
            Vector3 dir = AimFrom(at, aim);
            Vector3 tip = Tip(right) + Vector3.up * RingLift;
            switch (skill)
            {
                case "Storm Blade":
                    // In front, the ring's top level with the head.
                    Shot.Wind(_body.position + Vector3.up * (1.75f - Shot.WindRadius) + _body.forward * 1f, dir, shoot?.Invoke(h, 1f));
                    break;
                case "Vacuum Slice":
                    Shot.Cut(_body.position + Vector3.up * 1.1f + _body.forward * 0.6f, dir, shoot?.Invoke(h, 1f), 32f, 16f, VacuumCut, true, null);
                    break;
                case "Stormcaller":
                    StormWind(_body.position, Combat.BulletShape(skill, out float reach, out _) ? reach : 3f);
                    break;
                case "Waves of Darkness":
                    // Three waves round where the weapon went in, each wider, at ER's timing (Combat strikes them), each its own burst.
                    Character who = _body.GetComponent<Character>();
                    float[] delay = { 0f, 0.7f, 1.9f };
                    float[] radius = { 3f, 4.25f, 5.5f };
                    int[] sound = { 440631, 440632, 440633 };
                    for (int w = 0; w < 3; w++)
                    {
                        float wide = radius[w];
                        Repeat.Make(at => DarkWave(at, wide), tip, 1f, 1, delay[w]);
                        ErSounds.PlayEffect(who, sound[w], delay[w], 3f, tip);
                    }
                    break;
                case "Poisonous Mist":
                case "Chilling Mist":
                {
                    // The cloud sits where it was made, in front of the weapon (Combat.Clouds poisons or chills whoever is in it):
                    // a Blob's burst once (the poison Blob's, the Frost Blob's), then its fog (alone, thicker) each second it lasts.
                    Vector3 ground = Combat.GroundAt(Combat.MistCentre(_body));
                    bool poison = skill == "Poisonous Mist";
                    string blob = poison ? "vfx_blob_attack" : "vfx_blob_frost_attack";
                    Shared(ground, blob);
                    if (poison)
                    {
                        Shared(ground, "sfx_blob_attack");
                    }
                    Repeat.Make(at => Fog(blob, at), ground, 1f, poison ? Combat.PoisonPulses : Combat.MistPulses);
                    break;
                }
                case "Lightning Slash":
                {
                    // Himminafl's burst of lightning where the blade's tip meets the ground (its sound with it), its arcs one
                    // bolt, straight up from the tip (its own spread them over 2.6 m: two bolts, off to the sides).
                    // (A copy for its look: the prefab's own scripts kept its light lit through the flashes.) Its own crackle, sounding
                    // as it is made, half a second before its bolt, left out (Elden Ring's thunder at 59 is the strike's).
                    GameObject burst = Copy("fx_himminafl_aoe", Combat.LightningAt(_body, right), false, null, "sfx_shockwave (1)");
                    Plugin.Trace($"skill fx: lightning strike at {Combat.LightningAt(_body, right):F1} (frame {p.Act.F:0.0}, {(burst != null ? "made" : "none")})");
                    OneBolt(burst, true);
                    break;
                }
                case "Piercing Throw":
                    // A copy of the weapon thrown hard, point first (an axe end over end), through whatever it meets, twice a throw's
                    // reach. Level, at waist height: aimed down at a target's middle it went into the ground just past it.
                    if (right?.Item?.m_dropPrefab != null)
                    {
                        Vector3 from = _body.position + Vector3.up * 1.1f + _body.forward * 0.4f;
                        Vector3 level = Vector3.ProjectOnPlane(AimFrom(from, aim), Vector3.up).normalized;
                        Shot.Thrown(from, level, right.Item.m_dropPrefab, 30f, 24f, true, new[] { 0f }, shoot?.Invoke(h, 1f), Spins(right.Item));
                    }
                    break;
                case "Scattershot Throw":
                    // Copies of the weapon from both hands at once, a fan of them (eight, two to a shot: a target meets at most four).
                    if (right?.Item?.m_dropPrefab != null && System.Array.FindIndex(hits, o => o.Throw == 3) == i)
                    {
                        Vector3 from = _body.position + Vector3.up * 1.4f + _body.forward * 0.4f;
                        Vector3 ahead = AimFrom(from, aim);
                        foreach (float yaw in new[] { -9f, -3f, 3f, 9f })
                        {
                            Shot.Thrown(from, Quaternion.AngleAxis(yaw, Vector3.up) * ahead, right.Item.m_dropPrefab, 28f, 16f, false,
                                        new[] { -0.12f, 0.12f }, shoot?.Invoke(h, 1f), Spins(right.Item));
                        }
                    }
                    break;
                case "Ice Spear":
                {
                    // Moder's ice, thrown as a spear (its own look: long, frosted), bursting where it strikes.
                    Vector3 from = _body.position + Vector3.up * 1.3f + _body.forward * 0.8f;
                    Shot.Ice(from, AimFrom(from, aim), shoot?.Invoke(h, 1f));
                    Sound(from, 2f, "sfx_dragon_coldball_launch");
                    break;
                }
                case "Flame Spear":
                {
                    // A spear of flame straight ahead: charged (held), further.
                    Vector3 from = _body.position + Vector3.up * 1.2f + _body.forward * 1f;
                    Shot.FireSpear(from, AimFrom(from, aim), p.Act.Id.Kind == AttackKind.Skill1 ? 14f : 8f, shoot?.Invoke(h, 1f));
                    break;
                }
                case "Flame of the Redmanes":
                    RedmaneFlames();
                    break;
                case "Hoarfrost Stomp":
                    IceFan();
                    break;
                case "Black Flame Tornado":
                {
                    // Held, in front of the player as it spins, going with it; the slam's there too, standing, its top rising.
                    // (The quick finish's: a short, low one going with the player as the weapon ignites, gone before the slam's; a frame bullet.)
                    bool quick = p.Act.Id.Kind == AttackKind.SkillRelease && h.From == Combat.QuickTornadoFrame;
                    bool spinning = !quick && Combat.Spinning(p, i);
                    float wide = Combat.TornadoRadius(right?.Item);
                    if (quick)
                    {
                        Tornado.Make(Combat.TornadoAt(_body), _body, Tornado.Black, wide, Combat.QuickTornadoLast, Combat.TornadoAhead, Combat.QuickTornadoTall);
                        break;
                    }
                    Tornado.Make(Combat.TornadoAt(_body), spinning ? _body : null, Tornado.Black, wide, spinning ? (h.To - h.From) / 30f : Combat.TornadoLast, Combat.TornadoAhead, 1.1f, !spinning);
                    break;
                }
                case "Blinkbolt: Long-hafted Axe":
                {
                    // Himminafl's burst where the blade comes down, its bolt at once.
                    // (With its thunder: it has no Elden Ring sound of its own here.)
                    GameObject burst = Copy("fx_himminafl_aoe", Combat.LightningAt(_body, right), false, null);
                    OneBolt(burst);
                    break;
                }
                case "Palm Blast":
                    // A sphere of wind ahead of the palm, where and as wide as Combat strikes.
                    Combat.PalmBlast(_body, p.Act.Id.Kind, out Vector3 centre, out float size);
                    PalmWind(centre, size, p.Act.Id.Kind == AttackKind.SkillHeavy);
                    break;
            }
        }

        private readonly CoatLook _coatRight = new CoatLook(), _coatLeft = new CoatLook();
        private readonly Combat.Blade _edgeRight = new Combat.Blade(), _edgeLeft = new Combat.Blade();

        /// <summary>
        /// What a buff's look lies along: a Warfare scythe's blade, out sideways from the head of its shaft (kept in edge, its ends
        /// against the item); any other weapon as it strikes.
        /// </summary>
        private static Combat.Blade Edged(Combat.Blade b, Combat.Blade edge)
        {
            if (b == null || !b.Valid || b.Instance == null || !Controller.IsScythe(b.Item))
            {
                return b;
            }
            Transform item = b.Instance.transform;
            if (edge.Instance != b.Instance)
            {
                edge.Instance = b.Instance;
                edge.HeldA = edge.HeldB = Vector3.zero;
                MeshFilter mf = Combat.Longest(b.Instance);
                Mesh mesh = mf != null ? Readable(mf.sharedMesh) : null;
                if (mesh != null)
                {
                    // (All of Warfare's scythes: the shaft along z, its head at -z, the blade out along -x.)
                    float reach = mesh.bounds.min.x;
                    Vector3[] head = mesh.vertices.Where(v => v.z < 0f).ToArray();
                    Vector3 Middle(float from, float to)
                    {
                        Vector3[] part = head.Where(v => v.x <= reach * from && v.x >= reach * to).ToArray();
                        return part.Length == 0 ? Vector3.zero
                            : item.InverseTransformPoint(mf.transform.TransformPoint(part.Aggregate(Vector3.zero, (sum, v) => sum + v) / part.Length));
                    }
                    edge.HeldA = Middle(0.1f, 0.3f);
                    edge.HeldB = Middle(0.75f, 1f);
                }
            }
            if (edge.HeldA == edge.HeldB)
            {
                return b;
            }
            edge.Item = b.Item;
            edge.Move(item.TransformPoint(edge.HeldA), item.TransformPoint(edge.HeldB));
            return edge;
        }

        /// <summary>The coated item (the blades holding it wear the coat: both hands' for a pair).</summary>
        public ItemDrop.ItemData CoatItem;

        /// <summary>
        /// A coat's look on one blade's weapon: every element wears the Forge of Potential's glow (Valheim's upgraded
        /// weapons' "UpgraderGlow": motes off the whole mesh, and its light) in its colour; fire as Dyrnwyn's blade burns
        /// too (its "Burny vfx" with its flare and torch fire, and its light), lightning as Himminafl's crackles (its
        /// "equiped" sparks and light, four times as thick). Copied from those items' prefabs, laid along this weapon's blade.
        /// </summary>
        private class CoatLook
        {
            private GameObject _fx, _glow, _on, _crystal;
            /// <summary>A second coat worn with it (Frostner's cold with the ice lightning and the moonlight).</summary>
            private CoatLook _also;
            /// <summary>Frostner's mist, this see-through of its own.</summary>
            private const float FrostMist = 0.6f;
            private Combat.Element _shown;

            /// <summary>
            /// Shows (or ends) the coat on the blade's weapon (or, anchor given, on that: a pair's left hand, its half not an
            /// instance of its own); true while one is worn.
            /// </summary>
            public bool Show(Combat.Element coat, Combat.Blade b, Transform anchor = null, float width = 0.04f, bool body = false)
            {
                bool wanted = coat != Combat.Element.None && b != null && b.Valid && (anchor != null || b.Instance != null);
                Transform item = wanted ? anchor ?? b.Instance.transform : null;
                if ((_fx != null || _glow != null) && (!wanted || coat != _shown || _on != item.gameObject))
                {
                    Clear();
                }
                if (!wanted)
                {
                    return false;
                }
                if (coat == Combat.Element.IceLightning || coat == Combat.Element.Moon || coat == Combat.Element.Rime)
                {
                    (_also = _also ?? new CoatLook()).Show(Combat.Element.Frost, b, anchor, width, body);
                }
                if (_fx == null)
                {
                    _shown = coat;
                    _on = item.gameObject;
                    _fx = new GameObject("EldenheimCoat");
                    _fx.transform.SetParent(item, false);
                    Plugin.Trace($"skill fx: {coat} coat on {item.name}");
                    // Ice Lightning Sword's coat is lightning's look made nearly white; Flare's, fire's made darker.
                    Combat.Element shownAs = coat;
                    coat = coat == Combat.Element.IceLightning || coat == Combat.Element.RedLightning ? Combat.Element.Lightning
                        : coat == Combat.Element.DarkFire || coat == Combat.Element.PinkFire || coat == Combat.Element.BloodFire ? Combat.Element.Fire : coat;
                    // (On a hand, or a skinned pair with no mesh of its own to glow over: along the blade.)
                    // (Lightning's blue at half: it bathed the player.)
                    // (Frost: Frostner's mist alone, no blue glow.)
                    // (Poison: Jotun Bane's drips and glow alone, no green glow.)
                    float glowAt = coat == Combat.Element.Lightning ? 0.5f : 1f;
                    // (On the body: no glow, the sparks alone.)
                    _glow = body || coat == Combat.Element.Frost || coat == Combat.Element.Rime || coat == Combat.Element.Poison ? null
                        : Glow(item, Combat.ElementColour(shownAs), anchor != null || Controller.IsScythe(b.Item) ? _fx.transform : null, glowAt)
                          ?? Glow(item, Combat.ElementColour(shownAs), _fx.transform, glowAt);
                    string from = coat == Combat.Element.Fire || coat == Combat.Element.BlackFire ? "SwordDyrnwyn"
                        : coat == Combat.Element.Lightning ? "AtgeirHimminAfl" : coat == Combat.Element.Frost ? "MaceSilver"
                        : coat == Combat.Element.Poison ? "AxeJotunBane" : null;
                    GameObject source = from != null ? ObjectDB.instance?.GetItemPrefab(from) : null;
                    // (Frost: Frostner's cold cloud and the snow drifting off it.)
                    string[] parts = coat == Combat.Element.Fire ? new[] { "attach/Burny vfx", "attach/Point Light" }
                        : coat == Combat.Element.BlackFire ? new[] { "attach/Burny vfx" }
                        : coat == Combat.Element.Lightning ? new[] { "attach/equiped/Lighting", "attach/equiped/Lighting (1)", "attach/equiped/Sparcs", "attach/Point light" }
                        : coat == Combat.Element.Frost ? new[] { "attach/effects" }
                        : coat == Combat.Element.Poison ? new[] { "attach/poison drip", "attach/poison drip swing", "attach/Glow", "attach/Point light" }
                        : new string[0];
                    foreach (string path in parts)
                    {
                        if (body && path.EndsWith("Point light"))
                        {
                            continue;
                        }
                        Transform part = source != null ? source.transform.Find(path) : null;
                        if (part != null)
                        {
                            GameObject copy = Object.Instantiate(part.gameObject, _fx.transform, false);
                            copy.name = part.name;
                            if (coat == Combat.Element.Poison)
                            {
                                // Along the blade (as made, a patch on Jotun Bane's head), twice as thick.
                                foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    ParticleSystem.ShapeModule shape = ps.shape;
                                    if (shape.shapeType == ParticleSystemShapeType.Cone)
                                    {
                                        continue;
                                    }
                                    shape.shapeType = ParticleSystemShapeType.Box;
                                    shape.scale = new Vector3(0.06f, 0.06f, 1f);
                                    shape.position = Vector3.zero;
                                    shape.rotation = Vector3.zero;
                                    ParticleSystem.EmissionModule e = ps.emission;
                                    e.rateOverTimeMultiplier *= 2f;
                                    e.rateOverDistanceMultiplier *= 2f;
                                    ParticleSystem.MainModule m = ps.main;
                                    m.maxParticles *= 2;
                                    if (m.loop)
                                    {
                                        // At its full thickness at once (Poison Moth's blow comes half a second after).
                                        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                                        m.prewarm = true;
                                        ps.Play(false);
                                    }
                                }
                            }
                            if (coat == Combat.Element.Frost)
                            {
                                // Along the blade (round Frostner's head, as made).
                                // (At four times as thick it built up into a white cloud there was no seeing through.)
                                foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    ParticleSystem.ShapeModule shape = ps.shape;
                                    shape.shapeType = ParticleSystemShapeType.Box;
                                    shape.scale = new Vector3(0.08f, 0.08f, 1f);
                                    shape.position = Vector3.zero;
                                    ParticleSystem.MainModule m = ps.main;
                                    Color mist = m.startColor.color;
                                    m.startColor = new Color(mist.r, mist.g, mist.b, mist.a * FrostMist);
                                }
                            }
                            if (coat == Combat.Element.BlackFire)
                            {
                                // Dyrnwyn's flames, some white, more of them black.
                                // (Not its flare: a wide faint glow, which the colours below made a solid white or black blot.)
                                Transform flare = copy.transform.Find("flare");
                                if (flare != null)
                                {
                                    Object.DestroyImmediate(flare.gameObject);
                                }
                                Whiten(copy);
                                foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    HalfBlack(ps);
                                }
                            }
                            if (coat == Combat.Element.Lightning)
                            {
                                // Himminafl's own are a spark or two a second (its arcs bursts now and then): far thicker, a crackling blade.
                                foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    ParticleSystem.EmissionModule e = ps.emission;
                                    // (On the body: half as thick, nine limbs at once.)
                                    e.rateOverTimeMultiplier = Mathf.Max(e.rateOverTimeMultiplier * 12f, ps.name == "Sparcs" ? 45f : 14f) * (body ? 0.5f : 1f);
                                    var bursts = new ParticleSystem.Burst[e.burstCount];
                                    e.GetBursts(bursts);
                                    for (int k = 0; k < bursts.Length; k++)
                                    {
                                        bursts[k].count = new ParticleSystem.MinMaxCurve(bursts[k].count.constantMax * (body ? 3f : 6f));
                                    }
                                    e.SetBursts(bursts);
                                    ParticleSystem.MainModule m = ps.main;
                                    m.maxParticles = Mathf.Max(m.maxParticles * 20, 300);
                                    if (ps.name == "Sparcs")
                                    {
                                        // Left where they flew off: a swung blade trails its sparks.
                                        m.simulationSpace = ParticleSystemSimulationSpace.World;
                                    }
                                    if (ps.name.StartsWith("Lighting"))
                                    {
                                        ParticleSystem.ShapeModule shape = ps.shape;
                                        shape.shapeType = ParticleSystemShapeType.Box;
                                        shape.scale = new Vector3(width, width, 1f);
                                    }
                                }
                                foreach (Light light in copy.GetComponentsInChildren<Light>(true))
                                {
                                    light.intensity *= 0.5f;
                                }
                            }
                        }
                    }
                    if (shownAs == Combat.Element.IceLightning)
                    {
                        Whiten(_fx);
                        TintAll(_fx, PaleLightning);
                    }
                    if (shownAs == Combat.Element.PinkFire || shownAs == Combat.Element.RedLightning || shownAs == Combat.Element.BloodFire)
                    {
                        Whiten(_fx);
                        TintAll(_fx, shownAs == Combat.Element.PinkFire ? new Color(1f, 0.28f, 0.75f, 1f) : shownAs == Combat.Element.BloodFire ? new Color(1f, 0.16f, 0.07f, 1f) : RedLightning);
                    }
                    bool sorcery = shownAs == Combat.Element.Sorcery, holy = shownAs == Combat.Element.Holy;
                    if (sorcery || holy || shownAs == Combat.Element.Glint || shownAs == Combat.Element.Moon || shownAs == Combat.Element.Forge || shownAs == Combat.Element.Rime)
                    {
                        // (A particle's colour is held to 1: brighter only washes it out.)
                        // Motes off the whole blade, left hanging where it swept: glintstone's, the moonlight's few and bright, the forge's embers.
                        bool rime = shownAs == Combat.Element.Rime, moon = shownAs == Combat.Element.Moon || rime || sorcery, forge = shownAs == Combat.Element.Forge;
                        ParticleSystem motes = Particles(_fx.transform, "Motes", forge ? new Color(1f, 0.45f, 0.1f, 1f) : holy ? new Color(1f, 0.82f, 0.4f, 1f) : sorcery ? new Color(0.25f, 0.65f, 1f, 1f) : rime ? new Color(0.85f, 0.95f, 1f, 1f) : moon ? new Color(0.55f, 0.85f, 1f, 1f) : new Color(0.35f, 0.65f, 1f, 0.95f),
                                                         moon ? 0.055f : 0.07f, moon ? 1.1f : 0.8f, moon ? 0.5f : 0.3f);
                        ParticleSystem.MainModule mm = motes.main;
                        mm.gravityModifier = forge ? -0.15f : moon ? -0.02f : 0f;
                        ParticleSystem.ShapeModule ms = motes.shape;
                        ms.shapeType = ParticleSystemShapeType.Box;
                        ms.scale = new Vector3(0.14f, 0.14f, 1f);
                        ParticleSystem.EmissionModule me = motes.emission;
                        me.rateOverTime = rime ? 160f : moon ? 38f : 130f;
                        Glimmer(motes.transform, forge ? new Color(1f, 0.4f, 0.1f) : holy ? new Color(1f, 0.78f, 0.35f) : new Color(0.4f, 0.7f, 1f), 4.5f, moon ? 1.4f : 1.8f);
                        // (Wolf's Assault: the frost's motes alone, the blade its own colour.)
                        if (moon && !rime && anchor == null)
                        {
                            Skills.SkillType type = b.Item != null ? b.Item.m_shared.m_skillType : Skills.SkillType.None;
                            _crystal = CrystalBlade(item, b.A, b.B, type == Skills.SkillType.Swords || type == Skills.SkillType.Knives, Controller.IsScythe(b.Item), sorcery);
                        }
                    }
                    if (shownAs == Combat.Element.DarkFire)
                    {
                        foreach (ParticleSystem ps in _fx.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            ParticleSystem.MainModule m = ps.main;
                            Color c = m.startColor.color;
                            m.startColor = new Color(c.r * 0.9f, c.g * 0.6f, c.b * 0.4f, c.a);
                        }
                    }
                }
                // Along the blade, its local z from hilt to tip (as the source items' own run), stretched to its length.
                Vector3 a = item.InverseTransformPoint(b.A), tip = item.InverseTransformPoint(b.B);
                float length = (tip - a).magnitude;
                _fx.transform.localPosition = (a + tip) * 0.5f;
                if (length > 1e-3f)
                {
                    _fx.transform.localRotation = Quaternion.LookRotation((tip - a) / length);
                }
                foreach (Transform t in _fx.transform)
                {
                    switch (t.name)
                    {
                        case "effects":
                        case "Motes":
                        case "Black":
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.identity;
                            foreach (ParticleSystem inner in t.GetComponentsInChildren<ParticleSystem>(true))
                            {
                                // (Frostner's sit 0.65 m up its head: up the blade, too high.)
                                if (inner.transform != t)
                                {
                                    inner.transform.localPosition = Vector3.zero;
                                    inner.transform.localRotation = Quaternion.identity;
                                }
                                SetShapeLength(inner, length);
                            }
                            break;
                        case "Sparcs":
                            // Its rectangle's long side (y) along the blade (z): left as made, the sparks ran out across it.
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.Euler(90f, 0f, 0f);
                            SetShapeLength(t.GetComponent<ParticleSystem>(), length);
                            break;
                        case "Burny vfx":
                        case "Glow vfx":
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.identity;
                            SetShapeLength(t.GetComponent<ParticleSystem>(), length);
                            foreach (ParticleSystem inner in t.GetComponentsInChildren<ParticleSystem>(true))
                            {
                                if (inner.transform != t && (inner.name == "fx_Torch_Basic" || t.name == "Glow vfx"))
                                {
                                    SetShapeLength(inner, length);
                                }
                            }
                            break;
                        case "poison drip":
                        case "poison drip swing":
                        case "Glow":
                            // (Jotun Bane's sit 0.64 m up its head: along this blade instead.)
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.identity;
                            SetShapeLength(t.GetComponent<ParticleSystem>(), length);
                            break;
                        case "Lighting":
                        case "Lighting (1)":
                            // Arcs all along the blade (as made, two points off to one side).
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.identity;
                            SetShapeLength(t.GetComponent<ParticleSystem>(), length);
                            break;
                        default:
                            t.localPosition = Vector3.zero;
                            break;
                    }
                }
                return true;
            }

            public void Clear()
            {
                if (_fx != null)
                {
                    Object.Destroy(_fx);
                }
                if (_glow != null)
                {
                    Object.Destroy(_glow);
                }
                if (_crystal != null)
                {
                    Object.Destroy(_crystal);
                }
                _fx = _glow = _crystal = null;
                _also?.Clear();
            }

            /// <summary>
            /// The Forge of Potential's glow (an upgraded Frostner's "attach/UpgraderGlow"), on the weapon's largest mesh,
            /// its motes and light in this colour, three times as thick.
            /// </summary>
            private static GameObject Glow(Transform item, Color colour, Transform along = null, float strength = 1f)
            {
                Transform source = ObjectDB.instance?.GetItemPrefab("SwordGold_FrostFire")?.transform.Find("attach/UpgraderGlow");
                MeshRenderer mesh = along != null ? null : item.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => r.GetComponent<MeshFilter>()?.sharedMesh != null)
                    .OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault();
                if (source == null || mesh == null && along == null)
                {
                    return null;
                }
                GameObject glow = Object.Instantiate(source.gameObject, along != null ? along : mesh.transform, false);
                glow.name = along != null ? "Glow vfx" : "EldenheimCoatGlow";
                glow.transform.localPosition = Vector3.zero;
                glow.transform.localRotation = Quaternion.identity;
                glow.transform.localScale = Vector3.one;
                float top = Mathf.Max(colour.r, colour.g, colour.b, 1e-3f);
                var tint = new Color(colour.r / top, colour.g / top, colour.b / top);
                foreach (ParticleSystem ps in glow.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.transform.localPosition = Vector3.zero;
                    ParticleSystem.ShapeModule shape = ps.shape;
                    if (mesh != null)
                    {
                        shape.shapeType = ParticleSystemShapeType.MeshRenderer;
                        shape.meshRenderer = mesh;
                    }
                    else
                    {
                        // Along the blade (Show stretches it to the blade's length).
                        shape.shapeType = ParticleSystemShapeType.Box;
                        shape.scale = new Vector3(0.05f, 0.05f, 1f);
                        shape.rotation = Vector3.zero;
                    }
                    ParticleSystem.MainModule m = ps.main;
                    // (At the forge's own faintness, 0.3, it barely showed in daylight.)
                    m.startColor = new Color(tint.r, tint.g, tint.b, Mathf.Max(m.startColor.color.a * 2f, 0.6f));
                    m.maxParticles *= 3;
                    ParticleSystem.EmissionModule e = ps.emission;
                    e.rateOverTimeMultiplier *= 3f * strength;
                }
                foreach (Light light in glow.GetComponentsInChildren<Light>(true))
                {
                    light.color = tint;
                    light.intensity *= strength;
                }
                Plugin.Trace($"skill fx: coat glow on {(mesh != null ? mesh.name : "the left hand")}, {glow.GetComponentsInChildren<ParticleSystem>(true).Length} particle systems, active {glow.activeInHierarchy}");
                return glow;
            }
        }

        private static void SetShapeLength(ParticleSystem ps, float length)
        {
            if (ps == null)
            {
                return;
            }
            ParticleSystem.ShapeModule shape = ps.shape;
            Vector3 scale = shape.scale;
            if (shape.shapeType == ParticleSystemShapeType.Box)
            {
                shape.scale = new Vector3(scale.x, scale.y, length);
            }
            else if (shape.shapeType == ParticleSystemShapeType.Rectangle)
            {
                shape.scale = new Vector3(scale.x, length, scale.z);
            }
        }

        /// <summary>A spray of glowing motes off a point, onward (Flaming Strike's flame), with a flash.</summary>
        private static void Burst(Vector3 at, Vector3 dir, Color color, float reach)
        {
            var go = new GameObject("EldenheimBurst");
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
            ParticleSystem ps = Particles(go.transform, "Flame", color, 0.45f, 0.5f, 0f);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.3f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(reach * 1.5f, reach * 3f);
            main.gravityModifier = -0.3f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 25f;
            shape.radius = 0.3f;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70), new ParticleSystem.Burst(0.1f, 40) });
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            ps.Play();
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = Vector3.forward * reach * 0.5f;
            light.type = LightType.Point;
            light.color = new Color(color.r, color.g, color.b) / Mathf.Max(color.r, color.g, color.b);
            light.range = reach * 2f;
            light.intensity = 2.5f;
            Object.Destroy(light, 0.35f);
            Object.Destroy(go, 1.5f);
        }

        /// <summary>The circles stand this far off the ground, clear of grass and bumps.</summary>
        private const float RingLift = 0.5f;

        /// <summary>The ground under the weapon's tip (or 1.5 m ahead).</summary>
        private Vector3 Tip(Combat.Blade right) => Combat.GroundAt(right != null && right.Valid ? right.B : _body.position + _body.forward * 1.5f, _body);

        /// <summary>Gravitas' and Waves of Darkness' glow: violet, over 1 for the bloom.</summary>
        private static readonly Color Purple = new Color(0.62f, 0.36f, 1.3f, 0.85f);

        /// <summary>Thrown copies of an axe (one-handed, two-handed or paired) spin end over end, as the Smithscript Axe's throw.</summary>
        private static bool Spins(ItemDrop.ItemData item) =>
            item?.m_shared.m_skillType == Skills.SkillType.Axes || (item?.m_shared.m_attack?.m_attackAnimation ?? "").StartsWith("ThrowAxe");

        private GameObject _leftCopy;
        private ItemDrop.ItemData _leftCopyOf;

        /// <summary>Scattershot Throw: a copy of the weapon conjured in the left hand until the throw (its copies thrown from both hands).</summary>
        private void LeftCopy(ItemDrop.ItemData item)
        {
            // (Not of a pair, which is in the left hand already.)
            bool on = item?.m_dropPrefab != null && _leftAttach != null && item.m_dropPrefab.transform.Find("attach_skin") == null;
            if (_leftCopy != null && (!on || item != _leftCopyOf))
            {
                Object.Destroy(_leftCopy);
                _leftCopy = null;
            }
            if (!on || _leftCopy != null)
            {
                return;
            }
            GameObject attach = ItemStand.GetAttachPrefab(item.m_dropPrefab);
            if (attach == null)
            {
                return;
            }
            _leftCopy = Object.Instantiate(ItemStand.GetAttachGameObject(attach), _leftAttach, false);
            _leftCopy.name = "EldenheimLeftCopy";
            _leftCopy.transform.localPosition = Vector3.zero;
            _leftCopy.transform.localRotation = Quaternion.identity;
            foreach (Collider c in _leftCopy.GetComponentsInChildren<Collider>())
            {
                Object.Destroy(c);
            }
            _leftCopyOf = item;
        }

        /// <summary>From a point at the lock-on target's middle if there is one, else the way Aimed says.</summary>
        private Vector3 AimFrom(Vector3 from, Vector3? aim) =>
            Target != null && !Target.IsDead() ? (Target.GetCenterPoint() - from).normalized : Aimed(aim);

        /// <summary>The body's forward, pitched as the owner looks (±45°).</summary>
        private Vector3 Aimed(Vector3? aim)
        {
            Vector3 forward = _body.forward;
            if (!aim.HasValue)
            {
                return forward;
            }
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.Value.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -45f, 45f);
            return Quaternion.AngleAxis(-pitch, _body.right) * forward;
        }

        // --- Valheim's prefabs ---------------------------------------------------------------

        private static readonly HashSet<string> Missing = new HashSet<string>();

        /// <summary>The first of these prefabs ZNetScene has, made at a point (networked: the owner's shows for all). Others report once.</summary>
        public static GameObject Fx(Vector3 at, params string[] names) => Fx(at, Quaternion.identity, names);

        public static GameObject Fx(Vector3 at, Quaternion rot, params string[] names)
        {
            foreach (string name in names)
            {
                GameObject prefab = ZNetScene.instance?.GetPrefab(name);
                if (prefab != null)
                {
                    return Object.Instantiate(prefab, at, rot);
                }
            }
            if (Missing.Add(names[0]))
            {
                Plugin.Report("skill fx: none of " + string.Join(", ", names) + " found");
            }
            return null;
        }

        /// <summary>
        /// One of a Valheim sound prefab's recordings (its ZSFX's), played here only, as its own source
        /// plays them (mixer, volume, distance), faded out by maxSeconds. Every client plays its own.
        /// </summary>
        public static void Sound(Vector3 at, float maxSeconds, params string[] names) => SoundOf(at, maxSeconds, 0f, names);

        /// <summary>As Sound, of the recordings at least this long (any, if none is).</summary>
        public static void SoundOf(Vector3 at, float maxSeconds, float least, params string[] names)
        {
            foreach (string name in names)
            {
                GameObject prefab = ZNetScene.instance?.GetPrefab(name);
                ZSFX sfx = prefab != null ? prefab.GetComponentInChildren<ZSFX>(true) : null;
                AudioSource like = prefab != null ? prefab.GetComponentInChildren<AudioSource>(true) : null;
                if (sfx == null || sfx.m_audioClips == null || sfx.m_audioClips.Length == 0)
                {
                    continue;
                }
                var go = new GameObject("EldenheimSound " + name);
                go.transform.position = at;
                AudioSource s = go.AddComponent<AudioSource>();
                if (like != null)
                {
                    s.outputAudioMixerGroup = like.outputAudioMixerGroup;
                    s.volume = like.volume;
                    s.minDistance = like.minDistance;
                    s.maxDistance = like.maxDistance;
                    s.rolloffMode = like.rolloffMode;
                    if (like.rolloffMode == AudioRolloffMode.Custom)
                    {
                        s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, like.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
                    }
                }
                s.spatialBlend = 1f;
                // A source made in code takes every reverb zone at full (reverbZoneMix 1): caves and houses echoed.
                s.bypassReverbZones = true;
                s.reverbZoneMix = 0f;
                AudioClip[] clips = sfx.m_audioClips.Where(c => c != null && c.length >= least).ToArray();
                clips = clips.Length > 0 ? clips : sfx.m_audioClips;
                s.clip = clips[Random.Range(0, clips.Length)];
                s.pitch = Random.Range(sfx.m_minPitch, sfx.m_maxPitch);
                s.Play();
                go.AddComponent<FadeOut>().Begin(s, Mathf.Min(maxSeconds, s.clip.length / Mathf.Max(s.pitch, 0.1f)));
                return;
            }
            if (Missing.Add(names[0]))
            {
                Plugin.Report("skill sound: none of " + string.Join(", ", names) + " found");
            }
        }

        // --- Particles made here: a soft round puff on an unlit sprite material ----------

        private static Texture2D _soft;

        private static Texture2D Soft()
        {
            if (_soft != null)
            {
                return _soft;
            }
            const int n = 64;
            _soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    _soft.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            _soft.Apply();
            return _soft;
        }

        private static Shader _unlit;
        private static Material _particles;

        public static Material Unlit(Color tint, bool soft)
        {
            var m = new Material(_unlit ? _unlit : (_unlit = Shader.Find("Sprites/Default"))) { color = tint };
            if (soft)
            {
                m.mainTexture = Soft();
            }
            return m;
        }

        /// <summary>A particle system that emits only when told (rate, or over distance), in world or its own space.</summary>
        public static ParticleSystem Particles(Transform parent, string name, Color color, float size, float life, float speed, bool world = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, speed);
            main.startColor = color;
            main.maxParticles = 400;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            // One material for every system (their colour is the particles'): one each was never freed.
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _particles ? _particles : (_particles = Unlit(Color.white, true));
            ps.Play();
            return ps;
        }

        // --- The Stamp's brace: white smoke clinging to the body --------------------------------

        private static readonly string[] SmokeBones = { "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftForeArm", "RightArm",
                                                        "RightForeArm", "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg" };
        private List<ParticleSystem> _smoke;

        /// <summary>Small puffs on each limb, in the limb's own space: a thin layer of smoke over the skin, not a cloud rising off it.</summary>
        private void Smoke(bool on)
        {
            if (_smoke == null && !on)
            {
                return;
            }
            if (_smoke == null)
            {
                _smoke = new List<ParticleSystem>();
                Transform[] all = (_visual != null ? _visual.transform : _body).GetComponentsInChildren<Transform>(true);
                foreach (string bone in SmokeBones)
                {
                    Transform t = all.FirstOrDefault(x => x.name == bone);
                    if (t == null)
                    {
                        continue;
                    }
                    ParticleSystem ps = Particles(t, "EldenheimBraceSmoke", new Color(0.95f, 0.96f, 1f, 0.35f), 0.22f, 0.45f, 0.02f, world: false);
                    ParticleSystem.ShapeModule shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.09f;
                    shape.radiusThickness = 0f;
                    _smoke.Add(ps);
                }
            }
            foreach (ParticleSystem ps in _smoke)
            {
                if (ps != null)
                {
                    ParticleSystem.EmissionModule emission = ps.emission;
                    emission.rateOverTime = on ? 22f : 0f;
                }
            }
        }

        // --- Lightning Ram: the weapon's lightning coat worn on the body, a coat per limb -----------

        private static readonly string[][] CoatLimbs = { new[] { "Hips", "Head" }, new[] { "LeftArm", "LeftForeArm" },
            new[] { "LeftForeArm", "LeftHand" }, new[] { "RightArm", "RightForeArm" }, new[] { "RightForeArm", "RightHand" },
            new[] { "LeftUpLeg", "LeftLeg" }, new[] { "LeftLeg", "LeftFoot" }, new[] { "RightUpLeg", "RightLeg" }, new[] { "RightLeg", "RightFoot" } };
        private List<(Transform from, Transform to, Combat.Blade blade, CoatLook look)> _bodyCoat;

        private void BodyCoat(bool on)
        {
            if (_bodyCoat == null && !on)
            {
                return;
            }
            if (_bodyCoat == null)
            {
                _bodyCoat = new List<(Transform, Transform, Combat.Blade, CoatLook)>();
                Transform[] all = (_visual != null ? _visual.transform : _body).GetComponentsInChildren<Transform>(true);
                foreach (string[] limb in CoatLimbs)
                {
                    Transform from = all.FirstOrDefault(x => x.name == limb[0]), to = all.FirstOrDefault(x => x.name == limb[1]);
                    if (from != null && to != null)
                    {
                        _bodyCoat.Add((from, to, new Combat.Blade(), new CoatLook()));
                    }
                }
            }
            foreach (var (from, to, blade, look) in _bodyCoat)
            {
                if (from == null || to == null)
                {
                    continue;
                }
                blade.Move(from.position, to.position);
                // Over the skin, not inside the limb.
                look.Show(on ? Combat.Element.Lightning : Combat.Element.None, blade, from, width: 0.14f, body: true);
            }
        }

        // --- Determination, Royal Knight's Resolve: the weapon glows white till the boost goes -----

        private float _glowUntil;
        private float _glowStrength;
        private bool _glowSpent;
        private ParticleSystem _glowPs;
        private Light _glowLight;
        private GameObject _glowOn;

        private float GlowStrength(SimPlayer p, string skill, bool full, bool fresh, float? boost)
        {
            if (boost.HasValue)
            {
                // The owner: as long as Combat holds the boost (1.5 Determination, 1.8 Royal Knight's Resolve).
                return boost.Value > 1.6f ? 1f : boost.Value > 1f ? 0.5f : 0f;
            }
            // Others: from their sim, the buff's part paid in full till the end of the next attack (or 10 s).
            bool acting = p != null && p.State == StateKind.Act && p.Act.Id.IsAttack;
            if (fresh && full && (skill == "Determination" || skill == "Royal Knight's Resolve") && SimPlayer.ChainPart(p.Act.Id) == 1)
            {
                _glowStrength = skill == "Royal Knight's Resolve" ? 1f : 0.5f;
                _glowUntil = Time.time + 10f;
                _glowSpent = false;
            }
            else if (fresh && acting && !SimPlayer.IsSkill(p.Act.Id))
            {
                _glowSpent = true;
            }
            else if (_glowSpent && !acting)
            {
                _glowUntil = 0f;
            }
            return Time.time < _glowUntil ? _glowStrength : 0f;
        }

        /// <summary>
        /// Glitter along the blade and a light, both on the held item itself (in its space, so nothing trails
        /// behind as it swings), laid along the blade's line as the tracking last measured it.
        /// </summary>
        private static readonly Color WhiteGlow = new Color(1.6f, 1.65f, 1.8f, 0.9f), PurpleGlow = new Color(1.3f, 0.45f, 2.1f, 0.95f);
        /// <summary>Gravitas' and Waves of Darkness' violet on the weapon, from their plunge's sound, this long (s). ESTIMATED.</summary>
        private const float PurpleGlowFor = 1.2f, PurpleLead = 5f;
        private float _purpleUntil;
        private Color _glowTint;

        private void Glow(float strength, Combat.Blade right, Combat.Blade left, Color tint)
        {
            Combat.Blade b = right != null && right.Valid && right.Instance != null ? right : left != null && left.Valid && left.Instance != null ? left : null;
            if (_glowPs == null && strength <= 0f)
            {
                return;
            }
            bool on = strength > 0f && b != null;
            if (_glowPs != null && (_glowOn != (on ? b.Instance : _glowOn) || _glowPs.transform.parent == null || on && tint != _glowTint))
            {
                Object.Destroy(_glowPs.gameObject);
                _glowPs = null;
            }
            if (_glowPs == null)
            {
                if (!on)
                {
                    return;
                }
                _glowOn = b.Instance;
                _glowTint = tint;
                _glowPs = Particles(b.Instance.transform, "EldenheimBladeGlow", tint, 0.16f, 0.35f, 0.03f, world: false);
                ParticleSystem.ShapeModule shape = _glowPs.shape;
                shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
                shape.radius = 0.5f;
                _glowLight = new GameObject("EldenheimBladeLight").AddComponent<Light>();
                _glowLight.transform.SetParent(_glowPs.transform, false);
                _glowLight.type = LightType.Point;
                _glowLight.color = new Color(tint.r, tint.g, tint.b) / Mathf.Max(tint.r, tint.g, tint.b);
                _glowLight.range = 2.5f;
            }
            ParticleSystem.EmissionModule emission = _glowPs.emission;
            emission.rateOverTime = on ? 60f + 140f * strength : 0f;
            _glowLight.enabled = on;
            if (!on)
            {
                return;
            }
            Transform item = b.Instance.transform;
            Vector3 a = item.InverseTransformPoint(b.A), e = item.InverseTransformPoint(b.B);
            _glowPs.transform.localPosition = (a + e) * 0.5f;
            if ((e - a).sqrMagnitude > 1e-6f)
            {
                // The edge runs along its local x.
                _glowPs.transform.localRotation = Quaternion.FromToRotation(Vector3.right, (e - a).normalized);
            }
            ParticleSystem.ShapeModule s = _glowPs.shape;
            s.radius = Mathf.Max((b.B - b.A).magnitude * 0.5f / Mathf.Max(item.lossyScale.x, 1e-3f), 0.05f);
            _glowLight.intensity = 0.8f + 1.6f * strength;
        }

        // --- Phantom Slash: a see-through white copy of the player, swinging ahead of them -----

        /// <summary>The phantom is this many frames ahead in the swing (it strikes first), and this far in front. ESTIMATED.</summary>
        private const float PhantomLead = 16f, PhantomAhead = 1.6f;

        /// <summary>
        /// A follow-up's phantom appears this close in front (at PhantomAhead it showed up behind the enemy the
        /// first had reached); with a locked target, a phantom stops this far short of it, its weapon's reach.
        /// ESTIMATED.
        /// </summary>
        private const float PhantomFollowAhead = 0.5f, PhantomReach = 1.4f;

        /// <summary>The owner's locked-on target (the Controller's, each frame; synced for others' players); null for none.</summary>
        public Character Target;

        /// <summary>The owner's weapon coat (the Controller's, each frame): its weapon glows in the element.</summary>
        public Combat.Element Coat;

        private Vector3 _phantomOrigin, _phantomPos;
        private float _phantomAhead = PhantomAhead, _phantomTravel = 1f;
        private Quaternion _phantomRot;

        private GameObject _phantom;
        private Transform[] _from, _to;
        private Dictionary<Transform, Transform> _copyOf;
        private Material _phantomMat;
        private Light _phantomLight;
        private float _phantomAt, _phantomF;
        private ActionId _phantomAct;
        private Quaternion[] _phantomLocal;
        private Ribbon _ribbon;
        private readonly HashSet<GameObject> _phantomStruck = new HashSet<GameObject>();
        private System.Func<Collider, Vector3, bool> _phantomStrike;
        private static readonly Collider[] Overlap = new Collider[256];
        private static readonly int Targets = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv", "piece");

        private void Phantom(SimPlayer p, string skill, bool full, float f, float from, Combat.Blade right, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot)
        {
            if (_phantom == null)
            {
                return;
            }
            if (!full || skill != "Phantom Slash")
            {
                EndPhantom();
                return;
            }
            ActionDef def = p.Act.Id.Def();
            _phantomAct = p.Act.Id;
            _phantomF = f + PhantomLead;
            // Where the clip's own motion takes it, from where the player stood and the way they faced as it
            // appeared (the player covers the same, a moment behind), PhantomAhead in front.
            def.MotionAt(Mathf.Min(_phantomF, def.Total), out float side, out _, out float forward);
            _phantomPos = OnGround(_phantomOrigin + _phantomRot * new Vector3(-side * _phantomTravel, 0f, forward * _phantomTravel + _phantomAhead), _phantomPos.y);
            float alpha = Mathf.Clamp01((Time.time - _phantomAt) / 0.15f) * Mathf.Clamp01((def.Total - 8f - _phantomF) / 12f);
            _phantomMat.color = GhostColour(alpha);
            _phantomMat.SetColor("_EmissionColor", GhostGlow * alpha);
            if (_phantomLight != null)
            {
                _phantomLight.intensity = 1.6f * alpha;
            }

            // Its blows: the part's own windows, PhantomLead frames sooner, along the copy's weapon.
            Hit[] hits = def.Hits;
            bool swinging = false;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].Throw != 0)
                {
                    continue;
                }
                float open = hits[i].From - PhantomLead, close = hits[i].To - PhantomLead;
                if (from < open && f >= open)
                {
                    _phantomStruck.Clear();
                    _phantomStrike = shoot?.Invoke(hits[i], 1f);
                }
                swinging |= f >= open - 3f && f <= close + 4f;
                if (f >= open && f <= close && _phantomStrike != null && PhantomBlade(right, out Vector3 a, out Vector3 b))
                {
                    int n = Physics.OverlapCapsuleNonAlloc(a, b, 0.3f, Overlap, Targets, QueryTriggerInteraction.Ignore);
                    for (int c = 0; c < n; c++)
                    {
                        GameObject go = Projectile.FindHitObject(Overlap[c]);
                        if (go != null && go != _body.gameObject && !_phantomStruck.Contains(go) && go.GetComponent<Character>() != null && _phantomStrike(Overlap[c], (a + b) * 0.5f))
                        {
                            _phantomStruck.Add(go);
                        }
                    }
                }
            }
            if (_ribbon != null)
            {
                _ribbon.Emit = swinging && PhantomBlade(right, out Vector3 ra, out Vector3 rb) && _ribbon.Add(ra, rb);
            }
        }

        /// <summary>
        /// The phantom's feet on the ground under it, as a player's walking up or down a slope: found from a step's
        /// height over where it last stood (not from high above: onto roofs and overhangs), kept where it was over nothing.
        /// </summary>
        private static readonly int PhantomGround = LayerMask.GetMask("terrain", "static_solid", "piece");

        private static Vector3 OnGround(Vector3 at, float lastY)
        {
            const float step = 1.5f;
            if (Physics.Raycast(new Vector3(at.x, lastY + step, at.z), Vector3.down, out RaycastHit hit, step * 3f, PhantomGround, QueryTriggerInteraction.Ignore))
            {
                at.y = hit.point.y;
            }
            else
            {
                at.y = lastY;
            }
            return at;
        }

        /// <summary>Where the copy's weapon is: the held blade's line, carried from the hand's attach point to the copy's.</summary>
        private bool PhantomBlade(Combat.Blade right, out Vector3 a, out Vector3 b)
        {
            a = b = Vector3.zero;
            if (right == null || !right.Valid || _rightAttach == null || _copyOf == null || !_copyOf.TryGetValue(_rightAttach, out Transform copy) || copy == null)
            {
                return false;
            }
            a = copy.TransformPoint(_rightAttach.InverseTransformPoint(right.A));
            b = copy.TransformPoint(_rightAttach.InverseTransformPoint(right.B));
            return true;
        }

        /// <summary>After the pose is written: the copy takes the player's pose, then its own swing's (ahead) where there's a retarget.</summary>
        public void LateUpdate()
        {
            LateUpdate33();
            if (_phantom == null)
            {
                return;
            }
            for (int i = 0; i < _from.Length; i++)
            {
                if (_from[i] != null && _to[i] != null)
                {
                    _to[i].localPosition = _from[i].localPosition;
                    _to[i].localRotation = _from[i].localRotation;
                }
            }
            _phantom.transform.SetPositionAndRotation(_phantomPos + (_visual.transform.position - _body.position), _phantomRot);
            if (_pose == null || _poseBones == null)
            {
                return;
            }
            if (_phantomLocal == null || _phantomLocal.Length != _poseBones.Count)
            {
                _phantomLocal = new Quaternion[_poseBones.Count];
            }
            if (!_pose(_phantomF, _phantomLocal, out Vector3 hips, out Quaternion rightAttach, out Quaternion leftAttach))
            {
                return;
            }
            for (int i = 0; i < _poseBones.Count; i++)
            {
                if (_poseBones[i] != null && _copyOf.TryGetValue(_poseBones[i], out Transform t) && t != null)
                {
                    t.localRotation = _phantomLocal[i];
                }
            }
            if (_rightAttach != null && _copyOf.TryGetValue(_rightAttach, out Transform r) && r != null)
            {
                r.localRotation = rightAttach;
            }
            if (_leftAttach != null && _copyOf.TryGetValue(_leftAttach, out Transform l) && l != null)
            {
                l.localRotation = leftAttach;
            }
            if (_hips != null && _copyOf.TryGetValue(_hips, out Transform h) && h != null && _hips.parent != null)
            {
                // The player's hips placed as the pose puts them, then carried over to the copy (same hierarchy).
                h.localPosition = _hips.parent.InverseTransformPoint(_body.TransformPoint(hips));
                if (_phantomFire != null)
                {
                    _phantomFire.transform.position = h.position;
                }
            }
        }

        private void StartPhantom(ActionId id)
        {
            EndPhantom();
            if (_visual == null)
            {
                return;
            }
            // Made under an inactive holder: the copy's components never wake, and go before it shows.
            var holder = new GameObject("EldenheimPhantomHolder");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(_visual, holder.transform, false);
            // An exact copy: its transforms in the same order (those destroyed below go null).
            _from = _visual.GetComponentsInChildren<Transform>(true);
            _to = copy.GetComponentsInChildren<Transform>(true);
            _copyOf = new Dictionary<Transform, Transform>();
            for (int i = 0; i < _from.Length && i < _to.Length; i++)
            {
                _copyOf[_from[i]] = _to[i];
            }
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps != null && ps.gameObject != copy)
                {
                    Object.DestroyImmediate(ps.gameObject);
                }
            }
            // Scripts first, then what they may require (a modded item's script holding on to its Rigidbody kept that
            // Rigidbody alive, and the phantom fell): two passes, anything left over tried again.
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (Component c in copy.GetComponentsInChildren<Component>(true))
                {
                    bool script = c is Behaviour || c.GetType().Name == "Cloth" || c is TrailRenderer || c is LineRenderer;
                    if (c != null && (script || pass > 0 && (c is Collider || c is Rigidbody || c is Joint)))
                    {
                        try
                        {
                            Object.DestroyImmediate(c);
                        }
                        catch (System.Exception)
                        {
                            // (Still required by another: the next pass.)
                        }
                    }
                }
            }
            // Modded armour or weapons skinned to bones outside what was copied (their own armature, or the body's
            // reached another way) would stay on the player: bound to the copy's bones of the same names instead.
            var copyBones = new Dictionary<string, Transform>();
            foreach (Transform t in _to)
            {
                if (t != null && !copyBones.ContainsKey(t.name))
                {
                    copyBones[t.name] = t;
                }
            }
            // Alight, as Rosus's skeletons.
            _phantomMat = Ghostly(true);
            _phantomLight = Glimmer(copy.transform, new Color(0.85f, 0.92f, 1f), 5f, 0f);
            _phantomLight.transform.localPosition = new Vector3(0f, 1.2f, 0.5f);
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(_phantomMat, Mathf.Max(r.sharedMaterials.Length, 1)).ToArray();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                    Transform[] bones = smr.bones;
                    bool moved = false;
                    for (int b = 0; b < bones.Length; b++)
                    {
                        if (bones[b] != null && !bones[b].IsChildOf(copy.transform) && copyBones.TryGetValue(bones[b].name, out Transform own))
                        {
                            bones[b] = own;
                            moved = true;
                        }
                    }
                    if (moved)
                    {
                        smr.bones = bones;
                    }
                    if (smr.rootBone != null && !smr.rootBone.IsChildOf(copy.transform) && copyBones.TryGetValue(smr.rootBone.name, out Transform root))
                    {
                        smr.rootBone = root;
                    }
                }
            }
            copy.transform.SetParent(null, true);
            Object.Destroy(holder);
            copy.name = "EldenheimPhantom";
            copy.SetActive(true);
            _phantom = copy;
            _phantomAt = Time.time;
            _phantomF = PhantomLead;
            _phantomOrigin = _body.position;
            _phantomRot = Quaternion.Euler(0f, _body.eulerAngles.y, 0f);
            _phantomAhead = SimPlayer.ChainPart(id) > 1 ? PhantomFollowAhead : PhantomAhead;
            _phantomTravel = 1f;
            Vector3 to = Target != null && !Target.IsDead() ? Target.transform.position - _body.position : Vector3.zero;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
            {
                // Locked on: towards the target, going only as far as reaches it (never further than it would go).
                _phantomRot = Quaternion.LookRotation(to);
                id.Def().MotionAt(id.Def().Total, out _, out _, out float travel);
                float want = to.magnitude - PhantomReach;
                _phantomAhead = Mathf.Clamp(want, 0.3f, _phantomAhead);
                _phantomTravel = travel > 0.01f ? Mathf.Clamp01((want - _phantomAhead) / travel) : 1f;
            }
            _phantomPos = OnGround(_phantomOrigin + _phantomRot * Vector3.forward * _phantomAhead, _phantomOrigin.y);
            _ribbon = new GameObject("EldenheimPhantomTrail").AddComponent<Ribbon>();
            _ribbon.Alpha = 0.14f;
            // A wake of white motes off its body as it goes, as Vacuum Slice's.
            // From the whole body: a box from the feet to the head on the copy's (upright) root.
            ParticleSystem wake = Particles(copy.transform, "EldenheimPhantomWake", new Color(1.4f, 1.5f, 1.7f, 0.5f), 0.12f, 0.45f, 0.1f);
            ParticleSystem.ShapeModule wakeShape = wake.shape;
            wakeShape.shapeType = ParticleSystemShapeType.Box;
            wakeShape.position = new Vector3(0f, 0.9f, 0f);
            wakeShape.scale = new Vector3(0.5f, 1.7f, 0.35f);
            ParticleSystem.EmissionModule wakeRate = wake.emission;
            wakeRate.rateOverDistance = 30f;
            wakeRate.rateOverTime = 20f;
            // Out of a burst of white fire, and wrapped in it.
            GhostFlare(_phantomPos, 0.12f);
            _phantomFire = WhiteFire(_phantomPos + Vector3.up * 0.95f, new Vector3(0.5f, 1.5f, 0.4f), 7f, 0.5f);
            LateUpdate();
        }

        private ParticleSystem _phantomFire;

        private void EndPhantom()
        {
            LetGo(_phantomFire, 1f);
            _phantomFire = null;
            if (_phantom != null)
            {
                GhostFlare(_phantomPos, 0.1f);
                Object.Destroy(_phantom);
                Object.Destroy(_phantomMat);
            }
            if (_ribbon != null)
            {
                _ribbon.Emit = false;
                _ribbon.DieAfter(0.4f);
            }
            _ribbon = null;
            _phantom = null;
            _phantomStrike = null;
        }

        public void Destroy()
        {
            EndPhantom();
            EndDraught();
            PalmGather(false, 0f, default);
            Object.Destroy(_nocked);
            foreach (ParticleSystem ps in _smoke ?? new List<ParticleSystem>())
            {
                if (ps != null)
                {
                    Object.Destroy(ps.gameObject);
                }
            }
            if (_glowPs != null)
            {
                Object.Destroy(_glowPs.gameObject);
            }
            BloodBlade(0, false, null);
            BloodBlade(1, false, null);
            if (_flame != null)
            {
                Object.Destroy(_flame.gameObject);
            }
            if (_blood != null)
            {
                Object.Destroy(_blood.gameObject);
            }
            _coatRight.Clear();
            _coatLeft.Clear();
            BodyCoat(false);
            End34();
        }
    }

    /// <summary>A sound fading out over its last 0.3 s, gone at its end.</summary>
    /// <summary>
    /// An effect's lights as a lightning flash, after a delay: lit, nearly out, lit again at once, then fading (set after
    /// the effect's own flicker sets them; dark before and after).
    /// </summary>
    public class LightFlash : MonoBehaviour
    {
        private Light[] _lights;
        private float[] _was;
        private float _at;

        public static void On(GameObject go, float delay)
        {
            if (go == null)
            {
                return;
            }
            LightFlash f = go.AddComponent<LightFlash>();
            f._lights = go.GetComponentsInChildren<Light>(true);
            f._was = f._lights.Select(l => l.intensity).ToArray();
            f._at = Time.time + delay;
            f.LateUpdate();
        }

        public static float Level(float t) => t < 0f ? 0f : t < 0.07f ? 1f : t < 0.12f ? 0.1f : t < 0.4f ? 1.2f * (1f - (t - 0.12f) / 0.28f) : 0f;

        private void LateUpdate()
        {
            float t = Time.time - _at, k = Level(t);
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lights[i] != null)
                {
                    _lights[i].intensity = _was[i] * k;
                    _lights[i].enabled = k > 0f;
                }
            }
            if (t > 0.4f)
            {
                enabled = false;
            }
        }
    }

    /// <summary>A light that goes out as Valheim's own does (its LightFlicker's time and fade).</summary>
    public class SpentLight : MonoBehaviour
    {
        public float Lasts, Fades;
        private Light _light;
        private float _start, _bright;

        private void Start() => (_light, _start) = (GetComponent<Light>(), Time.time);

        private void Update()
        {
            float left = Lasts - (Time.time - _start);
            if (_light == null || left > Fades)
            {
                _bright = _light != null ? _light.intensity : 0f;
                return;
            }
            _bright = _bright > 0f ? _bright : _light.intensity;
            _light.intensity = _bright * Mathf.Clamp01(left / Mathf.Max(0.01f, Fades));
            _light.enabled = left > 0f;
        }
    }

    public class FadeOut : MonoBehaviour
    {
        private AudioSource _source;
        private float _end, _volume;

        public void Begin(AudioSource source, float seconds)
        {
            _source = source;
            _volume = source.volume;
            _end = Time.time + seconds;
        }

        private void Update()
        {
            float left = _end - Time.time;
            if (_source != null)
            {
                _source.volume = _volume * Mathf.Clamp01(left / 0.3f);
            }
            if (left <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>A swing's trail drawn by hand: a strip between a blade's base and tip at each frame, fading over 0.25 s.</summary>
    public class Ribbon : MonoBehaviour
    {
        /// <summary>How long a point lasts (s).</summary>
        public float Life = 0.25f;
        /// <summary>Even: as bright at both edges (a shot's wake); else fading to nothing at A (a blade's, from the hand).</summary>
        public bool Even;
        /// <summary>How opaque at its brightest.</summary>
        public float Alpha = 0.55f;
        /// <summary>Drawn as a curve through its points (a fast swing's are far apart).</summary>
        public bool Smooth;
        /// <summary>Torn into streaks along its way, as wind (SkillFx.Torn).</summary>
        public bool Wind
        {
            set => _mat.mainTexture = value ? SkillFx.Torn() : null;
        }
        private readonly List<(Vector3 A, Vector3 B, float At)> _points = new List<(Vector3, Vector3, float)>();
        private Mesh _mesh;
        private Material _mat;
        private float _dieAt = float.MaxValue;
        public bool Emit;

        private void Awake()
        {
            _mesh = new Mesh { name = "EldenheimRibbon" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat = SkillFx.Unlit(new Color(1.6f, 1.7f, 1.9f, 1f), false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A point of the trail (world space); true to keep emitting.</summary>
        public bool Add(Vector3 a, Vector3 b)
        {
            _points.Add((a, b, Time.time));
            return true;
        }

        public void DieAfter(float seconds) => _dieAt = Time.time + seconds;

        // Filled again for every ribbon and frame.
        private static readonly List<Vector3> V = new List<Vector3>();
        private static readonly List<Color> Col = new List<Color>();
        private static readonly List<Vector2> Uv = new List<Vector2>();
        private static readonly List<int> Tri = new List<int>();

        // However it goes (its time up, or destroyed with what it hung from): Unity doesn't free these with the object.
        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_mat);
        }

        /// <summary>Its colour (HDR for the bloom).</summary>
        public void Tint(Color c) => _mat.color = c;

        /// <summary>The points with others between them, on a Catmull-Rom curve through them.</summary>
        private List<(Vector3 A, Vector3 B, float At)> Curved()
        {
            const int between = 6;
            var all = new List<(Vector3, Vector3, float)> { _points[0] };
            for (int i = 1; i < _points.Count; i++)
            {
                var p0 = _points[Mathf.Max(0, i - 2)];
                var p1 = _points[i - 1];
                var p2 = _points[i];
                var p3 = _points[Mathf.Min(_points.Count - 1, i + 1)];
                for (int k = 1; k <= between; k++)
                {
                    float t = k / (float)between;
                    Vector3 On(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    all.Add((On(p0.A, p1.A, p2.A, p3.A), On(p0.B, p1.B, p2.B, p3.B), Mathf.Lerp(p1.At, p2.At, t)));
                }
            }
            return all;
        }

        private void LateUpdate()
        {
            _points.RemoveAll(q => Time.time - q.At > Life);
            if (Time.time > _dieAt)
            {
                Destroy(gameObject);
                return;
            }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _mesh.Clear();
            if (_points.Count < 2)
            {
                return;
            }
            List<Vector3> v = V;
            List<Color> col = Col;
            List<Vector2> uv = Uv;
            List<int> tri = Tri;
            v.Clear();
            col.Clear();
            uv.Clear();
            tri.Clear();
            List<(Vector3 A, Vector3 B, float At)> points = Smooth ? Curved() : _points;
            for (int i = 0; i < points.Count; i++)
            {
                uv.Add(new Vector2(points[i].At * 3f, 0f));
                uv.Add(new Vector2(points[i].At * 3f, 0.9f));
                float a = 1f - (Time.time - points[i].At) / Life;
                v.Add(points[i].A);
                v.Add(points[i].B);
                col.Add(new Color(1f, 1f, 1f, Even ? a * Alpha : 0f));
                col.Add(new Color(1f, 1f, 1f, a * Alpha));
                if (i > 0)
                {
                    int k = i * 2;
                    tri.Add(k - 2);
                    tri.Add(k - 1);
                    tri.Add(k);
                    tri.Add(k - 1);
                    tri.Add(k + 1);
                    tri.Add(k);
                }
            }
            _mesh.SetVertices(v);
            _mesh.SetColors(col);
            _mesh.SetUVs(0, uv);
            _mesh.SetTriangles(tri, 0);
            _mesh.RecalculateBounds();
        }
    }

    /// <summary>Something played at a place, then again every so often (the Chilling Mist's fog).</summary>
    public class Repeat : MonoBehaviour
    {
        private System.Action<Vector3> _play;
        private float _every, _next;
        private int _left;

        public static void Make(System.Action<Vector3> play, Vector3 at, float every, int times, float delay = 0f)
        {
            var go = new GameObject("EldenheimRepeat");
            go.transform.position = at;
            Repeat r = go.AddComponent<Repeat>();
            r._play = play;
            r._every = every;
            r._left = times;
            r._next = Time.time + delay;
        }

        private void Update()
        {
            if (Time.time < _next)
            {
                return;
            }
            if (_left-- <= 0)
            {
                Destroy(gameObject);
                return;
            }
            _next += _every;
            _play(transform.position);
        }
    }

    /// <summary>A glowing circle on the ground (Gravitas, Waves of Darkness): it grows out to its radius, holds, fades.</summary>
    public class GroundRing : MonoBehaviour
    {
        private float _start, _radius, _life;
        private bool _inward;
        private Material _mat;
        private Color _color;
        private Light _light;
        private static Mesh _ring;

        /// <summary>
        /// A ring at a point after a delay; inward: it closes in (a pull) once out. With motes: glowing motes off its
        /// edge, drawn in to the middle (inward) or thrown up and out with the wave, and a dark pool under a pull.
        /// </summary>
        public static void Make(Vector3 at, float radius, Color color, float delay, float life, bool inward, bool motes = false)
        {
            var go = new GameObject("EldenheimGroundRing");
            go.transform.position = at + Vector3.up * 0.06f;
            GroundRing r = go.AddComponent<GroundRing>();
            r._start = Time.time + delay;
            r._radius = radius;
            r._life = life;
            r._inward = inward;
            r._color = color;
            go.AddComponent<MeshFilter>().sharedMesh = RingMesh();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = r._mat = SkillFx.Unlit(color, false);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r._light = new GameObject("Light").AddComponent<Light>();
            r._light.transform.SetParent(go.transform, false);
            r._light.transform.localPosition = Vector3.up * 0.5f;
            r._light.type = LightType.Point;
            r._light.color = new Color(color.r, color.g, color.b) / Mathf.Max(color.r, color.g, color.b, 0.01f);
            r._light.range = radius * 1.4f;
            go.transform.localScale = Vector3.zero;
            if (motes)
            {
                Motes(at, radius, color, delay, life, inward);
            }
        }

        /// <summary>The ring's motes and, for a pull, its dark pool: on their own objects (the ring's is scaled), gone after it.</summary>
        private static void Motes(Vector3 at, float radius, Color color, float delay, float life, bool inward)
        {
            var go = new GameObject("EldenheimGroundRingMotes");
            go.transform.position = at + Vector3.up * 0.15f;
            ParticleSystem ps = SkillFx.Particles(go.transform, "Motes", new Color(color.r * 1.3f, color.g * 1.3f, color.b * 1.3f, 1f),
                                                  0.22f, inward ? life * 0.55f : 1.1f, 0f);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 1f;
            main.startDelay = delay;
            // A pull: from the edge in to the middle over its life; a wave: out with it, rising.
            main.startSpeed = inward ? new ParticleSystem.MinMaxCurve(-radius / (life * 0.55f) * 0.7f, -radius / (life * 0.55f))
                                     : new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
            main.gravityModifier = inward ? -0.03f : -0.15f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = inward ? 0.1f : 0.25f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(radius * 28f)) });
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            ps.Play();
            Destroy(go, delay + life + 2f);
            if (inward)
            {
                // The pull's pool: a dark violet hollow under the ring, there as long as it is.
                var pool = new GameObject("EldenheimGravityPool");
                pool.transform.position = at + Vector3.up * 0.05f;
                pool.transform.localScale = new Vector3(radius, 1f, radius);
                pool.AddComponent<MeshFilter>().sharedMesh = DiscMesh();
                MeshRenderer mr = pool.AddComponent<MeshRenderer>();
                mr.sharedMaterial = SkillFx.Unlit(new Color(0.12f, 0.02f, 0.22f, 0.5f), false);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pool.AddComponent<Fade>().Begin(delay, life, mr.sharedMaterial);
            }
        }

        /// <summary>A mesh's material faded in quickly after a delay, held, faded out by its life's end, then gone.</summary>
        private sealed class Fade : MonoBehaviour
        {
            private float _start, _life, _alpha;
            private Material _mat;

            public void Begin(float delay, float life, Material mat)
            {
                _start = Time.time + delay;
                _life = life;
                _mat = mat;
                _alpha = mat.color.a;
                Color c = mat.color;
                mat.color = new Color(c.r, c.g, c.b, 0f);
            }

            private void Update()
            {
                float t = Time.time - _start;
                if (t > _life)
                {
                    Destroy(gameObject);
                    Destroy(_mat);
                    return;
                }
                float a = t < 0f ? 0f : Mathf.Min(t / 0.15f, 1f) * Mathf.Clamp01((_life - t) / (_life * 0.4f));
                Color c = _mat.color;
                _mat.color = new Color(c.r, c.g, c.b, _alpha * a);
            }
        }

        private static Mesh _disc;

        /// <summary>A flat disc of radius 1, solid in the middle, thinning to its edge (vertex alpha).</summary>
        private static Mesh DiscMesh()
        {
            if (_disc != null)
            {
                return _disc;
            }
            const int n = 48;
            var v = new List<Vector3> { Vector3.zero };
            var c = new List<Color> { Color.white };
            var tri = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                c.Add(new Color(1f, 1f, 1f, 0.25f));
                if (i > 0)
                {
                    tri.AddRange(new[] { 0, i + 1, i });
                }
            }
            _disc = new Mesh { name = "EldenheimDisc" };
            _disc.SetVertices(v);
            _disc.SetColors(c);
            _disc.SetTriangles(tri, 0);
            _disc.RecalculateBounds();
            return _disc;
        }

        /// <summary>A flat band, inner radius 0.82 to 1, brightest at its edge, and a faint fill (vertex alpha).</summary>
        private static Mesh RingMesh()
        {
            if (_ring != null)
            {
                return _ring;
            }
            const int n = 64;
            var v = new List<Vector3> { Vector3.zero };
            var c = new List<Color> { new Color(1f, 1f, 1f, 0.04f) };
            var tri = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * 0.88f);
                c.Add(new Color(1f, 1f, 1f, 0.08f));
                v.Add(d);
                c.Add(new Color(1f, 1f, 1f, 1f));
                if (i > 0)
                {
                    int k = 1 + i * 2;
                    tri.AddRange(new[] { k - 2, k, k - 1, k - 1, k, k + 1 });
                    tri.AddRange(new[] { 0, k, k - 2 });
                }
            }
            _ring = new Mesh { name = "EldenheimGroundRing" };
            _ring.SetVertices(v);
            _ring.SetColors(c);
            _ring.SetTriangles(tri, 0);
            _ring.RecalculateBounds();
            return _ring;
        }

        private void Update()
        {
            float t = Time.time - _start;
            if (t < 0f)
            {
                return;
            }
            if (t > _life)
            {
                Destroy(gameObject);
                Destroy(_mat);
                return;
            }
            // Out in the first fifth, (in again for a pull), fading over the last half.
            float grow = Mathf.Clamp01(t / (_life * 0.2f));
            float size = _radius * Mathf.Sqrt(grow) * (_inward && t > _life * 0.35f ? Mathf.Lerp(1f, 0.25f, (t - _life * 0.35f) / (_life * 0.65f)) : 1f);
            transform.localScale = new Vector3(size, 1f, size);
            float fade = Mathf.Clamp01((_life - t) / (_life * 0.5f));
            _mat.color = new Color(_color.r, _color.g, _color.b, _color.a * fade);
            _light.intensity = 1.2f * fade;
        }
    }

    /// <summary>
    /// A skill's shot (Storm Blade's wind ring, Vacuum Slice's crescent): flies straight, through
    /// creatures, striking each once (the owner's only), and ends at its range or on solid ground.
    /// </summary>
    public partial class Shot : MonoBehaviour
    {
        private Vector3 _dir;
        private float _speed, _range, _radius, _gone;
        private System.Func<Collider, Vector3, bool> _strike;
        private readonly HashSet<GameObject> _struck = new HashSet<GameObject>();
        private static readonly Collider[] Overlap = new Collider[256];
        private static readonly int Solid = LayerMask.GetMask("terrain", "static_solid", "piece");
        // (Pieces too: a training dummy is a character on the piece layer.)
        private static readonly int Targets = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv", "piece");
        private ParticleSystem _wake;
        private float _age;
        /// <summary>Goes on through what it strikes (Vacuum Slice); else ends at the first (Storm Blade).</summary>
        private bool _pierce = true;
        /// <summary>A thin line of light behind it, this half-wide.</summary>
        private Ribbon _ribbon;
        private float _ribbonHalf;
        /// <summary>A tall shot (Vacuum Slice's upright crescent): struck through a box this half-height, _radius half-wide.</summary>
        private float _tall;

        private static Shot Make(string name, Vector3 at, Vector3 dir, float speed, float range, float radius, System.Func<Collider, Vector3, bool> strike)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
            Shot s = go.AddComponent<Shot>();
            s._dir = dir.normalized;
            s._speed = speed;
            s._range = range;
            s._radius = radius;
            s._strike = strike;
            return s;
        }

        private float _gravity;
        /// <summary>Kept this high over the ground, up and down its slopes (0: flies straight).</summary>
        private float _hugs;

        /// <summary>It struck, met a wall or flew its range: what it left is fading.</summary>
        public bool Ended => _gone > 0f;

        /// <summary>Where it ends (struck, met a wall, or flew its range): Ice Spear's burst.</summary>
        private System.Action<Vector3> _onEnd;

        /// <summary>
        /// Piercing and Scattershot Throw: copies of the held weapon (its stand model, as a thrown Smithscript weapon shows its
        /// own) flying point first, side by side this far apart; through what they meet, or not.
        /// </summary>
        public static void Thrown(Vector3 at, Vector3 dir, GameObject itemPrefab, float speed, float range, bool pierce, float[] across,
                                  System.Func<Collider, Vector3, bool> strike, bool spin = false)
        {
            Shot s = Make("EldenheimThrownShot", at, dir, speed, range, 0.35f, strike);
            s._pierce = pierce;
            foreach (float x in across)
            {
                var pivot = new GameObject("Copy").transform;
                pivot.SetParent(s.transform, false);
                pivot.localPosition = Vector3.right * x;
                GameObject model = Combat.TipForward(itemPrefab, pivot, out MeshFilter longest, out Vector3 a, out Vector3 z);
                if (spin && model != null && longest != null)
                {
                    // End over end about its middle, edge leading (Combat.ShowThrownModel's axe).
                    Combat.SpinReady(model, longest, a, z, true);
                    s._spinning.Add(pivot);
                }
            }
        }

        private readonly List<Transform> _spinning = new List<Transform>();

        /// <summary>Ice Spear: Moder's ice shot (its long frosted look and light), bursting as Moder's does where it ends. ESTIMATED: 25 m/s, 12 m.</summary>
        public static void Ice(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimIceSpearShot", at, dir, 25f, 12f, 0.4f, strike);
            s._pierce = false;
            // (Its meshes kept: stripped to its particles, the ice itself was gone.)
            GameObject look = SkillFx.Solid("dragon_ice_projectile", at);
            if (look != null)
            {
                look.transform.SetParent(s.transform, false);
                look.transform.localPosition = Vector3.zero;
                look.transform.localRotation = Quaternion.identity;
            }
            s._onEnd = end =>
            {
                SkillFx.Fx(end, "vfx_dragon_ice_hit");
                SkillFx.Sound(end, 2f, "sfx_dragon_coldball_explode");
            };
        }

        /// <summary>Flame Spear: a spear of flame (Dyrnwyn's fire streaming back off it) flying straight, through what it meets. ESTIMATED: 42 m/s.</summary>
        public static void FireSpear(Vector3 at, Vector3 dir, float range, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimFlameSpearShot", at, dir, 42f, range, 0.5f, strike);
            ParticleSystem fire = SkillFx.TorchFire("Flame");
            if (fire != null)
            {
                fire.transform.SetParent(s.transform, false);
                fire.transform.localPosition = Vector3.zero;
                fire.transform.localRotation = Quaternion.LookRotation(Vector3.back);
                ParticleSystem.MainModule main = fire.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.3f);
                ParticleSystem.ShapeModule shape = fire.shape;
                shape.angle = 6f;
                shape.radius = 0.12f;
                ParticleSystem.EmissionModule e = fire.emission;
                e.rateOverTime = 0f;
                e.rateOverDistance = 45f;
                fire.Play(true);
            }
            Light glow = new GameObject("Light").AddComponent<Light>();
            glow.transform.SetParent(s.transform, false);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.55f, 0.15f);
            glow.range = 5f;
            glow.intensity = 2.5f;
        }

        private static GameObject _windPrefab;
        private static bool _windLooked;

        /// <summary>
        /// Storm Blade: a small whirl of wind flying flat, its particles left where they were made, so the
        /// turning ring draws its own spiral behind it. ESTIMATED: 16 m/s, 14 m.
        /// </summary>
        /// <summary>Storm Blade's ring, half its width.</summary>
        public const float WindRadius = 0.3f;

        public static void Wind(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimStormBladeShot", at, dir, 16f, 14f, 0.8f, strike);
            s._pierce = false;
            Whirl(s.transform, WindRadius);
            // Beast's Roar's strokes about it.
            s.Strokes(0.75f, 14f / 16f);
        }

        /// <summary>A turning ring of wind on a shot, half this wide, drawing its spiral behind it.</summary>
        private static void Whirl(Transform on, float radius)
        {
            if (!_windLooked && ZNetScene.instance != null)
            {
                _windLooked = true;
                _windPrefab = ZNetScene.instance.GetPrefab("fx_fallenfalkyrie_spin")?.transform.Find("Swirl Edge")?.gameObject;
            }
            if (_windPrefab == null)
            {
                return;
            }
            // The ring itself flies (its particles carried on at the shot's speed: in its own space they kept the
            // prefab's 7 m speeds); a fainter copy leaves its particles where they were made, so the turning ring
            // draws its spiral behind it.
            foreach (bool trail in new[] { false, true })
            {
                GameObject ring = Instantiate(_windPrefab, on, false);
                ring.name = trail ? "Spiral" : "Ring";
                foreach (Transform child in ring.transform)
                {
                    Destroy(child.gameObject);
                }
                // The prefab's ring (7 m round, flat as it lies on the ground for Spinning Slash), 0.8 m round, flat along the flight.
                // Centred on the shot: the prefab sits it off its own origin.
                ring.transform.localPosition = Vector3.zero;
                ring.transform.localRotation = Quaternion.identity;
                ring.transform.localScale = Vector3.one * (radius * 2f / 7f);
                foreach (ParticleSystem ps in ring.GetComponents<ParticleSystem>())
                {
                    ParticleSystem.MainModule main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    ParticleSystem.InheritVelocityModule inherit = ps.inheritVelocity;
                    inherit.enabled = !trail;
                    inherit.mode = ParticleSystemInheritVelocityMode.Current;
                    inherit.curveMultiplier = 1f;
                    main.loop = true;
                    main.startColor = trail ? new Color(0.92f, 0.95f, 1f, 0.4f) : new Color(0.95f, 0.97f, 1f, 0.6f);
                    // No burst as it starts: made before the shot first moves, it stayed there as a ring in front
                    // of the player. The trail copy emits by distance too, a longer wake behind.
                    ParticleSystem.EmissionModule emission = ps.emission;
                    emission.SetBursts(new ParticleSystem.Burst[0]);
                    if (emission.rateOverTimeMultiplier <= 0f)
                    {
                        emission.rateOverTimeMultiplier = 60f;
                    }
                    if (trail)
                    {
                        emission.rateOverDistanceMultiplier = 25f;
                        main.startLifetimeMultiplier *= 1.5f;
                    }
                    // What it emitted as it was made, at the prefab's 7 m, would hang there as a big faint ring.
                    ps.Clear(true);
                    ps.Play();
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            foreach (Transform pivot in _spinning)
            {
                pivot.localRotation = Quaternion.AngleAxis(_age * 900f, Vector3.right);
            }
            if (_gone > 0f)
            {
                // Ended: what it left (the wind's spiral, the wake) fades, then it goes.
                _gone -= dt;
                if (_gone <= 0f)
                {
                    Destroy(gameObject);
                }
                return;
            }
            if (_gravity > 0f)
            {
                // Lobbed: falling as it goes (its range is then its time, s).
                Vector3 v = _dir * _speed + Vector3.down * _gravity * dt;
                _speed = v.magnitude;
                _dir = v / Mathf.Max(1e-3f, _speed);
            }
            Vector3 from = transform.position, to = from + _dir * _speed * dt;
            if (_hugs > 0f)
            {
                // (Off an edge, it drops no faster than this.)
                to.y = Mathf.MoveTowards(from.y, Combat.GroundAt(to + Vector3.up).y + _hugs, _speed * dt * 1.5f);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to - from), 12f * dt);
            }
            // (Lobbed: only as it comes down.)
            if (_strike != null && !(_gravity > 0f && _dir.y > 0f))
            {
                int n = _tall > 0f
                    ? Physics.OverlapBoxNonAlloc((from + to) * 0.5f, new Vector3(_radius, _tall, (to - from).magnitude * 0.5f + _radius), Overlap,
                                                 Quaternion.LookRotation(_dir), Targets, QueryTriggerInteraction.Ignore)
                    : Physics.OverlapCapsuleNonAlloc(from, to, _radius, Overlap, Targets, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    GameObject go = Projectile.FindHitObject(Overlap[i]);
                    if (go != null && go != VPlayer.m_localPlayer?.gameObject && !_struck.Contains(go) && go.GetComponent<Character>() != null)
                    {
                        _struck.Add(go);
                        _strike(Overlap[i], to);
                        if (!_pierce)
                        {
                            _range = 0f;
                            break;
                        }
                    }
                }
            }
            _range -= _gravity > 0f ? dt : _speed * dt;
            // (Not in its first 0.1 s: it starts by the player's own body and gear.)
            RaycastHit wall = default;
            bool blocked = _age > 0.1f && Physics.Linecast(from, to, out wall, Solid, QueryTriggerInteraction.Ignore);
            transform.position = blocked ? wall.point : to;
            _ribbon?.Add(transform.position - _ribbonAxis * _ribbonHalf, transform.position + _ribbonAxis * _ribbonHalf);
            if (_range <= 0f || blocked)
            {
                _onEnd?.Invoke(transform.position);
                // Long enough for what's in the air to fade out by itself (the wind's motes live over a second).
                _gone = 1f;
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    _gone = Mathf.Max(_gone, ps.main.startLifetime.constantMax * ps.main.startLifetimeMultiplier + 0.2f);
                }
                // (A prefab's look may keep a particle alive for ever: the lava rock's glow hung in the air.)
                _gone = Mathf.Min(_gone, 3f);
                _ribbon?.DieAfter(_ribbon.Life);
                foreach (Renderer r in GetComponentsInChildren<Renderer>())
                {
                    if (!(r is ParticleSystemRenderer))
                    {
                        r.enabled = false;
                    }
                }
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                foreach (Light l in GetComponentsInChildren<Light>())
                {
                    l.enabled = false;
                }
            }
        }
    }

    /// <summary>A burst of particles (and its light) that emits a moment, its light fading, then goes.</summary>
    public class Flare : MonoBehaviour
    {
        private ParticleSystem _ps;
        private Light _light;
        private float _start, _emit, _life, _bright;

        public static void Make(ParticleSystem ps, Light light, float emit, float life)
        {
            Flare f = ps.gameObject.AddComponent<Flare>();
            f._ps = ps;
            f._light = light;
            f._start = Time.time;
            f._emit = emit;
            f._life = life;
            f._bright = light != null ? light.intensity : 0f;
        }

        private void Update()
        {
            float t = Time.time - _start;
            if (t >= _emit && _ps.isEmitting)
            {
                _ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_light != null)
            {
                _light.intensity = _bright * Mathf.Clamp01(1f - (t - _emit) / Mathf.Max(0.1f, _life - _emit));
            }
            if (t >= _life)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// A whirl of fire, black flame or frost swept wide round a point: flames (or fog) from the ground up, long streaks and strokes of light
    /// sweeping round with them, embers climbing off it. On a body it goes with it; else it stays, its top rising if it rises (the slam's).
    /// </summary>
    public class Tornado : MonoBehaviour
    {
        /// <summary>What one is made of.</summary>
        public class Look
        {
            /// <summary>Its streaks, low to high, its embers and its light.</summary>
            public Color[] Streaks;
            public Color Embers, Light;
            public float Bright;
            /// <summary>Flames: their own colours, or half black and half white; none: fog of this colour, ice flying in it.</summary>
            public bool Black;
            public Color? Fog;
            /// <summary>Curved strokes of light thrown round it (none: clear).</summary>
            public Color Strokes;
        }

        /// <summary>Moon-and-Fire Stance's true fire, Black Flame Tornado's black flame and white light, Zamor's ice storm.</summary>
        public static readonly Look Fire = new Look
        {
            Streaks = new[] { new Color(1f, 0.32f, 0.06f, 0.85f), new Color(1f, 0.6f, 0.16f, 0.9f), new Color(1f, 0.45f, 0.1f, 0.9f) },
            Embers = new Color(1f, 0.6f, 0.15f, 1f), Light = new Color(1f, 0.5f, 0.15f), Bright = 2.5f,
        }, Black = new Look
        {
            Black = true, Streaks = new[] { new Color(1f, 1f, 1f, 0.8f), new Color(0.9f, 0.9f, 0.95f, 0.85f), new Color(1f, 1f, 1f, 0.8f) },
            Embers = Color.white, Light = new Color(1f, 0.97f, 0.93f), Bright = 1.8f, Strokes = new Color(2f, 2f, 2.05f, 0.95f),
        }, Frost = new Look
        {
            Fog = new Color(0.66f, 0.8f, 1f, 0.28f), Streaks = new[] { new Color(0.75f, 0.88f, 1f, 0.5f), new Color(0.65f, 0.82f, 1f, 0.5f), new Color(0.85f, 0.94f, 1f, 0.45f) },
            Embers = new Color(0.9f, 0.96f, 1f, 1f), Light = new Color(0.6f, 0.8f, 1f), Bright = 2.2f, Strokes = new Color(1.1f, 1.5f, 2f, 0.7f),
        };

        private Transform _follow, _round;
        private float _end;
        private Light _light;
        private bool _ending, _rises;
        private float _ahead, _radius, _tall, _stroke;
        private Color _strokes;
        private float _born;
        private ParticleSystem[] _systems;
        private float[] _speeds, _rates;
        /// <summary>The column: this tall (about), its top rising this fast when it does; its strokes thrown this often. ESTIMATED.</summary>
        private const float Height = 5f, RiseSpeed = 1.5f, StrokesEvery = 0.2f;

        /// <summary>ahead: this far in front of the body it goes with; tall: times the others' height.</summary>
        public static void Make(Vector3 at, Transform follow, Look look, float radius, float life, float ahead = 0f, float tall = 1f, bool rises = false)
        {
            var go = new GameObject("EldenheimTornado");
            go.transform.position = at;
            Tornado t = go.AddComponent<Tornado>();
            t._follow = follow;
            t._end = Time.time + life;
            t._rises = rises;
            t._ahead = ahead;
            t._radius = radius;
            t._tall = tall;
            t._strokes = look.Strokes;
            t._round = new GameObject("Strokes").transform;
            t._round.SetParent(go.transform, false);
            t._round.localRotation = Quaternion.LookRotation(Vector3.up);
            foreach ((float wide, float rate, float high, float size, float last) in new[] { (1.15f, 60f, 0.1f, 1.7f, 0.45f), (1f, 70f, 0.3f, 1.7f, 0.5f), (0.9f, 70f, 0.55f, 1.6f, 0.55f), (0.75f, 60f, 0.8f, 1.5f, 0.55f) })
            {
                if (look.Fog.HasValue)
                {
                    // Low, thick and slow, thinner the higher.
                    Color fog = look.Fog.Value;
                    fog.a *= 1.2f - high;
                    Turn(Column(SkillFx.Particles(go.transform, "Fog", fog, 1.7f, 1f, 0f, false), radius * wide * 0.9f, 26f, high * 0.45f * tall), -3.6f);
                    continue;
                }
                ParticleSystem fire = SkillFx.TorchFire("Fire");
                if (fire == null)
                {
                    break;
                }
                if (look.Black)
                {
                    SkillFx.Whiten(fire.gameObject);
                    SkillFx.HalfBlack(fire, 0.97f, 0.6f);
                }
                fire.transform.SetParent(go.transform, false);
                fire.transform.localPosition = Vector3.zero;
                ParticleSystem.MainModule main = fire.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(last * 0.7f, last);
                // (The black ones wisps, to see through between.)
                main.startSizeMultiplier *= look.Black ? size * 0.55f : size;
                // (The flames' own colours over their life kept: they are their shape.)
                ParticleSystem.ColorOverLifetimeModule own = fire.colorOverLifetime;
                bool had = own.enabled;
                ParticleSystem.MinMaxGradient colours = own.color;
                Column(fire, radius * wide, rate, high * tall);
                own.enabled = had;
                own.color = colours;
                Round(fire, look.Black ? 3.2f : 2.2f, 0.06f);
                fire.Play(true);
            }
            // Long streaks swept round with it.
            foreach ((float wide, float high, Color colour) in new[] { (1.2f, 0.12f, look.Streaks[0]), (1f, 0.4f, look.Streaks[1]), (0.85f, 0.75f, look.Streaks[2]) })
            {
                Round(Column(SkillFx.Particles(go.transform, "Streaks", colour, look.Black ? 0.06f : 0.1f, 0.4f, 0f, false), radius * wide, look.Black ? 24f : 40f, high * tall), look.Black ? 5f : 3f, 0.14f);
            }
            ParticleSystem embers = Column(SkillFx.Particles(go.transform, "Embers", look.Embers, 0.07f, 1.1f, 0f, false), radius, 60f, 0.9f * tall);
            Turn(embers, -5f);
            ParticleSystem.SizeOverLifetimeModule shrink = embers.sizeOverLifetime;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            if (look.Fog.HasValue)
            {
                ParticleSystem ice = Column(SkillFx.Particles(go.transform, "Ice", new Color(0.85f, 0.94f, 1f, 0.95f), 0.1f, 0.9f, 0f, false), radius, 16f, 0.5f * tall);
                Turn(ice, -6f);
                SkillFx.Splinters(ice, 0.12f, 0.45f);
            }
            t._light = new GameObject("Light").AddComponent<Light>();
            t._light.transform.SetParent(go.transform, false);
            t._light.transform.localPosition = Vector3.up * 1.5f;
            t._light.type = LightType.Point;
            t._light.color = look.Light;
            t._light.range = radius * 4f;
            t._light.intensity = look.Bright;
        }

        /// <summary>Swept round the player's left (counterclockwise from above), drawn out along the way.</summary>
        private static void Round(ParticleSystem ps, float length, float velocity)
        {
            Turn(ps, -7.5f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = length;
            r.velocityScale = velocity;
        }

        private static void Turn(ParticleSystem ps, float speed)
        {
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.orbitalZ = speed;
        }

        /// <summary>
        /// Rising from a ring this wide in a widening cone (the column, Height tall), turning about it fast: a swirl. Faster
        /// than its lifetime's climb would make it, so the particles reach the top.
        /// </summary>
        private static ParticleSystem Column(ParticleSystem ps, float radius, float rate, float speedScale)
        {
            ParticleSystem.MainModule main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 4000;
            float life = main.startLifetime.constantMax;
            // (At Height / life they reached only half way: the swirl takes from the climb.)
            main.startSpeed = new ParticleSystem.MinMaxCurve(Height / life * 1.2f * speedScale, Height / life * 1.6f * speedScale);
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            // The cone's axis (the system's own z) straight up; the swirl about it. (Turned by the shape alone, it emitted sideways.)
            ps.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            shape.rotation = Vector3.zero;
            // As wide as it strikes at the ground (Combat's radius), widening a little as it climbs.
            shape.radius = radius * 0.9f;
            shape.radiusThickness = 0.3f;
            shape.angle = 8f;
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = v.y = v.z = 0f;
            v.orbitalX = 0f;
            v.orbitalY = 0f;
            // A tight twist.
            v.orbitalZ = 7.5f;
            v.radial = 0f;
            // Fading in gently (a quick fade-in popped) and out from two thirds up, growing as they climb.
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 2f));
            ParticleSystem.EmissionModule e = ps.emission;
            e.enabled = true;
            e.rateOverTime = rate * Mathf.Max(1f, radius);
            e.rateOverDistance = 0f;
            // (Drawn oldest first, not by distance: sorted afresh each frame as they whirled round, they swapped places and the
            // column flickered.)
            ps.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.OldestInFront;
            ps.Play();
            return ps;
        }

        private void Update()
        {
            if (_follow != null)
            {
                transform.position = Combat.GroundAt(_follow.position + _follow.forward * _ahead + Vector3.up);
            }
            else if (_rises && !_ending)
            {
                // The slam's stays on the ground, its top rising: each puff thrown faster (and more of them) as it goes on.
                if (_systems == null)
                {
                    _born = Time.time;
                    _systems = GetComponentsInChildren<ParticleSystem>();
                    _speeds = _systems.Select(s => s.main.startSpeedMultiplier).ToArray();
                    _rates = _systems.Select(s => s.emission.rateOverTimeMultiplier).ToArray();
                }
                float tall = 1f + RiseSpeed * (Time.time - _born) / Height;
                for (int i = 0; i < _systems.Length; i++)
                {
                    ParticleSystem.MainModule main = _systems[i].main;
                    main.startSpeedMultiplier = _speeds[i] * tall;
                    ParticleSystem.EmissionModule e = _systems[i].emission;
                    e.rateOverTimeMultiplier = _rates[i] * Mathf.Sqrt(tall);
                }
            }
            if (!_ending && _strokes.a > 0f && Time.time >= _stroke)
            {
                _stroke = Time.time + StrokesEvery;
                WindShell.Ring(_round, Vector3.forward * (Random.Range(0.15f, 2.2f) * _tall), _radius * Random.Range(0.95f, 1.3f), _strokes, 9, 0.5f, Random.Range(-620f, -820f));
            }
            if (!_ending && Time.time >= _end)
            {
                _ending = true;
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                Destroy(gameObject, 1.6f);
            }
            if (_ending && _light != null)
            {
                _light.intensity = Mathf.MoveTowards(_light.intensity, 0f, Time.deltaTime * 2f);
            }
        }
    }

    /// <summary>One of Hoarfrost Stomp's crystals: Moder's ice breaking up out of the ground after a moment, then sinking back.</summary>
    public class IceCrystal : MonoBehaviour
    {
        private float _start, _scale;
        private const float Rise = SkillFx.IceRise, Stay = 1.4f, Sink = 0.5f;

        public static void Make(Vector3 at, float delay, float scale, bool burst)
        {
            // (Its "Capsule", a plain white cylinder: the blocker's collider drawn.)
            GameObject ice = SkillFx.Solid("IceBlocker", at, "Capsule");
            if (ice == null)
            {
                return;
            }
            ice.name = "EldenheimIce";
            ice.transform.rotation = Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
            ice.transform.localScale = Vector3.zero;
            // (Seen in play: the white capsule still drawn. Any untextured mesh off, wherever it sits.)
            foreach (MeshRenderer r in ice.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "Capsule" || r.sharedMaterial == null || r.sharedMaterial.name.StartsWith("Default-Material"))
                {
                    r.enabled = false;
                }
            }
            IceCrystal c = ice.AddComponent<IceCrystal>();
            c._start = Time.time + delay;
            c._scale = scale;
            c._burst = burst;
            // Its light (a world range: it doesn't shrink with the crystal) scaled to it, fading as it grows and sinks.
            c._lights = ice.GetComponentsInChildren<Light>(true);
            c._lit = new float[c._lights.Length];
            for (int i = 0; i < c._lights.Length; i++)
            {
                c._lit[i] = c._lights[i].intensity;
                c._lights[i].range *= scale;
                c._lights[i].intensity = 0f;
            }
        }

        private bool _burst;
        private Light[] _lights;
        private float[] _lit;

        private void Update()
        {
            float t = Time.time - _start;
            if (_burst && t >= 0f)
            {
                _burst = false;
                // (An ice shard's small burst: Moder's own, even at half size, hid the whole fan in cloud. Its white smoke column left
                // out: it stood among the crystals like a cylinder.)
                GameObject shards = SkillFx.Copy("fx_iceshard_hit", transform.position, false, null, "smoke");
                if (shards != null)
                {
                    // (Its scripts stripped, it stood lit for Copy's 10 s: gone with the crystal, its light fading with it.)
                    Destroy(shards, Rise + Stay + Sink);
                    Light[] more = shards.GetComponentsInChildren<Light>(true);
                    _lit = _lit.Concat(more.Select(l => l.intensity)).ToArray();
                    _lights = _lights.Concat(more).ToArray();
                }
            }
            float grown = t < 0f ? 0f : t < Rise ? t / Rise : t < Rise + Stay ? 1f : 1f - (t - Rise - Stay) / Sink;
            transform.localScale = Vector3.one * (_scale * Mathf.Clamp01(grown));
            for (int i = 0; i < _lights.Length; i++)
            {
                if (_lights[i] != null)
                {
                    _lights[i].intensity = _lit[i] * Mathf.Clamp01(grown);
                }
            }
            if (t >= Rise + Stay + Sink)
            {
                Destroy(gameObject);
            }
        }
    }
}
