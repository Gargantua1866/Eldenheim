using Eldenheim.Sim;
using UnityEngine;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = Player;

namespace Eldenheim
{
    /// <summary>
    /// The bows' and crossbows' looks: the trail each kind of shot leaves, and the bow skills' glows and bursts, after their GIFs on the
    /// wiki. Drawn on every client. ESTIMATED sizes, colours and times throughout.
    /// </summary>
    public partial class SkillFx
    {
        private static readonly Color Teal = new Color(0.35f, 1.5f, 1.4f, 1f), PaleArrow = new Color(1.5f, 1.6f, 1.8f, 1f), Gravity = new Color(1.1f, 0.45f, 1.9f, 1f),
            PaleGhost = new Color(1.25f, 1.35f, 1.5f, 1f), Ember = new Color(2.2f, 1f, 0.35f, 1f);

        /// <summary>A trail behind an arrow: width at the arrow (m), how long it lasts (s), torn into threads as wind or smooth.</summary>
        private static TrailRenderer Wake(Transform arrow, Color colour, float width, float life, bool torn)
        {
            var go = new GameObject("EldenheimWake");
            go.transform.SetParent(arrow, false);
            TrailRenderer t = go.AddComponent<TrailRenderer>();
            t.time = life;
            t.minVertexDistance = 0.15f;
            t.startWidth = width;
            t.endWidth = torn ? width * 2.2f : 0f;
            t.sharedMaterial = Unlit(colour, false);
            if (torn)
            {
                t.sharedMaterial.mainTexture = Torn();
            }
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(torn ? 0.5f : 0.8f, 0f), new GradientAlphaKey(0.35f, 0.4f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<OwnedMaterial>().Material = t.sharedMaterial;
            return t;
        }

        /// <summary>Motes left along an arrow's flight, this many a metre.</summary>
        private static ParticleSystem Motes(Transform arrow, Color colour, float size, float life, float perMetre)
        {
            ParticleSystem ps = Particles(arrow, "EldenheimMotes", colour, size, life, 0.4f);
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverDistance = perMetre;
            ps.Play();
            return ps;
        }

        /// <summary>An arrow's look in flight (Combat.ArrowKey). The light bows' and greatbows' are Valheim's own trail, thinner or denser.</summary>
        public static void DressArrow(Transform arrow, int style)
        {
            if (style == Combat.ArrowLight || style == Combat.ArrowHeavy)
            {
                bool light = style == Combat.ArrowLight;
                foreach (ParticleSystem ps in arrow.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.MainModule main = ps.main;
                    ParticleSystem.EmissionModule emission = ps.emission;
                    main.startSizeMultiplier *= light ? 0.5f : 1.5f;
                    main.startLifetimeMultiplier *= light ? 0.5f : 1.6f;
                    main.maxParticles = Mathf.Max(main.maxParticles, 600);
                    emission.rateOverTimeMultiplier *= light ? 0.5f : 2.5f;
                    emission.rateOverDistanceMultiplier *= light ? 0.5f : 2.5f;
                }
                if (!light)
                {
                    Wake(arrow, new Color(1f, 1f, 1f, 0.5f), 0.09f, 0.35f, true);
                }
                return;
            }
            switch (style)
            {
                case Combat.ArrowFan: Wake(arrow, PaleArrow, 0.05f, 0.3f, false); break;
                case Combat.ArrowMighty:
                    Wake(arrow, PaleArrow, 0.12f, 0.45f, false);
                    Wake(arrow, new Color(1.2f, 1.3f, 1.5f, 0.7f), 0.3f, 0.5f, true);
                    break;
                case Combat.ArrowSky: Wake(arrow, new Color(1.2f, 1.3f, 1.5f, 0.8f), 0.14f, 0.7f, true); break;
                case Combat.ArrowEnchanted:
                    Wake(arrow, Teal, 0.14f, 0.9f, false);
                    Motes(arrow, Teal, 0.1f, 0.8f, 4f);
                    Glimmer(arrow, new Color(0.3f, 1f, 0.95f), 5f, 1.6f);
                    break;
                case Combat.ArrowThrough:
                    Wake(arrow, new Color(1.3f, 1.35f, 1.5f, 0.9f), 0.35f, 0.5f, true);
                    Wake(arrow, PaleArrow, 0.08f, 0.35f, false);
                    break;
                case Combat.ArrowRain:
                    arrow.gameObject.AddComponent<UnseenTillAway>();
                    Wake(arrow, new Color(1.1f, 1.4f, 1.9f, 0.9f), 0.06f, 0.35f, false);
                    break;
                case Combat.ArrowRainSplits:
                case Combat.ArrowRadahnSplits:
                    bool radahn = style == Combat.ArrowRadahnSplits;
                    Wake(arrow, radahn ? Gravity : new Color(1.1f, 1.4f, 1.9f, 0.9f), radahn ? 0.22f : 0.14f, 0.45f, false);
                    Glimmer(arrow, radahn ? new Color(0.7f, 0.3f, 1f) : new Color(0.7f, 0.85f, 1f), 6f, 2f);
                    arrow.gameObject.AddComponent<SplitBurst>().Radahn = radahn;
                    break;
                case Combat.ArrowRadahn:
                    arrow.gameObject.AddComponent<UnseenTillAway>();
                    Wake(arrow, Gravity, 0.1f, 0.45f, false);
                    Motes(arrow, Gravity, 0.12f, 0.5f, 1.5f);
                    break;
                case Combat.ArrowRancor:
                    // The spirit that steers it.
                    Wake(arrow, PaleGhost, 0.2f, 0.9f, true);
                    Motes(arrow, new Color(0.9f, 1f, 1.1f, 0.6f), 0.22f, 0.7f, 5f);
                    break;
                case Combat.ArrowIgon:
                    Wake(arrow, new Color(0.35f, 0.2f, 0.5f, 0.9f), 0.5f, 0.6f, true);
                    Wake(arrow, PaleArrow, 0.14f, 0.45f, false);
                    Glimmer(arrow, new Color(0.7f, 0.5f, 1f), 6f, 1.5f);
                    break;
                case Combat.ArrowFlare:
                    GameObject flame = null;
                    Renderer mesh = arrow.GetComponentInChildren<MeshRenderer>();
                    TipFlame(ref flame, true, arrow, mesh != null ? mesh.bounds.center + arrow.forward * mesh.bounds.extents.magnitude * 0.9f : arrow.position);
                    Wake(arrow, Ember, 0.1f, 0.35f, false);
                    break;
                case Combat.ArrowRepeat: Wake(arrow, Ember, 0.05f, 0.18f, false); break;
            }
        }

        /// <summary>Fire at an arrow's tip (a fire arrow's, Flare, O Serpent's), while it burns.</summary>
        internal static void TipFlame(ref GameObject flame, bool on, Transform arrow, Vector3 tip)
        {
            if (!on)
            {
                Object.Destroy(flame);
                return;
            }
            if (flame == null)
            {
                ParticleSystem fire = TorchFire("EldenheimTipFlame");
                if (fire == null)
                {
                    return;
                }
                flame = fire.gameObject;
                flame.transform.SetParent(arrow, true);
                ParticleSystem.MainModule main = fire.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.35f);
                main.startSizeMultiplier *= 0.3f;
                main.maxParticles = 200;
                // (A crossbow's loaded model goes off and on.)
                main.playOnAwake = true;
                ParticleSystem.ShapeModule shape = fire.shape;
                shape.radius = 0.02f;
                ParticleSystem.EmissionModule e = fire.emission;
                e.rateOverTime = 70f;
                Glimmer(flame.transform, new Color(1f, 0.45f, 0.1f), 3f, 1.2f);
                fire.Play(true);
            }
            flame.transform.SetPositionAndRotation(tip, Quaternion.LookRotation(Vector3.up));
        }

