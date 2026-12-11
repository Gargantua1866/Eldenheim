using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Wolf's Assault's burst of frost and Waves of Darkness' waves, after their GIFs on the wiki. ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        private static Material _star;

        /// <summary>A four-pointed glint.</summary>
        private static Material Star()
        {
            if (_star != null)
            {
                return _star;
            }
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "EldenheimStar", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / size * 2f - 1f), v = Mathf.Abs((y + 0.5f) / size * 2f - 1f), r = Mathf.Sqrt(u * u + v * v);
                    float rays = Mathf.Exp(-v * 28f) * Mathf.Clamp01(1f - u) + Mathf.Exp(-u * 28f) * Mathf.Clamp01(1f - v);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Exp(-r * r * 40f) + rays * 0.7f) * Mathf.Clamp01((1f - r) * 4f)));
                }
            }
            tex.Apply(true);
            _star = Unlit(Color.white, true);
            _star.mainTexture = tex;
            return _star;
        }

        private static Mesh _splinter;
        private static Material _ice;

        /// <summary>A system's particles as splinters of ice, this long (m), tumbling.</summary>
        public static void Splinters(ParticleSystem ps, float least, float most)
        {
            if (_splinter == null)
            {
                var p = new[] { Vector3.up * 0.5f, Vector3.down * 0.5f, new Vector3(0.1f, 0.12f, 0f), new Vector3(-0.05f, 0.05f, 0.06f), new Vector3(-0.05f, -0.05f, -0.06f) };
                _splinter = new Mesh
                {
                    name = "EldenheimSplinter", vertices = p,
                    triangles = new[] { 0, 2, 3, 0, 3, 4, 0, 4, 2, 1, 3, 2, 1, 4, 3, 1, 2, 4 },
                    // (Each corner its own shade: unlit, one shade showed no facets.)
                    colors = new[] { Color.white, new Color(0.6f, 0.8f, 1f), new Color(0.8f, 0.92f, 1f), new Color(0.45f, 0.65f, 0.95f), new Color(0.95f, 1f, 1f) },
                };
                _splinter.RecalculateBounds();
            }
            ParticleSystem.MainModule main = ps.main;
            main.startSize = new ParticleSystem.MinMaxCurve(least, most);
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-5f, 5f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = _splinter;
            r.sharedMaterial = _ice = _ice != null ? _ice : Unlit(Color.white, false);
        }

        /// <summary>
        /// Frost bursting: a ball of white light and rays, mist thrown up out of it in curling plumes that fills the place, then glints of frost
        /// left hanging in the air. white: how thick its mist and light are.
        /// </summary>
        private static void FrostBurst(Vector3 at, float radius, float white)
        {
            var go = new GameObject("EldenheimFrostBurst");
            go.transform.position = at;
            Object.Destroy(go, 4f);
            Flash(go.transform, new Color(0.75f, 0.9f, 1f), radius * 4f, 5f * white, 0.8f);
            SoftFlash.Make(at, Vector2.one * (radius * 2.4f), new Color(1.6f, 2f, 2.4f, 0.9f * white), 0.3f);
            ParticleSystem rays = PuffRound(go.transform, "Rays", new Color(0.85f, 0.95f, 1f, 0.8f * white), 0.14f, 0.4f, radius * 3f, radius * 8f, 120, 0.3f);
            Streaks(rays, 3.5f, 0.12f);
            Drag(rays, 3f);
            rays.Emit(90);
            WindShell.Make(at, radius, new Color(1.5f, 1.9f, 2.4f, 0.8f * white), 26, 0.45f);
            // Out low along the ground, and up in plumes.
            ParticleSystem mist = Puff(go.transform, "Mist", new Color(0.8f, 0.9f, 1f, 0.42f * white), radius * 0.8f, 1.3f, radius * 0.2f, radius * 1f, 120, 78f, 0.5f);
            Slowing(mist);
            mist.Emit(110);
            ParticleSystem plumes = Puff(go.transform, "Plumes", new Color(0.88f, 0.95f, 1f, 0.5f * white), radius * 0.2f, 0.8f, radius * 0.7f, radius * 1.9f, 90, 60f, 0.5f);
            Streaks(plumes, 3.5f, 0.12f);
            Slowing(plumes);
            plumes.Emit(70);
            ParticleSystem glints = PuffRound(go.transform, "Glints", new Color(0.85f, 0.95f, 1f, 1f), 0.26f, 1.7f, radius * 0.2f, radius * 0.95f, 240, 0.5f);
            Slowing(glints);
            ParticleSystem.MainModule falls = glints.main;
            falls.gravityModifier = 0.02f;
            falls.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.38f);
            glints.GetComponent<ParticleSystemRenderer>().sharedMaterial = Star();
            glints.Emit(220);
        }

        /// <summary>
        /// One of Waves of Darkness' waves: a dome of violet light swelling out to what it strikes, its crest bright on the ground, dark violet
        /// smoke rolling under it, shafts of light and of darkness standing up where it passes, sparks on the ground.
        /// </summary>
        private static void DarkWave(Vector3 at, float radius)
        {
            GroundRing.Make(at, radius, new Color(0.75f, 0.45f, 1.5f, 0.6f), 0f, 0.7f, false, motes: true);
            RimSphere.Make(at, radius, new Color(0.8f, 0.45f, 1.7f, 0.4f));
            WindShell.Make(at, radius, new Color(1.1f, 0.65f, 2.2f, 0.9f), 34, 0.65f);
            Vector3 ground = Combat.GroundAt(at + Vector3.up);
            var go = new GameObject("EldenheimDarkWave");
            go.transform.position = ground + Vector3.up * 0.25f;
            Object.Destroy(go, 3f);
            Flash(go.transform, new Color(0.5f, 0.35f, 1f), radius * 2.5f, 2.5f, 0.6f);
            SoftFlash.Make(at + Vector3.up * 0.4f, new Vector2(radius * 1.2f, radius * 0.6f), new Color(0.9f, 0.7f, 1.8f, 0.6f), 0.25f);
            foreach ((Color c, float size, int count) in new[] { (new Color(0.42f, 0.18f, 0.8f, 0.4f), 0.45f, 70), (new Color(0.06f, 0.01f, 0.12f, 0.5f), 0.35f, 34) })
            {
                ParticleSystem smoke = Puff(go.transform, "Smoke", c, radius * size, 1.1f, radius * 0.3f, radius * 1.05f, count, 82f, 0.4f);
                Slowing(smoke);
                smoke.Emit(count);
            }
            ParticleSystem sparks = Puff(go.transform, "Sparks", new Color(0.85f, 0.6f, 1f, 1f), 0.08f, 1f, radius * 0.3f, radius * 1.3f, 90, 80f, 0.4f);
            Slowing(sparks);
            sparks.Emit(70);
            for (int k = 0; k < 9; k++)
            {
                bool dark = k % 3 == 2;
                float tall = Random.Range(2.5f, 4.5f);
                Vector3 foot = Combat.GroundAt(ground + Quaternion.AngleAxis(k * 40f + Random.Range(-14f, 14f), Vector3.up) * Vector3.forward * (radius * Random.Range(0.6f, 0.95f)) + Vector3.up);
                SoftFlash.Make(foot + Vector3.up * (tall * 0.4f), new Vector2(dark ? 0.8f : 0.6f, tall * 1.5f), dark ? new Color(0.02f, 0f, 0.05f, 1f) : new Color(0.62f, 0.45f, 1.5f, 0.9f), Random.Range(0.4f, 0.7f));
            }
        }
    }
}
