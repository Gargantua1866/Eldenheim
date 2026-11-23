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
    /// Storm Stomp's gust, the buffs' glow and Phantom Slash's phantom. Runs for every
    /// player (from its sim, synced for others); only the owner's shots strike and only
    /// the owner spawns Valheim's (networked) sound and effect prefabs.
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

        /// <summary>Damage taken now, as a multiplier: the Stamp's brace (0.6), else 1.</summary>
        public float DamageTaken { get; private set; } = 1f;

        /// <summary>Phantom Slash: how far ahead its phantom swings (the blades strike there), zero without one.</summary>
        public Vector3 PhantomOffset { get; private set; }

        private static string SkillOf(ActionId id) => id.Skill >= 0 && id.Skill < ErData.Skills.Length ? ErData.Skills[id.Skill].Name : null;

        // The Stamp's brace: from its 6th frame to its 30th, 40% less damage taken (ESTIMATED: ER's
        // stamps take less damage as they stomp), with white smoke off the body.
        private const float BraceFrom = 6f, BraceTo = 30f, BraceTaken = 0.6f;

        /// <summary>
        /// Each frame, after the sim ticked. shoot strikes for the owner (null for others), boost is the owner's
        /// pending damage boost (null for others: then from the sim, a buff's part till the next attack).
        /// </summary>
        public void Update(SimPlayer p, Combat.Blade right, Combat.Blade left, bool local,
                           System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot, float? boost)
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
                Started(p.Act.Id, local);
            }
            _acting = acting;
            _act = acting ? p.Act.Id : default;
            _f = f;

            DamageTaken = 1f;
            bool bracing = false;
            string skill = acting ? SkillOf(p.Act.Id) : null;
            bool full = acting && SimPlayer.FullSkill(p.Act.Id);
            if (full)
            {
                if (skill == "Stamp" && p.Act.Id.Kind == AttackKind.Skill1 && f >= BraceFrom && f < BraceTo)
                {
                    bracing = true;
                    DamageTaken = BraceTaken;
                    if (from < BraceFrom && local)
                    {
                        Fx(_body.position + Vector3.up, "sfx_stafffrostorbs_shield_spawn", "sfx_perfectblock");
                    }
                }
                Hit[] hits = p.Act.Id.Def().Hits;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (from < hits[i].From && f >= hits[i].From)
                    {
                        Window(p, skill, hits, i, local, shoot);
                    }
                }
            }
            Smoke(bracing);
            Glow(GlowStrength(p, skill, full, fresh, boost), right, left);
            Phantom(p, skill, full, f);
        }

        private void Started(ActionId id, bool local)
        {
            if (!SimPlayer.FullSkill(id))
            {
                return;
            }
            string skill = SkillOf(id);
            Vector3 at = _body.position + Vector3.up;
            // The leaps (Lion's Claws, Giant Hunt): Valheim's heavy whooshes as they go.
            if (local && (skill == "Lion's Claw" || skill == "Savage Lion's Claw"))
            {
                Fx(at, "sfx_fenring_jump_start", "sfx_battleaxe_swing_wosh");
            }
            else if (local && skill == "Giant Hunt")
            {
                Fx(at, "sfx_frozenking_attackmelee_double_whoosh_lead", "sfx_battleaxe_swing_wosh");
            }
            if (skill == "Phantom Slash")
            {
                StartPhantom();
            }
        }

        /// <summary>A hit window opening in a part paid in full.</summary>
        private void Window(SimPlayer p, string skill, Hit[] hits, int i, bool local, System.Func<Hit, float, System.Func<Collider, Vector3, bool>> shoot)
        {
            Vector3 at = _body.position + Vector3.up;
            Hit h = hits[i];
            if (h.Throw != 3)
            {
                if (!local || i > 0 && hits.Take(i).Any(o => o.Throw != 3))
                {
                    return;
                }
                // The leaps' landing blow.
                if (skill == "Lion's Claw" || skill == "Savage Lion's Claw")
                {
                    Fx(at + _body.forward * 1.5f, "sfx_seeker_brute_groundslam_impact", "sfx_sledge_iron_hit");
                }
                else if (skill == "Giant Hunt")
                {
                    Fx(at + _body.forward, "sfx_frozenking_attackmelee_single_impact", "sfx_sledge_iron_hit");
                }
                return;
            }
            switch (skill)
            {
                case "Storm Blade":
                    Shot.Wind(_body.position + Vector3.up * 1.1f + _body.forward * 0.6f, _body.forward, shoot?.Invoke(h, 1f));
                    break;
                case "Vacuum Slice":
                    Shot.Crescent(_body.position + Vector3.up * 1.1f + _body.forward * 0.6f, _body.forward, _body.right, shoot?.Invoke(h, 1f));
                    break;
                case "Storm Stomp":
                    if (local)
                    {
                        Fx(at, "sfx_frozenking_frozentwirl_wind", "sfx_frozenking_frozentwirl_tornado");
                    }
                    break;
            }
        }

        // --- Valheim's prefabs (networked: the owner's copy shows for everyone) ---------

        private static readonly HashSet<string> Missing = new HashSet<string>();

        /// <summary>The first of these prefabs ZNetScene has, made at a point (others report once).</summary>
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

        public static Material Unlit(Color tint, bool soft)
        {
            var m = new Material(Shader.Find("Sprites/Default")) { color = tint };
            if (soft)
            {
                m.mainTexture = Soft();
            }
            return m;
        }

        /// <summary>A world-space particle system that emits only when told (rate, or over distance).</summary>
        public static ParticleSystem Particles(Transform parent, string name, Color color, float size, float life, float speed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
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
            ps.GetComponent<ParticleSystemRenderer>().material = Unlit(Color.white, true);
            ps.Play();
            return ps;
        }

        // --- The Stamp's brace: white smoke off the body --------------------------------

        private ParticleSystem _smoke;

        private void Smoke(bool on)
        {
            if (_smoke == null && !on)
            {
                return;
            }
            if (_smoke == null)
            {
                _smoke = Particles(_body, "EldenheimBraceSmoke", new Color(0.95f, 0.95f, 0.97f, 0.55f), 0.7f, 0.9f, 0.4f);
                _smoke.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                ParticleSystem.ShapeModule shape = _smoke.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.55f, 1.6f, 0.45f);
                ParticleSystem.VelocityOverLifetimeModule rise = _smoke.velocityOverLifetime;
                rise.enabled = true;
                rise.space = ParticleSystemSimulationSpace.World;
                rise.y = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
                rise.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            }
            ParticleSystem.EmissionModule emission = _smoke.emission;
            emission.rateOverTime = on ? 70f : 0f;
        }

        // --- Determination, Royal Knight's Resolve: the weapon glows white till the boost goes -----

        private float _glowUntil;
        private float _glowStrength;
        private bool _glowSpent;
        private ParticleSystem _glowPs;
        private Light _glowLight;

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

        private void Glow(float strength, Combat.Blade right, Combat.Blade left)
        {
            Combat.Blade b = right != null && right.Valid && right.Item != null ? right : left != null && left.Valid && left.Item != null ? left : null;
            if (_glowPs == null && strength <= 0f)
            {
                return;
            }
            if (_glowPs == null)
            {
                _glowPs = Particles(_body, "EldenheimBladeGlow", new Color(1f, 1f, 1f, 0.8f), 0.12f, 0.35f, 0.05f);
                ParticleSystem.ShapeModule shape = _glowPs.shape;
                shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
                shape.radius = 0.5f;
                var lit = new GameObject("EldenheimBladeLight");
                lit.transform.SetParent(_body, false);
                _glowLight = lit.AddComponent<Light>();
                _glowLight.type = LightType.Point;
                _glowLight.color = new Color(0.9f, 0.95f, 1f);
                _glowLight.range = 2.5f;
            }
            bool on = strength > 0f && b != null;
            ParticleSystem.EmissionModule emission = _glowPs.emission;
            emission.rateOverTime = on ? 60f + 140f * strength : 0f;
            _glowLight.enabled = on;
            if (!on)
            {
                return;
            }
            Vector3 mid = (b.A + b.B) * 0.5f, along = b.B - b.A;
            _glowPs.transform.position = mid;
            if (along.sqrMagnitude > 1e-6f)
            {
                // The edge runs along its local x.
                _glowPs.transform.rotation = Quaternion.FromToRotation(Vector3.right, along.normalized);
            }
            ParticleSystem.ShapeModule s = _glowPs.shape;
            s.radius = Mathf.Max(along.magnitude * 0.5f, 0.05f);
            _glowLight.transform.position = mid;
            _glowLight.intensity = 0.8f + 1.6f * strength;
        }

        // --- Phantom Slash: a bright white copy of the player, swinging ahead ---------------

        private GameObject _phantom;
        private Transform[] _from, _to;
        private Material _phantomMat;
        private float _phantomAt;

        /// <summary>The phantom: ahead from 1 m to 2.2 m by the part's first blow (it lunges), fading out at the end.</summary>
        private void Phantom(SimPlayer p, string skill, bool full, float f)
        {
            if (_phantom == null)
            {
                PhantomOffset = Vector3.zero;
                return;
            }
            if (!full || skill != "Phantom Slash")
            {
                EndPhantom();
                return;
            }
            ActionDef def = p.Act.Id.Def();
            float strike = def.FirstHit?.From ?? def.Total * 0.5f;
            float u = Mathf.Clamp01(f / Mathf.Max(strike, 1f));
            PhantomOffset = _body.forward * Mathf.Lerp(1f, 2.2f, u * u * (3f - 2f * u));
            float alpha = Mathf.Clamp01((Time.time - _phantomAt) / 0.15f) * Mathf.Clamp01((def.Total - 8f - f) / 12f);
            _phantomMat.color = new Color(2.2f, 2.3f, 2.5f, 0.42f * alpha);
        }

        /// <summary>After the pose is written: the phantom takes the player's pose, ahead of them.</summary>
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
            _phantom.transform.SetPositionAndRotation(_visual.transform.position + PhantomOffset, _visual.transform.rotation);
        }

        private void StartPhantom()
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
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps != null && ps.gameObject != copy)
                {
                    Object.DestroyImmediate(ps.gameObject);
                }
            }
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c is Behaviour || c is Collider || c is Rigidbody || c.GetType().Name == "Cloth" || c is TrailRenderer || c is LineRenderer)
                {
                    Object.DestroyImmediate(c);
                }
            }
            _phantomMat = Unlit(new Color(2.2f, 2.3f, 2.5f, 0f), false);
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(_phantomMat, Mathf.Max(r.sharedMaterials.Length, 1)).ToArray();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                }
            }
            copy.transform.SetParent(null, true);
            Object.Destroy(holder);
            copy.name = "EldenheimPhantom";
            copy.SetActive(true);
            _phantom = copy;
            _phantomAt = Time.time;
            LateUpdate();
        }

        private void EndPhantom()
        {
            if (_phantom != null)
            {
                Object.Destroy(_phantom);
                Object.Destroy(_phantomMat);
            }
            _phantom = null;
            PhantomOffset = Vector3.zero;
        }

        public void Destroy()
        {
            EndPhantom();
            if (_smoke != null)
            {
                Object.Destroy(_smoke.gameObject);
            }
            if (_glowPs != null)
            {
                Object.Destroy(_glowPs.gameObject);
                Object.Destroy(_glowLight.gameObject);
            }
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
        private static readonly int Solid = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
        private static readonly int Targets = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv");
        private Transform[] _spin;
        private float _turn;
        private ParticleSystem _wake;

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

        /// <summary>Storm Blade: a small whirl of wind, its ring facing the way it flies, two white threads spiralling round it. ESTIMATED: 16 m/s, 14 m.</summary>
        public static void Wind(Vector3 at, Vector3 dir, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimStormBladeShot", at, dir, 16f, 14f, 0.8f, strike);
            if (!_windLooked && ZNetScene.instance != null)
            {
                _windLooked = true;
                _windPrefab = ZNetScene.instance.GetPrefab("fx_fallenfalkyrie_spin")?.transform.Find("Swirl Edge")?.gameObject;
            }
            if (_windPrefab != null)
            {
                GameObject ring = Instantiate(_windPrefab, s.transform, false);
                foreach (Transform child in ring.transform)
                {
                    Destroy(child.gameObject);
                }
                // The prefab's ring lies flat (7 m round): stood up across the flight, 0.8 m round.
                ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                ring.transform.localScale = Vector3.one * (0.8f / 7f);
                foreach (ParticleSystem ps in ring.GetComponents<ParticleSystem>())
                {
                    ParticleSystem.MainModule main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.loop = true;
                    main.startColor = new Color(0.9f, 0.93f, 0.97f, 0.35f);
                    ps.Play();
                }
            }
            s._spin = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var thread = new GameObject("Thread" + i).transform;
                thread.SetParent(s.transform, false);
                TrailRenderer trail = thread.gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.45f;
                trail.minVertexDistance = 0.05f;
                trail.widthMultiplier = 0.05f;
                trail.material = SkillFx.Unlit(new Color(1.4f, 1.45f, 1.5f, 0.7f), false);
                trail.colorGradient = Fading();
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s._spin[i] = thread;
            }
            s.Spin(0f);
        }

        /// <summary>Vacuum Slice: a thin white crescent, flat across the flight, leaving a thin wake. ESTIMATED: 32 m/s, 16 m.</summary>
        public static void Crescent(Vector3 at, Vector3 dir, Vector3 right, System.Func<Collider, Vector3, bool> strike)
        {
            Shot s = Make("EldenheimVacuumSliceShot", at, dir, 32f, 16f, 1.1f, strike);
            var blade = new GameObject("Crescent");
            blade.transform.SetParent(s.transform, false);
            blade.AddComponent<MeshFilter>().sharedMesh = CrescentMesh();
            MeshRenderer r = blade.AddComponent<MeshRenderer>();
            r.sharedMaterial = SkillFx.Unlit(new Color(2f, 2.05f, 2.15f, 0.85f), false);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s._wake = SkillFx.Particles(s.transform, "Wake", new Color(1f, 1f, 1f, 0.7f), 0.06f, 0.3f, 0.1f);
            ParticleSystem.ShapeModule shape = s._wake.shape;
            shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
            shape.radius = 0.5f;
            ParticleSystem.EmissionModule emission = s._wake.emission;
            emission.rateOverDistance = 14f;
        }

        private static Mesh _crescent;

        /// <summary>A crescent in the xz plane, bowed forward (+z): 1.1 m tip to tip, thickest (0.16 m) mid-way.</summary>
        private static Mesh CrescentMesh()
        {
            if (_crescent != null)
            {
                return _crescent;
            }
            const int n = 24;
            var v = new List<Vector3>();
            var tri = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, a = Mathf.Lerp(-65f, 65f, t) * Mathf.Deg2Rad;
                float thick = 0.16f * Mathf.Sin(t * Mathf.PI);
                v.Add(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a) - 0.7f) * 0.6f);
                v.Add(new Vector3(Mathf.Sin(a) * (1f - thick), 0f, (Mathf.Cos(a) - 0.7f) - thick) * 0.6f);
                if (i > 0)
                {
                    int k = i * 2;
                    tri.AddRange(new[] { k - 2, k - 1, k, k - 1, k + 1, k });
                }
            }
            _crescent = new Mesh { name = "EldenheimCrescent" };
            _crescent.SetVertices(v);
            _crescent.SetTriangles(tri, 0);
            _crescent.RecalculateBounds();
            return _crescent;
        }

        private static Gradient Fading()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private void Spin(float dt)
        {
            if (_spin == null)
            {
                return;
            }
            _turn += 900f * dt;
            for (int i = 0; i < _spin.Length; i++)
            {
                float a = (_turn + 180f * i) * Mathf.Deg2Rad;
                _spin[i].localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.45f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_gone > 0f)
            {
                // Ended: what it left (threads, wake) fades, then it goes.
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
                int n = Physics.OverlapCapsuleNonAlloc(from, to, _radius, Overlap, Targets, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    GameObject go = Projectile.FindHitObject(Overlap[i]);
                    if (go != null && !_struck.Contains(go) && go.GetComponent<Character>() != null && _strike(Overlap[i], to))
                    {
                        _struck.Add(go);
                    }
                }
            }
            _range -= _speed * dt;
            bool blocked = Physics.Linecast(from, to, out RaycastHit wall, Solid, QueryTriggerInteraction.Ignore);
            transform.position = blocked ? wall.point : to;
            Spin(dt);
            if (_range <= 0f || blocked)
            {
                _gone = 0.5f;
                foreach (Transform child in transform)
                {
                    if (child.GetComponent<TrailRenderer>() == null && child.GetComponent<ParticleSystem>() == null)
                    {
                        child.gameObject.SetActive(false);
                    }
                    else if (child.GetComponent<ParticleSystem>() is ParticleSystem ps)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }
        }
    }
}