        /// <summary>The burst in which a rain's one arrow becomes many.</summary>
        internal static void Split(Vector3 at, bool radahn)
        {
            Color c = radahn ? new Color(0.75f, 0.35f, 1f, 0.8f) : new Color(0.75f, 0.88f, 1f, 0.7f);
            var go = new GameObject("EldenheimSplit");
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.down));
            Object.Destroy(go, 2f);
            SoftFlash.Make(at, Vector2.one * (radahn ? 1.8f : 1.2f), radahn ? Gravity : PaleArrow, 0.2f);
            WindShell.Ring(go.transform, Vector3.zero, radahn ? 1f : 0.7f, c, 14, 0.4f, 380f);
            ParticleSystem ps = Puff(go.transform, "Spray", c, 0.1f, 0.4f, 5f, 16f, 50, 26f, 0.05f);
            ps.transform.localRotation = Quaternion.identity;
            Streaks(ps, 2.5f, 0.1f);
            ps.Emit(50);
            Flash(go.transform, c, 8f, 3f, 0.35f);
        }

        private SimPlayer _sim;
        private GameObject _nocked;
        private string _nockedOf;
        /// <summary>How far behind its model's origin the arrow's tail and middle are (m).</summary>
        private float _nockedLength, _nockedMiddle, _nockedHead, _nockedSize;
        private GameObject _nockedFlame;
        /// <summary>How far the hand is on the string of a bow at rest (Controller.NockIdle).</summary>
        public float Nocked;
        /// <summary>How far that hand hangs at the side instead, crouched, and where its fist points the arrow (world).</summary>
        public float Loose;
        public Vector3 LooseWay;
        /// <summary>How far the arrow in that hand lies as at rest, along the string or in the fist (1), not on the string to be shot (0).</summary>
        private float _alongString;

        /// <summary>After the pose: the arrow from the drawing hand to the bow, till it is shot.</summary>
        private void NockArrow(SimPlayer p)
        {
            // (Its tip alight, the next arrow is in the hand at rest too, to be seen.)
            Controller body = _body.GetComponent<Controller>();
            bool burns = body?.TipBurns(true) == true, shown = (Nocked + Loose > 0.7f || Loose > 0f && SimPlayer.Drawing(p.Act.Id) && p.State == StateKind.Act) && (Settings.IdleArrow.Value || body?.TipCoated(true) == true);
            if (p.State == StateKind.Act && SimPlayer.IsBow(p.Act.Id.A) && SimPlayer.IsRangedAct(p.Act.Id) && p.Act.Id.Kind != AttackKind.SkillStanceEnd && !SimPlayer.IsJumpLanding(p.Act.Id.Kind))
            {
                Hit[] hits = p.Act.Id.Def().Hits;
                // (Barrage and Rancor Shot: one after another, each arrow only as it is shot.)
                shown = SimPlayer.DrawsLate(p.Act.Id) && SimPlayer.InStance(p.Act.Id) ? shown : ShotsInARow(p.Act.Id.Skill) ? hits.Length > 0 && p.Act.F < hits[0].From && p.Act.F >= hits[0].From - 4f
                    : shown || (hits.Length > 0 ? p.Act.F < hits[0].From : !(SimPlayer.IsDraw(p.Act.Id.Kind) || p.Act.Id.Kind == AttackKind.SkillStance) || p.Act.F > p.Act.Id.Def().Total * Controller.DrawNocked);
            }
            else if (p.AirAttackState is AirAttack air && SimPlayer.IsBow(air.Moveset.Weapon))
            {
                shown = air.F < air.Def.From;
            }
            // To be shot the moment a draw or a skill's shot begins, before the hand leaves the string.
            bool draws = p.AirAttackState.HasValue || p.State == StateKind.Act && SimPlayer.IsRangedAct(p.Act.Id) && !(SimPlayer.DrawsLate(p.Act.Id) && SimPlayer.InStance(p.Act.Id));
            _alongString = !draws ? Mathf.Min(Nocked + Loose, 1f) : Loose > 0f ? Mathf.Min(_alongString, Loose) : Mathf.MoveTowards(_alongString, 0f, Time.deltaTime / 0.1f);
            if (_rightAttach != null && _leftAttach != null && body?.HeldBow() is GameObject bow)
            {
                PullString(p, bow, shown);
            }
            if (!shown || _rightAttach == null || _leftAttach == null)
            {
                if (_nocked != null)
                {
                    Object.Destroy(_nocked);
                }
                return;
            }
            string prefab = body?.ShotModel(true) ?? "bow_projectile";
            float size = SimPlayer.IsGreatbow(p.Left) ? Combat.GreatArrow : 1f;
            if (_nocked == null || _nockedOf != prefab || _nockedSize != size)
            {
                Object.Destroy(_nocked);
                _nocked = Kept(prefab);
                _nockedOf = prefab;
                _nockedSize = size;
                if (_nocked == null)
                {
                    return;
                }
                foreach (ParticleSystem ps in _nocked.GetComponentsInChildren<ParticleSystem>(true))
                {
                    // Its trail is for the flight.
                    ps.gameObject.SetActive(false);
                }
                // (Valheim's arrows are as long as a man's leg: smaller in the hand than in flight.)
                _nocked.transform.localScale *= 0.67f * size;
                _nocked.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _nockedLength = 0f;
                float head = -9f;
                foreach (Renderer r in _nocked.GetComponentsInChildren<MeshRenderer>())
                {
                    _nockedLength = Mathf.Max(_nockedLength, -r.bounds.min.z);
                    head = Mathf.Max(head, r.bounds.max.z);
                }
                _nockedMiddle = (_nockedLength - head) / 2f;
                _nockedHead = head;
            }
            // At rest it is held by its middle along the string, its head to the bow's foot, or crouched in the fist, its head forward; drawn, it lies from the hand to the bow.
            Vector3 rest = Vector3.Slerp(_leftAttach.TransformDirection(AlongString), LooseWay, Loose > 0f ? Loose / (Nocked + Loose) : 0f);
            Vector3 nock = _rightAttach.position, along = Vector3.Slerp((_leftAttach.position - nock).normalized, rest, _alongString);
            _nocked.transform.SetPositionAndRotation(nock + along * Mathf.Lerp(_nockedLength, _nockedMiddle, _alongString), Quaternion.LookRotation(along));
            TipFlame(ref _nockedFlame, burns, _nocked.transform, _nocked.transform.position + along * _nockedHead);
            TipGathers(p, _nocked.transform.position + along * _nockedHead);
        }

        /// <summary>Radahn's Rain's shot gathers from here on: its clip's sounds of it begin, as the draw does.</summary>
        private const float RadahnGathers = 29f;
        private GameObject _gathering;
        private Light _gatheringLight;

        /// <summary>Gravity gathering at the arrow's tip as Radahn's Rain is drawn, till it is shot.</summary>
        private void TipGathers(SimPlayer p, Vector3 tip)
        {
            Hit[] hits = p.State == StateKind.Act ? p.Act.Id.Def().Hits : null;
            if (hits == null || hits.Length == 0 || p.Act.F < RadahnGathers || p.Act.F >= hits[0].From || !SimPlayer.IsRangedAct(p.Act.Id) || !SimPlayer.FullSkill(p.Act.Id)
                || p.Act.Id.Skill < 0 || ErData.Skills[p.Act.Id.Skill].Name != "Radahn's Rain")
            {
                Object.Destroy(_gathering);
                _gathering = null;
                return;
            }
            if (_gathering == null)
            {
                // (Made apart, then put on the arrow: its model's scale isn't theirs.)
                _gathering = new GameObject("EldenheimGathering");
                _gathering.transform.position = tip;
                ParticleSystem glow = PuffRound(_gathering.transform, "Glow", Gravity, 0.16f, 0.22f, 0.02f, 0.15f, 60, 0.02f);
                ParticleSystem.EmissionModule e = glow.emission;
                e.rateOverTime = 70f;
                glow.Play();
                ParticleSystem sparks = PuffRound(_gathering.transform, "Sparks", new Color(0.75f, 0.35f, 1f, 0.8f), 0.04f, 0.3f, 0.8f, 2.2f, 80, 0.03f);
                Streaks(sparks, 2f, 0.06f);
                e = sparks.emission;
                e.rateOverTime = 60f;
                sparks.Play();
                _gatheringLight = Glimmer(_gathering.transform, new Color(0.75f, 0.35f, 1f), 4f, 0f);
                SoftFlash.Make(tip, Vector2.one * 0.5f, Gravity, 0.2f);
                _gathering.transform.SetParent(_nocked.transform, true);
            }
            _gathering.transform.position = tip;
            _gatheringLight.intensity = Mathf.Lerp(0.8f, 3.5f, Mathf.InverseLerp(RadahnGathers, hits[0].From, p.Act.F));
        }

        /// <summary>The string goes with the hand from where that takes hold of it till the shot.</summary>
        private void PullString(SimPlayer p, GameObject bow, bool arrow)
        {
            bool on = arrow && (p.AirAttackState.HasValue || p.State == StateKind.Act && SimPlayer.IsRangedAct(p.Act.Id) && !(SimPlayer.DrawsLate(p.Act.Id) && SimPlayer.InStance(p.Act.Id)));
            if (on && !Controller.Draws(p) && !Bowstring.Pulled(bow))
            {
                // (A skill's clip that nocks on its way: once the hand is at the string.)
                on = Vector3.ProjectOnPlane(_leftAttach.InverseTransformPoint(_rightAttach.position) - StringAt, AlongString).magnitude < 0.12f;
            }
            Bowstring.Pull(bow, _leftAttach, AlongString, on, _rightAttach.position);
        }

        /// <summary>Down the string of the bow in hand, and a place on it, in its attach point's space.</summary>
        public Vector3 AlongString = Vector3.forward, StringAt;

        internal static bool ShotsInARow(int skill) => skill >= 0 && (ErData.Skills[skill].Name == "Barrage" || ErData.Skills[skill].Name == "Rancor Shot");

        private ParticleSystem _draught;
        private Light _draughtLight;
        private string _draughtOf;

        /// <summary>A skill's glow at the arrow as it is drawn: its colour, or none.</summary>
        private static Color? DraughtOf(string skill)
        {
            switch (skill)
            {
                case "Enchanted Shot": return new Color(0.35f, 1f, 0.95f, 0.8f);
                case "Fan Shot": return new Color(0.9f, 0.95f, 1f, 0.7f);
                case "Radahn's Rain": return new Color(0.7f, 0.3f, 1f, 0.8f);
                case "Rain of Arrows": return new Color(0.6f, 0.8f, 1f, 0.6f);
                case "Rancor Shot": return new Color(0.8f, 0.9f, 1f, 0.6f);
                case "Igon's Drake Hunt": return new Color(0.6f, 0.35f, 1f, 0.8f);
                case "Mighty Shot": case "Through and Through": return new Color(0.85f, 0.9f, 1f, 0.35f);
                default: return null;
            }
        }

        /// <summary>A bow or crossbow skill this frame: from is the frame last time (-1: just begun).</summary>
        private void RangedLook(SimPlayer p, string skill, bool full, float from, float f)
        {
            bool shooting = p.Act.Id.Kind == AttackKind.SkillLight || p.Act.Id.Kind == AttackKind.SkillHeavy;
            Hit[] hits = p.Act.Id.Def().Hits;
            bool draws = SimPlayer.StanceDraw(p.Act.Id);
            bool before = hits.Length == 0 || f < hits[0].From;
            Color? glow = full && p.Act.Id.Kind != AttackKind.SkillStanceEnd && before && !(SimPlayer.DrawsLate(p.Act.Id) && SimPlayer.InStance(p.Act.Id)) ? DraughtOf(skill) : null;
            if (glow.HasValue && _rightAttach != null)
            {
                if (_draught == null || _draughtOf != skill)
                {
                    EndDraught();
                    _draughtOf = skill;
                    _draught = PuffRound(_rightAttach, "EldenheimDraught", glow.Value, 0.09f, 0.6f, 0.05f, 0.35f, 120, 0.06f);
                    ParticleSystem.EmissionModule e = _draught.emission;
                    e.rateOverTime = 45f;
                    _draught.Play();
                    _draughtLight = Glimmer(_rightAttach, glow.Value, 3f, 0f);
                }
                // Brighter as the shot nears.
                _draughtLight.intensity = shooting || draws ? Mathf.Lerp(0.5f, 2.2f, f / Mathf.Max(draws ? SimPlayer.FullyDrawn : hits[0].From, 1f)) : 0.5f;
            }
            else
            {
                EndDraught();
            }
            if (!full)
            {
                return;
            }
            // Elden Ring's own sounds of the shot: the draw, what gathers, the string (loaded while it is still aimed).
            ActionId shot = p.Act.Id;
            shot.C = (byte)AttackKind.SkillLight;
            // (A stance that draws has the clip's sounds till it is drawn, its shot the rest. The clip draws the string at frame 2 too, where the
            // arrow is only nocked.)
            from = draws ? Mathf.Max(from, 3f) : SimPlayer.StanceDraws(p.Act.Id.Skill) ? Mathf.Max(from, SimPlayer.FullyDrawn) : from;
            ErSounds.PlayAll(_body.GetComponent<Character>(), shot.Def()?.Source, shooting || draws ? f : -1f, from, skill == "Igon's Drake Hunt" ? IgonGain : 1f);
            if (!shooting && !draws)
            {
                return;
            }
            bool At(float frame) => from < frame && f >= frame;
            if (skill == "Igon's Drake Hunt" && At(6f))
            {
                // Igon's yell: Moder's roar.
                Sound(_body.position + Vector3.up * 1.6f, 5f, "sfx_dragon_scream");
                var ground = new GameObject("EldenheimIgon");
                ground.transform.position = Combat.GroundAt(_body.position + Vector3.up);
                Object.Destroy(ground, 4f);
                Flash(ground.transform, new Color(0.6f, 0.3f, 1f), 7f, 3f, 1.8f);
                ParticleSystem rise = Puff(ground.transform, "Rise", new Color(0.55f, 0.3f, 0.9f, 0.5f), 0.5f, 1.2f, 0.6f, 2.2f, 90, 8f, 1.1f);
                rise.Emit(70);
                WindShell.Make(_body.position + Vector3.up * 1.4f, 1.6f, new Color(0.8f, 0.7f, 1f, 0.5f), 12, 0.6f);
            }
            for (int i = 0; i < hits.Length; i++)
            {
                if (At(hits[i].From))
                {
                    Loosed(p, skill);
                }
            }
        }

        /// <summary>Igon's arrow on its way and where it lands (its bullet's effects'), and how much louder his shot's Elden Ring sounds are: his yell drowned them.</summary>
        internal const int IgonFlies = 5100001, IgonHit = 5100002;
        internal const float IgonGain = 1.75f;

        private void EndDraught()
        {
            if (_draught != null)
            {
                _draught.transform.SetParent(null, true);
                LetGo(_draught, 0.8f);
            }
            if (_draughtLight != null)
            {
                Object.Destroy(_draughtLight.gameObject);
            }
            _draught = null;
            _draughtLight = null;
            _draughtOf = null;
        }

        /// <summary>The burst as a skill's arrow leaves.</summary>
        private void Loosed(SimPlayer p, string skill)
        {
            bool crossbow = SimPlayer.IsCrossbow(p.Act.Id.A);
            Transform bow = crossbow ? _rightAttach : _leftAttach;
            if (bow == null)
            {
                return;
            }
            Vector3 dir = Quaternion.AngleAxis(-p.AimPitch * Mathf.Rad2Deg, _body.right) * _body.forward;
            Vector3 at = bow.position + dir * (crossbow ? 0.9f : 0.35f);
            var go = new GameObject("EldenheimLoosed");
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
            Object.Destroy(go, 3f);
            void Ring(Color c, float radius, int strokes) => WindShell.Ring(go.transform, Vector3.zero, radius, c, strokes, 0.45f, 380f);
            void Spray(Color c, float size, int count, float angle, float fast)
            {
                ParticleSystem ps = Puff(go.transform, "Spray", c, size, 0.45f, fast * 0.3f, fast, count, angle, 0.05f);
                ps.transform.localRotation = Quaternion.identity;
                Streaks(ps, 2.5f, 0.1f);
                Drag(ps, 3f);
                ps.Emit(count);
            }
            switch (skill)
            {
                case "Repeating Fire":
                    Spray(new Color(1f, 0.6f, 0.2f, 1f), 0.05f, 12, 22f, 9f);
                    Flash(go.transform, new Color(1f, 0.6f, 0.25f), 3f, 2f, 0.12f);
                    break;
                case "Barrage": Spray(new Color(1f, 1f, 1f, 0.35f), 0.06f, 8, 14f, 8f); break;
                case "Fan Shot":
                    SoftFlash.Make(at, Vector2.one * 0.8f, PaleArrow, 0.18f);
                    Spray(new Color(0.9f, 0.95f, 1f, 0.7f), 0.08f, 40, 35f, 12f);
                    break;
                case "Enchanted Shot":
                    SoftFlash.Make(at, Vector2.one * 0.9f, Teal, 0.25f);
                    Ring(new Color(0.4f, 1.4f, 1.3f, 0.8f), 0.7f, 14);
                    Spray(new Color(0.4f, 1f, 0.95f, 0.8f), 0.08f, 40, 25f, 8f);
                    Flash(go.transform, new Color(0.3f, 1f, 0.95f), 6f, 3f, 0.35f);
                    break;
                case "Mighty Shot":
                    Ring(new Color(1f, 1.1f, 1.3f, 0.6f), 0.6f, 12);
                    Spray(new Color(1f, 1f, 1f, 0.5f), 0.1f, 30, 12f, 14f);
                    break;
                case "Through and Through":
                    // The air it goes through, ring after ring.
                    for (int i = 0; i < 3; i++)
                    {
                        WindShell.Ring(go.transform, Vector3.forward * (0.6f + i * 1.1f), 0.95f - i * 0.2f, new Color(1f, 1.1f, 1.3f, 0.7f), 16, 0.5f + i * 0.08f, 420f);
                    }
                    Spray(new Color(1f, 1f, 1f, 0.5f), 0.12f, 45, 10f, 18f);
                    SoftFlash.Make(at, Vector2.one * 1.1f, PaleArrow, 0.15f);
                    break;
                case "Sky Shot": Ring(new Color(1f, 1.1f, 1.3f, 0.5f), 0.5f, 10); Spray(new Color(1f, 1f, 1f, 0.4f), 0.1f, 22, 14f, 12f); break;
                case "Rain of Arrows":
                case "Radahn's Rain":
                    bool radahn = skill == "Radahn's Rain";
                    Color c = radahn ? new Color(0.75f, 0.35f, 1f, 0.8f) : new Color(0.7f, 0.85f, 1f, 0.7f);
                    go.transform.rotation = Quaternion.LookRotation(Vector3.up + _body.forward * 0.3f);
                    Ring(c, radahn ? 1f : 0.7f, 14);
                    Spray(c, 0.12f, 60, 16f, 16f);
                    Flash(go.transform, c, 8f, 3f, 0.4f);
                    if (radahn)
                    {
                        Object.Destroy(JaggedBolt.Make(go.transform, 2.5f, Gravity).gameObject, 0.35f);
                    }
                    break;
                case "Rancor Shot": Spray(new Color(0.85f, 0.95f, 1f, 0.6f), 0.14f, 30, 40f, 6f); break;
                case "Igon's Drake Hunt":
                    ErSounds.PlayEffect(_body.GetComponent<Character>(), IgonFlies, 0f, 2.5f, null, IgonGain * 2f);
                    Ring(new Color(0.7f, 0.45f, 1.2f, 0.8f), 1.1f, 18);
                    Spray(new Color(0.75f, 0.6f, 1f, 0.8f), 0.14f, 60, 20f, 18f);
                    SoftFlash.Make(at, Vector2.one * 1.6f, new Color(1.5f, 1.2f, 2f, 1f), 0.22f);
                    Flash(go.transform, new Color(0.7f, 0.5f, 1f), 9f, 4f, 0.4f);
                    break;
            }
        }
    }

    /// <summary>On a rain's one arrow, on every client: it bursts where it ends.</summary>
    public class SplitBurst : MonoBehaviour
    {
        public bool Radahn;

        private void OnDestroy()
        {
            // (Not as the world is left.)
            if (gameObject.scene.isLoaded && VPlayer.m_localPlayer != null)
            {
                SkillFx.Split(transform.position, Radahn);
            }
        }
    }

    /// <summary>On a rain's arrows, on every client: not seen until they are away (one after another, they hung in the air where they split).</summary>
    public class UnseenTillAway : MonoBehaviour
    {
        private Vector3 _from;
        private float _since;
        private Renderer[] _hidden;

        private void Awake()
        {
            _from = transform.position;
            _since = Time.time;
            _hidden = System.Array.FindAll(GetComponentsInChildren<Renderer>(), r => r.enabled);
            Show(false);
        }

        private void LateUpdate()
        {
            if ((transform.position - _from).sqrMagnitude > 2.25f || Time.time - _since > 0.3f)
            {
                Show(true);
                Destroy(this);
            }
        }

        private void Show(bool on)
        {
            foreach (Renderer r in _hidden)
            {
                if (r != null)
                {
                    r.enabled = on;
                }
            }
        }
    }

    /// <summary>Frees a material made for one object with it.</summary>
    public class OwnedMaterial : MonoBehaviour
    {
        public Material Material;

        private void OnDestroy() => Destroy(Material);
    }
}
