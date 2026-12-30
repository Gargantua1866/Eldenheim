using System.Collections.Generic;
using System.Linq;
using Eldenheim.Sim;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;

namespace Eldenheim
{
    /// <summary>
    /// The looks from round 33's second play-test: the weapons that float out of the hand (Spinning Weapon, Devonia's Vortex, Eochaid's
    /// Dancing Blade), Red Bear Hunt's wind, Moon-and-Fire Stance's two weapons, the Moonlight blade, Horn Calling's
    /// horn on the weapon, Ancient Lightning Spear's storm. ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        // --- Weapons out of the hand ------------------------------------------------------------

        /// <summary>How a weapon floats: turning upright ahead, flat above the hand, or pointing ahead and spinning about its length.</summary>
        public enum Floating { None, Disc, Overhead, Drill }

        /// <summary>The skill has its weapon out of the hand at this frame (the hand held still: Controller.StillHand).</summary>
        public static Floating Floats(string skill, AttackKind kind, float f)
        {
            bool release = kind == AttackKind.SkillRelease || kind == AttackKind.SkillReleaseWeak;
            switch (skill)
            {
                case "Spinning Weapon":
                case Settings.StaffSkill: return f >= SpinFrom && f < SpinTo ? Floating.Disc : Floating.None;
                // From the first of its whooshes till it is caught for the blow.
                case "Devonia's Vortex": return (release ? f < 24f : f >= 23f && f < 94f) ? Floating.Overhead : Floating.None;
                case "Eochaid's Dancing Blade": return (release ? f >= 11f && f < 47f : f >= 44f && f < 91f) ? Floating.Drill : Floating.None;
                default: return Floating.None;
            }
        }

        /// <summary>The skills whose weapon spins upright ahead: any weapon's, and the Carian Regal Scepter's, of magic.</summary>
        public static bool Spins(string skill) => skill == "Spinning Weapon" || skill == Settings.StaffSkill;

        /// <summary>The tip and the middle of the weapon that spins now (what of Elden Ring's is on it: ControllerMagic); null: none does.</summary>
        internal (Vector3 Tip, Vector3 Middle, Quaternion Turn)? Spun =>
            _float == Floating.Disc && _spinner != null ? (_spinner.position + _spinner.forward * _spinHalf, _spinner.position, _spinner.rotation) : ((Vector3, Vector3, Quaternion)?)null;

        /// <summary>Out of the hand now.</summary>
        public static Floating Floats(SimPlayer p) =>
            p != null && p.State == StateKind.Act && !p.AirAttackState.HasValue ? Floats(Combat.SkillName(p), p.Act.Id.Kind, p.Act.F) : Floating.None;

        private Floating _float;
        private ItemDrop.ItemData _floatItem;
        private Transform _spinner;
        private Ribbon[] _spinTrail;
        private ParticleSystem _spinMotes;
        private float _spinHalf, _spinAngle, _spinAge;
        /// <summary>Spinning Weapon's weapon is out of the hand through these frames, at this many degrees a second (Elden Ring's: about a turn in 9 frames).</summary>
        public const float SpinFrom = 19f, SpinTo = 72f;
        private const float SpinDegrees = 1200f, DrillDegrees = 2100f;
        /// <summary>Eochaid's blade starts this far ahead of the body; Devonia's weapon turns this far above the hand.</summary>
        private const float DrillAhead = 1.4f, VortexAbove = 0.3f;

