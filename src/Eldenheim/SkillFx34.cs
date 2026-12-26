using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;

namespace Eldenheim
{
    /// <summary>
    /// The looks added to round 33's skills after its play-test: the roars' voices, Spinning Gravity Thrust's lift and swirl, the weapon
    /// spinning out of the hand, the needle under Poison Flower's feet, Prelate's Charge's burning trail, the wings' feathers.
    /// ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        // --- The roars' voices: Valheim's creatures' -------------------------------------------------

        /// <summary>(Skill, frame, sound, its recordings at least this long: the bear's shorter ones are grunts, seconds kept.)</summary>
        private static readonly (string Skill, float Frame, string Sound, float Least, float Keep)[] Voices =
        {
            ("Hoarah Loux's Earthshaker", 9f, "sfx_goblinking_taunt", 0f, 3f),
            ("War Cry", 8f, "sfx_bear_bite_attack", 1.8f, 3f), ("Barbaric Roar", 8f, "sfx_bear_bite_attack", 1.8f, 3f),
            ("Braggart's Roar", 34f, "sfx_unbjorn_claw_attack", 0f, 3.8f),
            ("Beast's Roar", 14f, "sfx_bear_claw_attack", 1.9f, 3f),
            ("Troll's Roar", 32f, "sfx_troll_alerted", 0f, 3f),
        };

        /// <summary>The frame a roar is heard from (its buff's).</summary>
        public static float RoarHeard(string skill) => System.Array.Find(Voices, v => v.Skill == skill).Frame;

        private void Voice(string skill, AttackKind part, float from, float f)
        {
            foreach (var v in Voices)
            {
                if (v.Skill == skill && part == AttackKind.Skill1 && from < v.Frame && f >= v.Frame)
                {
                    SoundOf(_body.position + Vector3.up * 1.5f, v.Keep, v.Least, v.Sound);
                }
            }
        }

        /// <summary>Moonlight Greatsword's wave leaving the blade (Transient Moonlight's).</summary>
        public const int MoonWave = 450871;

        /// <summary>Flare, O Serpent's explosion (of: its size, drawn here alone, for a skill every client plays).</summary>
        public static void FlareBurst(Vector3 at, float of = 1f)
        {
            // The Explosive Payload's.
            if (of == 1f)
            {
                Fx(at, "fx_siegebomb_explosion");
            }
            else if (Copy("fx_siegebomb_explosion", at, false, null) is GameObject small)
            {
                foreach (ParticleSystem ps in small.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.MainModule main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                }
                foreach (Light light in small.GetComponentsInChildren<Light>(true))
                {
                    light.range *= of;
                    light.gameObject.AddComponent<Dying>().Set(0.5f);
                }
                small.transform.localScale *= of;
            }
            Sound(at, 4f, "sfx_bombdynamite_explosion", "fx_fireball_staff_explosion");
        }

        /// <summary>Smithing Art's spears breaking out: a puff of sparks off the forge.</summary>
        private static void ForgeSparks(Vector3 at)
        {
            ParticleSystem sparks = Particles(null, "EldenheimForgeSparks", new Color(3f, 1.1f, 0.25f, 1f), 0.07f, 0.9f, 7f);
            sparks.transform.position = at;
            ParticleSystem.MainModule main = sparks.main;
            main.gravityModifier = 1.2f;
            sparks.Emit(90);
            Object.Destroy(sparks.gameObject, 1.5f);
        }

        // --- Spinning Gravity Thrust --------------------------------------------------------------

        private ParticleSystem _liftLines, _liftStones;
        private LineRenderer[] _swirl;
        private Material _swirlMat;
        /// <summary>The swirl: ribbons round the body and the weapon, turning this fast (degrees a second).</summary>
        private const int BodySwirls = 6, BladeSwirls = 4, SwirlPoints = 24;
        private const float SwirlSpeed = 1000f;

        /// <summary>Violet lines and pebbles drawn up off the ground under the player while it hangs there.</summary>
        private void GravityLift(bool on)
        {
            if (_liftLines == null)
            {
                if (!on)
                {
                    return;
                }
                _liftLines = Particles(_body, "EldenheimGravityLines", new Color(0.75f, 0.3f, 1.8f, 0.9f), 0.05f, 0.9f, 0f);
                Rising(_liftLines, 2.5f, 6f);
                var lines = _liftLines.GetComponent<ParticleSystemRenderer>();
                lines.renderMode = ParticleSystemRenderMode.Stretch;
                lines.velocityScale = 0.14f;
                lines.lengthScale = 2f;
                _liftStones = Particles(_body, "EldenheimGravityStones", Color.white, 0.1f, 1.4f, 0f);
                Rising(_liftStones, 0.8f, 2.2f);
                Pebbles(_liftStones, 0.06f, 0.2f);
            }
            ParticleSystem.EmissionModule a = _liftLines.emission, b = _liftStones.emission;
            a.rateOverTime = on ? 90f : 0f;
            b.rateOverTime = on ? 28f : 0f;
        }

