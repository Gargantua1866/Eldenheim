using System.Collections.Generic;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// More looks drawn after the skills' own GIFs on the wiki: the flying slashes' torn sheets of wind and light, the roars' shells of wind,
    /// Dragonwound's fire along the ground, Poison Flower's bloom, Devonia's burst of gold. ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        private static Texture2D _torn;

        /// <summary>Long soft streaks along x, torn into threads across y: what a sheet of wind is drawn with.</summary>
        public static Texture2D Torn()
        {
            if (_torn != null)
            {
                return _torn;
            }
            const int wide = 128, tall = 128;
            _torn = new Texture2D(wide, tall, TextureFormat.RGBA32, true) { name = "EldenheimTorn", wrapMode = TextureWrapMode.Mirror };
            var px = new Color32[wide * tall];
            for (int y = 0; y < tall; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    float u = x / (float)wide, v = y / (float)tall;
                    float threads = Mathf.PerlinNoise(u * 2.2f + 3f, v * 30f), broad = Mathf.PerlinNoise(u * 3f + 40f, v * 9f + 7f);
                    float a = Mathf.Clamp01((threads * 0.6f + broad * 0.7f - 0.4f) * 2.1f);
                    px[y * wide + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            _torn.SetPixels32(px);
            _torn.Apply(true);
            return _torn;
        }

        private static Material _ghost, _goldWings;

        /// <summary>A ghost's body (a copy: fade and destroy it): Valheim's building preview's glass, lit and shaded by the world, see-through.</summary>
        private static Material Ghostly()
        {
            if (_ghost == null)
            {
                _ghost = System.Array.Find(Resources.FindObjectsOfTypeAll<Material>(), m => m.name == "ghost" && m.shader != null && m.shader.name == "Standard");
            }
            Material ghost = _ghost != null ? new Material(_ghost) { color = GhostColour(0f) } : Unlit(GhostColour(0f), false);
            // (Not glassy: it mirrored the sky's blue.)
            foreach (string shine in new[] { "_Glossiness", "_Metallic", "_GlossyReflections", "_SpecularHighlights" })
            {
                if (ghost.HasProperty(shine))
                {
                    ghost.SetFloat(shine, 0f);
                }
            }
            return ghost;
        }

        private static Color GhostColour(float alpha) => new Color(0.6f, 0.63f, 0.67f, 0.5f * alpha);

        /// <summary>The Valkyrie's black wings in gold, their feathers' own shading kept, faintly glowing.</summary>
        private static Material GoldWings(Material wings)
        {
            if (_goldWings != null || wings == null)
            {
                return _goldWings;
            }
            _goldWings = new Material(Grey(wings)) { color = new Color(1f, 0.72f, 0.28f, 1f) };
            if (Brightened(_goldWings.mainTexture) is Texture2D bright)
            {
                _goldWings.mainTexture = bright;
                if (_goldWings.HasProperty("_EmissionMap") && _goldWings.HasProperty("_EmissionColor"))
                {
                    _goldWings.SetTexture("_EmissionMap", bright);
                    _goldWings.SetColor("_EmissionColor", new Color(0.35f, 0.2f, 0.05f));
                }
            }
            return _goldWings;
        }

        /// <summary>A grey texture (Grey's) with its darks raised.</summary>
        private static Texture2D Brightened(Texture grey)
        {
            if (!(grey is Texture2D dark) || !dark.isReadable)
            {
                return null;
            }
            var bright = new Texture2D(dark.width, dark.height, TextureFormat.RGBA32, true) { wrapMode = dark.wrapMode };
            Color32[] px = dark.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)Mathf.Min(255, 100 + px[i].r * 2);
                px[i] = new Color32(v, v, v, px[i].a);
            }
            bright.SetPixels32(px);
            bright.Apply(true);
            return bright;
        }

        private static Material _goldFeathers;

        /// <summary>The Feather Cape's blue feathers in gold, as the wings.</summary>
        private static void GoldFeathers(ParticleSystemRenderer r)
        {
            if (_goldFeathers == null)
            {
                _goldFeathers = new Material(Grey(r.sharedMaterial));
                Texture2D bright = Brightened(_goldFeathers.mainTexture);
                // (Its shader draws _AlbedoMap.)
                foreach (string map in new[] { "_MainTex", "_AlbedoMap" })
                {
                    if (bright != null && _goldFeathers.HasProperty(map))
                    {
                        _goldFeathers.SetTexture(map, bright);
                    }
                }
            }
            r.sharedMaterial = _goldFeathers;
        }

        // --- The roars ------------------------------------------------------------------------------

        /// <summary>
        /// A roar's wave: streaks of wind burst out every way, a broken shell of curved strokes swells after them, gone in a third of a second;
        /// dust off the ground, a great roar's thrown up in a wall all round.
        /// </summary>
        public static void RoarWave(Vector3 at, float radius)
        {
            var go = new GameObject("EldenheimRoar");
            go.transform.position = at;
            Object.Destroy(go, 3f);
            int count = (int)(50f + radius * 25f);
            ParticleSystem rays = PuffRound(go.transform, "Rays", new Color(0.93f, 0.94f, 0.97f, 0.3f), 0.12f + radius * 0.04f, 0.26f, radius * 5f, radius * 12f, count, 0.3f);
            Streaks(rays, 2.5f, 0.1f);
            Drag(rays, 4f);
            rays.Emit(count);
            WindShell.Make(at, radius, new Color(1.15f, 1.17f, 1.25f, 0.6f), 26, 0.36f);
            WindShell.Make(at, radius * 0.7f, new Color(1.05f, 1.06f, 1.12f, 0.45f), 18, 0.3f);
            Vector3 ground = Combat.GroundAt(at) + Vector3.up * 0.05f;
            Dust(ground, radius, 30);
            if (radius < 3f)
            {
                return;
            }
            var wall = new GameObject("Wall");
            wall.transform.SetParent(go.transform, false);
            wall.transform.position = ground;
            ParticleSystem dust = Puff(wall.transform, "Dust", new Color(0.6f, 0.55f, 0.47f, 0.4f), 1.1f, 1.3f, 2.5f, 6f, 130, 14f, radius * 0.85f);
            ParticleSystem.ShapeModule ring = dust.shape;
            ring.radiusThickness = 0.25f;
            Drag(dust, 2.5f);
            dust.Emit(130);
            ParticleSystem spray = Puff(wall.transform, "Spray", new Color(0.85f, 0.82f, 0.75f, 0.45f), 0.12f, 0.8f, 5f, 11f, 120, 16f, radius * 0.85f);
            ring = spray.shape;
            ring.radiusThickness = 0.25f;
            ParticleSystem.MainModule falls = spray.main;
            falls.gravityModifier = 1.2f;
            Streaks(spray, 2f, 0.08f);
            spray.Emit(120);
        }

        // --- Stormcaller ----------------------------------------------------------------------------

        /// <summary>A turn of the storm: loose strokes of wind sweeping low and wide round the player, see-through, brown dust blown round under them.</summary>
        private static void StormWind(Vector3 feet, float reach)
        {
            var go = new GameObject("EldenheimStormWind");
            go.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(Vector3.up));
            Object.Destroy(go, 2f);
            foreach ((float up, float wide, int strokes, float spin, float life, float alpha) in new[]
                     { (0.2f, 1.12f, 13, -620f, 0.75f, 0.6f), (0.45f, 0.95f, 11, -760f, 0.7f, 0.5f), (0.8f, 1.05f, 9, -560f, 0.6f, 0.4f), (1.15f, 0.8f, 6, -820f, 0.5f, 0.35f) })
            {
                WindShell.Ring(go.transform, Vector3.forward * up, reach * wide, new Color(1.1f, 1.12f, 1.16f, alpha), strokes, life, spin);
            }
            ParticleSystem dust = Particles(go.transform, "Dust", new Color(0.5f, 0.4f, 0.28f, 0.5f), 1f, 1f, 0.6f, world: false);
            ParticleSystem.ShapeModule shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = reach * 0.9f;
            shape.radiusThickness = 0.45f;
            ParticleSystem.VelocityOverLifetimeModule v = dust.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = v.y = 0f;
            v.z = 0.5f;
            v.orbitalX = v.orbitalY = 0f;
            v.orbitalZ = -4.5f;
            // (Clear of the grass.)
            dust.transform.localPosition = Vector3.forward * 0.4f;
            dust.Emit(70);
        }

        // --- Dragonwound Slash ----------------------------------------------------------------------

        /// <summary>The slash's way over the ground: low pink fire and sparks along it, left burning a moment.</summary>
        private static void PinkTrail(Vector3 from, Vector3 dir, float length)
        {
            Vector3 ahead = Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
            var go = new GameObject("EldenheimPinkTrail");
            Vector3 middle = Combat.GroundAt(from + ahead * (length * 0.5f));
            go.transform.SetPositionAndRotation(middle + Vector3.up * 0.1f, Quaternion.LookRotation(ahead));
            Object.Destroy(go, 3f);
            for (int k = 0; k < (int)(length / 0.4f); k++)
            {
                // Each a little after the last, as the slash passes over.
                Vector3 spot = Combat.GroundAt(from + ahead * (k * 0.4f + 0.6f)) + Vector3.up * 0.05f;
                var here = new GameObject("Fire").transform;
                here.SetParent(go.transform, false);
                here.position = spot;
                ParticleSystem fire = Puff(here, "Flame", new Color(1f, 0.28f, 0.5f, 0.75f), 0.3f, 0.6f, 0.6f, 2.2f, 30, 20f, 0.22f);
                Streaks(fire, 1.6f, 0.1f);
                Later(fire, k * 0.4f / 30f, 5, 0.9f, 9f);
                ParticleSystem sparks = Puff(here, "Sparks", new Color(1f, 0.5f, 0.65f, 1f), 0.05f, 0.9f, 1.5f, 5f, 30, 45f, 0.2f);
                ParticleSystem.MainModule falls = sparks.main;
                falls.gravityModifier = 0.9f;
                Streaks(sparks, 1.5f, 0.05f);
                Later(sparks, k * 0.4f / 30f, 7, 0.7f, 5f);
                if (k % 6 == 3)
                {
                    Flash(here, new Color(1f, 0.35f, 0.55f), 4f, 2f, 1.1f);
                }
            }
        }

        /// <summary>A burst after a moment, then this many a second till it ends.</summary>
        private static void Later(ParticleSystem ps, float delay, short burst, float seconds, float rate)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = seconds;
            main.startDelay = delay;
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = rate;
            e.SetBursts(new[] { new ParticleSystem.Burst(0f, burst) });
            ps.Play();
        }

        // --- Poison Flower --------------------------------------------------------------------------

        /// <summary>A flower of light thrown open low over the ground, petal on petal, then a reddish haze where it was.</summary>
        public static void Bloom(Vector3 at, float radius)
        {
            Vector3 ground = Combat.GroundAt(at + Vector3.up) + Vector3.up * 0.1f;
            Petals.Make(ground, radius, new Color(2.2f, 1.15f, 0.85f, 0.95f));
            var go = new GameObject("EldenheimBloom");
            go.transform.position = ground;
            Object.Destroy(go, 3f);
            Flash(go.transform, new Color(1f, 0.5f, 0.38f), radius * 2.5f, 3f, 0.5f);
            ParticleSystem pollen = Puff(go.transform, "Pollen", new Color(1f, 0.6f, 0.42f, 1f), 0.06f, 1f, radius, radius * 3.5f, 90, 72f, 0.3f);
            Drag(pollen, 3f);
            pollen.Emit((int)(30f * radius));
            ParticleSystem haze = Puff(go.transform, "Haze", new Color(0.42f, 0.2f, 0.15f, 0.3f), 1.2f, 1.6f, radius * 0.5f, radius * 1.6f, 60, 80f, radius * 0.4f);
            Drag(haze, 2.5f);
            haze.Emit((int)(14f * radius));
        }

        // --- Devonia's Vortex -----------------------------------------------------------------------

        /// <summary>The vortex brought down: a column of pale gold light, blades of gold standing up in a ring like grass, a bright haze.</summary>
        private static void GoldBurst(Vector3 at, float radius)
        {
            Vector3 ground = Combat.GroundAt(at + Vector3.up) + Vector3.up * 0.1f;
            var go = new GameObject("EldenheimGoldBurst");
            go.transform.position = ground;
            Object.Destroy(go, 3f);
            Flash(go.transform, new Color(1f, 0.85f, 0.5f), radius * 3f, 4f, 0.6f);
            SoftFlash.Make(ground + Vector3.up * 2.6f, new Vector2(radius * 0.9f, 8.5f), new Color(1.5f, 1.25f, 0.75f, 0.55f), 0.55f);
            SoftFlash.Make(ground + Vector3.up * 0.5f, new Vector2(radius * 3f, radius * 0.9f), new Color(1.5f, 1.25f, 0.75f, 0.5f), 0.45f);
            foreach ((float ring, int count, float fast) in new[] { (0.35f, 70, 8f), (0.65f, 110, 6f), (1f, 150, 4.5f) })
            {
                ParticleSystem grass = Puff(go.transform, "Grass", new Color(1f, 0.84f, 0.42f, 0.9f), 0.07f, 0.75f, fast * 0.4f, fast, count, 12f + ring * 14f, radius * ring);
                ParticleSystem.ShapeModule shape = grass.shape;
                shape.radiusThickness = 0.2f;
                Drag(grass, 3.5f);
                Streaks(grass, 4f, 0.2f);
                grass.Emit(count);
            }
            ParticleSystem haze = Puff(go.transform, "Haze", new Color(1f, 0.88f, 0.6f, 0.2f), 1.5f, 1f, 1f, 3.5f, 40, 70f, radius * 0.6f);
            Drag(haze, 2f);
            haze.Emit(36);
            Dust(ground, radius, 30);
            Sound(at, 3f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
        }

        // --- Surge of Faith -------------------------------------------------------------------------

        /// <summary>The fire in the bowl going off: a blast overhead that lights everything, spreading into a canopy of flame that comes down all round.</summary>
        private static void SurgeBlast(Vector3 at)
        {
            Explosion(at, 1.8f, new Color(2.8f, 1.2f, 0.3f, 1f), new Color(0.14f, 0.11f, 0.1f, 0.4f));
            FlameBurst(at, Vector3.up, 0.3f);
            ParticleSystem canopy = TorchFire("EldenheimCanopy");
            if (canopy == null)
            {
                return;
            }
            // Out flat, then down.
            canopy.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up));
            ParticleSystem.MainModule main = canopy.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(Combat.SurgeRadius * 1.2f, Combat.SurgeRadius * 2.4f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.95f);
            main.startSizeMultiplier *= 2.4f;
            main.gravityModifier = 1.1f;
            main.maxParticles = 500;
            ParticleSystem.ShapeModule shape = canopy.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 80f;
            shape.radius = 0.3f;
            Drag(canopy, 1.2f);
            canopy.Emit(220);
            Flash(canopy.transform, new Color(1f, 0.6f, 0.2f), 14f, 5f, 0.9f);
            Object.Destroy(canopy.gameObject, 1.6f);
        }

        /// <summary>An enemy this near the player, any of them; null for none.</summary>
        private Character Near(float reach)
        {
            Character me = _body.GetComponent<Character>();
            List<Character> near = Character.GetAllCharacters().FindAll(c => c != null && c != me && !c.IsDead() && (me == null || BaseAI.IsEnemy(me, c))
                                                                             && (c.transform.position - _body.position).sqrMagnitude < reach * reach);
            return near.Count > 0 ? near[Random.Range(0, near.Count)] : null;
        }

        // --- Solitary Moon Slash, Ancient Lightning Spear ---------------------------------------------

        /// <summary>Strokes of light thrown out round a point, every way, a flare across it.</summary>
        private static void StarBurst(Vector3 at, float size, Color colour)
        {
            var go = new GameObject("EldenheimStarBurst");
            go.transform.position = at;
            Object.Destroy(go, 1.5f);
            Color soft = new Color(Mathf.Min(1f, colour.r), Mathf.Min(1f, colour.g), Mathf.Min(1f, colour.b));
            int count = (int)(45f * size);
            ParticleSystem rays = PuffRound(go.transform, "Rays", new Color(soft.r, soft.g, soft.b, 0.75f), 0.09f * size, 0.32f, size * 3f, size * 9f, count, 0.15f);
            Streaks(rays, 3.5f, 0.14f);
            Drag(rays, 3f);
            rays.Emit(count);
            Flash(go.transform, soft, size * 4f, 4f, 0.35f);
            SoftFlash.Make(at, new Vector2(size * 4f, size * 0.22f), new Color(colour.r, colour.g, colour.b, 0.8f), 0.25f);
            SoftFlash.Make(at, new Vector2(size * 1.5f, size * 1.5f), new Color(colour.r, colour.g, colour.b, 0.6f), 0.25f);
        }
    }

    /// <summary>How a flying slash is drawn (TornSheet).</summary>
    public struct Slash
    {
        /// <summary>Tip to tip (m), how far its sheet trails behind its edge (m), how far its flanks spread (of that).</summary>
        public float Size, Deep, Spread;
        /// <summary>90: upright, 0: flat.</summary>
        public float Roll;
        /// <summary>The bright edge's colour and width (HDR), and the sheet's.</summary>
        public Color Edge, Sheet;
        public float EdgeWidth;
        /// <summary>Its wisps stream back from the edge (else they run along it).</summary>
        public bool Feather;
        /// <summary>Its edge broken up, this far (m).</summary>
        public float Jagged;
    }

    /// <summary>
    /// A flying slash: a bowed bright edge with a torn, see-through sheet streaming off it in two flanks (so it shows from behind as from the
    /// side), that breaks into wisps as it goes and where it ends.
    /// </summary>
    public class TornSheet : MonoBehaviour
    {
        private const int Along = 36, Back = 7;
        private const float Linger = 0.3f;
        private Slash _look;
        private Transform _shot;
        private Vector3 _last, _speed;
        private float _start, _life, _seed, _ended = -1f;
        private Mesh _mesh;
        private Material _mat, _edgeMat;
        private LineRenderer _edge;
        private readonly Vector3[] _v = new Vector3[(Along + 1) * (Back + 1) * 2];
        private readonly Color[] _c = new Color[(Along + 1) * (Back + 1) * 2];
        private readonly Vector2[] _uv = new Vector2[(Along + 1) * (Back + 1) * 2];

        /// <summary>On a shot that flies for life seconds.</summary>
        public static TornSheet Make(Transform shot, Slash look, float life)
        {
            TornSheet s = new GameObject("EldenheimTornSheet").AddComponent<TornSheet>();
            s._look = look;
            s._shot = shot;
            s._last = shot.position;
            s._start = Time.time;
            s._life = life;
            s._seed = Random.Range(0f, 60f);
            s.transform.SetPositionAndRotation(shot.position, shot.rotation * Quaternion.Euler(0f, 0f, look.Roll));
            var tri = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                for (int i = 0; i < Along; i++)
                {
                    for (int k = 0; k < Back; k++)
                    {
                        int a = (side * (Along + 1) + i) * (Back + 1) + k, b = a + Back + 1;
                        tri.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                    }
                }
            }
            s._mesh = new Mesh { name = "EldenheimTornSheet" };
            s._mesh.MarkDynamic();
            s._mesh.vertices = s._v;
            s._mesh.SetTriangles(tri, 0);
            s.gameObject.AddComponent<MeshFilter>().sharedMesh = s._mesh;
            MeshRenderer r = s.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = s._mat = SkillFx.Unlit(new Color(look.Sheet.r, look.Sheet.g, look.Sheet.b, 1f), false);
            s._mat.mainTexture = SkillFx.Torn();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._edge = new GameObject("Edge").AddComponent<LineRenderer>();
            s._edge.transform.SetParent(s.transform, false);
            s._edge.useWorldSpace = false;
            s._edge.sharedMaterial = s._edgeMat = SkillFx.Unlit(look.Edge, false);
            s._edge.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._edge.positionCount = Along + 1;
            s._edge.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));
            s._edge.widthMultiplier = look.EdgeWidth;
            s.LateUpdate();
            return s;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            Shot shot = _shot != null ? _shot.GetComponent<Shot>() : null;
            if (_ended < 0f && shot != null && !shot.Ended)
            {
                transform.SetPositionAndRotation(_shot.position, _shot.rotation * Quaternion.Euler(0f, 0f, _look.Roll));
                _speed = (_shot.position - _last) / dt;
                _last = _shot.position;
            }
            else
            {
                if (_ended < 0f)
                {
                    _ended = Time.time;
                    // (Carried on a little, as wind is.)
                    _speed *= 0.18f;
                }
                transform.position += _speed * dt;
            }
            float gone = _ended < 0f ? 0f : (Time.time - _ended) / Linger;
            if (gone >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mesh);
                Destroy(_mat);
                Destroy(_edgeMat);
                return;
            }
            float age = Time.time - _start, t = Mathf.Clamp01(age / Mathf.Max(0.1f, _life));
            // Opening out of the blow, then torn the more, the further it has gone.
            float open = Mathf.SmoothStep(0.35f, 1f, age / 0.08f), tear = 0.45f * t * t + 0.75f * gone, fade = (1f - gone) * Mathf.Clamp01(age / 0.03f + 0.3f);
            float half = _look.Size * 0.5f * open, deep = _look.Deep * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(age / 0.14f));
            const float bow = 62f * Mathf.Deg2Rad;
            float round = half / Mathf.Sin(bow);
            for (int i = 0; i <= Along; i++)
            {
                float u = i / (float)Along * 2f - 1f, a = u * bow, end = 1f - u * u;
                float nick = _look.Jagged > 0f ? (Mathf.PerlinNoise(_seed + u * 9f, _seed + 3f) - 0.5f) * 2f * _look.Jagged * Mathf.Sqrt(end) : 0f;
                var lead = new Vector3(Mathf.Sin(a) * round, 0f, (Mathf.Cos(a) - Mathf.Cos(bow)) * round - half * 0.5f + nick);
                _edge.SetPosition(i, lead);
                // Longer wisps and shorter, side by side.
                float ragged = 0.55f + 0.9f * Mathf.PerlinNoise(_seed + u * 6f, _seed + age * 3f);
                for (int k = 0; k <= Back; k++)
                {
                    float h = k / (float)Back, far = h * deep * ragged * (0.35f + 0.65f * end);
                    float wave = (Mathf.PerlinNoise(_seed + u * 3f, age * 5f + h * 2f) - 0.5f) * 0.25f * far;
                    float body = end * (1f - h) * (0.35f + 0.65f * (1f - h)) * fade;
                    float hole = Mathf.PerlinNoise(_seed + 30f + u * 7f, h * 3f + age * 2f);
                    float alpha = _look.Sheet.a * body * Mathf.Clamp01((hole - tear) * 4f + 1f - tear);
                    for (int side = 0; side < 2; side++)
                    {
                        int n = (side * (Along + 1) + i) * (Back + 1) + k;
                        float way = side == 0 ? 1f : -1f;
                        _v[n] = new Vector3(lead.x * (1f + 0.12f * h), way * far * _look.Spread * (1f - 0.35f * h) + wave, lead.z - far);
                        _c[n] = new Color(1f, 1f, 1f, alpha);
                        _uv[n] = _look.Feather ? new Vector2(h * 0.8f + _seed + age * 1.5f, u * 0.9f + side * 0.37f) : new Vector2(u * 0.8f + _seed + side * 0.4f, h * 0.7f + side * 0.31f + age * 0.8f);
                    }
                }
            }
            _mesh.vertices = _v;
            _mesh.colors = _c;
            _mesh.uv = _uv;
            _mesh.RecalculateBounds();
            _edgeMat.color = new Color(_look.Edge.r, _look.Edge.g, _look.Edge.b, _look.Edge.a * fade * fade * (1f - 0.35f * t));
        }
    }

    /// <summary>A broken shell of wind: curved strokes lying on a sphere, swelling out and fading; or a ring of them, whirling (Ring).</summary>
    public class WindShell : MonoBehaviour
    {
        private const int Points = 14;
        private Mesh _mesh;
        private Material _mat;
        private Color _colour;
        private float _start, _radius, _life, _spin;

        public static void Make(Vector3 at, float radius, Color colour, int strokes, float life) => Make(null, at, radius, colour, strokes, life, 0f);

        /// <summary>Strokes in a loose ring about the z of what it is on, turning (degrees a second): a whirl that keeps its size.</summary>
        public static void Ring(Transform on, Vector3 at, float radius, Color colour, int strokes, float life, float spin) => Make(on, at, radius, colour, strokes, life, spin);

        private static void Make(Transform on, Vector3 at, float radius, Color colour, int strokes, float life, float spin)
        {
            WindShell w = new GameObject("EldenheimWindShell").AddComponent<WindShell>();
            w.transform.SetParent(on, false);
            w.transform.localPosition = at;
            w._spin = spin;
            w._radius = radius;
            w._colour = colour;
            w._life = life;
            w._start = Time.time;
            var v = new List<Vector3>();
            var c = new List<Color>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            for (int s = 0; s < strokes; s++)
            {
                // Each its own stretch of a great circle, leaning its own way.
                Quaternion turn = spin == 0f ? Random.rotationUniform : Quaternion.Euler(90f + Random.Range(-14f, 14f), Random.Range(-14f, 14f), 0f);
                float from = Random.Range(0f, 360f), arc = Random.Range(45f, 120f), wide = Random.Range(0.03f, 0.1f), bright = Random.Range(0.35f, 1f), off = Random.Range(spin == 0f ? 0.86f : 0.6f, 1.04f), row = Random.value;
                for (int i = 0; i < Points; i++)
                {
                    float u = i / (Points - 1f), thin = Mathf.Sin(u * Mathf.PI);
                    Vector3 p = turn * (Quaternion.AngleAxis(from + arc * u, Vector3.up) * Vector3.forward) * off, across = turn * Vector3.up * (wide * thin);
                    v.Add(p - across);
                    v.Add(p + across);
                    c.Add(new Color(1f, 1f, 1f, bright * thin));
                    c.Add(new Color(1f, 1f, 1f, bright * thin * 0.25f));
                    uv.Add(new Vector2(u, row));
                    uv.Add(new Vector2(u, row + 0.12f));
                    if (i > 0)
                    {
                        int k = v.Count - 4;
                        tri.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
                    }
                }
            }
            w._mesh = new Mesh { name = "EldenheimWindShell" };
            w._mesh.SetVertices(v);
            w._mesh.SetColors(c);
            w._mesh.SetUVs(0, uv);
            w._mesh.SetTriangles(tri, 0);
            w._mesh.RecalculateBounds();
            w.gameObject.AddComponent<MeshFilter>().sharedMesh = w._mesh;
            MeshRenderer r = w.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = w._mat = SkillFx.Unlit(colour, false);
            w._mat.mainTexture = SkillFx.Torn();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            w.Update();
        }

        private void Update()
        {
            float t = (Time.time - _start) / _life;
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mesh);
                Destroy(_mat);
                return;
            }
            transform.localScale = Vector3.one * (_radius * (_spin != 0f ? 0.8f + 0.2f * t : 1f - 0.8f * (1f - t) * (1f - t)));
            if (_spin != 0f)
            {
                transform.localRotation = Quaternion.AngleAxis(_spin * (Time.time - _start), Vector3.forward);
            }
            _mat.color = new Color(_colour.r, _colour.g, _colour.b, _colour.a * Mathf.Clamp01(t / 0.1f) * (1f - t));
        }
    }

    /// <summary>A flower thrown open low over the ground: three rings of pointed petals of light, the outer the lower, springing out and fading.</summary>
    public class Petals : MonoBehaviour
    {
        private const float Life = 0.65f;
        private Mesh _mesh;
        private Material _mat;
        private Color _colour;
        private float _start, _radius;

        public static void Make(Vector3 at, float radius, Color colour)
        {
            Petals p = new GameObject("EldenheimPetals").AddComponent<Petals>();
            p.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            p._radius = radius;
            p._colour = colour;
            p._start = Time.time;
            var v = new List<Vector3>();
            var c = new List<Color>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            const int steps = 6;
            for (int ring = 0; ring < 3; ring++)
            {
                int count = 9 + ring * 4;
                for (int k = 0; k < count; k++)
                {
                    float lift = 52f - ring * 19f + Random.Range(-6f, 6f), length = (0.55f + ring * 0.22f) * Random.Range(0.8f, 1.1f), wide = 0.075f * length;
                    Quaternion way = Quaternion.Euler(0f, (k + ring * 0.4f) * 360f / count + Random.Range(-5f, 5f), 0f);
                    for (int i = 0; i <= steps; i++)
                    {
                        // Up and over, its point drooping.
                        float u = i / (float)steps, a = lift * Mathf.Deg2Rad, w = wide * Mathf.Sin(Mathf.Pow(u, 0.7f) * Mathf.PI) * (1f - 0.3f * u);
                        var mid = new Vector3(0f, Mathf.Sin(a) * length * (u - 0.35f * u * u), Mathf.Cos(a) * length * u);
                        // (A keel along its middle: seen flat or side on.)
                        v.Add(way * (mid + Vector3.left * w));
                        v.Add(way * (mid - Vector3.up * (w * 0.5f)));
                        v.Add(way * (mid + Vector3.right * w));
                        float bright = Mathf.Clamp01(u * 5f) * (1f - 0.55f * u);
                        // Bright at their edges, darker and pinker out to the point.
                        Color edge = Color.Lerp(new Color(1f, 0.95f, 0.8f), new Color(0.95f, 0.45f, 0.6f), u);
                        c.Add(new Color(edge.r, edge.g, edge.b, bright));
                        c.Add(new Color(edge.r * 0.8f, edge.g * 0.5f, edge.b * 0.5f, bright * 0.3f));
                        c.Add(new Color(edge.r, edge.g, edge.b, bright));
                        float row = k * 0.17f + ring * 0.31f;
                        uv.Add(new Vector2(u, row));
                        uv.Add(new Vector2(u, row + 0.1f));
                        uv.Add(new Vector2(u, row + 0.2f));
                        if (i > 0)
                        {
                            int n = v.Count - 6;
                            tri.AddRange(new[] { n, n + 1, n + 3, n + 1, n + 4, n + 3, n + 1, n + 2, n + 4, n + 2, n + 5, n + 4 });
                        }
                    }
                }
            }
            p._mesh = new Mesh { name = "EldenheimPetals" };
            p._mesh.SetVertices(v);
            p._mesh.SetColors(c);
            p._mesh.SetUVs(0, uv);
            p._mesh.SetTriangles(tri, 0);
            p._mesh.RecalculateBounds();
            p.gameObject.AddComponent<MeshFilter>().sharedMesh = p._mesh;
            MeshRenderer r = p.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = p._mat = SkillFx.Unlit(colour, false);
            p._mat.mainTexture = SkillFx.Torn();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.Update();
        }

        private void Update()
        {
            float t = (Time.time - _start) / Life;
            if (t >= 1f)
            {
                Destroy(gameObject);
                Destroy(_mesh);
                Destroy(_mat);
                return;
            }
            float shut = Mathf.Max(0f, 1f - t / 0.25f);
            float open = _radius * (1f - shut * shut);
            transform.localScale = new Vector3(open, open * (1f - 0.4f * t), open);
            _mat.color = new Color(_colour.r, _colour.g, _colour.b, _colour.a * Mathf.Clamp01((1f - t) / 0.7f));
        }
    }

    /// <summary>
    /// A great bolt of lightning held still: a white-hot jagged shaft along its z, its glow, arcs branching off it all round, struck anew
    /// every few hundredths.
    /// </summary>
    public class JaggedBolt : MonoBehaviour
    {
        private const int Points = 13, Arcs = 9, ArcPoints = 6;
        private const float Every = 0.045f;
        private LineRenderer[] _shafts, _arcs;
        private Material _core, _glow;
        private Light _light;
        private float _length, _next;

        /// <summary>This long, its middle at the transform's own place.</summary>
        public static JaggedBolt Make(Transform on, float length, Color glow)
        {
            JaggedBolt b = new GameObject("EldenheimBolt").AddComponent<JaggedBolt>();
            b.transform.SetParent(on, false);
            b._length = length;
            b._core = SkillFx.Unlit(new Color(3.2f, 2.3f, 2f, 1f), false);
            b._glow = SkillFx.Unlit(glow, false);
            b._shafts = new[] { b.Line(b._glow, 0.34f, Points, 0.35f), b.Line(b._glow, 0.2f, Points, 0.9f), b.Line(b._core, 0.1f, Points, 1f) };
            b._arcs = new LineRenderer[Arcs];
            for (int i = 0; i < Arcs; i++)
            {
                b._arcs[i] = b.Line(i % 3 == 0 ? b._core : b._glow, 0.045f, ArcPoints, 0.9f);
            }
            b._light = new GameObject("Light").AddComponent<Light>();
            b._light.transform.SetParent(b.transform, false);
            b._light.type = LightType.Point;
            b._light.color = new Color(1f, 0.22f, 0.14f);
            b._light.range = 5f + length * 2f;
            b.Update();
            return b;
        }

        private LineRenderer Line(Material m, float width, int points, float alpha)
        {
            LineRenderer r = new GameObject("Line").AddComponent<LineRenderer>();
            r.transform.SetParent(transform, false);
            r.useWorldSpace = false;
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.positionCount = points;
            r.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.35f, 1f), new Keyframe(0.75f, 0.8f), new Keyframe(1f, 0f));
            r.widthMultiplier = width;
            r.startColor = r.endColor = new Color(1f, 1f, 1f, alpha);
            return r;
        }

        private void Update()
        {
            if (Time.time < _next)
            {
                return;
            }
            _next = Time.time + Every;
            _light.intensity = Random.Range(1.8f, 3f);
            var shaft = new Vector3[Points];
            for (int k = 0; k < Points; k++)
            {
                float u = k / (Points - 1f);
                Vector2 off = Random.insideUnitCircle * (0.13f * Mathf.Sin(u * Mathf.PI));
                shaft[k] = new Vector3(off.x, off.y, (u - 0.5f) * _length);
            }
            foreach (LineRenderer r in _shafts)
            {
                r.SetPositions(shaft);
            }
            foreach (LineRenderer r in _arcs)
            {
                Vector3 at = shaft[Random.Range(1, Points - 2)], way = ((Vector3)Random.insideUnitCircle.normalized + Vector3.forward * Random.Range(-0.5f, 1.2f)).normalized * Random.Range(0.08f, 0.2f);
                for (int k = 0; k < ArcPoints; k++)
                {
                    r.SetPosition(k, at);
                    at += way + Random.insideUnitSphere * 0.09f;
                }
            }
        }

        private void OnDestroy()
        {
            Destroy(_core);
            Destroy(_glow);
        }
    }
}