        /// <summary>After the pose (the hand where it is now): the floating weapon, its trails and motes.</summary>
        private void SpinWeapon(Floating kind, ItemDrop.ItemData item, string skill)
        {
            BloodHands(kind == Floating.Drill);
            if (kind == Floating.None || item?.m_dropPrefab == null)
            {
                if (_spinner != null)
                {
                    LetGo(_spinMotes, 1.5f);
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
                _spinAngle = _spinAge = 0f;
                _spinner = new GameObject("EldenheimSpinningWeapon").transform;
                GameObject model = Combat.TipForward(item.m_dropPrefab, _spinner, out _, out Vector3 a, out Vector3 z);
                if (model != null)
                {
                    // About its middle.
                    model.transform.localPosition = -(model.transform.localRotation * ((a + z) * 0.5f));
                }
                _spinHalf = (a - z).magnitude * 0.5f;
                if (kind == Floating.Drill)
                {
                    BloodGlow(_spinner, _spinHalf);
                }
                _spinTrail = new Ribbon[kind == Floating.Drill ? 0 : 2];
                for (int i = 0; i < _spinTrail.Length; i++)
                {
                    _spinTrail[i] = new GameObject("EldenheimSpinTrail").AddComponent<Ribbon>();
                    _spinTrail[i].Life = kind == Floating.Overhead ? 0.2f : 0.12f;
                    _spinTrail[i].Alpha = kind == Floating.Overhead ? 0.5f : 0.35f;
                    if (kind == Floating.Overhead)
                    {
                        _spinTrail[i].Tint(new Color(2.2f, 1.85f, 1.1f, 1f));
                    }
                    else if (skill == Settings.StaffSkill && SimPlayer.FullSkill(_sim.Act.Id))
                    {
                        _spinTrail[i].Tint(MoonBlue);
                    }
                }
                _spinMotes = kind == Floating.Disc ? null : Motes(kind, _spinHalf);
            }
            _spinAge += Time.deltaTime;
            // (The vortex gathers speed over its first second.)
            // (And turns counterclockwise, from above.)
            _spinAngle += Time.deltaTime * (kind == Floating.Drill ? DrillDegrees : kind == Floating.Disc ? -SpinDegrees : -Mathf.Lerp(500f, 1700f, _spinAge));
            Vector3 centre, point;
            if (kind == Floating.Drill)
            {
                // Level ahead of the chest, its point away: struck with as it is drawn (Combat.GhostBlade).
                point = Vector3.ProjectOnPlane(_body.forward, Vector3.up).normalized;
                Vector3 hilt = _body.position + Vector3.up * 1.2f + point * DrillAhead;
                centre = hilt + point * _spinHalf;
                _spinner.SetPositionAndRotation(centre, Quaternion.LookRotation(point, Vector3.up) * Quaternion.Euler(0f, 0f, _spinAngle));
                GhostBlade.Move(hilt, hilt + point * (_spinHalf * 2f));
            }
            else
            {
                Vector3 axis = kind == Floating.Disc ? _body.forward : Vector3.up;
                if (kind == Floating.Disc)
                {
                    // Upright across the front, its point going round.
                    Combat.SpinDisc(_body, item, SimPlayer.FullSkill(_sim.Act.Id), out centre, out _);
                    point = Quaternion.AngleAxis(_spinAngle, axis) * _body.up;
                }
                else
                {
                    centre = (_rightAttach != null ? _rightAttach.position : _body.position + Vector3.up * 2f) + Vector3.up * VortexAbove;
                    point = Quaternion.AngleAxis(_spinAngle, axis) * _body.forward;
                }
                _spinner.SetPositionAndRotation(centre, Quaternion.LookRotation(point, axis));
                _spinTrail[0].Add(centre + point * (_spinHalf * 0.45f), centre + point * _spinHalf);
                _spinTrail[1].Add(centre - point * (_spinHalf * 0.45f), centre - point * _spinHalf);
            }
            if (_spinMotes != null)
            {
                _spinMotes.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(kind == Floating.Drill ? point : Vector3.up));
                if (kind == Floating.Overhead)
                {
                    ParticleSystem.EmissionModule e = _spinMotes.emission;
                    e.rateOverTime = Mathf.Lerp(450f, 1500f, _spinAge / 1.5f);
                }
            }
        }

        /// <summary>Round the floating weapon: gold drawn round and up (the vortex), red off the blade's outside (the dancing blade).</summary>
        private static ParticleSystem Motes(Floating kind, float half)
        {
            bool gold = kind == Floating.Overhead;
            ParticleSystem ps = Particles(null, "EldenheimFloatMotes", gold ? new Color(1f, 0.7f, 0.18f, 1f) : new Color(1f, 0.12f, 0.08f, 0.95f),
                                          gold ? 0.14f : 0.08f, gold ? 0.8f : 0.45f, gold ? 0.6f : 0.8f, world: false);
            ParticleSystem.MainModule main = ps.main;
            main.maxParticles = 2000;
            ParticleSystem.ShapeModule shape = ps.shape;
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = v.y = v.z = 0f;
            v.orbitalX = v.orbitalY = 0f;
            if (gold)
            {
                shape.shapeType = ParticleSystemShapeType.Donut;
                shape.radius = half * 0.9f;
                shape.donutRadius = 0.4f;
                v.orbitalZ = -9f;
                v.radial = -0.8f;
            }
            else
            {
                // A sleeve round the blade, clear of it: within the blade itself they were lost.
                shape.shapeType = ParticleSystemShapeType.ConeVolume;
                shape.angle = 0f;
                shape.radius = 0.17f;
                shape.radiusThickness = 0f;
                shape.length = half * 2f;
                shape.position = Vector3.back * half;
                v.orbitalZ = 14f;
                v.radial = 0.4f;
            }
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = gold ? 200f : 420f;
            Glimmer(ps.transform, gold ? new Color(1f, 0.78f, 0.35f) : new Color(1f, 0.2f, 0.12f), gold ? 6f : 4f, 2f);
            return ps;
        }

        private static Light Glimmer(Transform on, Color colour, float range, float intensity)
        {
            Light light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(on, false);
            light.type = LightType.Point;
            light.color = colour;
            light.range = range;
            light.intensity = intensity;
            return light;
        }

        /// <summary>Emits no more; what is in the air fades by itself.</summary>
        private static void LetGo(ParticleSystem ps, float after)
        {
            if (ps == null)
            {
                return;
            }
            // (Its own scale kept: off a bone, whose armature is drawn at 100x, it became 100x itself and what was in the air a huge cloud.)
            Vector3 scale = ps.transform.localScale;
            ps.transform.SetParent(null, true);
            ps.transform.localScale = scale;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            foreach (Light l in ps.GetComponentsInChildren<Light>())
            {
                Object.Destroy(l.gameObject);
            }
            Object.Destroy(ps.gameObject, after);
        }

