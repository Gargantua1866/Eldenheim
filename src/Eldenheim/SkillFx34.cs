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
            ("Hoarah Loux's Earthshaker", 4f, "sfx_serpent_alerted", 0f, 3.9f),
            ("War Cry", 8f, "sfx_bear_bite_attack", 1.8f, 3f), ("Barbaric Roar", 8f, "sfx_bear_bite_attack", 1.8f, 3f),
            ("Braggart's Roar", 34f, "sfx_unbjorn_claw_attack", 0f, 3.8f),
            ("Beast's Roar", 11f, "sfx_bear_claw_attack", 1.9f, 3f),
            ("Troll's Roar", 32f, "sfx_troll_alerted", 0f, 3f),
        };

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
                ParticleSystem.MainModule main = _liftStones.main;
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                ParticleSystem.RotationOverLifetimeModule turn = _liftStones.rotationOverLifetime;
                turn.enabled = true;
                turn.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
                // A stone's own mesh, as Valheim's lie on the ground.
                MeshFilter stone = ZNetScene.instance?.GetPrefab("Stone")?.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.sharedMesh != null);
                if (stone != null)
                {
                    var r = _liftStones.GetComponent<ParticleSystemRenderer>();
                    r.renderMode = ParticleSystemRenderMode.Mesh;
                    r.mesh = stone.sharedMesh;
                    r.sharedMaterial = stone.GetComponent<MeshRenderer>().sharedMaterial;
                    float size = stone.sharedMesh.bounds.size.magnitude;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.06f / size, 0.2f / size);
                }
            }
            ParticleSystem.EmissionModule a = _liftLines.emission, b = _liftStones.emission;
            a.rateOverTime = on ? 90f : 0f;
            b.rateOverTime = on ? 28f : 0f;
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

        private bool _swirling, _held;
        /// <summary>The right weapon's ends against its hand (Update33): true to the pose once that is written.</summary>
        private Vector3 _heldA, _heldB;

        /// <summary>After the pose: violet streaks wound round the body and along the weapon, turning fast.</summary>
        private void Swirl()
        {
            if (!_swirling)
            {
                foreach (LineRenderer r in _swirl ?? new LineRenderer[0])
                {
                    Object.Destroy(r.gameObject);
                }
                Object.Destroy(_swirlMat);
                _swirl = null;
                return;
            }
            if (_swirl == null)
            {
                _swirl = new LineRenderer[BodySwirls + BladeSwirls];
                _swirlMat = Unlit(new Color(0.75f, 0.3f, 1.8f, 1f), false);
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
            for (int i = 0; i < _swirl.Length; i++)
            {
                bool body = i < BodySwirls;
                _swirl[i].enabled = body || _held;
                int k = body ? i : i - BodySwirls, of = body ? BodySwirls : BladeSwirls;
                // Each in its own place up the axis, its ring tipped a little its own way.
                float place = (k + 0.5f) / of * 2f - 1f;
                Vector3 axis = body ? Quaternion.Euler(14f * Mathf.Sin(k * 2.4f), 0f, 14f * Mathf.Cos(k * 2.4f)) * Vector3.up : (b - a).normalized;
                Vector3 middle = body ? hips + Vector3.up * (place * 0.85f) : Vector3.Lerp(a, b, 0.5f + place * 0.45f);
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

        // --- Spinning Weapon: out of the hand, turning about its middle --------------------------------

        private Transform _spinner;
        private Ribbon[] _spinTrail;
        private float _spinHalf;
        /// <summary>The weapon is out of the hand through these frames, at this many degrees a second (Elden Ring's: about a turn in 9 frames).</summary>
        public const float SpinFrom = 19f, SpinTo = 72f;
        private const float SpinDegrees = 1200f;

        private void SpinWeapon(bool on, ItemDrop.ItemData item)
        {
            if (!on || item?.m_dropPrefab == null)
            {
                if (_spinner != null)
                {
                    Object.Destroy(_spinner.gameObject);
                    _spinner = null;
                    foreach (Ribbon r in _spinTrail)
                    {
                        r.DieAfter(r.Life);
                    }
                }
                return;
            }
            if (_spinner == null)
            {
                _spinner = new GameObject("EldenheimSpinningWeapon").transform;
                GameObject model = Combat.TipForward(item.m_dropPrefab, _spinner, out _, out Vector3 a, out Vector3 z);
                if (model != null)
                {
                    // About its middle.
                    model.transform.localPosition = -(model.transform.localRotation * ((a + z) * 0.5f));
                }
                _spinHalf = (a - z).magnitude * 0.5f;
                _spinTrail = new Ribbon[2];
                for (int i = 0; i < 2; i++)
                {
                    _spinTrail[i] = new GameObject("EldenheimSpinTrail").AddComponent<Ribbon>();
                    _spinTrail[i].Life = 0.12f;
                    _spinTrail[i].Alpha = 0.35f;
                }
            }
            Combat.SpinDisc(_body, item, out Vector3 centre, out _);
            // Upright across the front, its point going round.
            Vector3 point = Quaternion.AngleAxis(Time.time * SpinDegrees, _body.forward) * _body.up;
            _spinner.SetPositionAndRotation(centre, Quaternion.LookRotation(point, _body.forward));
            _spinTrail[0].Add(centre + point * (_spinHalf * 0.45f), centre + point * _spinHalf);
            _spinTrail[1].Add(centre - point * (_spinHalf * 0.45f), centre - point * _spinHalf);
        }

        // --- The Poison Flower Blooms Twice: the needle under the feet ----------------------------------

        private Transform _needle;
        private Transform[] _feet;
        private bool _needleOn;
        /// <summary>It shows from the skill's first sound to its landing's burst, this long.</summary>
        private const float NeedleFrom = 12f, NeedleTo = 41f, NeedleLength = 1.1f;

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
                _feet = (_visual != null ? _visual.transform : _body).GetComponentsInChildren<Transform>(true)
                    .Where(t => t.name == "LeftFoot" || t.name == "RightFoot").ToArray();
            }
            Vector3 feet = _feet != null && _feet.Length == 2 && _feet[0] != null && _feet[1] != null
                ? (_feet[0].position + _feet[1].position) * 0.5f : _body.position;
            _needle.SetPositionAndRotation(feet, Quaternion.LookRotation(Vector3.down, _body.forward));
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
            SpinWeapon(false, null);
            KromGhost(_kromOf = null, 0f);
        }

        // --- The wings' feathers -------------------------------------------------------------------

        /// <summary>The Feather Cape's own feathers (left in the air where they fell off), as many to the metre; null without the cape.</summary>
        private static ParticleSystem Feathers(Transform on, float perMetre)
        {
            Transform source = ObjectDB.instance?.GetItemPrefab("CapeFeather")?.transform.Find("attach_skin/equiped/feathers");
            if (source == null)
            {
                Plugin.Report("skill fx: no Feather Cape feathers");
                return null;
            }
            GameObject copy = Object.Instantiate(source.gameObject, on, false);
            copy.name = "EldenheimFeathers";
            copy.transform.localPosition = Vector3.zero;
            foreach (Transform child in copy.transform)
            {
                // (Its pink glow.)
                Object.Destroy(child.gameObject);
            }
            ParticleSystem ps = copy.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.maxParticles = 400;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            ParticleSystem.EmissionModule e = ps.emission;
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
            gold.Emit(110);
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
                feathers.Emit(45);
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
            }
        }

        private void Update()
        {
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
