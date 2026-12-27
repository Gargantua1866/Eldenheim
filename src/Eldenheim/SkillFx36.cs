using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Looks drawn after the skills' own GIFs on the wiki: the ground breaking up (I Command Thee, Kneel!), Hoarah Loux's shafts of dust,
    /// Carian Sovereignty's bursts and its wave, the white ghost fire (Rosus's skeletons, Phantom Slash's phantom). ESTIMATED sizes, colours and
    /// times throughout.
    /// </summary>
    public partial class SkillFx
    {
        /// <summary>A system for one burst (Emit), thrown up in a cone off a disc.</summary>
        private static ParticleSystem Puff(Transform parent, string name, Color colour, float size, float life, float slow, float fast, int most, float angle, float radius)
        {
            ParticleSystem ps = Particles(parent, name, colour, size, life, 0f);
            ParticleSystem.MainModule main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(slow, fast);
            main.maxParticles = most;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
            ps.transform.localRotation = Quaternion.LookRotation(Vector3.up);
            return ps;
        }

        /// <summary>The same, out of a ball every way.</summary>
        private static ParticleSystem PuffRound(Transform parent, string name, Color colour, float size, float life, float slow, float fast, int most, float radius)
        {
            ParticleSystem ps = Puff(parent, name, colour, size, life, slow, fast, most, 0f, radius);
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            return ps;
        }

        /// <summary>A system's particles drawn out along their flight.</summary>
        private static void Streaks(ParticleSystem ps, float length, float velocity)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = length;
            r.velocityScale = velocity;
        }

        private static void Drag(ParticleSystem ps, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.drag = drag;
        }

        /// <summary>Fast off, coming to rest as they end: each goes its speed times its life (Drag stops the large ones far sooner).</summary>
        private static void Slowing(ParticleSystem ps)
        {
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.enabled = true;
            v.x = v.y = v.z = 0f;
            v.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 2f, 1f, 0f));
        }

        /// <summary>Rocks thrown up, falling back (solid: they don't fade).</summary>
        private static void ThrowRocks(Transform parent, int count, float least, float most, float slow, float fast, float angle, float radius)
        {
            ParticleSystem rocks = Puff(parent, "Rocks", Color.white, 0.1f, 1.5f, slow, fast, count, angle, radius);
            ParticleSystem.ColorOverLifetimeModule fade = rocks.colorOverLifetime;
            fade.enabled = false;
            ParticleSystem.MainModule main = rocks.main;
            main.gravityModifier = 1f;
            Pebbles(rocks, least, most);
            ChunkMeshes(rocks, least, most);
            rocks.Emit(count);
        }

        private static Mesh[] _chunks;
        private static Material _chunkMat;

        /// <summary>Jagged pieces of a broken rock (a boulder's own fragments), each about its middle and 1 m across; none if they can't be read.</summary>
        private static Mesh[] Chunks()
        {
            if (_chunks != null && _chunks.All(m => m != null))
            {
                return _chunks;
            }
            var found = new List<Mesh>();
            foreach (MeshFilter mf in ZNetScene.instance?.GetPrefab("Rock_3_frac")?.GetComponentsInChildren<MeshFilter>(true) ?? new MeshFilter[0])
            {
                Mesh read = found.Count < 4 && mf.sharedMesh != null && mf.GetComponent<MeshRenderer>() != null ? Readable(mf.sharedMesh) : null;
                if (read == null)
                {
                    continue;
                }
                Bounds b = read.bounds = mf.sharedMesh.bounds;
                float scale = 1f / Mathf.Max(1e-4f, b.size.x, b.size.y, b.size.z);
                var chunk = new Mesh { name = "EldenheimChunk", vertices = read.vertices.Select(v => (v - b.center) * scale).ToArray(), normals = read.normals, uv = read.uv, triangles = read.triangles };
                chunk.RecalculateTangents();
                chunk.RecalculateBounds();
                found.Add(chunk);
                _chunkMat = mf.GetComponent<MeshRenderer>().sharedMaterial;
            }
            Plugin.Trace($"skill fx: {found.Count} chunks of rock ({_chunkMat?.shader?.name})");
            return _chunks = found.ToArray();
        }

        /// <summary>A system of stones (Pebbles) thrown as jagged chunks instead.</summary>
        private static void ChunkMeshes(ParticleSystem ps, float least, float most)
        {
            Mesh[] chunks = Chunks();
            if (chunks.Length == 0)
            {
                return;
            }
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.SetMeshes(chunks, chunks.Length);
            r.sharedMaterial = _chunkMat;
            ParticleSystem.MainModule main = ps.main;
            main.startSize = new ParticleSystem.MinMaxCurve(least, most);
        }

        private static void Flash(Transform on, Color colour, float range, float intensity, float seconds) =>
            Glimmer(on, colour, range, intensity).gameObject.AddComponent<Dying>().Set(seconds);

        /// <summary>
        /// A slam that breaks the ground: slabs of it heaved up in rings round the blow, rocks and pebbles thrown up that hang and fall back, a
        /// short flash of pale light and streaks of dust. big: the last slam's.
        /// </summary>
        private static void Crumble(Vector3 at, float radius, bool big)
        {
            Vector3 ground = Combat.GroundAt(at);
            var go = new GameObject("EldenheimCrumble");
            go.transform.position = ground + Vector3.up * 0.1f;
            Object.Destroy(go, 4f);
            RimSphere.Make(ground + Vector3.up * 0.2f, radius * 0.45f, new Color(2f, 1.7f, 1.2f, 0.7f));
            Flash(go.transform, new Color(1f, 0.85f, 0.6f), radius * 2.5f, 3f, 0.25f);

            Mesh[] chunks = Chunks();
            for (int ring = 0; chunks.Length > 0 && ring < 3; ring++)
            {
                int count = 5 + ring * 4;
                float turn = Random.Range(0f, 360f);
                for (int k = 0; k < count; k++)
                {
                    Vector3 way = Quaternion.AngleAxis(turn + (k + Random.Range(-0.25f, 0.25f)) * 360f / count, Vector3.up) * Vector3.forward;
                    Vector3 spot = Combat.TerrainAt(ground + way * (radius * (0.35f + 0.3f * ring) + Random.Range(-0.15f, 0.15f)) + Vector3.up);
                    // Each slab on its edge, tipped back from the middle.
                    var slab = new GameObject("EldenheimSlab");
                    slab.transform.SetPositionAndRotation(spot + Vector3.up * 0.05f,
                                                          Quaternion.LookRotation(way) * Quaternion.Euler(Random.Range(25f, 60f), Random.Range(-25f, 25f), Random.Range(-20f, 20f)));
                    var model = new GameObject("Rock");
                    model.transform.SetParent(slab.transform, false);
                    model.AddComponent<MeshFilter>().sharedMesh = chunks[Random.Range(0, chunks.Length)];
                    model.AddComponent<MeshRenderer>().sharedMaterial = _chunkMat;
                    float wide = Random.Range(0.8f, 1.3f) * (big ? 1.2f : 1f);
                    model.transform.localScale = new Vector3(wide, wide * Random.Range(0.7f, 1.1f), wide * 0.55f);
                    Riser.Make(slab, 1.2f, ring * 0.05f, (big ? 1f : 0.65f) + Random.Range(0f, 0.25f));
                }
            }
            ThrowRocks(go.transform, big ? 50 : 26, 0.2f, 0.45f, 3f, big ? 9f : 7.5f, 22f, radius * 0.75f);
            ThrowRocks(go.transform, big ? 140 : 70, 0.06f, 0.16f, 3f, big ? 9f : 7.5f, 22f, radius * 0.75f);
            ParticleSystem streaks = Puff(go.transform, "Streaks", new Color(0.85f, 0.72f, 0.5f, 0.5f), 0.16f, 0.55f, 3f, 9f, 60, 14f, radius * 0.8f);
            Streaks(streaks, 3f, 0.12f);
            streaks.Emit(60);
            ParticleSystem dust = Puff(go.transform, "Dust", new Color(0.5f, 0.46f, 0.4f, big ? 0.4f : 0.28f), 1.4f, 1.5f, 1f, 3.5f, 45, 40f, radius * 0.8f);
            Drag(dust, 2f);
            dust.Emit(big ? 45 : 28);
            Sound(at, 3f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
        }

        /// <summary>Hoarah Loux's slam: pale rays of dust bursting up and out of the ground, shafts of them standing a moment, pebbles and thin dust.</summary>
        private static void EarthBurst(Vector3 at, float radius)
        {
            Vector3 ground = Combat.GroundAt(at);
            var go = new GameObject("EldenheimEarthBurst");
            go.transform.position = ground + Vector3.up * 0.1f;
            Object.Destroy(go, 3.5f);
            Flash(go.transform, new Color(1f, 0.93f, 0.78f), radius * 2.5f, 3.5f, 0.35f);
            RimSphere.Make(ground + Vector3.up * 0.2f, radius * 0.7f, new Color(1.8f, 1.65f, 1.35f, 0.7f));
            ParticleSystem rays = Puff(go.transform, "Rays", new Color(1f, 0.95f, 0.82f, 0.75f), 0.3f, 0.5f, 8f, 20f, 160, 62f, 0.5f);
            Streaks(rays, 4f, 0.13f);
            Drag(rays, 3f);
            rays.Emit(160);
            ParticleSystem shafts = Puff(go.transform, "Shafts", new Color(1f, 0.94f, 0.8f, 0.35f), 0.5f, 0.8f, 5f, 12f, 40, 6f, radius * 0.7f);
            Streaks(shafts, 5f, 0.2f);
            Drag(shafts, 2f);
            shafts.Emit(40);
            ThrowRocks(go.transform, 90, 0.06f, 0.24f, 4f, 11f, 45f, radius * 0.4f);
            Dust(ground + Vector3.up * 0.05f, radius, 60);
            Sound(at, 3f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
        }

        private ParticleSystem _haze;

        /// <summary>Hoarah Loux's shout: a blurred haze of dust round the player while it lasts.</summary>
        private void ShoutHaze(bool on)
        {
            if (_haze == null)
            {
                if (!on)
                {
                    return;
                }
                _haze = Particles(_body, "EldenheimShoutHaze", new Color(0.8f, 0.72f, 0.6f, 0.38f), 1.6f, 0.6f, 5f);
                _haze.transform.localPosition = Vector3.up * 1.1f;
                ParticleSystem.ShapeModule shape = _haze.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.6f;
                Drag(_haze, 3f);
            }
            ParticleSystem.EmissionModule e = _haze.emission;
            e.rateOverTime = on ? 90f : 0f;
        }

        // --- Carian Sovereignty ---------------------------------------------------------------------

        /// <summary>Glintstone bursting off the great blade as it forms, and as it comes to its full size: rays all round, a flare across, sparkles.</summary>
        private static void MagicBurst(Vector3 at, float size, float sphere = 1f)
        {
            var go = new GameObject("EldenheimMagicBurst");
            go.transform.position = at;
            Object.Destroy(go, 2f);
            if (sphere > 0f)
            {
                RimSphere.Make(at, size, new Color(0.7f, 1.4f, 2.8f, 0.8f * sphere));
            }
            Flash(go.transform, new Color(0.45f, 0.72f, 1f), size * 5f, 4.5f, 0.4f);
            int count = (int)(50 * size);
            ParticleSystem rays = PuffRound(go.transform, "Rays", new Color(0.6f, 0.85f, 1f, 0.9f), 0.1f, 0.4f, size * 3f, size * 8f, count, 0.1f);
            Streaks(rays, 3f, 0.14f);
            Drag(rays, 3f);
            rays.Emit(count);
            ParticleSystem motes = PuffRound(go.transform, "Motes", new Color(0.45f, 0.75f, 1f, 1f), 0.08f, 1.1f, size * 0.5f, size * 3f, count * 2, size * 0.3f);
            Drag(motes, 2f);
            motes.Emit(count * 2);
            SoftFlash.Make(at, new Vector2(size * 5f, size * 0.35f), new Color(1.2f, 1.9f, 3f, 0.8f), 0.35f);
            SoftFlash.Make(at, new Vector2(size * 1.6f, size * 1.6f), new Color(1.2f, 1.9f, 3f, 0.8f), 0.35f);
        }

        /// <summary>The charged slam's wave: sheets of blue light standing up off the ground and racing out ahead, shards of glintstone in their wake.</summary>
        private void MagicWave()
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized;
            Vector3 near = Combat.GroundAt(_body.position + ahead * 1.8f + Vector3.up);
            MagicBurst(near + Vector3.up * 0.8f, 2.2f);
            for (int k = 0; k < 3; k++)
            {
                WaveSheet.Make(near - ahead * 0.6f, ahead, k * 0.07f, 5.5f - k * 0.8f, 8f);
            }
            for (int k = 0; k < 20; k++)
            {
                GameObject shard = Kept("staff_iceshard_projectile");
                if (shard == null)
                {
                    break;
                }
                foreach (ParticleSystem ps in shard.GetComponentsInChildren<ParticleSystem>(true))
                {
                    // (Its snow, meant for a shard in flight.)
                    ParticleSystem.EmissionModule e = ps.emission;
                    e.enabled = false;
                }
                float along = Random.Range(0f, 7f), side = Random.Range(-1f, 1f) * (1f + along * 0.3f);
                Vector3 at = Combat.TerrainAt(near + ahead * along + Vector3.Cross(Vector3.up, ahead) * side + Vector3.up);
                shard.transform.SetPositionAndRotation(at + Vector3.up * 0.3f, Quaternion.LookRotation(Vector3.up + Random.insideUnitSphere * 0.7f));
                shard.transform.localScale = Vector3.one * Random.Range(0.9f, 1.8f);
                Riser.Make(shard, 1f, along * 0.045f, Random.Range(0.35f, 0.7f));
            }
        }

        // --- White ghost fire -----------------------------------------------------------------------

        /// <summary>Dyrnwyn's torch fire turned white, rising off a box; left behind by what moves. Null without it.</summary>
        private static ParticleSystem WhiteFire(Vector3 centre, Vector3 box, float rate, float size)
        {
            ParticleSystem fire = TorchFire("EldenheimWhiteFire");
            if (fire == null)
            {
                return null;
            }
            fire.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(Vector3.up));
            fire.transform.localScale = Vector3.one;
            Whiten(fire.gameObject);
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSizeMultiplier *= size * 0.5f;
            // Tongues that narrow as they rise (as Dyrnwyn's swell, they made a cloud).
            ParticleSystem.SizeOverLifetimeModule taper = fire.sizeOverLifetime;
            taper.enabled = true;
            taper.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            Streaks(fire, 2.2f, 0.12f);
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            // (Turned to rise: its z is up.)
            shape.scale = new Vector3(box.x, box.z, box.y);
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = rate;
            fire.Play(true);
            return fire;
        }

        /// <summary>A tall burst of white fire, where a ghost comes out of nothing or goes back into it.</summary>
        private static void GhostFlare(Vector3 feet, float strength)
        {
            ParticleSystem fire = WhiteFire(feet + Vector3.up * 0.9f, new Vector3(0.9f, 1.7f, 0.9f), 0f, 1.5f);
            if (fire == null)
            {
                return;
            }
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            fire.Emit((int)(120 * strength));
            Flash(fire.transform, new Color(0.9f, 0.95f, 1f), 5f, 2.5f * strength, 0.5f);
            Object.Destroy(fire.gameObject, 1.2f);
        }

        // --- On the weapon as posed: Flower Dragonbolt's red lightning, Poison Moth Flight's fumes ---------------

        private bool _arcsOn, _spearOn, _pinkOn;
        private JaggedBolt _spear;
        private ParticleSystem _shards;
        /// <summary>The bolt held to be thrown, this long.</summary>
        private const float SpearLong = 3.5f;
        public static readonly Color BoltRed = new Color(2.4f, 0.22f, 0.14f, 0.75f);
        private LineRenderer[] _arcs;
        private const int Arcs = 6, ArcPoints = 12;
        private readonly (float Along, Vector3 Off)[,] _arcPoints = new (float, Vector3)[Arcs, ArcPoints];
        private Material _arcMat;
        private Light _arcLight;
        private float _arcsNext;

        private void PoseOnBlade()
        {
            bool arcs = _arcsOn && _held;
            Vector3 a = _held ? _rightAttach.TransformPoint(_edgeA) : Vector3.zero, b = _held ? _rightAttach.TransformPoint(_edgeB) : Vector3.zero;
            if (!arcs && _arcs != null)
            {
                foreach (LineRenderer r in _arcs)
                {
                    Object.Destroy(r.gameObject);
                }
                Object.Destroy(_arcMat);
                Object.Destroy(_arcLight.gameObject);
                _arcs = null;
            }
            if (arcs)
            {
                if (_arcs == null)
                {
                    _arcMat = Unlit(new Color(0.95f, 0f, 0.01f, 1f), false);
                    _arcs = new LineRenderer[Arcs];
                    for (int i = 0; i < _arcs.Length; i++)
                    {
                        LineRenderer r = _arcs[i] = new GameObject("EldenheimRedArc").AddComponent<LineRenderer>();
                        r.sharedMaterial = _arcMat;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.positionCount = ArcPoints;
                    }
                    _arcLight = Glimmer(null, new Color(1f, 0.15f, 0.1f), 7f, 4f);
                    _arcsNext = 0f;
                }
                _arcLight.transform.position = Vector3.Lerp(a, b, 0.4f);
                if (Time.time >= _arcsNext)
                {
                    // Struck anew every few hundredths, each over its own stretch of the blade.
                    _arcsNext = Time.time + 0.045f;
                    _arcLight.intensity = Random.Range(3f, 5f);
                    for (int i = 0; i < _arcs.Length; i++)
                    {
                        LineRenderer r = _arcs[i];
                        float from = Random.Range(-0.05f, 0.5f), to = from + Random.Range(0.35f, 0.6f);
                        r.widthMultiplier = Random.Range(0.015f, 0.04f);
                        for (int k = 0; k < r.positionCount; k++)
                        {
                            _arcPoints[i, k] = (Mathf.Lerp(from, to, k / (r.positionCount - 1f)), Random.insideUnitSphere * 0.13f);
                        }
                    }
                }
                // (Along with the blade between strikes.)
                for (int i = 0; i < _arcs.Length; i++)
                {
                    for (int k = 0; k < ArcPoints; k++)
                    {
                        _arcs[i].SetPosition(k, Vector3.LerpUnclamped(a, b, _arcPoints[i, k].Along) + _arcPoints[i, k].Off);
                    }
                }
            }
            // Ancient Lightning Spear's bolt in the hand, along the weapon.
            bool spear = _spearOn && _held;
            if (!spear && _spear != null)
            {
                Object.Destroy(_spear.gameObject);
                _spear = null;
            }
            if (spear)
            {
                _spear = _spear != null ? _spear : JaggedBolt.Make(null, SpearLong, BoltRed);
                _spear.transform.SetPositionAndRotation(Vector3.Lerp(a, b, 0.3f), Quaternion.LookRotation(b - a));
            }
            // Dragonwound's shards of pink fire streaming down off the blade.
            bool pink = _pinkOn && _held;
            if (!pink)
            {
                LetGo(_shards, 1.2f);
                _shards = null;
                return;
            }
            if (_shards == null)
            {
                _shards = Particles(null, "EldenheimPinkShards", new Color(1f, 0.3f, 0.48f, 0.95f), 0.11f, 0.75f, 0.7f);
                ParticleSystem.ShapeModule shape = _shards.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.12f, 0.12f, (b - a).magnitude);
                ParticleSystem.MainModule main = _shards.main;
                main.gravityModifier = 0.8f;
                Streaks(_shards, 2.2f, 0.07f);
                ParticleSystem.EmissionModule e = _shards.emission;
                e.rateOverTime = 170f;
                Glimmer(_shards.transform, new Color(1f, 0.35f, 0.5f), 5f, 2.5f);
            }
            _shards.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(b - a));
        }

        /// <summary>Rosus's first cue: a ring of white and black ghost flame whirling out round the raised weapon.</summary>
        private void GhostRing(Vector3 at)
        {
            ParticleSystem fire = WhiteFire(at, Vector3.one, 0f, 1.2f);
            if (fire == null)
            {
                return;
            }
            HalfBlack(fire);
            fire.transform.rotation = Quaternion.LookRotation(_body.forward);
            ParticleSystem.MainModule main = fire.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.gravityModifier = 0f;
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.25f;
            ParticleSystem.VelocityOverLifetimeModule v = fire.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = v.y = v.z = 0f;
            v.orbitalX = v.orbitalY = 0f;
            v.orbitalZ = 7f;
            v.radial = 0f;
            fire.Emit(170);
            RimSphere.Make(at, 1.5f, new Color(2.2f, 2.2f, 2.4f, 0.8f));
            Flash(fire.transform, new Color(0.9f, 0.95f, 1f), 6f, 3.5f, 0.4f);
            Object.Destroy(fire.gameObject, 1.2f);
        }
    }

    /// <summary>A light that fades out and goes.</summary>
    public class Dying : MonoBehaviour
    {
        private Light _light;
        private float _from, _bright, _life;

        public void Set(float life)
        {
            _light = GetComponent<Light>();
            _bright = _light.intensity;
            _from = Time.time;
            _life = life;
        }

        private void Update()
        {
            float left = 1f - (Time.time - _from) / _life;
            _light.intensity = _bright * Mathf.Max(0f, left);
            if (left <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>A soft sprite facing the camera, swelling a little as it fades.</summary>
    public class SoftFlash : MonoBehaviour
    {
        private Vector2 _size;
        private Color _colour;
        private float _from, _life;
        private Material _mat;

        public static void Make(Vector3 at, Vector2 size, Color colour, float life)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "EldenheimSoftFlash";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = at;
            SoftFlash f = go.AddComponent<SoftFlash>();
            f._size = size;
            f._colour = colour;
            f._from = Time.time;
            f._life = life;
            MeshRenderer r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = f._mat = SkillFx.Unlit(colour, true);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            f.LateUpdate();
        }

        private void LateUpdate()
        {
            float t = (Time.time - _from) / _life;
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mat);
                return;
            }
            Camera cam = Camera.main;
            if (cam != null)
            {
                transform.rotation = cam.transform.rotation;
            }
            float grow = 0.6f + 0.4f * Mathf.Sqrt(t);
            transform.localScale = new Vector3(_size.x * grow, _size.y * grow, 1f);
            _mat.color = new Color(_colour.r, _colour.g, _colour.b, _colour.a * (1f - t) * (1f - t));
        }
    }

    /// <summary>
    /// A sheet of light standing up off the ground across the way ahead, bowed back at its ends, racing out and widening as it goes: bright along
    /// its foot, torn and fading to nothing at its top.
    /// </summary>
    public class WaveSheet : MonoBehaviour
    {
        private const int Across = 40, Up = 8;
        private const float Life = 0.95f;
        private Mesh _mesh;
        private Material _mat;
        private Light _light;
        private Vector3 _from, _ahead;
        private float _start, _tall, _far, _seed;
        private readonly Vector3[] _v = new Vector3[(Across + 1) * (Up + 1)];
        private readonly Color[] _c = new Color[(Across + 1) * (Up + 1)];

        public static void Make(Vector3 from, Vector3 ahead, float delay, float tall, float far)
        {
            WaveSheet w = new GameObject("EldenheimWave").AddComponent<WaveSheet>();
            w._from = from;
            w._ahead = ahead;
            w._start = Time.time + delay;
            w._tall = tall;
            w._far = far;
            w._seed = Random.Range(0f, 50f);
            var tri = new List<int>();
            for (int i = 0; i < Across; i++)
            {
                for (int k = 0; k < Up; k++)
                {
                    int a = i * (Up + 1) + k, b = a + Up + 1;
                    tri.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            }
            w._mesh = new Mesh { name = "EldenheimWave" };
            w._mesh.MarkDynamic();
            w._mesh.vertices = w._v;
            w._mesh.SetTriangles(tri, 0);
            w.gameObject.AddComponent<MeshFilter>().sharedMesh = w._mesh;
            MeshRenderer r = w.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = w._mat = SkillFx.Unlit(new Color(0.75f, 1.35f, 2.6f, 1f), false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            w._light = new GameObject("Light").AddComponent<Light>();
            w._light.transform.SetParent(w.transform, false);
            w._light.type = LightType.Point;
            w._light.color = new Color(0.4f, 0.68f, 1f);
            w._light.range = 8f;
            w.LateUpdate();
        }

        private void LateUpdate()
        {
            float t = Mathf.Max(0f, (Time.time - _start) / Life);
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mesh);
                Destroy(_mat);
                return;
            }
            // Fast off the blow, slowing.
            float gone = 1f - (1f - t) * (1f - t), half = Mathf.Lerp(1.6f, 4f, gone), tall = _tall * Mathf.SmoothStep(0.25f, 1f, t / 0.25f) * (1f - 0.35f * t);
            float fade = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((1f - t) / 0.55f);
            Vector3 centre = _from + _ahead * (_far * gone), side = Vector3.Cross(Vector3.up, _ahead);
            float ground = Combat.GroundAt(centre + Vector3.up).y;
            for (int i = 0; i <= Across; i++)
            {
                float u = i / (float)Across * 2f - 1f, end = 1f - u * u;
                float ragged = 0.65f + 0.6f * Mathf.PerlinNoise(_seed + u * 4f, _seed + Time.time * 5f);
                Vector3 foot = centre + side * (u * half) - _ahead * (u * u * half * 0.55f);
                foot.y = ground - 0.1f;
                for (int k = 0; k <= Up; k++)
                {
                    float h = k / (float)Up;
                    int n = i * (Up + 1) + k;
                    // Leaning on over its foot, as a breaking wave's.
                    _v[n] = foot + Vector3.up * (h * tall * ragged * Mathf.Sqrt(end)) + _ahead * (h * h * 0.6f);
                    float streak = 0.55f + 0.9f * Mathf.PerlinNoise(_seed + 20f + u * 14f, h * 1.5f - Time.time * 2.5f + 50f);
                    _c[n] = new Color(1f, 1f, 1f, 0.65f * fade * end * (1f - h) * streak);
                }
            }
            _mesh.vertices = _v;
            _mesh.colors = _c;
            _mesh.RecalculateBounds();
            _light.transform.position = centre + Vector3.up;
            _light.intensity = 3f * fade;
        }
    }
}
