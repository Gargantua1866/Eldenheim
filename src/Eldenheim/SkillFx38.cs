using System.Collections.Generic;
using Eldenheim.Sim;
using UnityEngine;

namespace Eldenheim
{
    /// <summary>
    /// Horn Calling's thicket, Eochaid's blood-red blade, Night-and-Flame Stance's comet and wave of flame, after their GIFs on the wiki.
    /// ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        // --- Horn Calling ---------------------------------------------------------------------------

        /// <summary>Shafts of gold light stand where the horns will come up, from this frame.</summary>
        private const float HornMarks = HornsUp - 15f;

        private void HornLights()
        {
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized;
            Vector3 centre = Target != null && !Target.IsDead() ? Target.GetCenterPoint() : _body.position + ahead * Combat.HornsAhead + Vector3.up;
            for (int k = 0; k < 5; k++)
            {
                // (Where each of the five horns will come up.)
                float tall = Random.Range(1f, 1.8f);
                Vector3 at = Combat.GroundAt(centre + HornThicket.Corner(k, ahead));
                SoftFlash.Make(at + Vector3.up * (tall * 0.5f), new Vector2(0.22f, tall * 1.6f), new Color(2.2f, 1.6f, 0.8f, 0.9f), 0.5f);
                var go = new GameObject("EldenheimHornLight");
                go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up));
                Object.Destroy(go, 1.6f);
                Puff(go.transform, "Sparks", new Color(1f, 0.82f, 0.45f, 1f), 0.06f, 0.8f, 1f, 4f, 30, 8f, 0.12f).Emit(16);
                Flash(go.transform, new Color(1f, 0.8f, 0.45f), 3f, 1.5f, 0.5f);
            }
        }

        // --- Eochaid's Dancing Blade ----------------------------------------------------------------

        private static Material _bloodMat;

        /// <summary>The floating blade burning blood red: its own shape drawn over it in red light, red mist streaming off it.</summary>
        private static void BloodGlow(Transform spinner, float half)
        {
            _bloodMat = _bloodMat != null ? _bloodMat : Unlit(new Color(2.4f, 0.16f, 0.14f, 0.55f), false);
            foreach (MeshFilter own in spinner.GetComponentsInChildren<MeshFilter>())
            {
                var shell = new GameObject("Blood");
                shell.transform.SetParent(own.transform, false);
                shell.transform.localScale = Vector3.one * 1.02f;
                shell.AddComponent<MeshFilter>().sharedMesh = own.sharedMesh;
                MeshRenderer r = shell.AddComponent<MeshRenderer>();
                var all = new Material[own.sharedMesh != null ? own.sharedMesh.subMeshCount : 1];
                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = _bloodMat;
                }
                r.sharedMaterials = all;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ParticleSystem mist = Particles(spinner, "EldenheimBloodMist", new Color(1f, 0.1f, 0.08f, 0.4f), 0.34f, 0.4f, 0.5f);
            ParticleSystem.ShapeModule shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.12f, 0.12f, half * 1.9f);
            ParticleSystem.EmissionModule e = mist.emission;
            e.rateOverTime = 150f;
        }

        private ParticleSystem[] _bloodHands;

        /// <summary>The hands that drive it, wreathed in the same red light.</summary>
        private void BloodHands(bool on)
        {
            if (!on)
            {
                if (_bloodHands != null)
                {
                    foreach (ParticleSystem ps in _bloodHands)
                    {
                        LetGo(ps, 0.8f);
                    }
                    _bloodHands = null;
                }
                return;
            }
            if (_bloodHands == null)
            {
                _bloodHands = new ParticleSystem[2];
                for (int i = 0; i < 2; i++)
                {
                    ParticleSystem ps = _bloodHands[i] = Particles(null, "EldenheimBloodHand", new Color(1f, 0.12f, 0.08f, 0.55f), 0.16f, 0.4f, 0.5f);
                    ParticleSystem.ShapeModule shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.09f;
                    ParticleSystem.MainModule main = ps.main;
                    main.gravityModifier = -0.12f;
                    ParticleSystem.EmissionModule e = ps.emission;
                    e.rateOverTime = 70f;
                    Glimmer(ps.transform, new Color(1f, 0.15f, 0.1f), 2.5f, 1.8f);
                }
            }
            for (int i = 0; i < 2; i++)
            {
                Transform hand = PosedBone(i == 0 ? "RightHand" : "LeftHand");
                if (hand != null)
                {
                    _bloodHands[i].transform.position = hand.position;
                }
            }
        }

        // --- Night-and-Flame Stance -----------------------------------------------------------------

        private static readonly Color CometCyan = new Color(0.5f, 2.1f, 2.7f, 1f);
        /// <summary>The comet gathering from this frame; the flame dragged by the blade between these.</summary>
        private const float CometFrom = 14f, SweepFrom = 10f, SweepTo = 46f;
        private ParticleSystem _sweep;

        private void NightAndFlame(AttackKind kind, float from, float f, Combat.Blade right)
        {
            bool held = right != null && right.Valid;
            if (kind == AttackKind.SkillLight && held)
            {
                foreach (float at in new[] { CometFrom, CometFrom + 10f, CometFrom + 20f })
                {
                    if (from < at && f >= at)
                    {
                        // A turning seal of light before the blade, rays and wisps off it.
                        var go = new GameObject("EldenheimCometSeal");
                        go.transform.SetPositionAndRotation(right.B, Quaternion.LookRotation(_body.forward));
                        Object.Destroy(go, 1.2f);
                        WindShell.Ring(go.transform, Vector3.zero, 0.8f, CometCyan, 12, 0.6f, 420f);
                        WindShell.Ring(go.transform, Vector3.forward * 0.1f, 0.5f, CometCyan, 9, 0.5f, -560f);
                        PuffRound(go.transform, "Haze", new Color(0.35f, 0.75f, 1f, 0.22f), 0.6f, 0.7f, 0.3f, 1.4f, 16, 0.5f).Emit(14);
                        StarBurst(right.B, 0.5f, CometCyan);
                    }
                }
            }
            if (kind != AttackKind.SkillHeavy || f < SweepFrom || f >= SweepTo || !held)
            {
                if (_sweep != null)
                {
                    _sweep.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    Object.Destroy(_sweep.gameObject, 1.2f);
                    _sweep = null;
                }
                return;
            }
            right = Edged(right, _edgeRight);
            if (_sweep == null)
            {
                // Fire pouring off the blade as it is swung over, left hanging in its wake.
                _sweep = TorchFire("EldenheimFlameSweep");
                if (_sweep == null)
                {
                    return;
                }
                ParticleSystem.MainModule main = _sweep.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.8f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
                main.startSizeMultiplier *= 1.6f;
                ParticleSystem.ShapeModule shape = _sweep.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.25f, 0.25f, (right.B - right.A).magnitude * 1.1f);
                ParticleSystem.EmissionModule e = _sweep.emission;
                e.rateOverTime = 200f;
                e.rateOverDistance = 45f;
                Glimmer(_sweep.transform, new Color(1f, 0.5f, 0.15f), 7f, 3f);
                _sweep.Play(true);
            }
            _sweep.transform.SetPositionAndRotation(Vector3.Lerp(right.A, right.B, 0.65f), Quaternion.LookRotation(right.B - right.A));
        }

        /// <summary>The comet loosed: a blinding flash, then a tunnel of light streaming round the beam.</summary>
        private void Comet(System.Func<Vector3> at, float pitch)
        {
            Vector3 from = at();
            StarBurst(from, 1.6f, CometCyan);
            var go = new GameObject("EldenheimComet");
            go.transform.SetPositionAndRotation(from, BeamPulse.Way(_body, pitch));
            // (Round the beam, wherever the weapon takes it.)
            go.AddComponent<BeamPulse>().Set(at, _body, pitch);
            Object.Destroy(go, 2f);
            Flash(go.transform, new Color(0.35f, 0.85f, 1f), 10f, 2.2f, 0.9f);
            for (int k = 0; k < 22; k++)
            {
                Color c = CometCyan;
                c.a = 0.7f - 0.02f * k;
                WindShell.Ring(go.transform, Vector3.forward * (0.2f + k * 0.82f), 1f + 0.015f * k + Random.Range(-0.15f, 0.2f), c, 8, 1.05f, (k % 2 == 0 ? 1f : 1.35f) * -760f);
            }
            ParticleSystem stream = Puff(go.transform, "Stream", new Color(0.5f, 0.95f, 1f, 0.8f), 0.07f, 0.8f, 16f, 26f, 300, 1f, 1f);
            // (Puff's rise; these go on ahead.)
            stream.transform.localRotation = Quaternion.identity;
            Streaks(stream, 4f, 0.08f);
            Later(stream, 0f, 60, 0.8f, 180f);
        }

        /// <summary>The flame brought down: a great wall of it rolling out wide ahead, from the ground to over the head, embers after it.</summary>
        private void FlameWave()
        {
            ParticleSystem fire = TorchFire("EldenheimFlameWave");
            if (fire == null)
            {
                return;
            }
            Vector3 ahead = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized, feet = _body.position;
            fire.transform.position = feet + ahead * 3f + Vector3.up;
            fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = fire.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1f);
            main.startSizeMultiplier *= 2.6f;
            main.maxParticles = 1000;
            ParticleSystem.EmissionModule e = fire.emission;
            e.rateOverTime = 0f;
            fire.Play(true);
            for (int i = 0; i < 340; i++)
            {
                float round = Random.Range(-68f, 68f), from = Random.Range(1f, 2.2f), across = Combat.FlameAhead * Mathf.Sin(round * Mathf.Deg2Rad);
                Vector3 way = Quaternion.AngleAxis(round, Vector3.up) * ahead;
                // Out to the edge of what Combat burns, that way, slowing as it gets there.
                float edge = Combat.FlameAhead * Mathf.Cos(round * Mathf.Deg2Rad) + Mathf.Sqrt(Combat.FlameRadius * Combat.FlameRadius - across * across);
                float far = Mathf.Max(0.5f, edge * Random.Range(0.5f, 1f) - from), life = Random.Range(0.5f, 0.95f);
                fire.Emit(new ParticleSystem.EmitParams
                {
                    position = feet + way * from + Vector3.up * Random.Range(0.1f, 2.4f),
                    startLifetime = life,
                    velocity = way * (far / life) + Vector3.Cross(Vector3.up, way) * Random.Range(0.5f, 2.5f) + Vector3.up * Random.Range(0f, 1.5f),
                }, 1);
            }
            Slowing(fire);
            PuffRound(fire.transform, "Embers", new Color(1f, 0.5f, 0.15f, 1f), 0.06f, 1.5f, 1f, 5f, 120, 2.2f).Emit(110);
            Flare.Make(fire, Glimmer(fire.transform, new Color(1f, 0.5f, 0.15f), 12f, 5f), 0.3f, 1.8f);
        }
    }

    /// <summary>
    /// Horn Calling's horns: five great antlers burst up out of the ground at a pentagon's corners, its point to the player, all alight with
    /// pale gold, then gone as light is.
    /// </summary>
    public class HornThicket : MonoBehaviour
    {
        private const float Rise = 0.1f, Stay = 0.75f, Fade = 0.3f;
        private static readonly Color Gold = new Color(1.6f, 1.15f, 0.55f, 0.3f), Ember = new Color(0.75f, 0.48f, 0.17f);
        private readonly List<(Transform At, float Delay)> _horns = new List<(Transform, float)>();
        private Material[] _gold;
        private Light _light;
        private ParticleSystem _wisps;
        private float _start;

        /// <summary>How far out the five stand.</summary>
        private const float Out = 1.25f;

        /// <summary>A pentagon's corner from its middle, the first of them the player's way.</summary>
        public static Vector3 Corner(int k, Vector3 ahead) => Quaternion.AngleAxis(180f + 72f * k, Vector3.up) * ahead * Out;

        /// <summary>An antler gold and lit from within, a glow drawn over it (the pair of materials made once: destroy them).</summary>
        public static void Gild(GameObject antler, ref Material[] gold)
        {
            MeshRenderer horn = antler != null ? antler.GetComponent<MeshRenderer>() : null;
            if (horn == null)
            {
                return;
            }
            if (gold == null)
            {
                gold = new[] { new Material(horn.sharedMaterial) { color = new Color(1f, 0.84f, 0.55f) }, SkillFx.Unlit(Gold, false) };
                gold[0].EnableKeyword("_EMISSION");
                gold[0].SetColor("_EmissionColor", Ember);
            }
            horn.sharedMaterials = gold;
            horn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public static void Make(Vector3 centre, Vector3 ahead)
        {
            HornThicket t = new GameObject("EldenheimHorns").AddComponent<HornThicket>();
            t.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(Vector3.ProjectOnPlane(ahead, Vector3.up)));
            t._start = Time.time;
            float half = Combat.HornsRadius;
            for (int k = 0; k < 5; k++)
            {
                Vector3 corner = Corner(k, t.transform.forward);
                var pivot = new GameObject("Horn").transform;
                // Leaning out a little from the middle (but the one by the player, not onto them).
                Vector3 up = Vector3.up + corner.normalized * (k == 0 ? -0.05f : Random.Range(0.1f, 0.2f));
                pivot.SetPositionAndRotation(Combat.TerrainAt(centre + corner + Vector3.up) + Vector3.down * 0.1f, Quaternion.LookRotation(up, Random.onUnitSphere));
                pivot.SetParent(t.transform, true);
                Gild(SkillFx.Horn(pivot, Random.Range(2.3f, 2.8f)), ref t._gold);
                t._horns.Add((pivot, k * 0.015f));
            }
            t._wisps = SkillFx.Particles(t.transform, "Wisps", new Color(1f, 0.86f, 0.55f, 0.5f), 0.22f, 0.6f, 0.6f);
            t._wisps.transform.localPosition = Vector3.up * 0.8f;
            ParticleSystem.ShapeModule shape = t._wisps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(half * 1.8f, 1.5f, half * 1.8f);
            ParticleSystem.MainModule main = t._wisps.main;
            main.gravityModifier = -0.2f;
            t._wisps.Emit(90);
            ParticleSystem.EmissionModule e = t._wisps.emission;
            e.rateOverTime = 110f;
            t._light = new GameObject("Light").AddComponent<Light>();
            t._light.transform.SetParent(t.transform, false);
            t._light.transform.localPosition = Vector3.up * 1.2f;
            t._light.type = LightType.Point;
            t._light.color = new Color(1f, 0.82f, 0.5f);
            t._light.range = 9f;
            SkillFx.Dust(centre + Vector3.up * 0.05f, half, 45);
            t.Update();
        }

        private void Update()
        {
            float t = Time.time - _start, over = Mathf.Clamp01((t - Rise - Stay) / Fade);
            foreach ((Transform at, float delay) in _horns)
            {
                // (Drawn in: its points up the steeper.)
                at.localScale = new Vector3(0.75f * (1f - over), 0.75f * (1f - over), 1f) * Mathf.Max(0.001f, Mathf.Clamp01((t - delay) / Rise));
            }
            // White hot as they break out.
            float flare = Mathf.Clamp01(1f - t / 0.25f);
            if (_gold != null)
            {
                _gold[1].color = new Color(Gold.r + flare, Gold.g + flare, Gold.b + flare, (Gold.a + 0.5f * flare) * (1f - over));
                _gold[0].SetColor("_EmissionColor", Ember * (1f + 1.5f * flare));
            }
            _light.intensity = (2.5f + 3f * flare) * (1f - over);
            if (over > 0f && _wisps.isEmitting)
            {
                _wisps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (t > Rise + Stay + Fade + 0.5f)
            {
                Destroy(gameObject);
                foreach (Material m in _gold ?? new Material[0])
                {
                    Destroy(m);
                }
            }
        }
    }
}