        // --- Red Bear Hunt: rings of wind torn loose by the swings -----------------------------------

        private bool _bearOn, _bearSwing, _bearBoth;
        private ParticleSystem _bearSmoke;
        private readonly Ribbon[] _bearTrail = new Ribbon[2];
        private readonly Vector3[] _bearTip = new Vector3[2];
        private readonly Vector3[] _bearRing = new Vector3[2];
        /// <summary>The swinging fist leaves a ring of wind behind it each this far (m). ESTIMATED.</summary>
        private const float BearRingEvery = 0.55f;

        /// <summary>The left weapon's ends against its hand (the pair's left half, or the copy of the right one).</summary>
        private bool _heldLeft;
        private Vector3 _leftA, _leftB;

        private void HeldLeft(Combat.Blade left, Combat.Blade right)
        {
            Combat.Blade b = _copyBlade.Valid ? _copyBlade : left;
            _heldLeft = _leftAttach != null && b != null && b.Valid && (b == _copyBlade || b.Item != null || right != null && Hands.IsPair(right.Item));
            if (_heldLeft)
            {
                _leftA = _leftAttach.InverseTransformPoint(b.A);
                _leftB = _leftAttach.InverseTransformPoint(b.B);
            }
        }

        private void RedBear(SimPlayer p, string skill, bool full, float f)
        {
            _bearOn = _bearSwing = false;
            if (!full || skill != "Red Bear Hunt")
            {
                return;
            }
            foreach (Hit h in p.Act.Id.Def().Hits)
            {
                _bearOn |= f >= h.From - 9f && f <= h.To + 12f;
                _bearSwing |= h.Throw != 3 && f >= h.From - 2f && f <= h.To + 2f;
            }
            _bearBoth = SimPlayer.AsFirst(p.Act.Id.Kind) == AttackKind.Skill3;
        }

        private void PoseBear()
        {
            BearTrails();
            if (!_bearOn)
            {
                LetGo(_bearSmoke, 1f);
                _bearSmoke = null;
            }
        }

        /// <summary>A loose ring of wind about a swing's way, left hanging where the fist passed: spinning, spreading, gone.</summary>
        private static void BearRing(Vector3 at, Vector3 way, float radius)
        {
            var go = new GameObject("EldenheimBearRing");
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
            Object.Destroy(go, 1f);
            WindShell.Ring(go.transform, Vector3.zero, radius, new Color(1.25f, 1.28f, 1.35f, 0.75f), 8, 0.42f, 620f);
            WindShell.Ring(go.transform, Vector3.back * 0.12f, radius * 0.7f, new Color(1.15f, 1.18f, 1.25f, 0.5f), 6, 0.34f, -520f);
        }

