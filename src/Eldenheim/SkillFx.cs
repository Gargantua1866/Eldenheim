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
    public class SkillFx
    {
        private readonly Transform _body;
        private readonly GameObject _visual;
        private ActionId _act;
        private float _f = -1f;
        private bool _acting;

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
        };

        /// <summary>
        /// Each frame, after the sim ticked. shoot makes strikes for the owner (null for others); boost is the
        /// owner's pending damage boost (null for others: then from the sim, a buff's part till the next attack);
        /// aim the way the owner looks (shots go up or down with it; null: level).
        /// </summary>
        public void Update(SimPlayer p, Combat.Blade right, Combat.Blade left, bool local,
                           System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot, float? boost, Vector3? aim)
        {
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
            string skill = acting ? SkillOf(p.Act.Id) : null;
            bool full = acting && SimPlayer.FullSkill(p.Act.Id);
            if (fresh && full && skill == "Stamp" && p.Act.Id.Kind == AttackKind.Skill1)
            {
                _braceFrom = Time.time + (BraceFrom - f) / 30f;
                _braceTo = Time.time + (BraceTo - f) / 30f;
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
                // Lightning Slash: as the blade is raised (its first sound), a bolt out of the sky onto its tip.
                if (skill == "Lightning Slash" && p.Act.Id.Kind == AttackKind.Skill1 && from < RaiseBolt && f >= RaiseBolt && right != null && right.Valid)
                {
                    SkyBolt(right.B);
                }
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
                    if (s.Skill == skill && s.Part == p.Act.Id.Kind && from < s.Frame && f >= s.Frame)
                    {
                        ErSounds.PlayEffect(who, s.Id, 0f, s.Keep);
                    }
                }
            }
            Smoke(bracing);
            float glow = GlowStrength(p, skill, full, fresh, boost);
            // Fire and lightning wear Dyrnwyn's flames and Himminafl's sparks (CoatFx); the others glow in their colour.
            // The coat is the coated item's: on whichever blade holds it (both hands' for a pair).
            bool worn = _coatRight.Show(right != null && (right.Item == CoatItem || CoatItem == null) ? Coat : Combat.Element.None, right);
            _coatLeft.Show(left != null && left.Item != null && left.Item == CoatItem && left.Instance != right?.Instance ? Coat : Combat.Element.None, left);
            bool purple = Time.time < _purpleUntil, coated = !purple && glow <= 0f && Coat != Combat.Element.None && !worn;
            // (A coat's glow faint: at the buffs' strength the poison's green bloomed into a cloud round the blade.)
            Color coatTint = Combat.ElementColour(Coat);
            Glow(purple ? 1f : coated ? 0.15f : glow, right, left,
                 purple ? PurpleGlow : coated ? new Color(coatTint.r * 0.5f, coatTint.g * 0.5f, coatTint.b * 0.5f, 0.45f) : WhiteGlow);
            Phantom(p, skill, full, f, from, right, shoot);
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
            BloodBlade(1, cutting && left != null && left.Valid && left.Item != null && left.Item == right?.Item && left.Instance != right.Instance, left);
            bool flaming = false;
            if (full && skill == "Flaming Strike" && p.Act.Id.Kind == AttackKind.Skill1)
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                int blast = System.Array.FindIndex(hits, h => h.Throw == 3);
                float at = blast >= 0 ? hits[blast].From : 18f;
                flaming = f >= at - FlameBefore && f <= at + FlameAfter;
            }
            FlameHand(flaming);
            // Vacuum Slice: white motes gathering along the blade from its charge's sound until the crescent flies.
            float charge = -1f;
            if (full && skill == "Vacuum Slice" && p.Act.Id.Kind == AttackKind.Skill1)
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                float fire = hits.Length > 0 ? hits[0].From : 45f;
                charge = f >= VacuumChargeFrom && f < fire ? Mathf.InverseLerp(VacuumChargeFrom, fire, f) : -1f;
            }
            VacuumCharge(charge, right);
        }

        /// <summary>Vacuum Slice's charge sound's frame (440561).</summary>
        private const float VacuumChargeFrom = 16f;
        private ParticleSystem _vacuum;

        /// <summary>The crescent's wake's motes (Shot.Crescent's), more and larger as the charge builds (0 to 1; below 0: none).</summary>
        private void VacuumCharge(float k, Combat.Blade b)
        {
            if (k < 0f || b == null || !b.Valid)
            {
                return;
            }
            if (_vacuum == null)
            {
                _vacuum = Particles(null, "EldenheimVacuumCharge", new Color(1f, 1f, 1f, 0.8f), 0.05f, 0.3f, 0.1f);
                ParticleSystem.MainModule main = _vacuum.main;
                main.maxParticles = 1500;
            }
            var emit = new ParticleSystem.EmitParams();
            int n = Mathf.RoundToInt(Mathf.Lerp(3f, 22f, k));
            for (int i = 0; i < n; i++)
            {
                emit.position = Vector3.Lerp(b.A, b.B, Random.value) + Random.insideUnitSphere * 0.04f;
                emit.velocity = Random.insideUnitSphere * 0.35f;
                emit.startSize = Random.Range(0.03f, 0.05f) * (1f + k);
                emit.startLifetime = Random.Range(0.2f, 0.35f);
                _vacuum.Emit(emit, 1);
            }
        }

        /// <summary>Flaming Strike's fire leaves the left hand this many frames before its blast's frame and stops this many after.</summary>
        private const float FlameBefore = 8f, FlameAfter = 12f;
        private ParticleSystem _flame;
        private Light _flameLight;

        /// <summary>
        /// Flaming Strike's first part: fire pouring forward out of the left palm (Dyrnwyn's torch fire, its own flames,
        /// thrown on), left behind in the air as the hand sweeps across, right to left.
        /// </summary>
        private void FlameHand(bool on)
        {
            if (_flame == null)
            {
                if (!on || _leftAttach == null)
                {
                    return;
                }
                Transform torch = ObjectDB.instance?.GetItemPrefab("SwordDyrnwyn")?.transform.Find("attach/Burny vfx/fx_Torch_Basic");
                if (torch == null)
                {
                    Plugin.Report("skill fx: no Dyrnwyn torch fire");
                    _leftAttach = null;
                    return;
                }
                GameObject copy = Object.Instantiate(torch.gameObject);
                copy.name = "EldenheimFlameHand";
                foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
                {
                    t.gameObject.SetActive(true);
                }
                _flame = copy.GetComponent<ParticleSystem>();
                ParticleSystem.MainModule main = _flame.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                // Out about half a metre, fanning (it was thrown 2-5 m): left in the air as the hand sweeps, an arc of fire.
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
                main.startSizeMultiplier *= 2f;
                main.maxParticles = 2000;
                main.gravityModifier = -0.15f;
                ParticleSystem.ShapeModule shape = _flame.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 30f;
                shape.radius = 0.08f;
                shape.scale = Vector3.one;
                ParticleSystem.EmissionModule e = _flame.emission;
                e.rateOverTime = 260f;
                e.rateOverDistance = 0f;
                ParticleSystem.SizeOverLifetimeModule size = _flame.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
                _flameLight = new GameObject("Light").AddComponent<Light>();
                _flameLight.transform.SetParent(copy.transform, false);
                _flameLight.transform.localPosition = Vector3.forward * 0.5f;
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
            if (on && !_flame.isPlaying)
            {
                _flame.Play(true);
            }
            _flameLight.intensity = Mathf.MoveTowards(_flameLight.intensity, on ? 3f : 0f, Time.deltaTime * 12f);
        }

        private int _bulletsShown;
        /// <summary>Lightning Slash's raised blade is struck at this frame (its first sound's).</summary>
        private const float RaiseBolt = 25f;

        /// <summary>The Frost Blob's burst's lingering fog ("ooz (1)") without its splash, thicker.</summary>
        private static void FrostFog(Vector3 at)
        {
            GameObject fog = Spray.Stripped("vfx_blob_frost_attack");
            if (fog == null)
            {
                return;
            }
            fog.name = "EldenheimFrostFog";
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
                ParticleSystem.MainModule m = ps.main;
                m.maxParticles = Mathf.Max(m.maxParticles, 1) * 3;
                Color c = m.startColor.color;
                m.startColor = new Color(c.r, c.g, c.b, Mathf.Min(1f, c.a * 1.3f));
            }
            fog.SetActive(true);
            Object.Destroy(fog, 6f);
        }

        /// <summary>
        /// Himminafl's bolts (its burst's "lightning": a cone of upright bolts, 2.6 m round its origin) as one, straight
        /// up out of its origin: its own spread them round, two bolts off to the sides of the blade.
        /// </summary>
        private static void OneBolt(GameObject burst)
        {
            // Its light a flash (Himminafl's stays lit a long while after the bolt).
            LightFade.On(burst, 0.3f);
            // Its smoke ring (poff_ring) sits 1.2 m up in the prefab: on the ground here.
            Transform ring = burst != null ? burst.transform.Find("poff_ring") : null;
            if (ring != null)
            {
                ring.localPosition = new Vector3(0f, 0.1f, 0f);
            }
            Transform arcs = burst != null ? burst.transform.Find("lightning") : null;
            if (arcs == null || !(arcs.GetComponent<ParticleSystem>() is ParticleSystem ps))
            {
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
            if (bursts.Length > 0)
            {
                // At once (its own start waits half a second: it struck after the blade).
                bursts[0].count = 1;
                bursts[0].time = 0f;
                e.SetBursts(new[] { bursts[0] });
            }
            main.startDelay = 0f;
        }

        /// <summary>
        /// A bolt onto a point in the air (the raised blade's tip): Himminafl's own bolt (OneBolt) with its light and
        /// crackle, without its ground dust and rings (the point is in the air), its blast stripped.
        /// </summary>
        private static void SkyBolt(Vector3 at)
        {
            GameObject bolt = Visual("fx_himminafl_aoe", at, "lightning", "Point light (1)", "sfx_shockwave (1)");
            OneBolt(bolt);
            Plugin.Trace($"skill fx: sky bolt at {at:F1} ({(bolt != null ? bolt.GetComponentsInChildren<ParticleSystem>().Length + " particle systems" : "none")})");
            if (bolt != null)
            {
                Object.Destroy(bolt, 6f);
            }
        }

        /// <summary>
        /// A prefab copied for its look and sound alone: made under an inactive holder, everything but particles, lights and
        /// sounds stripped (no blasts, projectiles or networking wake), only the named children kept (all, for none).
        /// </summary>
        public static GameObject Visual(string prefabName, Vector3 at, params string[] keep)
        {
            GameObject prefab = ZNetScene.instance?.GetPrefab(prefabName);
            if (prefab == null)
            {
                Plugin.Report("skill fx: no " + prefabName);
                return null;
            }
            var holder = new GameObject("EldenheimVisualHolder");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, holder.transform, false);
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is ParticleSystem || c is ParticleSystemRenderer || c is Light || c is AudioSource || c is ZSFX)
                {
                    continue;
                }
                Object.DestroyImmediate(c);
            }
            if (keep.Length > 0)
            {
                foreach (Transform t in copy.transform)
                {
                    t.gameObject.SetActive(System.Array.IndexOf(keep, t.name) >= 0);
                }
            }
            copy.transform.SetParent(null, false);
            Object.Destroy(holder);
            copy.name = "EldenheimVisual";
            copy.transform.position = at;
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
                _bloodSlash[hand].Alpha = 0.85f;
                _bloodSlash[hand].Tint(new Color(0.42f, 0f, 0.02f, 1f));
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
            switch (skill)
            {
                // The leaps (Lion's Claws, Giant Hunt): Valheim's heavy whooshes as they go.
                case "Lion's Claw":
                case "Savage Lion's Claw":
                    Sound(at, 2f, "sfx_fenring_jump_start", "sfx_battleaxe_swing_wosh");
                    break;
                case "Giant Hunt":
                    Sound(at, 2f, "sfx_frozenking_attackmelee_double_whoosh_lead", "sfx_battleaxe_swing_wosh");
                    break;
                // The stomp's own Elden Ring sounds (its brace's among them).
                case "Stamp" when id.Kind == AttackKind.Skill1:
                    ErSounds.PlayAll(_body.GetComponent<Character>(), "a607_040000", BraceTo + 10f);
                    break;
                case "Phantom Slash":
                    StartPhantom(id);
                    break;
            }
        }

        /// <summary>A hit window opening in a part paid in full.</summary>
        private void Window(SimPlayer p, string skill, Hit[] hits, int i, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot,
                            Combat.Blade right, Vector3? aim)
        {
            Vector3 at = _body.position + Vector3.up;
            Hit h = hits[i];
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
            Vector3 dir = Aimed(aim);
            Vector3 tip = Tip(right) + Vector3.up * RingLift;
            switch (skill)
            {
                case "Storm Blade":
                    // In front, the ring's top level with the head.
                    Shot.Wind(_body.position + Vector3.up * (1.75f - Shot.WindRadius) + _body.forward * 1f, dir, shoot?.Invoke(h, 1f));
                    break;
                case "Vacuum Slice":
                    Shot.Crescent(_body.position + Vector3.up * 1.1f + _body.forward * 0.6f, dir, shoot?.Invoke(h, 1f));
                    break;
                case "Waves of Darkness":
                    // Three waves round where the weapon went in, each wider, at ER's timing (Combat strikes them), each its own burst.
                    Character who = _body.GetComponent<Character>();
                    float[] delay = { 0f, 0.7f, 1.9f };
                    float[] radius = { 3f, 4.25f, 5.5f };
                    int[] sound = { 440631, 440632, 440633 };
                    for (int w = 0; w < 3; w++)
                    {
                        GroundRing.Make(tip, radius[w], Purple, delay[w], 0.9f, false, motes: true);
                        ErSounds.PlayEffect(who, sound[w], delay[w], 3f, tip);
                    }
                    break;
                case "Poisonous Mist":
                case "Chilling Mist":
                {
                    // The cloud sits where it was made, in front of the weapon (Combat.Clouds poisons or chills whoever is in it).
                    // (From the grip at chest height: the tip is raised high at this frame, so the spray started over the head.)
                    Vector3 grip = right != null && right.Valid ? right.A : _body.position + _body.forward * 0.5f;
                    Vector3 from = new Vector3(grip.x, _body.position.y + 1.3f, grip.z) + _body.forward * 0.4f;
                    Vector3 cloud = Combat.MistCentre(_body);
                    if (skill == "Poisonous Mist")
                    {
                        // The Greydwarf Shaman's poison cloud, thrown out of the weapon and billowing where it stops, as the Shaman's
                        // does where it lands; twice as thick. Its sound.
                        // Half as wide as the Shaman's, lingering its 6 s.
                        cloud = Combat.MistCentre(_body, true);
                        Spray.Make("shaman_attack_aoe", from, cloud, 0.2f, Combat.PoisonLast - 1.5f, 2.5f, 0.5f);
                        Fx(from, "sfx_greydwarf_shaman_attack");
                    }
                    else
                    {
                        // The Frost Blob's burst once, then its cold fog (alone, thicker) again each second the cloud lasts.
                        Vector3 ground = Combat.GroundAt(cloud);
                        Fx(ground, "vfx_blob_frost_attack");
                        Repeat.Make(FrostFog, ground, 1f, Combat.MistPulses);
                    }
                    break;
                }
                case "Lightning Slash":
                {
                    // Himminafl's burst of lightning where the blade's tip meets the ground (its sound with it), its arcs one
                    // bolt, straight up from the tip (its own spread them over 2.6 m: two bolts, off to the sides).
                    GameObject burst = Fx(Combat.LightningAt(_body, right), "fx_himminafl_aoe");
                    Plugin.Trace($"skill fx: lightning strike at {Combat.LightningAt(_body, right):F1} (frame {p.Act.F:0.0}, {(burst != null ? "made" : "none")})");
                    OneBolt(burst);
                    break;
                }
                case "Palm Blast":
                    // A golden shockwave a metre past the right palm: the charged one as wide as its blast reaches,
                    // the quick one smaller.
                    bool charged = p.Act.Id.Kind == AttackKind.SkillHeavy || p.Act.Id.Kind == AttackKind.SkillHeavyWeak;
                    Vector3 palm = right != null && right.Valid ? right.B : _body.position + Vector3.up * 1.2f + _body.forward * 0.3f;
                    Shockwave.Make(palm + _body.forward * (charged ? 1.2f : 0.8f), charged ? 1.8f : 1f, new Color(2.8f, 2f, 0.6f, 0.3f), _body.forward);
                    break;
            }
        }

        private readonly CoatLook _coatRight = new CoatLook(), _coatLeft = new CoatLook();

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
            private GameObject _fx, _glow, _on;
            private Combat.Element _shown;

            /// <summary>Shows (or ends) the coat on the blade's weapon; true while one is worn.</summary>
            public bool Show(Combat.Element coat, Combat.Blade b)
            {
                bool wanted = coat != Combat.Element.None && b != null && b.Valid && b.Instance != null;
                if ((_fx != null || _glow != null) && (!wanted || coat != _shown || _on != b.Instance))
                {
                    Clear();
                }
                if (!wanted)
                {
                    return false;
                }
                Transform item = b.Instance.transform;
                if (_fx == null)
                {
                    _shown = coat;
                    _on = b.Instance;
                    _fx = new GameObject("EldenheimCoat");
                    _fx.transform.SetParent(item, false);
                    _glow = Glow(item, Combat.ElementColour(coat));
                    GameObject source = coat == Combat.Element.Fire || coat == Combat.Element.Lightning
                        ? ObjectDB.instance?.GetItemPrefab(coat == Combat.Element.Fire ? "SwordDyrnwyn" : "AtgeirHimminAfl") : null;
                    string[] parts = coat == Combat.Element.Fire ? new[] { "attach/Burny vfx", "attach/Point Light" }
                        : coat == Combat.Element.Lightning ? new[] { "attach/equiped/Lighting", "attach/equiped/Lighting (1)", "attach/equiped/Sparcs", "attach/Point light" }
                        : new string[0];
                    if (coat == Combat.Element.Poison && Spray.Stripped("shaman_attack_aoe") is GameObject mist)
                    {
                        // The Shaman's poison cloud's own puffs, small, rising off the blade (its light kept, dim).
                        mist.name = "Poison vfx";
                        mist.transform.SetParent(_fx.transform, false);
                        foreach (ParticleSystem ps in mist.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            ParticleSystem.MainModule m = ps.main;
                            m.simulationSpace = ParticleSystemSimulationSpace.World;
                            m.startSizeMultiplier *= ps.name == "flames_world" ? 0.2f : 0.6f;
                            m.startSpeedMultiplier *= 0.15f;
                            ParticleSystem.EmissionModule e = ps.emission;
                            e.rateOverTimeMultiplier *= ps.name == "flames_world" ? 0.5f : 1f;
                            ParticleSystem.ShapeModule shape = ps.shape;
                            shape.shapeType = ParticleSystemShapeType.Box;
                            shape.scale = new Vector3(0.04f, 0.04f, 1f);
                            shape.rotation = Vector3.zero;
                        }
                        foreach (Light light in mist.GetComponentsInChildren<Light>(true))
                        {
                            light.intensity *= 0.4f;
                            light.range = Mathf.Min(light.range, 2f);
                        }
                        mist.SetActive(true);
                    }
                    foreach (string path in parts)
                    {
                        Transform part = source != null ? source.transform.Find(path) : null;
                        if (part != null)
                        {
                            GameObject copy = Object.Instantiate(part.gameObject, _fx.transform, false);
                            copy.name = part.name;
                            if (coat == Combat.Element.Lightning)
                            {
                                foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    ParticleSystem.EmissionModule e = ps.emission;
                                    e.rateOverTimeMultiplier *= 4f;
                                    ParticleSystem.MainModule m = ps.main;
                                    m.maxParticles *= 4;
                                }
                            }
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
                        case "Burny vfx":
                        case "Sparcs":
                        case "Poison vfx":
                            t.localPosition = Vector3.zero;
                            t.localRotation = Quaternion.identity;
                            SetShapeLength(t.GetComponent<ParticleSystem>(), length);
                            foreach (ParticleSystem inner in t.GetComponentsInChildren<ParticleSystem>(true))
                            {
                                if (inner.transform != t && (inner.name == "fx_Torch_Basic" || t.name == "Poison vfx"))
                                {
                                    SetShapeLength(inner, length);
                                }
                            }
                            break;
                        case "Lighting":
                            t.localPosition = Vector3.forward * length * 0.5f;
                            break;
                        case "Lighting (1)":
                            t.localPosition = Vector3.forward * length * 0.3f;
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
                _fx = _glow = null;
            }

            /// <summary>
            /// The Forge of Potential's glow (an upgraded Frostner's "attach/UpgraderGlow"), on the weapon's largest mesh,
            /// its motes and light in this colour, three times as thick.
            /// </summary>
            private static GameObject Glow(Transform item, Color colour)
            {
                Transform source = ObjectDB.instance?.GetItemPrefab("SwordGold_FrostFire")?.transform.Find("attach/UpgraderGlow");
                MeshRenderer mesh = item.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => r.GetComponent<MeshFilter>()?.sharedMesh != null)
                    .OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault();
                if (source == null || mesh == null)
                {
                    return null;
                }
                GameObject glow = Object.Instantiate(source.gameObject, mesh.transform, false);
                glow.name = "EldenheimCoatGlow";
                glow.transform.localPosition = Vector3.zero;
                glow.transform.localRotation = Quaternion.identity;
                glow.transform.localScale = Vector3.one;
                float top = Mathf.Max(colour.r, colour.g, colour.b, 1e-3f);
                var tint = new Color(colour.r / top, colour.g / top, colour.b / top);
                foreach (ParticleSystem ps in glow.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.transform.localPosition = Vector3.zero;
                    ParticleSystem.ShapeModule shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.MeshRenderer;
                    shape.meshRenderer = mesh;
                    ParticleSystem.MainModule m = ps.main;
                    // (At the forge's own faintness, 0.3, it barely showed in daylight.)
                    m.startColor = new Color(tint.r, tint.g, tint.b, Mathf.Max(m.startColor.color.a * 2f, 0.6f));
                    m.maxParticles *= 3;
                    ParticleSystem.EmissionModule e = ps.emission;
                    e.rateOverTimeMultiplier *= 3f;
                }
                foreach (Light light in glow.GetComponentsInChildren<Light>(true))
                {
                    light.color = tint;
                }
                Plugin.Trace($"skill fx: coat glow on {mesh.name} ({mesh.GetComponent<MeshFilter>().sharedMesh.name}), {glow.GetComponentsInChildren<ParticleSystem>(true).Length} particle systems, active {glow.activeInHierarchy}");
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
        private Vector3 Tip(Combat.Blade right) => Combat.GroundAt(right != null && right.Valid ? right.B : _body.position + _body.forward * 1.5f);

        /// <summary>Gravitas' and Waves of Darkness' glow: violet, over 1 for the bloom.</summary>
        private static readonly Color Purple = new Color(0.8f, 0.3f, 1.25f, 0.85f);

        /// <summary>The body's forward, pitched as the owner looks (±45°); level for others.</summary>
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
        public static void Sound(Vector3 at, float maxSeconds, params string[] names)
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
                s.clip = sfx.m_audioClips[Random.Range(0, sfx.m_audioClips.Length)];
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

        /// <summary>The owner's locked-on target (the Controller's, each frame); null for none and for others' players.</summary>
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
        private float _phantomAt, _phantomF;
        private ActionId _phantomAct;
        private Quaternion[] _phantomLocal;
        private Ribbon _ribbon;
        private readonly HashSet<GameObject> _phantomStruck = new HashSet<GameObject>();
        private System.Func<Collider, Vector3, bool> _phantomStrike;
        private static readonly Collider[] Overlap = new Collider[64];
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
            _phantomPos = _phantomOrigin + _phantomRot * new Vector3(-side * _phantomTravel, 0f, forward * _phantomTravel + _phantomAhead);
            float alpha = Mathf.Clamp01((Time.time - _phantomAt) / 0.15f) * Mathf.Clamp01((def.Total - 8f - _phantomF) / 12f);
            _phantomMat.color = new Color(1.05f, 1.1f, 1.2f, 0.18f * alpha);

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
            _phantomMat = Unlit(new Color(1.8f, 1.9f, 2.1f, 0f), false);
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
            _phantomPos = _phantomOrigin + _phantomRot * Vector3.forward * _phantomAhead;
            _ribbon = new GameObject("EldenheimPhantomTrail").AddComponent<Ribbon>();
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
            LateUpdate();
        }

        private void EndPhantom()
        {
            if (_phantom != null)
            {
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
            if (_vacuum != null)
            {
                Object.Destroy(_vacuum.gameObject);
            }
            _coatRight.Clear();
            _coatLeft.Clear();
        }
    }

    /// <summary>A sound fading out over its last 0.3 s, gone at its end.</summary>
    /// <summary>An effect's lights dimmed to nothing over a moment (applied after the effect's own flicker sets them).</summary>
    public class LightFade : MonoBehaviour
    {
        private Light[] _lights;
        private float _start, _for;

        public static void On(GameObject go, float seconds)
        {
            if (go == null)
            {
                return;
            }
            LightFade f = go.AddComponent<LightFade>();
            f._lights = go.GetComponentsInChildren<Light>(true);
            f._start = Time.time;
            f._for = seconds;
        }

        private void LateUpdate()
        {
            float k = 1f - (Time.time - _start) / _for;
            foreach (Light l in _lights)
            {
                if (l != null)
                {
                    l.intensity *= Mathf.Clamp01(k);
                    l.enabled = k > 0f;
                }
            }
            if (k <= 0f)
            {
                enabled = false;
            }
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

        /// <summary>Its colour (HDR for the bloom).</summary>
        public void Tint(Color c) => _mat.color = c;

        private void LateUpdate()
        {
            _points.RemoveAll(q => Time.time - q.At > Life);
            if (Time.time > _dieAt)
            {
                Destroy(gameObject);
                Destroy(_mat);
                return;
            }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _mesh.Clear();
            if (_points.Count < 2)
            {
                return;
            }
            var v = new List<Vector3>();
            var col = new List<Color>();
            var tri = new List<int>();
            for (int i = 0; i < _points.Count; i++)
            {
                float a = 1f - (Time.time - _points[i].At) / Life;
                v.Add(_points[i].A);
                v.Add(_points[i].B);
                col.Add(new Color(1f, 1f, 1f, Even ? a * Alpha : 0f));
                col.Add(new Color(1f, 1f, 1f, a * Alpha));
                if (i > 0)
                {
                    int k = i * 2;
                    tri.AddRange(new[] { k - 2, k - 1, k, k - 1, k + 1, k });
                }
            }
            _mesh.SetVertices(v);
            _mesh.SetColors(col);
            _mesh.SetTriangles(tri, 0);
            _mesh.RecalculateBounds();
        }
    }

    /// <summary>
    /// A creature's spray copied for its look alone (the Greydwarf Shaman's poison): its prefab made under an inactive
    /// holder and stripped of everything but particles and lights (no projectile, area or networking wakes), then flown
    /// forward at its own 10 m/s for a moment and left to fade.
    /// </summary>
    public class Spray : MonoBehaviour
    {
        private const float Spread = 1.3f;
        private float _start, _flies, _emits;
        private Vector3 _from, _to;
        private bool _reported;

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
            var holder = new GameObject("EldenheimSprayHolder");
            holder.SetActive(false);
            GameObject copy = Instantiate(prefab, holder.transform, false);
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is ParticleSystem || c is ParticleSystemRenderer || c is Light)
                {
                    continue;
                }
                DestroyImmediate(c);
            }
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.gameObject.SetActive(true);
            }
            copy.SetActive(false);
            copy.transform.SetParent(null, false);
            Destroy(holder);
            return copy;
        }

        /// <summary>From at to "to" in "flies" seconds, then held there, emitting for "emits" seconds, "density" times as thick, "scale" as wide.</summary>
        public static void Make(string prefabName, Vector3 at, Vector3 to, float flies, float emits, float density, float scale = 1f)
        {
            GameObject copy = Stripped(prefabName);
            if (copy == null)
            {
                return;
            }
            copy.name = "EldenheimSpray";
            Vector3 dir = to - at;
            copy.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir.sqrMagnitude > 1e-4f ? dir : Vector3.forward));
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.EmissionModule e = ps.emission;
                e.rateOverTimeMultiplier *= density;
                ParticleSystem.MainModule m = ps.main;
                m.maxParticles = Mathf.CeilToInt(m.maxParticles * density);
                // Held still it would make one ball the size of a puff (the Shaman's spreads into a cloud as it flies its 7 m):
                // its puffs come from all through a cloud's width, and larger.
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = Spread * scale;
                m.startSizeMultiplier *= 1.5f * scale;
            }
            Spray s = copy.AddComponent<Spray>();
            s._start = Time.time;
            s._from = at;
            s._to = to;
            s._flies = Mathf.Max(0.01f, flies);
            s._emits = emits;
            copy.SetActive(true);
            Plugin.Trace($"spray: {prefabName} at {at:F1}, {copy.GetComponentsInChildren<ParticleSystem>().Length} particle systems");
        }

        private void Update()
        {
            float t = Time.time - _start;
            if (!_reported && t > 0.5f)
            {
                _reported = true;
                Plugin.Trace($"spray: at {transform.position:F1}, {GetComponentsInChildren<ParticleSystem>().Sum(ps => ps.particleCount)} particles, playing {GetComponentsInChildren<ParticleSystem>().Count(ps => ps.isPlaying)}");
            }
            // Then drifting on, slowly.
            transform.position = Vector3.Lerp(_from, _to, t / _flies) + (_to - _from).normalized * Mathf.Max(0f, t - _flies) * 0.5f;
            if (t > _emits + 3.5f)
            {
                Destroy(gameObject);
            }
            else if (t > _emits)
            {
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }
    }

    /// <summary>Something played at a place, then again every so often (the Chilling Mist's fog).</summary>
    public class Repeat : MonoBehaviour
    {
        private System.Action<Vector3> _play;
        private float _every, _next;
        private int _left;

        public static void Make(System.Action<Vector3> play, Vector3 at, float every, int times)
        {
            var go = new GameObject("EldenheimRepeat");
            go.transform.position = at;
            Repeat r = go.AddComponent<Repeat>();
            r._play = play;
            r._every = every;
            r._left = times;
            r._next = Time.time;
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
        /// facing: the ring's plane faces this way (default: flat on the ground).
        /// </summary>
        public static void Make(Vector3 at, float radius, Color color, float delay, float life, bool inward, bool motes = false, Vector3? facing = null)
        {
            var go = new GameObject("EldenheimGroundRing");
            go.transform.position = at + (facing.HasValue ? Vector3.zero : Vector3.up * 0.06f);
            if (facing.HasValue)
            {
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, facing.Value);
            }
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

    /// <summary>Palm Blast's blast: a glowing sphere swelling out to its radius in 0.3 s and fading, with a flash of light.</summary>
    public class Shockwave : MonoBehaviour
    {
        private const float Life = 0.45f;
        private float _start, _radius;
        private Material _mat;
        private Color _color;
        private Light _light;

        /// <summary>The sphere, a bright ring racing out across the blast's way (facing) past the sphere's edge, and a spray of sparks.</summary>
        public static void Make(Vector3 at, float radius, Color color, Vector3 facing)
        {
            GroundRing.Make(at, radius * 1.4f, new Color(color.r, color.g, color.b, 0.9f), 0f, 0.35f, false, facing: facing);
            var sparks = new GameObject("EldenheimShockwaveSparks");
            sparks.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing));
            ParticleSystem ps = SkillFx.Particles(sparks.transform, "Sparks", new Color(3f, 2.2f, 0.8f, 1f), 0.09f, 0.45f, 0f);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 3f, radius * 6f);
            main.gravityModifier = 0.4f;
            ParticleSystem.ShapeModule shape = ps.shape;
            // Mostly onward, the blast's way: a wide cone.
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.15f;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(radius * 25f)) });
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            ps.Play();
            Destroy(sparks, 1.5f);
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "EldenheimShockwave";
            go.transform.position = at;
            go.transform.localScale = Vector3.zero;
            Shockwave w = go.AddComponent<Shockwave>();
            w._start = Time.time;
            w._radius = radius;
            w._color = color;
            MeshRenderer r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = w._mat = SkillFx.Unlit(color, false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            w._light = new GameObject("Light").AddComponent<Light>();
            w._light.transform.SetParent(go.transform, false);
            w._light.type = LightType.Point;
            w._light.color = new Color(1f, 0.8f, 0.35f);
            w._light.range = radius * 3f;
        }

        private void Update()
        {
            float t = (Time.time - _start) / Life;
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mat);
                return;
            }
            // Out fast, easing; fading as it goes.
            float u = 1f - Mathf.Min(t / 0.65f, 1f);
            transform.localScale = Vector3.one * (_radius * 2f * (1f - u * u));
            float fade = 1f - t;
            _mat.color = new Color(_color.r, _color.g, _color.b, _color.a * fade * fade * fade);
            _light.intensity = 3f * fade;
        }
    }

    /// <summary>
    /// A skill's shot (Storm Blade's wind ring, Vacuum Slice's crescent): flies straight, through
    /// creatures, striking each once (the owner's only), and ends at its range or on solid ground.
    /// </summary>
    public class Shot : MonoBehaviour
    {
        private Vector3 _dir;
        private float _speed, _range, _radius, _gone;
        private System.Func<Collider, Vector3, bool> _strike;
        private readonly HashSet<GameObject> _struck = new HashSet<GameObject>();
        private static readonly Collider[] Overlap = new Collider[64];
        private static readonly int Solid = LayerMask.GetMask("terrain", "static_solid", "piece");
        // (Pieces too: a training dummy is a character on the piece layer.)
        private static readonly int Targets = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv", "piece");
        private ParticleSystem _wake;
        private float _age;
        /// <summary>Goes on through what it strikes (Vacuum Slice); else ends at the first (Storm Blade).</summary>
        private bool _pierce = true;
        /// <summary>Vacuum Slice's wake: a swing trail as tall as the crescent, its half-height this.</summary>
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
                GameObject ring = Instantiate(_windPrefab, s.transform, false);
                ring.name = trail ? "Spiral" : "Ring";
                foreach (Transform child in ring.transform)
                {
                    Destroy(child.gameObject);
                }
                // The prefab's ring (7 m round, flat as it lies on the ground for Spinning Slash), 0.8 m round, flat along the flight.
                // Centred on the shot: the prefab sits it off its own origin.
                ring.transform.localPosition = Vector3.zero;
                ring.transform.localRotation = Quaternion.identity;
                ring.transform.localScale = Vector3.one * (WindRadius * 2f / 7f);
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

        /// <summary>Vacuum Slice: a bright white crescent standing upright across the flight, leaving a thin wake. ESTIMATED: 32 m/s, 16 m.</summary>
        public static void Crescent(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike)
        {
            // Struck as tall as the crescent and only a little wider than its blade (as round as it is tall, it cut
            // a 2.6 m wide lane).
            Shot s = Make("EldenheimVacuumSliceShot", at, dir, 32f, 16f, 0.45f, strike);
            s._tall = 1f;
            var roll = new GameObject("Roll").transform;
            roll.SetParent(s.transform, false);
            // The crescent lies in its xz plane: rolled upright, and drawn 1.8x (2 m tip to tip).
            roll.localRotation = Quaternion.Euler(0f, 0f, 90f);
            roll.localScale = Vector3.one * 1.8f;
            var blade = new GameObject("Crescent");
            blade.transform.SetParent(roll, false);
            blade.AddComponent<MeshFilter>().sharedMesh = CrescentMesh();
            MeshRenderer r = blade.AddComponent<MeshRenderer>();
            r.sharedMaterial = SkillFx.Unlit(new Color(2.6f, 2.7f, 2.9f, 1f), false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._ribbon = new GameObject("EldenheimVacuumSliceTrail").AddComponent<Ribbon>();
            s._ribbon.Even = true;
            s._ribbon.Life = 0.22f;
            // Faint: the crescent itself stands out.
            s._ribbon.Alpha = 0.15f;
            s._ribbonHalf = 0.95f;
            s._wake = SkillFx.Particles(roll, "Wake", new Color(1f, 1f, 1f, 0.8f), 0.05f, 0.3f, 0.1f);
            ParticleSystem.ShapeModule shape = s._wake.shape;
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
            shape.radius = 0.5f;
            ParticleSystem.EmissionModule emission = s._wake.emission;
            emission.rateOverDistance = 18f;
            Light glow = new GameObject("Light").AddComponent<Light>();
            glow.transform.SetParent(s.transform, false);
            glow.type = LightType.Point;
            glow.range = 3f;
            glow.intensity = 1.5f;
        }

        private static Mesh _crescent;

        /// <summary>
        /// A crescent in the xz plane, bowed forward (+z): 1.1 m tip to tip, thickest (0.28 m) mid-way, and some
        /// depth across that plane (0.1 m mid-way, tapering to the tips): a slab, not a sheet seen edge-on.
        /// </summary>
        private static Mesh CrescentMesh()
        {
            if (_crescent != null)
            {
                return _crescent;
            }
            const int n = 24;
            var v = new List<Vector3>();
            var tri = new List<int>();
            // Four vertices a step: outer and inner edge, each above and below the plane.
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, a = Mathf.Lerp(-65f, 65f, t) * Mathf.Deg2Rad;
                float bulge = Mathf.Sin(t * Mathf.PI);
                float thick = 0.28f * bulge, depth = 0.05f / 0.6f * bulge;
                Vector3 outer = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a) - 0.7f);
                Vector3 inner = new Vector3(Mathf.Sin(a) * (1f - thick), 0f, (Mathf.Cos(a) - 0.7f) - thick);
                v.Add((outer + Vector3.up * depth) * 0.6f);
                v.Add((outer - Vector3.up * depth) * 0.6f);
                v.Add((inner + Vector3.up * depth) * 0.6f);
                v.Add((inner - Vector3.up * depth) * 0.6f);
                if (i > 0)
                {
                    int k = i * 4, j = k - 4;
                    // Top (outer-up, inner-up), bottom (outer-down, inner-down), outer and inner rims: each both ways round.
                    foreach ((int p, int q) in new[] { (0, 2), (1, 3), (0, 1), (2, 3) })
                    {
                        tri.AddRange(new[] { j + p, j + q, k + p, j + q, k + q, k + p });
                        tri.AddRange(new[] { j + p, k + p, j + q, j + q, k + p, k + q });
                    }
                }
            }
            _crescent = new Mesh { name = "EldenheimCrescent" };
            _crescent.SetVertices(v);
            _crescent.SetTriangles(tri, 0);
            _crescent.RecalculateBounds();
            return _crescent;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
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
            Vector3 from = transform.position, to = from + _dir * _speed * dt;
            if (_strike != null)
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
            _range -= _speed * dt;
            // (Not in its first 0.1 s: it starts by the player's own body and gear.)
            RaycastHit wall = default;
            bool blocked = _age > 0.1f && Physics.Linecast(from, to, out wall, Solid, QueryTriggerInteraction.Ignore);
            transform.position = blocked ? wall.point : to;
            _ribbon?.Add(transform.position - Vector3.up * _ribbonHalf, transform.position + Vector3.up * _ribbonHalf);
            if (_range <= 0f || blocked)
            {
                // Long enough for what's in the air to fade out by itself (the wind's motes live over a second).
                _gone = 1f;
                foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>())
                {
                    _gone = Mathf.Max(_gone, ps.main.startLifetime.constantMax * ps.main.startLifetimeMultiplier + 0.2f);
                }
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
}