        /// <summary>A system's particles as tumbling stones: a stone's own mesh, as Valheim's lie on the ground, this big.</summary>
        public static void Pebbles(ParticleSystem ps, float least, float most)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            MeshFilter stone = ZNetScene.instance?.GetPrefab("Stone")?.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.sharedMesh != null);
            if (stone != null)
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = stone.sharedMesh;
                r.sharedMaterial = stone.GetComponent<MeshRenderer>().sharedMaterial;
                float size = stone.sharedMesh.bounds.size.magnitude;
                main.startSize = new ParticleSystem.MinMaxCurve(least / size, most / size);
            }
        }

        /// <summary>Off the ground round the feet, straight up.</summary>
        private static void Rising(ParticleSystem ps, float slow, float fast)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startSpeed = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.1f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            // (All three the same kind of curve, or Unity refuses them.)
            v.x = v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            v.y = new ParticleSystem.MinMaxCurve(slow, fast);
        }

        private Transform _swirlHead, _swirlLight;
        private Transform[] _swirlFeet;
        private bool _swirling, _held;
        /// <summary>The right weapon's ends against its hand (Update33): true to the pose once that is written.</summary>
        private Vector3 _heldA, _heldB;
        /// <summary>The same, of what a buff lies along (Edged).</summary>
        private Vector3 _edgeA, _edgeB;

        /// <summary>After the pose: violet streaks wound round the body and along the weapon, turning fast.</summary>
        private void Swirl()
        {
            if (!_swirling)
            {
                foreach (LineRenderer r in _swirl ?? new LineRenderer[0])
                {
                    Object.Destroy(r.gameObject);
                }
                if (_swirlLight != null)
                {
                    Object.Destroy(_swirlLight.gameObject);
                }
                Object.Destroy(_swirlMat);
                _swirl = null;
                return;
            }
            if (_swirl == null)
            {
                _swirl = new LineRenderer[BodySwirls + BladeSwirls];
                _swirlMat = Unlit(new Color(0.75f, 0.3f, 1.8f, 1f), false);
                _swirlLight = new GameObject("EldenheimSwirlLight").transform;
                Glimmer(_swirlLight, new Color(0.62f, 0.28f, 1f), 8f, 3f);
                for (int i = 0; i < _swirl.Length; i++)
                {
                    LineRenderer r = _swirl[i] = new GameObject("EldenheimSwirl").AddComponent<LineRenderer>();
                    r.sharedMaterial = _swirlMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.positionCount = SwirlPoints;
                    // Thin and faint at its tail, its head the thickest.
                    r.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f));
                    r.widthMultiplier = i < BodySwirls ? 0.07f : 0.035f;
                    r.startColor = new Color(1f, 1f, 1f, 0f);
                    r.endColor = new Color(1f, 1f, 1f, 0.75f);
                }
            }
            Vector3 hips = _hips != null ? _hips.position : _body.position + Vector3.up;
            Vector3 a = _held ? _rightAttach.TransformPoint(_heldA) : hips, b = _held ? _rightAttach.TransformPoint(_heldB) : hips;
            // The body's own length, as it lies in the air: from between the feet to the head.
            if (_swirlHead == null)
            {
                _swirlHead = PosedBone("Head");
                _swirlFeet = new[] { PosedBone("LeftFoot"), PosedBone("RightFoot") };
            }
            Vector3 spine = Vector3.up;
            if (_swirlHead != null && _swirlFeet[0] != null && _swirlFeet[1] != null)
            {
                Vector3 feet = (_swirlFeet[0].position + _swirlFeet[1].position) * 0.5f;
                spine = (_swirlHead.position - feet).normalized;
                hips = (_swirlHead.position + feet) * 0.5f;
            }
            // (Purple light off them, on the body and the ground round it.)
            _swirlLight.position = hips + Vector3.up * 0.3f - _body.forward * 0.6f;
            Quaternion lie = Quaternion.FromToRotation(Vector3.up, spine);
            for (int i = 0; i < _swirl.Length; i++)
            {
                bool body = i < BodySwirls;
                _swirl[i].enabled = body || _held;
                int k = body ? i : i - BodySwirls, of = body ? BodySwirls : BladeSwirls;
                // Each in its own place up the axis, its ring tipped a little its own way.
                float place = (k + 0.5f) / of * 2f - 1f;
                Vector3 axis = body ? lie * Quaternion.Euler(14f * Mathf.Sin(k * 2.4f), 0f, 14f * Mathf.Cos(k * 2.4f)) * Vector3.up : (b - a).normalized;
                Vector3 middle = body ? hips + spine * (place * 0.85f) : Vector3.Lerp(a, b, 0.5f + place * 0.45f);
                float radius = body ? 0.5f + 0.12f * Mathf.Sin(k * 1.7f) : 0.13f, climb = body ? 0.3f : 0.35f;
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                float turn = Time.time * SwirlSpeed * (body ? 1f : 1.4f) + k * 137f;
                for (int n = 0; n < SwirlPoints; n++)
                {
                    float u = n / (SwirlPoints - 1f);
                    _swirl[i].SetPosition(n, middle + axis * ((u - 0.5f) * climb) + Quaternion.AngleAxis(turn + u * 210f, axis) * side * radius);
                }
            }
        }

        // --- The Poison Flower Blooms Twice: the needle under the feet ----------------------------------

        private Transform _needle;
        private Transform[] _feet;
        private bool _needleOn;
        /// <summary>It shows from the skill's first sound to its landing's burst, this long.</summary>
        private const float NeedleFrom = 16f, NeedleLean = 35f, NeedleTo = 41f, NeedleLength = 1.1f;

        private void Needle()
        {
            if (!_needleOn)
            {
                if (_needle != null)
                {
                    Object.Destroy(_needle.gameObject);
                    _needle = null;
                }
                return;
            }
            if (_needle == null)
            {
                _needle = new GameObject("EldenheimNeedle").transform;
                GameObject model = Combat.TipForward(ObjectDB.instance?.GetItemPrefab("Needle"), _needle, out _, out Vector3 a, out Vector3 z);
                if (model != null)
                {
                    // Its blunt end at the feet, its point below.
                    float length = (a - z).magnitude;
                    model.transform.localPosition = -(model.transform.localRotation * ((a + z) * 0.5f)) + Vector3.forward * (length * 0.5f);
                    _needle.localScale = Vector3.one * (NeedleLength / Mathf.Max(0.05f, length));
                }
                _feet = new[] { PosedBone("LeftFoot"), PosedBone("RightFoot") };
            }
            Vector3 feet = _feet != null && _feet[0] != null && _feet[1] != null
                ? (_feet[0].position + _feet[1].position) * 0.5f : _body.position;
            // Its point down and ahead.
            _needle.SetPositionAndRotation(feet, Quaternion.LookRotation(Quaternion.AngleAxis(-NeedleLean, _body.right) * Vector3.down, _body.forward));
        }

        // --- Prelate's Charge: the ground burning on behind ------------------------------------------

        private BurningTrail _prelateFire;

        private void PrelateTrail(bool on)
        {
            if (!on)
            {
                _prelateFire = null;
                return;
            }
            if (_prelateFire == null)
            {
                _prelateFire = BurningTrail.Make();
            }
            _prelateFire?.Add(Combat.GroundAt(_body.position - _body.forward * 0.4f + Vector3.up));
        }

        /// <summary>Everything here gone with the player.</summary>
        private void End34()
        {
            _swirling = _needleOn = false;
            Swirl();
            Needle();
            SpinWeapon(Floating.None, null, null);
            _bearOn = _bearSwing = false;
            PoseBear();
            HornCoat(false, null);
            KromGhost(_kromOf = null, 0f);
        }

        // --- The wings' feathers -------------------------------------------------------------------

        /// <summary>A crow's black feathers (Raptor of the Mists'), left in the air where they fell off, as many to the metre; null without them.</summary>
        private static ParticleSystem Feathers(Transform on, float perMetre)
        {
            Transform source = ZNetScene.instance?.GetPrefab("vfx_crow_death")?.transform.Find("GameObject");
            if (source == null)
            {
                Plugin.Report("skill fx: no crow's feathers");
                return null;
            }
            GameObject copy = Object.Instantiate(source.gameObject, on, false);
            copy.name = "EldenheimFeathers";
            copy.transform.localPosition = Vector3.zero;
            ParticleSystem ps = copy.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            ParticleSystem.EmissionModule e = ps.emission;
            e.SetBursts(new ParticleSystem.Burst[0]);
            e.rateOverTime = 0f;
            e.rateOverDistance = perMetre;
            ps.Play();
            return ps;
        }

        /// <summary>The wings come and go in a burst of gold and feathers.</summary>
        private static void WingBurst(Vector3 at, Quaternion facing)
        {
            var go = new GameObject("EldenheimWingBurst");
            go.transform.SetPositionAndRotation(at, facing);
            ParticleSystem gold = Particles(go.transform, "Gold", new Color(2.4f, 1.7f, 0.5f, 0.9f), 0.07f, 1f, 3f);
            ParticleSystem.ShapeModule shape = gold.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2f, 0.8f, 0.3f);
            shape.randomDirectionAmount = 1f;
            gold.Emit(280);
            ParticleSystem feathers = Feathers(go.transform, 0f);
            if (feathers != null)
            {
                ParticleSystem.ShapeModule fs = feathers.shape;
                fs.shapeType = ParticleSystemShapeType.Box;
                fs.position = Vector3.zero;
                fs.scale = new Vector3(2f, 0.8f, 0.3f);
                fs.randomDirectionAmount = 1f;
                ParticleSystem.MainModule main = feathers.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.5f);
                feathers.Emit(120);
            }
            Object.Destroy(go, 3.5f);
        }
    }

    /// <summary>Fire left burning along the ground where a charge passed: each spot for a few seconds, all from one emitter.</summary>
    public class BurningTrail : MonoBehaviour
    {
        private readonly List<(Vector3 At, float Until)> _spots = new List<(Vector3, float)>();
        private ParticleSystem _fire;
        private float _due, _idle;
        /// <summary>A spot this often along it, burning this long, this many flames a second each. ESTIMATED.</summary>
        private const float Gap = 0.35f, Burns = 5f, Rate = 14f;

        public static BurningTrail Make()
        {
            ParticleSystem fire = SkillFx.TorchFire("EldenheimBurningTrail");
            if (fire == null)
            {
                return null;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.maxParticles = 3000;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.enabled = false;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 0f;
            fire.Play(true);
            BurningTrail t = fire.gameObject.AddComponent<BurningTrail>();
            t._fire = fire;
            return t;
        }

        public void Add(Vector3 at)
        {
            if (_spots.Count == 0 || (at - _spots[_spots.Count - 1].At).sqrMagnitude > Gap * Gap)
            {
                _spots.Add((at, Time.time + Burns));
                if (_added++ % LightEvery == 0)
                {
                    Light light = new GameObject("EldenheimTrailLight").AddComponent<Light>();
                    light.transform.position = at + Vector3.up * 0.7f;
                    light.transform.SetParent(transform, true);
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.52f, 0.16f);
                    light.range = 5.5f;
                    light.intensity = 0f;
                    _lights.Add((light, Time.time));
                }
            }
        }

        /// <summary>A light every so many spots, lit as long as they burn.</summary>
        private const int LightEvery = 4;
        private int _added;
        private readonly List<(Light Light, float From)> _lights = new List<(Light, float)>();

        private void Update()
        {
            foreach ((Light light, float lit) in _lights)
            {
                float age = Time.time - lit;
                light.intensity = 1.9f * Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((Burns - age) / 1.5f) * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, lit * 10f));
            }
            _spots.RemoveAll(s => Time.time > s.Until);
            // (Gone once the last of it has burnt out: the next charge makes its own.)
            _idle = _spots.Count > 0 ? 0f : _idle + Time.deltaTime;
            if (_idle > 1.5f)
            {
                Destroy(gameObject);
                return;
            }
            _due += _spots.Count * Rate * Time.deltaTime;
            for (; _due >= 1f && _spots.Count > 0; _due--)
            {
                var spot = _spots[Random.Range(0, _spots.Count)];
                // Dying down over its last second and a half.
                if (Random.value > (spot.Until - Time.time) / 1.5f)
                {
                    continue;
                }
                _fire.Emit(new ParticleSystem.EmitParams
                {
                    position = spot.At + new Vector3(Random.Range(-0.35f, 0.35f), 0.05f, Random.Range(-0.35f, 0.35f)),
                    velocity = Vector3.up * Random.Range(0.5f, 1.4f),
                }, 1);
            }
        }
    }
}