        /// <summary>
        /// Its swings' trails, drawn here: Valheim's is the item's (one for both fists of a pair, none for the left hand's copy). The hand
        /// that swings (the faster), or both in its last part.
        /// </summary>
        private void BearTrails()
        {
            var speed = new float[2];
            Vector3[] from = new Vector3[2], tip = new Vector3[2];
            for (int hand = 0; hand < 2; hand++)
            {
                if (!_bearSwing)
                {
                    _bearTrail[hand]?.DieAfter(_bearTrail[hand].Life);
                    _bearTrail[hand] = null;
                }
                if (!_bearOn || !(hand == 0 ? _held : _heldLeft))
                {
                    continue;
                }
                Transform at = hand == 0 ? _rightAttach : _leftAttach;
                from[hand] = at.TransformPoint(hand == 0 ? _heldA : _leftA);
                tip[hand] = at.TransformPoint(hand == 0 ? _heldB : _leftB);
                Vector3 along = tip[hand] - from[hand];
                if (along.magnitude < 0.5f)
                {
                    // Fists: the wind off them, as long as a short claw.
                    tip[hand] = from[hand] + along.normalized * 0.55f;
                }
                speed[hand] = (tip[hand] - _bearTip[hand]).magnitude;
                _bearTip[hand] = tip[hand];
            }
            for (int hand = 0; hand < 2; hand++)
            {
                if (!_bearSwing || !(hand == 0 ? _held : _heldLeft) || !_bearBoth && speed[hand] < speed[1 - hand])
                {
                    continue;
                }
                if (_bearTrail[hand] == null)
                {
                    _bearTrail[hand] = new GameObject("EldenheimBearTrail").AddComponent<Ribbon>();
                    // A thick band of wind, smoke curling off it.
                    _bearTrail[hand].Life = 0.32f;
                    _bearTrail[hand].Alpha = 0.55f;
                    _bearTrail[hand].Smooth = true;
                    _bearTrail[hand].Wind = true;
                    _bearTrail[hand].Tint(new Color(1.25f, 1.28f, 1.35f, 1f));
                }
                if (_bearSmoke == null)
                {
                    _bearSmoke = Particles(null, "EldenheimBearSmoke", new Color(0.95f, 0.96f, 1f, 0.4f), 0.5f, 0.55f, 0.8f);
                    ParticleSystem.SizeOverLifetimeModule grow = _bearSmoke.sizeOverLifetime;
                    grow.enabled = true;
                    grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 1.3f));
                    ParticleSystem.NoiseModule curl = _bearSmoke.noise;
                    curl.enabled = true;
                    curl.strength = 1.2f;
                    curl.frequency = 1.5f;
                }
                for (int k = 0; k < 4; k++)
                {
                    _bearSmoke.Emit(new ParticleSystem.EmitParams { position = Vector3.Lerp(from[hand], tip[hand], Random.Range(0.4f, 1.1f)) + Random.insideUnitSphere * 0.08f }, 1);
                }
                _bearTrail[hand].Add(from[hand], tip[hand]);
                Vector3 fist = Vector3.Lerp(from[hand], tip[hand], 0.6f), went = fist - _bearRing[hand];
                if (went.magnitude > BearRingEvery)
                {
                    // (Further than a swing goes in a frame: the first of it.)
                    if (went.magnitude < 2f)
                    {
                        BearRing(fist, went, Random.Range(0.6f, 0.85f));
                    }
                    _bearRing[hand] = fist;
                }
            }
        }

        // --- Moon-and-Fire Stance: a weapon in each hand, one of moonlight, one of fire ------------------

        /// <summary>A copy of the right hand's weapon in the left (a pair holds its own).</summary>
        private static bool Doubles(string skill) => skill == "Red Bear Hunt" || skill == "Moon-and-Fire Stance";

        /// <summary>Its coats: both held in the stance; the lights keep the moonlight (right), the heavy the fire (left); without FP none.</summary>
        private static void MoonFire(AttackKind k, out Combat.Element right, out Combat.Element left)
        {
            bool weak = k == AttackKind.SkillLightWeak || k == AttackKind.SkillHeavyWeak || k == AttackKind.SkillLoopWeak || k == AttackKind.Skill2Weak || k == AttackKind.Skill3Weak;
            bool light = k == AttackKind.SkillLight || k == AttackKind.Skill2 || k == AttackKind.Skill3;
            right = weak || k == AttackKind.SkillHeavy ? Combat.Element.None : Combat.Element.Glint;
            left = weak || light ? Combat.Element.None : Combat.Element.Fire;
        }

        // --- Horn Calling: the weapon grown over with horn -----------------------------------------

        private GameObject _hornCoat;
        private ParticleSystem _hornMotes;
        private Material[] _hornGold;

        /// <summary>An antler along each side of the weapon as the skill starts.</summary>
        private void HornCoat(bool on, Combat.Blade right)
        {
            right = Edged(right, _edgeRight);
            if (!on || right == null || !right.Valid || right.Instance == null)
            {
                if (_hornCoat != null)
                {
                    Object.Destroy(_hornCoat);
                    _hornCoat = null;
                    foreach (Material m in _hornGold ?? new Material[0])
                    {
                        Object.Destroy(m);
                    }
                    _hornGold = null;
                    LetGo(_hornMotes, 1f);
                    _hornMotes = null;
                }
                return;
            }
            if (_hornCoat == null)
            {
                _hornCoat = new GameObject("EldenheimHornCoat");
                _hornCoat.transform.SetParent(right.Instance.transform, false);
                for (int i = 0; i < 2; i++)
                {
                    Transform side = new GameObject("Horn").transform;
                    side.SetParent(_hornCoat.transform, false);
                    side.localRotation = Quaternion.Euler(0f, 0f, i * 180f);
                    // (Alight with gold, as those out of the ground.)
                    HornThicket.Gild(Horn(side, (right.B - right.A).magnitude), ref _hornGold);
                    // (Drawn in against the blade.)
                    side.localScale = new Vector3(0.45f, 0.45f, 1f);
                }
                // Alight with gold, sparks rising off it.
                _hornMotes = Particles(null, "EldenheimHornMotes", new Color(1f, 0.82f, 0.45f, 0.95f), 0.07f, 0.8f, 0.4f);
                ParticleSystem.ShapeModule shape = _hornMotes.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.14f, 0.14f, (right.B - right.A).magnitude);
                ParticleSystem.MainModule main = _hornMotes.main;
                main.gravityModifier = -0.25f;
                ParticleSystem.EmissionModule e = _hornMotes.emission;
                e.rateOverTime = 130f;
                Glimmer(_hornMotes.transform, new Color(1f, 0.82f, 0.5f), 4f, 1.8f);
            }
            _hornCoat.transform.SetPositionAndRotation(right.A, Quaternion.LookRotation(right.B - right.A, _body.up));
            _hornMotes.transform.SetPositionAndRotation((right.A + right.B) * 0.5f, Quaternion.LookRotation(right.B - right.A));
        }

        /// <summary>A hard antler's own mesh (none of the dropped item's sparkle), its root at the parent, this long along its z.</summary>
        public static GameObject Horn(Transform parent, float length)
        {
            MeshFilter source = ObjectDB.instance?.GetItemPrefab("HardAntler")?.GetComponentInChildren<MeshFilter>(true);
            if (source == null)
            {
                Plugin.Report("skill fx: no antler");
                return null;
            }
            var go = new GameObject("Antler");
            go.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
            go.transform.SetParent(parent, false);
            Quaternion turn = Quaternion.FromToRotation(HornAxis, Vector3.forward);
            float scale = length / HornLong;
            go.transform.localScale = Vector3.one * scale;
            go.transform.localRotation = turn;
            go.transform.localPosition = turn * (-HornRoot * scale);
            return go;
        }

        /// <summary>
        /// The antler's mesh lies bent, its stem along -x, two tines up its y, one on along the stem, one off its -z: the way all four point
        /// up the most, the cut end of its stem, and how far its highest point is from that.
        /// </summary>
        private static readonly Vector3 HornAxis = new Vector3(-1f, 1f, -0.6f).normalized, HornRoot = new Vector3(0.21f, 0.02f, 0.08f);
        private const float HornLong = 0.44f;

        // --- Ancient Lightning Spear -------------------------------------------------------------

        /// <summary>A bolt out of the sky onto the weapon with its first thunder; held on, it goes on crackling from here till it is thrown.</summary>
        private const float SpearBolt = 32f, SpearStorm = 41f, SpearThrown = 94f, SpearEvery = 5f;

        private void LightningSpear(AttackKind part, float from, float f)
        {
            if (part != AttackKind.Skill1)
            {
                return;
            }
            Vector3 tip = _held ? _rightAttach.TransformPoint(_heldB) : _body.position + Vector3.up * 2.5f;
            if (from < SpearBolt && f >= SpearBolt)
            {
                TintAll(SkyBolt(tip), RedLightning);
                StarBurst(tip, 1.5f, new Color(2.6f, 0.45f, 0.3f));
            }
            int beat = (int)(f / SpearEvery);
            if (f < SpearStorm || f >= SpearThrown || beat == (int)(from / SpearEvery))
            {
                return;
            }
            // Red arcs off the weapon, and small bolts round the player every other time.
            Copy("fx_redlightning_burst", Vector3.Lerp(tip, _body.position + Vector3.up * 1.5f, Random.value * 0.6f), false, null, "smoke", "sfx");
            if (beat % 2 == 0)
            {
                Vector3 at = Combat.GroundAt(_body.position + Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward * Random.Range(1.2f, 2.2f) + Vector3.up);
                GameObject bolt = Copy("fx_himminafl_aoe", at, false, null, "sfx_shockwave (1)", "poff_ring");
                TintAll(bolt, RedLightning);
                OneBolt(bolt);
                GroundRing.Make(Combat.GroundAt(_body.position + Vector3.up) + Vector3.up * RingLift, 1.6f + (f - SpearStorm) * 0.02f, new Color(2.6f, 0.3f, 0.2f, 0.3f), 0f, 0.5f, false, motes: true);
            }
        }

        // --- The Moonlight blade ------------------------------------------------------------------

        /// <summary>A mesh that can be read (Valheim's weapons mostly can't: copied back off the graphics card), or null.</summary>
        internal static Mesh Readable(Mesh m)
        {
            if (m.isReadable)
            {
                return m;
            }
            try
            {
                var copy = new Mesh { indexFormat = m.indexFormat };
                copy.SetVertexBufferParams(m.vertexCount, m.GetVertexAttributes());
                for (int stream = 0; stream < m.vertexBufferCount; stream++)
                {
                    using (GraphicsBuffer vb = m.GetVertexBuffer(stream))
                    {
                        var data = new byte[vb.stride * vb.count];
                        vb.GetData(data);
                        copy.SetVertexBufferData(data, 0, 0, data.Length, stream);
                    }
                }
                using (GraphicsBuffer ib = m.GetIndexBuffer())
                {
                    var data = new byte[ib.stride * ib.count];
                    ib.GetData(data);
                    copy.SetIndexBufferParams(ib.count, m.indexFormat);
                    copy.SetIndexBufferData(data, 0, 0, data.Length);
                }
                copy.subMeshCount = m.subMeshCount;
                for (int i = 0; i < m.subMeshCount; i++)
                {
                    copy.SetSubMesh(i, m.GetSubMesh(i));
                }
                return copy;
            }
            catch (System.Exception e)
            {
                Plugin.Report($"skill fx: {m.name} can't be read ({e.Message})");
                return null;
            }
        }

        private static readonly Dictionary<Mesh, Mesh> Crystals = new Dictionary<Mesh, Mesh>();
        private static Material _crystal, _glintstone;

        /// <summary>
        /// The blade (not the hilt) of a weapon as glowing blue crystal, laid over its own mesh: deep blue and violet in its flats, its edges
        /// bright. Null for a weapon whose mesh can't be read (or a skinned pair's). a, b: the blade's ends (world; not a scythe's, whose blade
        /// is a piece of its mesh by itself).
        /// </summary>
        public static GameObject CrystalBlade(Transform item, Vector3 a, Vector3 b, bool sword, bool scythe = false, bool glintstone = false)
        {
            MeshFilter mf = item.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh != null && m.GetComponent<MeshRenderer>() != null && !m.name.StartsWith("Eldenheim"))
                .OrderByDescending(m => m.transform.TransformVector(m.sharedMesh.bounds.size).magnitude).FirstOrDefault();
            if (mf == null)
            {
                return null;
            }
            if (!Crystals.TryGetValue(mf.sharedMesh, out Mesh crystal) || crystal == null)
            {
                Mesh read = Readable(mf.sharedMesh);
                if (read == null)
                {
                    return null;
                }
                Vector3 from = scythe ? Vector3.zero : mf.transform.InverseTransformPoint(a),
                    to = scythe ? new Vector3(read.bounds.min.x, 0f, 0f) : mf.transform.InverseTransformPoint(b), axis = (to - from).normalized;
                float length = Mathf.Max(1e-4f, (to - from).magnitude);
                Vector3[] v = read.vertices, n = read.normals;
                int[] old = scythe ? Reaching(v, read.triangles, to.x * 0.3f) : read.triangles;
                // Across the blade: the way it is widest.
                Vector3 one = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, two = Vector3.Cross(axis, one), across = one;
                float Along(Vector3 x) => Vector3.Dot(x - from, axis) / length;
                // (A scythe's from its shaft's side.)
                float start = scythe ? 0.04f : BladeFrom;
                Vector3[] blade = (scythe ? old.Select(i => v[i]) : v).Where(x => Along(x) > start).ToArray();
                if (blade.Length == 0)
                {
                    return null;
                }
                float widest = 0f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 way = one * Mathf.Cos(k * Mathf.PI / 12f) + two * Mathf.Sin(k * Mathf.PI / 12f);
                    float w = blade.Max(x => Vector3.Dot(x - from, way)) - blade.Min(x => Vector3.Dot(x - from, way));
                    if (w > widest)
                    {
                        widest = w;
                        across = way;
                    }
                }
                if (sword)
                {
                    start = AboveGuard(v, Along, x => Vector3.Dot(x - from, across));
                    blade = v.Where(x => Along(x) > start).ToArray();
                    widest = blade.Max(x => Vector3.Dot(x - from, across)) - blade.Min(x => Vector3.Dot(x - from, across));
                }
                float left = blade.Min(x => Vector3.Dot(x - from, across));
                // Cut into slices along and strips across (a blade may be one long face, with nowhere for the colours to change).
                const int strips = 8;
                int slices = scythe ? 24 : 14;
                float skin = 0.006f / Mathf.Max(1e-4f, mf.transform.lossyScale.x), end = Mathf.Max(1f, blade.Max(Along)) + 0.01f;
                var points = new List<Vector3>();
                var colours = new List<Color>();
                var tri = new List<int>();
                for (int s = 0; s < slices; s++)
                {
                    float low = Mathf.Lerp(start, end, s / (float)slices), high = Mathf.Lerp(start, end, (s + 1f) / slices);
                    var cut = new List<List<Vector3>>();
                    for (int i = 0; i + 2 < old.Length; i += 3)
                    {
                        Vector3 Out(int k) => v[k] + (n.Length == v.Length ? n[k].normalized * skin : Vector3.zero);
                        var face = new List<Vector3> { Out(old[i]), Out(old[i + 1]), Out(old[i + 2]) };
                        face = Clip(Clip(face, x => Along(x) - low), x => high - Along(x));
                        if (face.Count > 2)
                        {
                            cut.Add(face);
                        }
                    }
                    if (cut.Count == 0)
                    {
                        continue;
                    }
                    if (scythe)
                    {
                        // (Curved: its edges are where they are in this slice.)
                        left = cut.Min(face => face.Min(x => Vector3.Dot(x - from, across)));
                        widest = cut.Max(face => face.Max(x => Vector3.Dot(x - from, across))) - left;
                    }
                    float here = Mathf.Max(1e-5f, cut.Max(face => face.Max(x => Mathf.Abs(Vector3.Dot(x - from, across) - left - widest * 0.5f))));
                    for (int k = 0; k < strips; k++)
                    {
                        float near = left + widest * k / strips - (k == 0 ? 1f : 0f), far = left + widest * (k + 1f) / strips + (k == strips - 1 ? 1f : 0f);
                        foreach (List<Vector3> face in cut)
                        {
                            List<Vector3> piece = Clip(Clip(face, x => Vector3.Dot(x - from, across) - near), x => far - Vector3.Dot(x - from, across));
                            for (int i = 2; i < piece.Count; i++)
                            {
                                tri.Add(points.Count);
                                tri.Add(points.Count + i - 1);
                                tri.Add(points.Count + i);
                            }
                            foreach (Vector3 x in piece)
                            {
                                points.Add(x);
                            }
                            foreach (Vector3 x in piece)
                            {
                                float edge = Mathf.Pow(Mathf.Clamp01(Mathf.Abs(Vector3.Dot(x - from, across) - left - widest * 0.5f) / here), 4f), violet = Mathf.PerlinNoise(Along(x) * 6f, 3.1f);
                                Color flat = Color.Lerp(new Color(0.08f, 0.3f, 1f, 0.78f), new Color(0.4f, 0.2f, 1f, 0.78f), violet * 0.8f);
                                colours.Add(Color.Lerp(flat, new Color(0.5f, 0.95f, 1f, 0.95f), edge));
                            }
                        }
                    }
                }
                if (tri.Count == 0)
                {
                    return null;
                }
                crystal = new Mesh { name = "EldenheimCrystal", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = points.ToArray(), colors = colours.ToArray() };
                crystal.SetTriangles(tri, 0);
                crystal.RecalculateBounds();
                Crystals[mf.sharedMesh] = crystal;
                Plugin.Trace($"skill fx: crystal blade for {mf.sharedMesh.name}: {crystal.vertexCount} points off {mf.sharedMesh.vertexCount}");
            }
            var go = new GameObject("EldenheimCrystal");
            go.transform.SetParent(mf.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = crystal;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            // (HDR through the material: vertex colours stop at 1.)
            // (Ice: the same, washed pale and thinner.)
            r.sharedMaterial = glintstone ? _glintstone ? _glintstone : (_glintstone = Unlit(new Color(0.45f, 2.6f, 2.6f, 1f), false))
                : _crystal ? _crystal : (_crystal = Unlit(new Color(1.5f, 1.9f, 2.4f, 1f), false));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>The triangles of a mesh's separate pieces that reach out past x (to its -x): a Warfare scythe's blade, without its shaft and fittings.</summary>
        private static int[] Reaching(Vector3[] v, int[] triangles, float x)
        {
            // (A piece's points are doubled at its seams: one by where they are.)
            var at = new Dictionary<Vector3Int, int>();
            int[] piece = v.Select(p =>
            {
                Vector3Int spot = Vector3Int.RoundToInt(p * 2000f);
                return at.TryGetValue(spot, out int known) ? known : at[spot] = at.Count;
            }).ToArray();
            int[] parent = Enumerable.Range(0, at.Count).ToArray();
            int Root(int i)
            {
                while (parent[i] != i)
                {
                    i = parent[i] = parent[parent[i]];
                }
                return i;
            }
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                parent[Root(piece[triangles[i + 1]])] = Root(piece[triangles[i]]);
                parent[Root(piece[triangles[i + 2]])] = Root(piece[triangles[i]]);
            }
            var reach = new HashSet<int>(Enumerable.Range(0, v.Length).Where(i => v[i].x < x).Select(i => Root(piece[i])));
            return Enumerable.Range(0, triangles.Length / 3).Where(i => reach.Contains(Root(piece[triangles[i * 3]])))
                .SelectMany(i => new[] { triangles[i * 3], triangles[i * 3 + 1], triangles[i * 3 + 2] }).ToArray();
        }

        /// <summary>Where a sword's blade begins (of its length): just over its crossguard, the widest place below its middle; without one, over the hand.</summary>
        private static float AboveGuard(Vector3[] v, System.Func<Vector3, float> along, System.Func<Vector3, float> across)
        {
            Vector3[] upper = v.Where(x => along(x) > 0.4f).ToArray(), lower = v.Where(x => along(x) > -0.05f && along(x) <= 0.4f).ToArray();
            if (upper.Length == 0 || lower.Length == 0)
            {
                return BladeFrom;
            }
            float most = upper.Max(across), least = upper.Min(across), middle = (most + least) * 0.5f, half = (most - least) * 0.5f;
            float guard = lower.Max(x => Mathf.Abs(across(x) - middle));
            float start = guard > half * 1.25f ? lower.Where(x => Mathf.Abs(across(x) - middle) > half + (guard - half) * 0.35f).Max(along) : 0.05f;
            Plugin.Trace($"skill fx: blade from {start:0.00} (guard {guard:0.00}, blade {half:0.00})");
            return start;
        }

        private const float BladeFrom = 0.16f;

        /// <summary>The part of a convex face where the measure isn't negative.</summary>
        private static List<Vector3> Clip(List<Vector3> face, System.Func<Vector3, float> inside)
        {
            var kept = new List<Vector3>();
            for (int i = 0; i < face.Count; i++)
            {
                Vector3 p = face[i], q = face[(i + 1) % face.Count];
                float a = inside(p), b = inside(q);
                if (a >= 0f)
                {
                    kept.Add(p);
                }
                if (a >= 0f != b >= 0f)
                {
                    kept.Add(Vector3.Lerp(p, q, a / (a - b)));
                }
            }
            return kept;
        }
    }

    /// <summary>The black flames' burn on an enemy: while it lasts, Valheim's own burning on it is white and black too.</summary>
    public class BlackBurning : MonoBehaviour
    {
        private Character _on;
        private float _next;
        private readonly HashSet<GameObject> _done = new HashSet<GameObject>();

        public static void On(GameObject look, Character target) => look.AddComponent<BlackBurning>()._on = target;

        private void Update()
        {
            if (_on == null || Time.time < _next)
            {
                return;
            }
            _next = Time.time + 0.05f;
            foreach (ParticleSystem ps in _on.GetComponentsInChildren<ParticleSystem>())
            {
                Transform t = ps.transform;
                while (t != null && t != _on.transform && !t.name.StartsWith("vfx_Burning"))
                {
                    t = t.parent;
                }
                if (t != null && t != _on.transform && _done.Add(t.gameObject))
                {
                    Darken(t);
                    ZNetView nview = t.GetComponent<ZNetView>();
                    if (nview != null && nview.IsValid() && nview.IsOwner())
                    {
                        nview.GetZDO().Set(BurnsBlack.Key, true);
                    }
                }
            }
        }

        internal static void Darken(Transform burning)
        {
            SkillFx.Whiten(burning.gameObject);
            foreach (ParticleSystem ps in burning.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name.StartsWith("flames"))
                {
                    // Its flames half black, half white.
                    SkillFx.HalfBlack(ps);
                }
            }
            foreach (Light l in burning.GetComponentsInChildren<Light>(true))
            {
                l.color = new Color(0.85f, 0.88f, 1f);
            }
            Plugin.Trace($"skill fx: {burning.name} burns black");
        }
    }

    /// <summary>On Valheim's burning itself: elsewhere (another player's game, a replay) it is an object of its own, not the enemy's child, and turns black by its owner's word.</summary>
    public class BurnsBlack : MonoBehaviour
    {
        internal static readonly int Key = "eh_black".GetStableHashCode();
        private ZNetView _nview;

        /// <summary>After ZNetScene.Awake.</summary>
        internal static void List(Dictionary<int, GameObject> prefabs)
        {
            foreach (GameObject prefab in prefabs.Values)
            {
                if (prefab != null && prefab.name.StartsWith("vfx_Burning") && prefab.GetComponent<ZNetView>() != null && prefab.GetComponent<BurnsBlack>() == null)
                {
                    prefab.AddComponent<BurnsBlack>();
                }
            }
        }

        private void Awake() => _nview = GetComponent<ZNetView>();

        private void Update()
        {
            if (_nview.IsValid() && !_nview.IsOwner() && _nview.GetZDO().GetBool(Key))
            {
                BlackBurning.Darken(transform);
                enabled = false;
            }
        }
    }

    /// <summary>The spell Comet Azur's beam, out of a weapon (Night-and-Flame Stance): its light at the point, and the bolts that make the shaft, as often and as fast as the spell's.</summary>
    public class AzurBeam : MonoBehaviour
    {
        private const float Lasts = 1.1f, BoltEach = 0.2f, BoltSpeed = 50f;
        private readonly System.Collections.Generic.List<(Transform Look, float Born)> _bolts = new System.Collections.Generic.List<(Transform, float)>();
        private System.Func<Vector3> _from;
        private Transform _body;
        private float _pitch, _age, _next;
        private GameObject[] _light;

        public static AzurBeam Make(System.Func<Vector3> from, Transform body, float pitch)
        {
            var b = new GameObject("EldenheimBeam").AddComponent<AzurBeam>();
            (b._from, b._body, b._pitch) = (from, body, pitch);
            b.transform.SetPositionAndRotation(from(), Way(body, pitch));
            b._light = new[] { 526251, 526254 }.Select(e => Controller.SpellLook.Make(e, b.transform.position, b.transform.rotation, Lasts)).Where(l => l != null).ToArray();
            Destroy(b.gameObject, Lasts + Combat.BeamLength / BoltSpeed);
            return b;
        }

        /// <summary>The way the body faces, tipped up this much (degrees).</summary>
        public static Quaternion Way(Transform body, float pitch) => Quaternion.AngleAxis(-pitch, body.right) * Quaternion.LookRotation(body.forward);

        /// <summary>Called once the body is posed: by itself, it was as often at the hand of Valheim's own pose, aside of the sword and behind it.</summary>
        public void Follow()
        {
            if (_body != null)
            {
                transform.SetPositionAndRotation(_from(), Way(_body, _pitch));
            }
            _age += Time.deltaTime;
            foreach (GameObject l in _light.Where(l => l != null))
            {
                l.transform.SetPositionAndRotation(transform.position, transform.rotation);
            }
            if (_age >= _next && _age < Lasts)
            {
                _next += BoltEach;
                GameObject bolt = Controller.SpellLook.Make(526252, transform.position, transform.rotation, Combat.BeamLength / BoltSpeed);
                if (bolt != null)
                {
                    _bolts.Add((bolt.transform, _age));
                }
            }
            foreach ((Transform bolt, float born) in _bolts.Where(b => b.Look != null))
            {
                bolt.SetPositionAndRotation(transform.position + transform.forward * ((_age - born) * BoltSpeed), transform.rotation);
            }
            foreach (Controller.SpellLook look in _light.Where(l => l != null).Concat(_bolts.Where(b => b.Look != null).Select(b => b.Look.gameObject)).Select(o => o.GetComponent<Controller.SpellLook>()))
            {
                look.Follow();
            }
        }
    }
}
