using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eldenheim.Fx;
using Eldenheim.Sim;
using HarmonyLib;
using UnityEngine;
using Camera = UnityEngine.Camera;
using SimPlayer = Eldenheim.Sim.Player;
using VPlayer = global::Player;

namespace Eldenheim
{
    /// <summary>
    /// Casting: the world as Eldenheim.Fx's Caster sees it (where the hands are, what is aimed at, who is struck), for the local
    /// player and, for looks alone, every other; the spell picked and its place on the screen. What a spell does: Magic.
    /// </summary>
    public partial class Controller : IStage
    {
        private Caster _caster;
        private Magic.Cast _cast;
        private ActionId _castAct;
        private float _castFrame = -1f;

        /// <summary>Whether it casts now (not the gesture of a spell that can't be).</summary>
        public bool Casting => Active && Sim != null && Sim.State == StateKind.Act && SimPlayer.IsCast(Sim.Act.Id);

        private static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        private static Vec3 V(Vector3 v) => new Vec3(v.x, v.y, v.z);
        private static Quat Q(Quaternion q) => new Quat(q.x, q.y, q.z, q.w);

        // ---- drawing, for all of them ----

        private static readonly Dictionary<int, Fxr> Effects = new Dictionary<int, Fxr>();
        private static FxDraw _fxDraw;
        private static string _fxDir;

        private static Fxr LoadEffect(int id)
        {
            if (!Effects.TryGetValue(id, out Fxr f))
            {
                string file = Path.Combine(GameData.Dir, "spells", "effects", $"f{id:D9}.fxr");
                try
                {
                    f = File.Exists(file) ? new Fxr(File.ReadAllBytes(file)) : null;
                }
                catch (Exception e)
                {
                    Plugin.Report($"spells: effect {id} can't be read: {e.Message}");
                }
                Effects[id] = f;
            }
            return f;
        }

        /// <summary>What draws the effects (once: its shader is in the mod), or null.</summary>
        private static FxDraw Drawer()
        {
            if (_fxDir == GameData.Dir)
            {
                return _fxDraw;
            }
            _fxDir = GameData.Dir;
            Effects.Clear();
            Prepared.Clear();
            _preparing = null;
            LoadShaders();
            if (_shader == null || !_shader.isSupported)
            {
                Plugin.Report($"spells: no effects are drawn, the shader {(_shader == null ? "is missing" : "doesn't run on this graphics card")}");
                return _fxDraw = null;
            }
            var under = new GameObject("Eldenheim spell lights");
            DontDestroyOnLoad(under);
            Camera.onPreCull -= DrawEffects;
            Camera.onPreCull += DrawEffects;
            return _fxDraw = new FxDraw(Path.Combine(_fxDir, "spells", "effects"), _shader, under.transform);
        }

        private static Shader _shader, _unseenShader, _sheenShader;

        private static void LoadShaders()
        {
            using (Stream s = typeof(Controller).Assembly.GetManifestResourceStream("eldenheimfx"))
            {
                if (_shader != null || s == null)
                {
                    return;
                }
                var bytes = new byte[s.Length];
                for (int at = 0, n; at < bytes.Length && (n = s.Read(bytes, at, bytes.Length - at)) > 0; at += n)
                {
                }
                AssetBundle bundle = AssetBundle.LoadFromMemory(bytes);
                _shader = bundle?.LoadAsset<Shader>("Assets/EldenheimFx.shader");
                _unseenShader = bundle?.LoadAsset<Shader>("Assets/EldenheimUnseen.shader");
                _sheenShader = bundle?.LoadAsset<Shader>("Assets/EldenheimSheen.shader");
            }
        }

        /// <summary>What draws light at a thing's edges, or null where it can't.</summary>
        internal static Shader SheenShader
        {
            get
            {
                LoadShaders();
                return _sheenShader != null && _sheenShader.isSupported ? _sheenShader : null;
            }
        }

        /// <summary>Effects that are no cast's: SpellLook's.</summary>
        private static readonly List<EffectPlayer> Loose = new List<EffectPlayer>();

        /// <summary>One of the spells' effects on something of the skills' (a glintblade): it goes along with it, and ends with it.</summary>
        internal sealed class SpellLook : MonoBehaviour
        {
            private EffectPlayer _look;

            /// <summary>Reads what these show, a piece at each step.</summary>
            public static IEnumerable<int> Prepare(params int[] effects) => Spells.Ordered.Length > 0 && Drawer() != null
                ? effects.Select(LoadEffect).Where(f => f != null).SelectMany(f => _fxDraw.Prepare(f, LoadEffect)) : Enumerable.Empty<int>();

            /// <summary>Null: there is none of that number. lasts: gone by itself after so long.</summary>
            public static GameObject Make(int effect, Vector3 at, Quaternion turn, float lasts = 0f, float blue = 0f, float thick = 1f)
            {
                Fxr f = Spells.Ordered.Length > 0 && Drawer() != null ? LoadEffect(effect) : null;
                if (f == null)
                {
                    return null;
                }
                var go = new GameObject("EldenheimSpellLook");
                go.transform.SetPositionAndRotation(at, turn);
                var p = new EffectPlayer(f, LoadEffect, (uint)UnityEngine.Random.Range(1, int.MaxValue)) { At = V(at), Turn = Q(turn), Blue = blue, Thick = thick };
                go.AddComponent<SpellLook>()._look = p;
                Loose.Add(p);
                if (lasts > 0f)
                {
                    Destroy(go, lasts);
                }
                return go;
            }

            private void LateUpdate() => Follow();

            public void Follow() => (_look.At, _look.Turn) = (V(transform.position), Q(transform.rotation));

            private void OnDestroy() => _look?.Stop();
        }

        private static void DrawEffects(Camera camera)
        {
            if (_fxDraw == null || GameCamera.instance == null || camera.gameObject != GameCamera.instance.gameObject)
            {
                return;
            }
            bool had = _fxDraw.Playing.Count > 0;
            _fxDraw.Playing.Clear();
            foreach (Controller c in All)
            {
                if (c._caster != null)
                {
                    _fxDraw.Playing.AddRange(c._caster.Playing);
                }
            }
            foreach (EffectPlayer p in Loose)
            {
                p.Update(Time.deltaTime);
                p.Sounds.Clear();
            }
            Loose.RemoveAll(p => p.Over);
            _fxDraw.Playing.AddRange(Loose);
            // (Once more when the last is over: an empty picture.)
            if (had || _fxDraw.Playing.Count > 0)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                _fxDraw.Show(camera);
                _spent += watch.Elapsed.TotalMilliseconds;
            }
        }

        // ---- each frame ----

        /// <summary>After the pose: the cast's effects and shots go on, and what is worn (a seal's sign, a spell that lasts).</summary>
        private void CastFrame()
        {
            bool holds = Active && (Catalysts.Of(Right) != null || Catalysts.Of(Left) != null);
            if (_caster == null)
            {
                if (Spells.Ordered.Length == 0 || Drawer() == null)
                {
                    return;
                }
                if (this == Local)
                {
                    WarmUp();
                    PrepareSpells();  // (before a staff is in the hand: else the first casts of each spell waited for its pictures)
                }
                if (!holds && !Casting && !Spinning && !Lasts())
                {
                    return;
                }
                _caster = new Caster(this, LoadEffect, UnityEngine.Random.Range(1, int.MaxValue));
            }
            Slow();
            PutAwayWornOut();
            ActionId act = Casting ? Sim.Act.Id : default;
            float frame = Casting ? Sim.Act.F : 0f;
            if (Casting)
            {
                bool on = act == _castAct && frame >= _castFrame && _castFrame >= 0f;
                bool lands = act.C == SimPlayer.QuickLand && _castAct.C >= SimPlayer.QuickUp && _castAct.C < SimPlayer.QuickFall && frame >= _castFrame;
                // (On from another part of the same cast: from its wind-up, or to one that only comes after another. 10, 20, 30: a cast of their own.)
                bool parts = _castFrame >= 0f && act.A == _castAct.A && act.B == _castAct.B && (act.C % 10 != 0 || (_castAct.C == SimPlayer.Launch || _castAct.C == SimPlayer.Low) && act.C == _castAct.C + SimPlayer.Fire);
                ErSounds.PlayAll(_vp, act.Def().Source, frame, on || lands ? _castFrame : -1f, 1f, 8f, () => Casting && Sim.Act.Id == act ? Sim.Act.F : -1f, parts, true);
                if (!on)
                {
                    _castStart++;
                }
                if (!on && !Remote && !SimPlayer.IsUse(act))
                {
                    _vp.AddNoise(30f);
                }
            }
            _castAct = act;
            _castFrame = Casting ? frame : -1f;
            if (!Casting)
            {
                _swings.Clear();
                _cast = null;
            }
            bool casts = Casting && !SimPlayer.IsFailedCast(act);
            if (casts && !Remote && !SimPlayer.IsUse(act))
            {
                Now();
            }
            if (this == Local)
            {
                WarmUp();
                if (!Casting)
                {
                    PrepareSpells();
                }
            }
            _caster.Update(Time.deltaTime, casts, act, frame, Sim?.Casting ?? 0);
            Wear(holds);
            while (this == Local && Magic.Soon.Count > 0)
            {
                Magic.Soon.Dequeue()();
            }
        }

        // ---- the first time ----

        private const int WarmFrames = 4;
        private static int _warm;
        private static readonly List<GameObject> Warming = new List<GameObject>();
        private static readonly List<EffectPlayer> WarmLooks = new List<EffectPlayer>();

        /// <summary>
        /// Once a session, behind the loading screen: some spells' effects and each kind of burst in front of the player for a few frames, and
        /// the casting's code compiled. Whatever comes for the first time (a shader, a light on the ground, a prefab of Valheim's made grey)
        /// holds the game up: a session's first cast stood still for 0.4 s.
        /// </summary>
        private void WarmUp()
        {
            // (Switched on in play, there is no curtain to do it behind: at the next one.)
            CanvasGroup curtain = Hud.instance?.m_loadingScreen;
            if (_warm > WarmFrames || curtain == null || _warm == 0 && (!curtain.gameObject.activeSelf || curtain.alpha < 0.5f || _vp.IsDead()))
            {
                return;
            }
            curtain.alpha = 1f;
            if (++_warm > WarmFrames)
            {
                Warming.ForEach(Destroy);
                Warming.Clear();
                Loose.RemoveAll(WarmLooks.Contains);
                WarmLooks.Clear();
                Plugin.Report($"spells: warmed up, the last frame of it {Time.unscaledDeltaTime * 1000f:0} ms");
                return;
            }
            if (_warm > 1)
            {
                return;
            }
            RecallPick();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Vector3 at = _vp.GetCenterPoint() + _vp.transform.forward * 2f;
            // A fire, rocks (solid), a blade (moving), a ring of light: with the picked one, all the ways there are to draw.
            foreach (int id in new[] { _picked, 6100, 4100, 7530, 6700 }.Distinct())
            {
                foreach (Fxr f in (Spells.Get(id) is Spell s ? Caster.Effects(s) : new HashSet<int>()).Select(LoadEffect).Where(f => f != null))
                {
                    foreach (int _ in _fxDraw.Prepare(f, LoadEffect))
                    {
                    }
                    var look = new EffectPlayer(f, LoadEffect, 1) { At = V(at), Turn = Quat.Identity };
                    for (int i = 0; i < 5; i++)
                    {
                        look.Update(0.1f);
                    }
                    WarmLooks.Add(look);
                }
            }
            Loose.AddRange(WarmLooks);
            double effects = watch.Elapsed.TotalMilliseconds;
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(scene.GetRootGameObjects());
            foreach (SkillFx.SpellKind kind in Enum.GetValues(typeof(SkillFx.SpellKind)))
            {
                try
                {
                    SkillFx.SpellBursts(kind, at, 3f);
                    SkillFx.SpellStrikes(kind, at);
                }
                catch (Exception e)
                {
                    Plugin.Report($"spells: {kind} not warmed up: {e.Message}");
                }
            }
            Warming.AddRange(scene.GetRootGameObjects().Where(o => !before.Contains(o)));
            double bursts = watch.Elapsed.TotalMilliseconds;
            Type[] casting = typeof(Caster).Assembly.GetTypes().Concat(new[] { typeof(Controller), typeof(Magic), typeof(SpellStatus), typeof(FxDraw) }.SelectMany(t => t.GetNestedTypes(AccessTools.all).Prepend(t))).ToArray();
            int compiled = 0;
            foreach (System.Reflection.MethodBase m in casting.Where(t => !t.ContainsGenericParameters)
                .SelectMany(t => t.GetMethods(AccessTools.allDeclared).Concat<System.Reflection.MethodBase>(t.GetConstructors(AccessTools.allDeclared)))
                .Where(m => !m.IsAbstract && !(m.IsStatic && m.IsConstructor) && !m.ContainsGenericParameters && m.GetMethodImplementationFlags() == System.Reflection.MethodImplAttributes.IL))
            {
                try
                {
                    m.MethodHandle.GetFunctionPointer();  // (compiles it; Mono's PrepareMethod does nothing)
                    compiled++;
                }
                catch (Exception e)
                {
                    Plugin.Report($"spells: {m.Name} not compiled ahead: {e.Message}");
                }
            }
            Plugin.Report($"spells: warming up took {watch.Elapsed.TotalMilliseconds:0} ms ({effects:0} effects, {bursts - effects:0} Valheim's, the rest {compiled} methods)");
        }

        private static readonly HashSet<int> Prepared = new HashSet<int>();
        private static IEnumerator<int> _preparing;

        private static double _spent;
        private static int _slowTold, _collected;

        /// <summary>Says in the log what a slow frame with a spell on the screen (the one before this) was slow by; the first few dozen of a session.</summary>
        private void Slow()
        {
            int collected = GC.CollectionCount(0);
            if (this != Local)
            {
                return;
            }
            if (_caster.Playing.Count > 0 && Time.unscaledDeltaTime > 0.045f && _slowTold < 40)
            {
                _slowTold++;
                Plugin.Report($"spells: a slow frame of {Time.unscaledDeltaTime * 1000f:0} ms, {_spent:0} of them the casting's ({Spells.Get(Sim?.Casting ?? 0)?.Name}, {_fxDraw?.Count} things, {Prepared.Count} spells prepared, {ErSounds.Ready} sounds ready{(collected != _collected ? ", memory cleaned up" : "")})");
            }
            _collected = collected;
            _spent = 0.0;
        }

        /// <summary>Reads the effects and pictures of the spells carried, the picked one's and those nearest to it first, 3 ms a frame.</summary>
        private void PrepareSpells()
        {
            // (Each takes a few MB of memory: not all two hundred.)
            const int most = 40;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed.TotalMilliseconds < 3.0)
            {
                if (_preparing == null)
                {
                    Spell[] order = _vp.GetInventory().HaveItem(Shards.Name) ? Equipped.Append(Spells.Get(Spells.Shards)).ToArray() : Equipped;
                    int at = Math.Max(0, Array.FindIndex(order, s => s.Id == _picked));
                    Spell next = order.Select((s, i) => (Of: s, Far: i == 0 ? 0 : Math.Min((i - at + order.Length) % order.Length, (at - i + order.Length) % order.Length)))
                        .Where(s => !Prepared.Contains(s.Of.Id) && (s.Far <= 3 || Prepared.Count < most)).OrderBy(s => s.Far).Select(s => s.Of).FirstOrDefault();
                    if (next == null)
                    {
                        return;
                    }
                    Prepared.Add(next.Id);
                    _preparing = Caster.Effects(next).Select(LoadEffect).Where(f => f != null).SelectMany(f => _fxDraw.Prepare(f, LoadEffect)).GetEnumerator();
                }
                if (!_preparing.MoveNext())
                {
                    _preparing = null;
                }
            }
        }

        /// <summary>Glintblades stay where it is Valheim that takes over: at a swim, or with a hammer in hand.</summary>
        private void EndCasting(bool forGood = false)
        {
            // (What lasts goes on as it was: begun anew, a buff was heard again each time a hammer was taken in hand.)
            _caster?.Clear(!forGood, forGood ? null : _worn.Values.SelectMany(w => w.Looks));
            _swings.Clear();
            _castFrame = -1f;
            Conceal(false);
            Fade(1f);
            Shine(0);
            HideSpellHud();
        }

        // ---- what is worn ----

        /// <summary>An effect that stays on: the points it is at now (none: gone), and its players.</summary>
        private sealed class Worn
        {
            public int Effect;
            public Func<List<(Vector3 At, Quaternion Turn)>> Where;
            public Func<bool> Lasts;
            public readonly List<EffectPlayer> Looks = new List<EffectPlayer>();
        }

        private readonly Dictionary<(Character, int), Worn> _worn = new Dictionary<(Character, int), Worn>();
        private readonly List<(Character, int)> _gone = new List<(Character, int)>();
        private static readonly int WornKey = "eh_spells".GetStableHashCode();
        private string _sentWorn = "", _gotWorn = "";
        private HashSet<int> _lasting = new HashSet<int>();
        private bool _concealed;

        private bool Lasts() => LastingNow().Count > 0;

        /// <summary>The spells that last on this player: its owner's own, told to the others.</summary>
        private HashSet<int> LastingNow()
        {
            if (_nview == null || !_nview.IsValid())
            {
                return _lasting;
            }
            if (Remote)
            {
                string got = _nview.GetZDO().GetString(WornKey);
                if (got != _gotWorn)
                {
                    _gotWorn = got;
                    _lasting = new HashSet<int>(got.Split(' ').Where(s => s != "").Select(int.Parse));
                }
                return _lasting;
            }
            _lasting.Clear();
            foreach (StatusEffect se in _vp.GetSEMan().GetStatusEffects())
            {
                if (se is SpellStatus s)
                {
                    _lasting.Add(s.Id);
                }
            }
            string now = _lasting.Count == 0 ? "" : string.Join(" ", _lasting.OrderBy(i => i));
            if (now != _sentWorn)
            {
                _sentWorn = now;
                _nview.GetZDO().Set(WornKey, now);
            }
            return _lasting;
        }

        private void Wear(bool holds)
        {
            HashSet<int> lasting = LastingNow();
            Charge(lasting);
            foreach (int id in lasting)
            {
                if (!_worn.ContainsKey((_vp, id)))
                {
                    WearLook(_vp, id, () => _lasting.Contains(id));
                }
            }
            foreach (bool left in new[] { false, true })
            {
                Catalysts.Kind kind = Catalysts.Of(left ? Left : Right);
                Catalyst c = kind == null ? null : Catalysts.Points(kind);
                int key = left ? -2 : -1;
                if (holds && c != null && c.Effect > 0 && !_worn.ContainsKey((_vp, key)))
                {
                    int point = (left ? 20000 : 10000) + c.EffectAt;
                    Put(_vp, key, c.Effect, () => Catalysts.Of(left ? Left : Right) == kind && HandShows(left), () => At(point));
                }
            }
            // (The three circles, the middle's, stand one before another: turned over, so that they face the caster.)
            for (int i = 0; i < OnScepter.Length; i++)
            {
                int n = i;
                if (OnSpin(n) && !_worn.ContainsKey((_vp, -10 - n)))
                {
                    Put(_vp, -10 - n, OnScepter[n].Effect, () => OnSpin(n), () => _fx.Spun is (Vector3 tip, Vector3 middle, Quaternion turn)
                        ? new List<(Vector3, Quaternion)> { OnScepter[n].Tip ? (tip, turn) : (middle, turn * Quaternion.Euler(0f, 0f, 180f)) } : At(10000 + OnScepter[n].Point));
                }
            }
            Conceal(Active && lasting.Contains(UnseenBlade));
            bool vanishes = Casting && Sim.Casting == MiriamsVanishing;
            bool gone = vanishes && Sim.Invincible();
            // (The game's own motion only has these where one goes: there again where one comes back.)
            foreach ((int effect, int point) in _vanished && !gone ? Returns : new (int, int)[0])
            {
                At(point)?.ForEach(p => _caster.Play(effect, V(p.At), Q(p.Turn)));
            }
            _vanished = gone;
            float most = lasting.Contains(SpellStatus.Unseen) ? 0f : 1f, seen = gone ? 0f : Casting ? Spells.Cast(Sim.Act.Id)?.Seen(Sim.Act.F) ?? 1f : 1f;
            Fade(Mathf.Min(most, seen * 2f - 1f), vanishes || seen < 1f || _seen < 0f ? 0.12f : 0.5f);
            Shine(_seen < 0.5f ? 0 : lasting.FirstOrDefault(Sheens.ContainsKey));
            _gone.Clear();
            foreach (KeyValuePair<(Character, int), Worn> w in _worn)
            {
                bool on = w.Key.Item1 != null && w.Value.Lasts();
                List<(Vector3 At, Quaternion Turn)> where = on ? w.Value.Where() : null;
                for (int i = w.Value.Looks.Count; where != null && i < where.Count; i++)
                {
                    w.Value.Looks.Add(_caster.Play(w.Value.Effect, V(where[i].At), Q(where[i].Turn), Charges.ContainsKey(w.Key.Item2) ? Electrocharge : 0));
                }
                for (int i = 0; i < w.Value.Looks.Count; i++)
                {
                    EffectPlayer look = w.Value.Looks[i];
                    if (look != null && where != null && i < where.Count)
                    {
                        look.At = V(where[i].At);
                        look.Turn = Q(where[i].Turn);
                    }
                    else
                    {
                        // (A seal's light goes with it: ended as the others are, it stood for seconds where the hand had been.)
                        if (w.Key.Item2 == -1 || w.Key.Item2 == -2)
                        {
                            look?.Cut();
                        }
                        else
                        {
                            look?.Stop();
                        }
                    }
                }
                if (!on)
                {
                    _gone.Add(w.Key);
                }
                else if (where == null)
                {
                    w.Value.Looks.Clear();
                }
            }
            _gone.ForEach(k => _worn.Remove(k));
        }

        /// <summary>(An item put away for a two-handed grip on the other, or for a skill, stays in the hand, only not drawn.)</summary>
        private bool HandShows(bool left) => Active && Sim?.Grip != (left ? Grip.TwoHandRight : Grip.TwoHandLeft) && (left ? LeftInstance(_vis) : RightInstance(_vis)) is GameObject held && held != null && held.activeInHierarchy && !_hidden.Contains(held)
            && !(held.GetComponentInChildren<Renderer>() is Renderer r && r != null && r.forceRenderingOff);  // (Replay Mod's unseen viewer, or what it was told to hide)

        private void Put(Character on, int key, int effect, Func<bool> lasts, Func<List<(Vector3, Quaternion)>> where) =>
            _worn[(on, key)] = new Worn { Effect = effect, Lasts = lasts, Where = where };

        /// <summary>What Elden Ring puts on the scepter that spins (Spinning Weapon, a799_040000): the effect, its point on a staff in the hand, whether that is its tip, and its frames.</summary>
        private static readonly (int Effect, int Point, bool Tip, float From, float To)[] OnScepter = { (450410, 181, true, 10f, 75f), (450411, 100, true, 21f, 75f), (450412, 120, false, 25f, 65f) };

        private bool Spinning => Active && Sim != null && Sim.State == StateKind.Act && SimPlayer.FullSkill(Sim.Act.Id) && Combat.SkillName(Sim) == Settings.StaffSkill;

        private bool OnSpin(int n) => Spinning && Sim.Act.F >= OnScepter[n].From && Sim.Act.F < OnScepter[n].To;

        /// <summary>A lasting effect's look: how it starts, and what stays (along the blade for an enchantment, else at its point).</summary>
        private void WearLook(Character on, int id, Func<bool> lasts)
        {
            if (!Spells.Lasting.TryGetValue(id, out Row e) || !Spells.Looks.TryGetValue(e.I32(0x170), out Row look))
            {
                Put(on, id, 0, lasts, () => null);
                return;
            }
            List<(Vector3, Quaternion)> Spot(int point) => on == _vp ? At(point) : new List<(Vector3, Quaternion)> { (on.GetCenterPoint(), on.transform.rotation) };
            List<(Vector3 At, Quaternion Turn)> starts = look.I32(8) > 0 ? Spot(look.I16(0x26)) : null;
            if (starts != null)
            {
                _caster.Play(look.I32(8), V(starts[0].At), Q(starts[0].Turn));
            }
            if (look.I32(4) > 0 || look.I32(0xC) > 0)
            {
                ErSounds.PlayEffect(_vp, look.I32(0xC) > 0 ? look.I32(0xC) : look.I32(4), 0f, 3f, on.GetCenterPoint(), 1f, () => on != null && lasts() ? on.GetCenterPoint() : (Vector3?)null, true);
            }
            if (id == SpellStatus.Blast)
            {
                float reach = 3f;
                if (Spells.Judged(3020) is var (shot, _))
                {
                    _caster.Play(shot.I32(4), V(on.GetCenterPoint()), Quat.Identity);
                    reach = shot.F32(0x44);
                }
                SkillFx.SpellBursts(SkillFx.SpellKind.Holy, on.GetCenterPoint(), reach);
            }
            bool blade = e.U8(0x158) == 1;
            Row own = SpellStatus.Of(id)?.Stays ?? look;
            // (The shards' own point is up the spine: at the neck of Valheim's shorter back, with the glow round the head. And its light is 0.2 m over its point.)
            bool shards = id == Spells.ShardsStatus;
            int stays = shards ? Torso : own.I16(0x24);
            Put(on, id, own.I32(0), lasts, () => blade ? AlongBlade() : shards ? Spot(stays)?.Select(s => (s.Item1 + Vector3.down * 0.15f, s.Item2)).ToList() : Spot(stays));
        }

        /// <summary>A creature's, where its own game runs; the others are told once, with how long it lasts (shortcut: not that it ended sooner or began anew, until creatures have a synced list as players do).</summary>
        internal static void WearOn(Character on, SpellStatus status)
        {
            if (Local?._caster != null && on != null && !Local._worn.ContainsKey((on, status.Id)))
            {
                Local.WearLook(on, status.Id, () => on.GetSEMan().GetStatusEffects().Contains(status));
                if (Local._nview != null && Local._nview.IsValid())
                {
                    // (The number in two: a float holds no more than seven digits.)
                    Local._nview.InvokeRPC(ZNetView.Everybody, LookRpc, (int)Look.Worn, on.GetZDOID(), on.GetCenterPoint(), new Vector3(status.Id / 1000, status.Id % 1000, status.m_ttl));
                }
            }
        }

        /// <summary>Another player's spell lasts on a creature: WearOn's way.</summary>
        private void WearTold(Character on, Vector3 what)
        {
            int id = (int)what.x * 1000 + (int)what.y;
            float until = Time.time + what.z;
            if (_caster != null && !_worn.ContainsKey((on, id)))
            {
                WearLook(on, id, () => on != null && !on.IsDead() && Time.time < until);
            }
        }

        /// <summary>A point's place, or each of those of that number (200's are all over the body, for what covers it).</summary>
        private List<(Vector3 At, Quaternion Turn)> At(int point)
        {
            (Vector3, Quaternion) Ours(Vec3 at, Quat turn) => (V(at), new Quaternion(turn.X, turn.Y, turn.Z, turn.W));
            if (point < 10000 && Spells.Body.TryGetValue(point, out List<FxPoint> all) && all.Count > 1 && _retarget != null && _chooser?.Shown != null)
            {
                return all.Select(p =>
                {
                    BodyPoint(point, p, out Vec3 on, out Quat way);
                    return Ours(on, way);
                }).ToList();
            }
            return ((IStage)this).Point(point, out Vec3 one, out Quat turned) ? new List<(Vector3, Quaternion)> { Ours(one, turned) } : null;
        }

        /// <summary>The game's coats are clusters about 0.3 m long, one after another from the hilt to the tip.</summary>
        private List<(Vector3, Quaternion)> AlongBlade()
        {
            Combat.Blade blade = _rightBlade;
            if (!blade.Valid || !HandShows(false))
            {
                return null;
            }
            Vector3 along = blade.B - blade.A;
            int n = Mathf.Clamp(Mathf.CeilToInt(along.magnitude / 0.3f), 1, 6);
            Quaternion turn = along == Vector3.zero ? Quaternion.identity : Quaternion.LookRotation(along);
            return Enumerable.Range(0, n).Select(i => (blade.A + along * (i / (float)n), turn)).ToList();
        }

        private const int UnseenBlade = 1466000;

        /// <summary>The spells that coat the right hand's weapon, by what lasts of them, and the skills' coat each is shown as.</summary>
        private static readonly Dictionary<int, Combat.Element> SpellCoats = new Dictionary<int, Combat.Element>
        {
            { 1446000, Combat.Element.Sorcery }, { 1449000, Combat.Element.Frost }, { 1626000, Combat.Element.BlackFire }, { 1632000, Combat.Element.BloodFire },
            { 1677000, Combat.Element.Holy }, { 1696000, Combat.Element.Lightning }, { 1723000, Combat.Element.Poison },
        };

        /// <summary>What a weapon in hand is coated with, by a skill or a spell, and which.</summary>
        private (Combat.Element Coat, ItemDrop.ItemData Item) WeaponCoat()
        {
            if (_combat.Coat != Combat.Element.None)
            {
                return (_combat.Coat, _combat.CoatItem);
            }
            int spell = _lasting.FirstOrDefault(SpellCoats.ContainsKey);
            return spell != 0 && Right != null ? (SpellCoats[spell], Right) : (Combat.Element.None, null);
        }

        private void Conceal(bool on)
        {
            GameObject held = _vis != null ? RightInstance(_vis) : null;
            if ((on || _concealed) && held != null)
            {
                foreach (Renderer r in held.GetComponentsInChildren<Renderer>())
                {
                    r.enabled = !on;
                }
            }
            _concealed = on;
        }

        // ---- an enchanted shield ----

        private const string SheenName = "EldenheimSheen";
        /// <summary>
        /// What Elden Ring makes of the look of a shield under Scholar's Shield and Immutable Shield (it has no effect of its own on it): its colour times
        /// the first, the second's light on all of it and the third's at its edges (PhantomParam 47 and 44, the light three times theirs against Valheim's day).
        /// </summary>
        private static readonly Dictionary<int, (Vector4 Tint, Vector4 Front, Vector4 Edge)> Sheens = new Dictionary<int, (Vector4, Vector4, Vector4)>
        {
            { 1447000, (new Vector4(0.45f, 0.5f, 1.3f), new Vector4(0.002f, 0.007f, 0.022f), new Vector4(0.02f, 0.07f, 0.25f, 2f)) },
            { 1674000, (new Vector4(1.3f, 0.98f, 0.6f), new Vector4(0.018f, 0.013f, 0.003f), new Vector4(0.15f, 0.11f, 0.02f, 1f)) },
        };
        private readonly List<GameObject> _sheen = new List<GameObject>();
        private GameObject _shines;
        private int _shinesOf;

        /// <summary>The left hand's shield, in hand or on the back, under this spell; 0: none.</summary>
        private void Shine(int spell)
        {
            GameObject on = spell == 0 || _vis == null || _sheenShader == null ? null : LeftInstance(_vis) != null ? LeftInstance(_vis) : LeftBack(_vis);
            if (on == _shines && (spell == _shinesOf || on == null))
            {
                return;
            }
            (_shines, _shinesOf) = (on, spell);
            _sheen.ForEach(Destroy);
            _sheen.Clear();
            if (on == null)
            {
                return;
            }
            var look = new Material(_sheenShader);
            look.SetVector("_Tint", Sheens[spell].Tint);
            look.SetVector("_Front", Sheens[spell].Front);
            look.SetVector("_Edge", Sheens[spell].Edge);
            foreach (MeshFilter part in on.GetComponentsInChildren<MeshFilter>().Where(p => p.sharedMesh != null && p.GetComponent<MeshRenderer>() != null))
            {
                var over = new GameObject(SheenName) { layer = part.gameObject.layer };
                over.transform.SetParent(part.transform, false);
                over.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                over.AddComponent<MeshRenderer>().sharedMaterials = Enumerable.Repeat(look, part.sharedMesh.subMeshCount).ToArray();
                _sheen.Add(over);
            }
        }

        // ---- Miriam's Vanishing, Unseen Form ----

        private const int MiriamsVanishing = 2004300;
        /// <summary>Its sparks about the body and its light on the ground, and the points they are at.</summary>
        private static readonly (int Effect, int Point)[] Returns = { (550002, 220), (550001, 900) };
        private bool _vanished;
        private readonly Dictionary<Renderer, Material[]> _faded = new Dictionary<Renderer, Material[]>();
        private float _fadesAt, _seen = 1f;
        /// <summary>What Valheim changes on a body as it is dressed.</summary>
        private static readonly string[] Clothes = { "_ChestTex", "_ChestBumpMap", "_ChestMetal", "_LegsTex", "_LegsBumpMap", "_LegsMetal" };

        /// <summary>
        /// The body and all it wears fade towards 1, as they are, 0, see-through but for the outline (Unseen Form), or -1, gone (Miriam's Vanishing), a step of
        /// one in so many seconds (0: at once). Looked over again now and then for what is newly put on.
        /// </summary>
        private void Fade(float to, float seconds = 0f)
        {
            if (_seen == to && to == 1f || _unseenShader == null)
            {
                return;
            }
            bool moves = _seen != to;
            _seen = seconds <= 0f ? to : Mathf.MoveTowards(_seen, to, Time.deltaTime / seconds);
            if (_seen < 1f)
            {
                foreach (Renderer r in Time.time < _fadesAt ? new Renderer[0] : GetComponentsInChildren<Renderer>())
                {
                    _fadesAt = Time.time + 0.25f;
                    if ((r is SkinnedMeshRenderer || r is MeshRenderer) && r.name != SheenName && !_faded.ContainsKey(r))
                    {
                        _faded[r] = r.sharedMaterials;
                        r.sharedMaterials = r.sharedMaterials.Where(m => m == null || m.shader != _sheenShader).Select(m => m == null ? null : new Material(m) { shader = _unseenShader, renderQueue = 3000 }).ToArray();
                        moves = true;
                    }
                }
                foreach (Material m in moves ? _faded.Keys.Where(r => r != null).SelectMany(r => r.sharedMaterials).Where(m => m != null) : new Material[0])
                {
                    m.SetFloat("_Seen", _seen);
                }
                return;
            }
            _fadesAt = 0f;
            foreach (KeyValuePair<Renderer, Material[]> f in _faded.Where(f => f.Key != null))
            {
                Material[] seen = f.Key.sharedMaterials;
                for (int i = 0; i < Mathf.Min(seen.Length, f.Value.Length); i++)
                {
                    foreach (string name in Clothes.Where(n => seen[i] != null && f.Value[i] != null && f.Value[i].HasProperty(n)))
                    {
                        f.Value[i].SetTexture(name, seen[i].GetTexture(name));
                    }
                }
                f.Key.sharedMaterials = f.Value;
                Array.ForEach(seen, Destroy);
            }
            _faded.Clear();
        }

        /// <summary>Under Unseen Form (another player's too: their enemies may be this game's to run).</summary>
        internal bool Unseen => Active && _lasting.Contains(SpellStatus.Unseen);

        /// <summary>Under Assassin's Approach (another player's too).</summary>
        internal bool Quiet => Active && _lasting.Any(SpellStatus.Quiets);

        // ---- the world, as spells ask of it ----

        Vec3 IStage.Feet => V(transform.position);
        Quat IStage.Facing => Q(Quaternion.Euler(0f, transform.eulerAngles.y, 0f));

        bool IStage.Point(int id, out Vec3 at, out Quat turn)
        {
            (at, turn) = (Vec3.Zero, Quat.Identity);
            if (_retarget == null || _chooser?.Shown == null)
            {
                return false;
            }
            if (id >= 10000)
            {
                bool left = id >= 20000;
                // Held in both hands, the left one's is in the right.
                Catalysts.Kind kind = Catalysts.Of(left ? Left : Right) ?? Catalysts.Of(left ? Right : Left);
                Catalyst c = kind == null ? null : Catalysts.Points(kind);
                bool moved = left && Sim != null && Sim.Grip == Grip.TwoHandLeft;
                Transform hand = left && !moved ? _retarget.LeftAttach : _retarget.RightAttach;
                if (hand == null)
                {
                    return false;
                }
                if (c == null || !c.Points.TryGetValue(id % 10000, out FxPoint tip))
                {
                    tip = new FxPoint { Forward = Vec3.UnitZ, Up = Vec3.UnitY };
                }
                Quat held = Q(Turned(left && !moved ? "L_Weapon" : "R_Weapon")) * Caster.InHand(left && !moved);
                tip.At *= kind?.Size ?? 1f;
                Caster.Place(tip, V(hand.position), held, out at, out turn);
                return true;
            }
            if (!Spells.Body.TryGetValue(id, out List<FxPoint> points))
            {
                return false;
            }
            BodyPoint(id, points[0], out at, out turn);
            return true;
        }

        private const int Torso = 905, StarlightsStar = 211;
        /// <summary>What the Starlight Shards' glow sounds like, one faint high note: at its bank's level (-24 dB) it was not heard here.</summary>
        private const int ShardsHum = 302222;

        private void BodyPoint(int id, FxPoint p, out Vec3 at, out Quat turn)
        {
            Vec3 bone = V(transform.position);
            Quat turned = ((IStage)this).Facing;
            if (p.Bone != null)
            {
                if (Clips.Bone(p.Bone) >= 0)
                {
                    Transform mine = p.Bone == "R_Weapon" ? _retarget.RightAttach : p.Bone == "L_Weapon" || p.Bone == "L_Shield" ? _retarget.LeftAttach
                        : _retarget.ByName.TryGetValue(p.Bone, out Transform t) ? t : _retarget.Hips;
                    bone = V(mine != null ? mine.position : transform.position);
                    turned = Q(Turned(p.Bone));
                }
                else if (Active && Sim != null && Caster.Track(Spells.Cast(Sim.Act.Id), p.Bone, Sim.Act.F, out Vec3 from, out Quat way))
                {
                    bone += turned * from + Vec3.UnitY * _castLift;
                    turned *= way;
                }
                // (Else one that only a cast moves, and no cast is on: it rests at the feet. Starlight's star is 2.1 m over it, and half a metre more here.)
                bone.Y += id == StarlightsStar ? 0.5f : 0f;
            }
            if (id == Torso && _retarget.ByName.TryGetValue("Neck", out Transform neck) && _retarget.Hips != null)
            {
                // (Where a body's effects are centred. On Valheim's shorter back the game's bone for it is no higher than the navel.)
                bone = V(Vector3.Lerp(_retarget.Hips.position, neck.position, 0.55f));
            }
            Caster.Place(p, bone, turned, out at, out turn);
        }

        private Quaternion Turned(string bone)
        {
            if (!Active)
            {
                return transform.rotation * _retarget.Stands(bone);  // (swimming, building: Valheim's own pose)
            }
            int i = Clips.Bone(bone);
            return transform.rotation * (i >= 0 ? _chooser.Shown.Rot[i] : Quaternion.identity);
        }

        private Character AimedAt => Remote ? Fx.Target : LockTarget;

        Vec3? IStage.Locked => AimedAt != null ? V(AimedAt.GetCenterPoint()) : (Vec3?)null;

        System.Func<Vec3?> IStage.Keep(Vec3 at)
        {
            Character who = Character.GetAllCharacters().Where(c => c != _vp && !c.IsDead()).OrderBy(c => (V(c.GetCenterPoint()) - at).LengthSquared()).FirstOrDefault();
            return () => who != null && !who.IsDead() ? V(who.GetCenterPoint()) : (Vec3?)null;
        }

        private static readonly int BodyMask = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv", "Default_small", "vehicle");

        float IStage.Pitch => !Remote ? Mathf.Asin(Mathf.Clamp(_vp.GetLookDir().y, -1f, 1f)) * Mathf.Rad2Deg : _nview.IsValid() ? _nview.GetZDO().GetInt(AimKey) : 0f;

        /// <summary>With AttackTowardCamera what the camera looks at; without it, as far away and as high as that, straight ahead (another player's: as far up as they look).</summary>
        Vec3 IStage.Aim(Vec3 from)
        {
            if (Remote && _nview.IsValid() && _nview.GetZDO().GetVec3(AimAtKey, Vector3.zero) is Vector3 told && told != Vector3.zero)
            {
                return V(told);
            }
            if (Remote || GameCamera.instance == null)
            {
                return V(_vp.GetEyePoint() + transform.rotation * Quaternion.Euler(-((IStage)this).Pitch, 0f, 0f) * Vector3.forward * 40f);
            }
            Vector3 seen = Seen(), start = V(from);
            if (Sim != null && SimPlayer.IsSpellBow(Sim.Casting))
            {
                seen = start + Space.DirToUnity(Sim.BowWay(Space.ToSim(seen - start)));
            }
            if (Settings.AttackTowardCamera.Value)
            {
                return V(seen);
            }
            Vector3 away = seen - start;
            away.y = 0f;
            return V(new Vector3(start.x, seen.y, start.z) + transform.forward * Mathf.Max(away.magnitude, 3f));
        }

        /// <summary>What is under the crosshair.</summary>
        private Vector3 Seen()
        {
            Transform cam = GameCamera.instance.transform;
            // From beside the player on, not what is between them and the camera.
            float past = Mathf.Max(0f, Vector3.Dot(_vp.GetEyePoint() - cam.position, cam.forward)) + 0.7f;
            Vector3 start = cam.position + cam.forward * past;
            foreach (RaycastHit hit in Physics.RaycastAll(start, cam.forward, 60f, SightMask | BodyMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                if (hit.collider.GetComponentInParent<Character>() != _vp)
                {
                    return hit.point;
                }
            }
            return start + cam.forward * 60f;
        }

        Vec3? IStage.Nearest(Vec3 to, float range, Vec3 from, Vec3 way, float off)
        {
            Character best = null;
            float least = range;
            foreach (Character c in Character.GetAllCharacters())
            {
                float far = Vector3.Distance(c.GetCenterPoint(), V(to));
                if (far <= least && (way == Vec3.Zero || Vector3.Angle(V(way), c.GetCenterPoint() - V(from)) <= off) && Hunts(c))
                {
                    (best, least) = (c, far);
                }
            }
            return best != null ? V(best.GetCenterPoint()) : (Vec3?)null;
        }

        Vec3? IStage.Ahead(Vec3 from, Vec3 way, float range)
        {
            Character best = null;
            float least = 45f;
            foreach (Character c in Character.GetAllCharacters())
            {
                float off = Vector3.Angle(V(way), c.GetCenterPoint() - V(from));
                if (off < least && Vector3.Distance(c.GetCenterPoint(), V(from)) <= range && Hunts(c))
                {
                    (best, least) = (c, off);
                }
            }
            return best != null ? V(best.GetCenterPoint()) : (Vec3?)null;
        }

        bool IStage.Wall(Vec3 from, Vec3 to, out Vec3 at, out Vec3 normal)
        {
            (at, normal) = (to, Vec3.UnitY);
            if (!Physics.Linecast(V(from), V(to), out RaycastHit hit, SightMask, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<Character>() != null)
            {
                return false;
            }
            (at, normal) = (V(hit.point), V(hit.normal));
            return true;
        }

        float IStage.Ground(Vec3 at) =>
            Physics.Raycast(V(at), Vector3.down, out RaycastHit hit, 60f, PhysicsLevel.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.y : transform.position.y;

        // ---- whom it strikes ----

        private static readonly Collider[] Near = new Collider[256];
        private static readonly int StrikeMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid",
            "character", "character_net", "character_ghost", "hitbox", "character_noenv", "vehicle");
        /// <summary>Whom each swing of a hand struck.</summary>
        private readonly Dictionary<object, HashSet<GameObject>> _swings = new Dictionary<object, HashSet<GameObject>>();
        /// <summary>Attacks that only stop what is shot: Carian Retaliation's, Eternal Darkness's and Thops's Barrier's.</summary>
        private const int Retaliation = 79981, Darkness = 79982, Barrier = 79984, EternalDarkness = 4650;
        /// <summary>What Cherishing Fingers puts round its caster while the fingers are there: no shot of any kind gets in.</summary>
        private static readonly int[] Fingers = { 210742007, 210742008, 210742057, 210742058 };

        /// <summary>Whether it is one of those an attack is for: 1 enemies, 2 allies, 4 the caster.</summary>
        internal bool Suits(Character c, int whom)
        {
            if (c == null || c.IsDead())
            {
                return false;
            }
            if (c == _vp)
            {
                return (whom & 4) != 0;
            }
            bool pvp = c.IsPlayer() && _vp.IsPVPEnabled() && c.IsPVPEnabled();
            bool enemy = BaseAI.IsEnemy(_vp, c) || c.GetBaseAI() != null && c.GetBaseAI().IsAggravatable() || c.GetFaction() == Character.Faction.TrainingDummy;
            return pvp || enemy && !c.IsPlayer() ? (whom & 1) != 0 : (whom & 2) != 0 && (c.IsPlayer() || c.IsTamed());
        }

        /// <summary>Whether what finds its own way goes for it: no one who would be made an enemy by that.</summary>
        internal bool Hunts(Character c) => Suits(c, 1) && !(c.GetBaseAI() is BaseAI ai && ai.IsAggravatable() && !ai.IsAggravated());

        /// <summary>The spells' glintblades over the player go: a skill's take their place.</summary>
        internal void PutAwayBlades() => _caster?.PutAway();

        bool IStage.Strike(Flying shot, Vec3 from, Vec3 to)
        {
            if (shot.Spell == EternalDarkness)
            {
                Magic.DrawIn(_vp, V(to));
                return false;
            }
            if (shot.Spell == Regression && shot.Radius > 10f)
            {
                Magic.StopShots(_vp, V(to), shot.Radius, false);
            }
            if (shot.Attack == Darkness && !shot.ThroughBodies)
            {
                Magic.StopShots(_vp, V(to), shot.Radius, false);  // (a moon, which bursts on whom it meets)
            }
            else if (shot.Attack == Retaliation || shot.Attack == Darkness || shot.Attack == Barrier)
            {
                // (Carian Retaliation's catch, at the staff's tip there and no wider than that, is all about the body: few of Valheim's enemies shoot.)
                return shot.Attack == Retaliation ? Magic.StopShots(_vp, _vp.GetCenterPoint(), 2f, false) && !Remote && Retaliate(shot.By as Magic.Cast)
                    : Magic.StopShots(_vp, V(to), shot.Radius, shot.Attack == Barrier) && false;
            }
            if (shot.Goes.LengthSquared() > 1f && Spells.Attacks.TryGetValue(shot.Attack, out Row does) && Magic.Does(does).Skip(1).Sum() > 0f)
            {
                foreach (Controller c in All)
                {
                    Flying wall = c != this && c._caster != null && Suits(c._vp, 1) ? c._caster.Shots.Find(s => (s.Attack == Barrier || Fingers.Contains(s.Id)) && s.At.Distance(to) <= s.Radius + shot.Radius) : null;
                    if (wall != null && shot.Goes.Dot(to - wall.At) < 0f)
                    {
                        shot.Bounce((to - wall.At).NormalizeOrZero());
                        return false;
                    }
                }
            }
            if (Fingers.Contains(shot.Id))
            {
                Magic.StopShots(_vp, V(to), shot.Radius, true, true);
                return false;
            }
            bool met = false;
            Vector3 along = V(to - from);
            if (!shot.ThroughBodies && along.magnitude > 1.5f)
            {
                // (The fastest go 30 m and more in a step: no further than the first they meet.)
                foreach (RaycastHit first in Physics.SphereCastAll(V(from), Mathf.Max(shot.Radius, 0.05f), along, along.magnitude, BodyMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                {
                    Character c = first.collider.GetComponentInParent<Character>();
                    if (c != null && c != _vp && Suits(c, shot.For) && !shot.Met.ContainsKey(c.gameObject))
                    {
                        shot.MetAt = to = from + (to - from).NormalizeOrZero() * (first.distance + 0.1f);
                        break;
                    }
                }
            }
            int n = Physics.OverlapCapsuleNonAlloc(V(from), V(to), Mathf.Max(shot.Radius, 0.05f), Near, StrikeMask, QueryTriggerInteraction.Ignore);
            Spells.Attacks.TryGetValue(shot.Attack, out Row attack);
            for (int i = 0; i < n; i++)
            {
                GameObject go = Projectile.FindHitObject(Near[i]);
                Character who = go != null ? go.GetComponent<Character>() : null;
                // (A great rock is one thing with many pieces, each mined by itself.)
                GameObject part = go != null && who == null && go.GetComponent<MineRock5>() != null ? Near[i].gameObject : go;
                bool again = go != null && shot.Met.TryGetValue(part, out float when) && !(shot.Again > 0f && shot.Now - when >= shot.Again);
                if (go == null || again || who != null && (!Suits(who, shot.For) || who != _vp && who.IsDodgeInvincible() && (shot.For & 1) != 0))
                {
                    continue;
                }
                if (who == null && (attack == null || (shot.For & 1) == 0 || go.GetComponent<IDestructible>() == null))
                {
                    continue;
                }
                shot.Met[part] = shot.Now;
                met |= who != null;
                if (!Remote && shot.By is Magic.Cast cast)
                {
                    Vector3 way = shot.Goes.LengthSquared() > 0.01f && shot.Radius < 1f ? V(shot.Goes) : (who != null ? who.GetCenterPoint() : Near[i].bounds.center) - V(shot.At);
                    Magic.Land(_vp, cast, attack, go, who, who == null || Suits(who, 1), Near[i], Closest(Near[i], V(shot.At)), way, shot.Of);
                }
            }
            return met;
        }

        /// <summary>(Unity measures only from simple shapes.)</summary>
        private static Vector3 Closest(Collider c, Vector3 to) =>
            c is BoxCollider || c is SphereCollider || c is CapsuleCollider || c is MeshCollider m && m.convex ? c.ClosestPoint(to) : c.bounds.ClosestPoint(to);

        void IStage.Swing(int id, object swing, List<(Vec3 A, Vec3 B, float Radius)> where)
        {
            if (Remote || !Spells.Attacks.TryGetValue(id, out Row attack))
            {
                return;
            }
            if (!_swings.TryGetValue(swing, out HashSet<GameObject> struck))
            {
                _swings[swing] = struck = new HashSet<GameObject> { gameObject };
            }
            foreach ((Vec3 a, Vec3 b, float radius) in where)
            {
                int n = Physics.OverlapCapsuleNonAlloc(V(a), V(b), radius, Near, StrikeMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    GameObject go = Projectile.FindHitObject(Near[i]);
                    Character who = go != null ? go.GetComponent<Character>() : null;
                    if (go == null || struck.Contains(go) || who != null && (!Suits(who, attack.Bits(0x81, 0, 3)) || who.IsDodgeInvincible()) || who == null && go.GetComponent<IDestructible>() == null)
                    {
                        continue;
                    }
                    struck.Add(go);
                    Magic.Land(_vp, Now(), attack, go, who, who == null || Suits(who, 1), Near[i], Closest(Near[i], V(a)), Near[i].bounds.center - transform.position, null);
                }
            }
        }

        // ---- the rest ----

        /// <summary>The cast that is on, for what comes of it before it is paid.</summary>
        private Magic.Cast Now()
        {
            if (_cast == null || _cast.Spell.Id != Sim.Casting)
            {
                _cast = Magic.Begin(_vp, Spells.Get(Sim.Casting), Sim.CastsWithLeft ? Left : Right);
                foreach (Catalysts.Kind k in Held().Where(k => k.Boosts(_cast.Spell)))
                {
                    _cast.Power *= 1f + k.More / 100f;
                }
                _caster.By = _cast;
            }
            return _cast;
        }

        /// <summary>What a second of casting earns at most: as Valheim's Staff of Embers does, 3 a shot and a shot each 0.79 s (its two-shot chain takes 1.583). A cheap spell earns less (Caster.Earns).</summary>
        private const float AdrenalineEach = 3f / 0.79f;

        void IStage.Pay(bool more, float seconds)
        {
            if (Remote)
            {
                return;
            }
            _cast = null;
            Magic.Cast cast = Now();
            // As much Eitr as it costs FP. (The same part again: a turn of a spell held on.)
            cast.Earns = Caster.Teaches(cast.Spell, Sim.Act.Id.C == SimPlayer.Held || _paidIn == (Sim.Act.Id, _castStart));
            _paidIn = (Sim.Act.Id, _castStart);
            _vp.UseEitr(Cost(cast.Spell, more));
            if (Sim.WearsNow())
            {
                WearCatalyst(Sim.CastsWithLeft ? Left : Right);
            }
            // (As Valheim's staffs: for the shot, whether it hits or not.)
            CombatLog.AdrenalineReason = cast.Spell.Name;
            _vp.AddAdrenaline(AdrenalineEach * seconds * Caster.Earns(cast.Spell));
        }

        /// <summary>The one worn out by the cast that is on: it lasts till that is over (Valheim puts away what is at 0 at once, and the cast would end with it).</summary>
        private ItemDrop.ItemData _wornOut;
        private const float LastBit = 0.01f;

        /// <summary>A cast takes 1 of its catalyst's durability, as a shot does of Valheim's own staffs.</summary>
        private void WearCatalyst(ItemDrop.ItemData with)
        {
            if (with == null || !with.m_shared.m_useDurability)
            {
                return;
            }
            with.m_durability -= with.m_shared.m_useDurabilityDrain * Game.m_durabilityRate;
            if (with.m_durability <= LastBit)
            {
                (with.m_durability, _wornOut) = (LastBit, with);
            }
        }

        /// <summary>The cast is over that wore it out: Valheim's rule for what is worn out.</summary>
        private void PutAwayWornOut()
        {
            if (_wornOut != null && !(Casting && !SimPlayer.IsFailedCast(Sim.Act.Id)))
            {
                _wornOut.m_durability = _wornOut.m_durability <= LastBit ? 0f : _wornOut.m_durability;
                _wornOut = null;
            }
        }

        /// <summary>The catalysts in the hands (two alike are both there: each does its part for a school's damage; what else they do counts once).</summary>
        private IEnumerable<Catalysts.Kind> Held() =>
            new[] { Sim?.Grip == Grip.TwoHandLeft ? null : Catalysts.Of(Right), Sim?.Grip == Grip.TwoHandRight ? null : Catalysts.Of(Left) }.Where(k => k != null);

        /// <summary>The Eitr a spell costs with what is held: the game's FP, more with Lusat's or Azur's staff.</summary>
        internal int Cost(Spell s, bool more = false) =>
            Mathf.RoundToInt(Held().Distinct().Where(k => s.Sorcery).Aggregate((float)(more ? s.FpMore : s.Fp), (cost, k) => cost * (1f + k.Dearer / 100f)));

        private (ActionId, int) _paidIn;
        private int _castStart;

        void IStage.Affect(int effect)
        {
            if (!Remote)
            {
                Magic.Affect(_vp, _vp, effect, Now());
            }
        }

        void IStage.Sound(int id, Vec3 at, Func<Vec3?> on) => ErSounds.PlayEffect(_vp, id, 0f, 8f, V(at), id == ShardsHum ? 3f : 1f, on == null ? (Func<Vector3?>)null : () => on() is Vec3 there ? V(there) : (Vector3?)null, true);

        /// <summary>(RumbleCamParam's strengths aren't read: how much each jolts is a guess.)</summary>
        void IStage.Shake(int id) => GameCamera.instance?.AddShake(transform.position, 25f, id <= 60 ? 0.4f : id == 65 ? 0.7f : id == 66 ? 1f : 1.4f, false);

        /// <summary>
        /// An effect that strikes by itself (an aura), round the body: Law of Causality with its shot's own strength and reach, Fire's Deadly Sin by lighting them.
        /// (The game's for that is 45 fire, 59 held longer, within 2 m; ours was asked for as it is.)
        /// </summary>
        internal void Judge(int judge, Magic.Cast cast)
        {
            if (_caster == null || cast == null)
            {
                return;
            }
            if (judge == 3020 && Spells.Judged(judge) is var (shot, a))
            {
                Magic.Around(_vp, cast, Magic.Does(a), 1, a.F32(0x84), a.U8(0x72), shot.F32(0x44), Suits, a.F32(0x10));
            }
            else if (judge == 3000 && Time.time >= _kindles)
            {
                // Valheim's burning, 60 a second at the strongest: it spends what is left of it over five seconds, so the first touch lights all five and each second after adds one.
                _kindles = Time.time + 1f;
                bool Lit(Character c) => _lit.TryGetValue(c, out float at) && Time.time - at < 1.5f;
                Magic.Around(_vp, cast, new[] { 0f, 0f, Burns, 0f, 0f }, 1, 0f, 0, KindleReach, (c, whom) => Lit(c) && Kindle(c, whom));
                Magic.Around(_vp, cast, new[] { 0f, 0f, Burns * 5f, 0f, 0f }, 1, 0f, 0, KindleReach, (c, whom) => !Lit(c) && Kindle(c, whom));
            }
        }

        private const float Burns = 60f;
        private const int Electrocharge = 2006920;
        internal const float KindleReach = 3f, ChargeReach = 2.5f, ChargeEvery = 1f;
        private float _kindles, _charges;
        private readonly Dictionary<Character, float> _lit = new Dictionary<Character, float>();

        private bool Kindle(Character c, int whom)
        {
            if (Suits(c, whom))
            {
                _lit[c] = Time.time;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Electrocharge, and held longer: the game's shots for it, one each second: their effect (Fxr.Pulse), and 45 and 59 lightning damage to all within 2.5 m
        /// of the caster, that make nobody flinch.
        /// </summary>
        internal static readonly Dictionary<int, int> Charges = new Dictionary<int, int> { { 21692000, 210692001 }, { 21692010, 210692051 } };

        private EffectPlayer _pulse;

        private void Charge(HashSet<int> lasting)
        {
            if (_pulse != null)
            {
                _pulse.At = V(transform.position);
            }
            int on = lasting.FirstOrDefault(Charges.ContainsKey);
            if (on == 0 || Time.time < _charges)
            {
                _charges = on == 0 ? Time.time + ChargeEvery : _charges;  // (its cast has the first)
                return;
            }
            _charges = Time.time + ChargeEvery;
            if (!Spells.Bullets.TryGetValue(Charges[on], out Row shot))
            {
                return;
            }
            _pulse = _caster.Play(shot.I32(4), V(transform.position), Q(transform.rotation), Electrocharge);
            if (!Remote && Magic.Auras.TryGetValue(on, out Magic.Cast cast) && Spells.Attacks.TryGetValue(shot.I32(0), out Row a))
            {
                Magic.Around(_vp, cast, Magic.Does(a), 1, a.F32(0x84), a.U8(0x72), ChargeReach, Suits);
            }
        }

        /// <summary>Rolling in a body of thorns: all who are touched on the way, each once a roll. (How hard is a guess: the game's row for it isn't known.)</summary>
        internal void Prick(Magic.Cast cast, HashSet<Character> pricked) => Magic.Around(_vp, cast, new[] { 90f, 0f, 0f, 0f, 0f }, 2, 5f, 2, 1.2f, (c, whom) => Suits(c, whom) && pricked.Add(c));

        /// <summary>How far into a roll it is, below 0: not in one.</summary>
        internal float RollFrame => Active && Sim != null && Sim.State == StateKind.Act && Sim.Act.Id.IsRollLike ? Sim.Act.F : -1f;

        /// <summary>Put on the back, not away for another.</summary>
        internal bool Sheathed(ItemDrop.ItemData item) => Hands.Sheathed(_vp, item);

        internal bool HoldsCatalyst => Active && Sim != null && (Sim.CastsRight || Sim.CastsLeft);

        /// <summary>Carian Retaliation caught a shot: three glintblades, the skill Glintblade Phalanx's, wait over the caster, each as strong as the game's own for it.</summary>
        private bool Retaliate(Magic.Cast cast)
        {
            if (cast != null && Spells.Judged(3010) is var (bullet, attack))
            {
                Show(Look.Glintblades, null, transform.position, default, (on, at) =>
                {
                    GameObject go = Projectile.FindHitObject(on);
                    Character who = go != null ? go.GetComponent<Character>() : null;
                    if (who == null || !Suits(who, 1) || who.IsDodgeInvincible())
                    {
                        return false;
                    }
                    Magic.Land(_vp, cast, attack, go, who, true, on, Closest(on, at), who.GetCenterPoint() - at, bullet);
                    return true;
                });
            }
            return true;
        }

        private readonly Queue<float> _bursts = new Queue<float>();

        /// <summary>The clouds of Darkness, anyone's: where, how wide, and until when they are to be seen.</summary>
        private static readonly List<(Vector3 At, float Wide, float Until)> Clouds = new List<(Vector3, float, float)>();
        /// <summary>The shot's three seconds and the two its cloud takes to thin out.</summary>
        internal const float CloudLasts = 5f;

        internal static bool InDarkness(Vector3 at) => Clouds.Exists(c => Time.time < c.Until && Vector3.Distance(c.At, at) <= c.Wide);

        void IStage.Born(Flying shot)
        {
            if (Caster.Overhead(shot) && shot.Index == 0)
            {
                Phalanx.End(transform);  // (a skill's: one arch at a time)
            }
            Vector3 way = Vector3.ProjectOnPlane(V(shot.Turn * Vec3.UnitZ), Vector3.up).normalized;
            switch (shot.Id)
            {
                case 10653001:
                    Clouds.RemoveAll(c => Time.time >= c.Until);
                    Clouds.Add((V(shot.At), shot.Of.F32(0x48), Time.time + CloudLasts));
                    break;
                // Glintstone Arc's own line of light is lost against Valheim's day: the crescent of the skills' in it.
                case 10407000:
                    SkillFx.SpellArc(V(shot.At), V(shot.Turn * Vec3.UnitZ), 15f, 0.2f * 3f + 0.65f);
                    break;
                // The magma that Magma Shot, Gelmir's Fury and Roiling Magma leave.
                case 10480004: case 10480054: case 10481010: case 10482007: case 10482057:
                    SkillFx.Magma(Combat.GroundAt(V(shot.At) + Vector3.up), shot.Of.F32(0x48) * 1.1f, shot.Life);
                    break;
                // The first of the bounds that Beast Claw's five and Gurranq's ten go on by.
                case 10682000: case 10682050:
                    SkillFx.SpellClaw(V(shot.At), way, (shot.Index - (shot.Count - 1) / 2f) * 6f, shot.Id == 10682050 ? 1.2f : 1f, shot.Id == 10682050 ? 10f : 6.5f);
                    break;
                case 10683000: case 10683050:
                    SkillFx.SpellClaw(V(shot.At), way, 0f, 0.8f, 4.5f);
                    break;
                // Valheim's own fireball blast (without its sound, Elden Ring's is heard): Giantsflame Take Thee's, the Flame of the Fell God's end, and Messmer's Orb's last.
                case 10610001: case 10610051: case 10611005: case 210782001: case 210782051:
                    SkillFx.Copy("fx_fireball_staff_explosion", V(shot.At), false, null, "sfx");
                    break;
                // Blasts too small, or harmless by themselves, for Burst: where a Lightning Spear struck; Noble Presence's; Black Flame Ritual's pillars; Bloodboon's pools; the bolt of Florissax on the caster.
                case 10690001: case 10690054: case 210690007: case 210690060:
                    if (Room())
                    {
                        SkillFx.SpellStrikes(SkillFx.SpellKind.Lightning, V(shot.At));
                    }
                    break;
                case 10652001:
                    SpellStatus.Lay(Combat.GroundAt(V(shot.At) + Vector3.up), shot.Life + 1.5f);
                    break;
                case 10624000: case 10624050:
                    SkillFx.SpellBursts(SkillFx.SpellKind.BlackFlame, V(shot.At), shot.Id == 10624050 ? 3f : 2f);
                    break;
                case 10625002: case 10625052:
                    SkillFx.SpellStrikes(SkillFx.SpellKind.BlackFlame, V(shot.At));
                    break;
                case 10631002:
                    SkillFx.SpellStrikes(SkillFx.SpellKind.Blood, V(shot.At));
                    break;
                case 210691001:
                    SkillFx.SpellBursts(SkillFx.SpellKind.RedLightning, V(shot.At), 2f);
                    break;
            }
        }

        /// <summary>Whether one more may burst: at most five in half a second, a rain of them is Elden Ring's effects' to show.</summary>
        private bool Room()
        {
            while (_bursts.Count > 0 && Time.time - _bursts.Peek() > 0.5f)
            {
                _bursts.Dequeue();
            }
            if (_bursts.Count >= 5)
            {
                return false;
            }
            _bursts.Enqueue(Time.time);
            return true;
        }

        /// <summary>
        /// Whose own flames are all there is to see: O, Flame!; Catch Flame; Flame Sling; Flame, Fall Upon Them; Whirl, O Flame!; Giantsflame Take Thee; Burn, O Flame! (the spheres round its pillars were all one saw, and what lagged); Rykard's Rancor; and Death Lightning's own bolts.
        /// </summary>
        private static readonly HashSet<int> Unadorned = new HashSet<int> { 6001, 6000, 6010, 6020, 6030, 6100, 6120, 4830, 5040 };
        private const int Regression = 6730;

        /// <summary>
        /// Whose blasts are Valheim's explosion and Elden Ring's own effect: Roiling Magma. And those whose blasts have no sphere of light round them: Cannon and Gavel of
        /// Haima, Great Oracular Bubble, Briars of Sin, Mass and Vortex of Putrescence, Explosive Ghostflame, Rellana's Twin Moons, Gravitational Missile, Fire's Deadly Sin,
        /// Bloodflame Talons, Shatter Earth, Loretta's Greatbow and Mastery. (Nor has any of madness: SkillFx.)
        /// </summary>
        private static readonly HashSet<int> Explodes = new HashSet<int> { 4820 };
        private static readonly HashSet<int> NoSphere = new HashSet<int> { 4080, 4120, 5110, 4900, 2006200, 2006210, 5010, 2004320, 2004710, 7900, 6300, 4100, 4380, 4381 };
        /// <summary>Messmer's Orb coming down: its great explosion follows.</summary>
        private static bool Lands(int shot) => shot == 210782000 || shot == 210782050;

        void IStage.Burst(Flying shot, float radius)
        {
            float lasts = shot.Of.F32(0x10);
            if (Caster.GoesOn(shot.Id))
            {
                return;
            }
            lasts += Spells.Bullets.TryGetValue(shot.Of.I32(0x68), out Row second) && Caster.GoesOn(shot.Of.I32(0x68)) ? second.F32(0x10) : 0f;
            if (radius > 0f && lasts > 1.2f && shot.Spell != 7090)  // (Greyoll's Roar is one roar)
            {
                // Poison Mist, Freezing Mist, Night Maiden's Mist (hardly seen by itself in Valheim's light); the other clouds are Elden Ring's alone.
                if (shot.Spell == 7220 || shot.Spell == 4420 || shot.Spell == 6500)
                {
                    SkillFx.SpellMist(shot.Spell == 7220, V(shot.At), lasts, shot.Spell == 6500 ? new Color(0.36f, 0.38f, 0.5f, 1f) : (Color?)null, Mathf.Max(1f, radius / 2.8f));
                }
                return;
            }
            int[] does = Spells.Attacks.TryGetValue(shot.Attack, out Row a) ? new int[] { a.U16(0x50), a.U16(0x52), a.U16(0x54), a.U16(0x56), a.U16(0x188) } : null;
            if (does == null || does.Max() == 0 || (shot.For & 1) == 0 || Unadorned.Contains(shot.Spell) || !Room())
            {
                return;
            }
            if (radius > 0f && Explodes.Contains(shot.Spell))
            {
                SkillFx.Copy("fx_fireball_staff_explosion", V(shot.At), false, null, "sfx");
                return;
            }
            SkillFx.SpellKind burst = SkillFx.KindOf(shot.Spell, Array.IndexOf(does, does.Max()));
            if (radius > 0f)
            {
                SkillFx.SpellBursts(burst, V(shot.At), radius, NoSphere.Contains(shot.Spell) || Lands(shot.Id) ? 0f : 1f);
            }
            else
            {
                SkillFx.SpellStrikes(burst, V(shot.At));
            }
        }

        private bool CanCast(int spell, bool left, bool more)
        {
            Spell s = Spells.Get(spell);
            Catalysts.Kind with = Catalysts.Of(left ? Left : Right);
            if (s == null || with == null || !with.Casts(s) || _vp.GetEitr() < Cost(s, more))
            {
                return false;
            }
            // (Worn out by the cast before, it does no other; that one goes on as long as it is held.)
            if (!more && (left ? Left : Right) is ItemDrop.ItemData item && item.m_shared.m_useDurability && item.m_durability <= LastBit)
            {
                return false;
            }
            // Those for a weapon buff the right hand's, so are cast with the left one's catalyst; those for a shield the other way round.
            return !s.Enchants || (s.Bit(0x31, 3) ? !left && Left?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield : left && Right != null && Catalysts.Of(Right) == null && Sim.Grip == Grip.OneHand);
        }

        // ---- the spell picked ----

        private const string SpellMark = "eldenheim.spell", SpellsMark = "eldenheim.spells";
        /// <summary>What a character starts with, an Astrologer's and a Prophet's: Glintstone Pebble, Glintstone Arc, Catch Flame, Urgent Heal.</summary>
        private const string FirstSpells = "4000,4070,6000,6420";
        private Spell[] _equipped, _equippedOf;
        private int _equippedIn, _equippedKnown, _picked;
        private float _switchHeld, _switchNext;

        /// <summary>The spells the character carries, in the order gone through (kept with the character).</summary>
        internal Spell[] Equipped
        {
            get
            {
                int room = Settings.MemorySlots.Value, known = Catalysts.Known(_vp);
                if (_equipped == null || _equippedOf != Spells.Ordered || _equippedIn != room || _equippedKnown != known)
                {
                    _equippedOf = Spells.Ordered;
                    _equippedIn = room;
                    _equippedKnown = known;
                    // (Those of a locked school wait in the list.)
                    _equipped = Spells.Carried(string.Join(",", Kept.Where(id => !Locked(id))), room);
                }
                return _equipped;
            }
        }

        private string[] Kept => (_vp.m_customData.TryGetValue(SpellsMark, out string kept) ? kept : FirstSpells).Split(',');

        private bool Locked(string id) => int.TryParse(id, out int n) && Spells.Get(n) is Spell s && Catalysts.Locked(s, _vp);

        private int SlotsUsed => Equipped.Sum(s => s.Slots);

        internal string SlotsSay => Settings.MemorySlots.Value < 0 ? $"{SlotsUsed} used" : $"{SlotsUsed} of {Settings.MemorySlots.Value} used";

        /// <summary>Takes a spell up, last in the order, or puts it away again. False: no room for it.</summary>
        internal bool Equip(Spell spell)
        {
            bool had = Equipped.Contains(spell);
            if (!had && Catalysts.Locked(spell, _vp))
            {
                return false;
            }
            if (!had && Settings.MemorySlots.Value >= 0 && SlotsUsed + spell.Slots > Settings.MemorySlots.Value)
            {
                return false;
            }
            Carry(had ? _equipped.Where(s => s != spell) : _equipped.Concat(new[] { spell }));
            return true;
        }

        /// <summary>Puts a spell at this place in the order (0: the first), taken up if it isn't carried. False: no room for it.</summary>
        internal bool Place(Spell spell, int at)
        {
            if (!Equipped.Contains(spell) && !Equip(spell))
            {
                return false;
            }
            List<Spell> order = _equipped.Where(s => s != spell).ToList();
            order.Insert(at, spell);
            Carry(order);
            return true;
        }

        private void Carry(IEnumerable<Spell> order)
        {
            _equipped = order.ToArray();
            _vp.m_customData[SpellsMark] = string.Join(",", _equipped.Select(s => s.Id.ToString()).Concat(Kept.Where(Locked)));
        }

        /// <summary>The spell the character had picked when it was last played.</summary>
        private void RecallPick()
        {
            if (_picked == 0 && _vp.m_customData.TryGetValue(SpellMark, out string was))
            {
                int.TryParse(was, out _picked);
            }
        }

        /// <summary>Before the tick's input: which hands cast, and what.</summary>
        private void ReadySpells(bool input)
        {
            Sim.CastsRight = Catalysts.Of(Right) != null;
            Sim.CastsLeft = Catalysts.Of(Left) != null;
            Sim.CastPace = Held().Distinct().Aggregate(1f, (pace, k) => pace * (1f + k.Quicker / 100f));
            _bindings.Catalyst = Sim.CastsRight || Sim.CastsLeft;
            Spell[] order = Equipped;
            if (order.Length == 0 || !_bindings.Catalyst)
            {
                Sim.Spell = Sim.FirstSpell = 0;
                return;
            }
            RecallPick();
            int at = Mathf.Max(0, Array.FindIndex(order, s => s.Id == _picked));
            int to = at, way = _bindings.SpellWay(input, out bool first, out bool pressed);
            if (first)
            {
                to = 0;
            }
            else if (way == 0)
            {
                _switchHeld = 0f;
            }
            else
            {
                // At once, then on and on while it is held.
                _switchHeld += Time.deltaTime;
                if (pressed || _switchHeld > 0.4f && Time.time >= _switchNext)
                {
                    to = (at + way + order.Length) % order.Length;
                    _switchNext = Time.time + 0.08f;
                }
            }
            if (order[to].Id != _picked)
            {
                _picked = order[to].Id;
                _vp.m_customData[SpellMark] = _picked.ToString();
            }
            Sim.Spell = _picked;
            Sim.FirstSpell = order[0].Id;
        }

        // ---- its place on the screen ----

        private static TMPro.TMP_Text _spellLabel;
        // The one before, the one after, and over them the one picked.
        private static UnityEngine.UI.Image[] _spellIcons;
        private static (int Id, int Cost) _spellShown;
        private static readonly Dictionary<int, Sprite> Pictures = new Dictionary<int, Sprite>();

        /// <summary>The spell's picture from the game's files (kept).</summary>
        internal static Sprite Picture(int spell)
        {
            if (!Pictures.TryGetValue(spell, out Sprite s) || s == null)
            {
                Pictures[spell] = s = SkillWheel.Load(Path.Combine(GameData.Dir, "spells", "icons", spell + ".png"));
            }
            return s;
        }

        private void HideSpellHud()
        {
            if (Local == this && _spellLabel != null)
            {
                _spellLabel.gameObject.SetActive(false);
                Array.ForEach(_spellIcons, i => i.gameObject.SetActive(false));
            }
        }

        /// <summary>The spell picked: its picture (grey if it can't be cast now) between the ones either side of it, its name and cost, halfway up the screen's left edge.</summary>
        private void SpellHud()
        {
            Hud hud = Hud.instance;
            Spell spell = Spells.Get(Sim.Spell);
            if (hud == null || hud.m_healthPanel == null || _skillLabel == null || spell == null || Hud.IsUserHidden() || Hud.InRadial())
            {
                HideSpellHud();
                return;
            }
            if (_spellLabel == null)
            {
                foreach (Transform old in hud.m_gpRoot.parent)
                {
                    if (old.name == "EldenheimSpellName" || old.name == "EldenheimSpellIcon")
                    {
                        Destroy(old.gameObject);
                    }
                }
                // (As the skill's, made just before.)
                _spellLabel = Instantiate(_skillLabel.gameObject, _skillLabel.transform.parent, false).GetComponent<TMPro.TMP_Text>();
                _spellLabel.name = "EldenheimSpellName";
                _spellIcons = new UnityEngine.UI.Image[3];
                for (int i = 0; i < 3; i++)
                {
                    _spellIcons[i] = Instantiate(_skillIcon.gameObject, _skillIcon.transform.parent, false).GetComponent<UnityEngine.UI.Image>();
                    _spellIcons[i].name = "EldenheimSpellIcon";
                }
                _spellShown = default;
            }
            if (_spellShown != (spell.Id, Cost(spell)))
            {
                _spellShown = (spell.Id, Cost(spell));
                _spellLabel.text = $"{spell.Name}  <color=#8fb4ff>{_spellShown.Cost}</color>";
            }
            bool can = Sim.CastsRight && CanCast(spell.Id, false, false) || Sim.CastsLeft && CanCast(spell.Id, true, false);
            _spellLabel.color = can ? Color.white : new Color(0.65f, 0.65f, 0.65f);
            _spellLabel.gameObject.SetActive(true);
            Spell[] order = Equipped;
            int at = Array.IndexOf(order, spell);
            // (With two, the other one is shown once, as the next.)
            Spell[] shown = { order.Length > 2 && at >= 0 ? order[(at + order.Length - 1) % order.Length] : null, order.Length > 1 && at >= 0 ? order[(at + 1) % order.Length] : null, spell };
            const float Tall = 5.1f, Beside = 3.7f, Out = 2.6f, Edge = 0.8f;
            float size = _spellLabel.fontSize * _spellLabel.transform.lossyScale.y;
            // At the screen's left edge, halfway up it.
            ((RectTransform)_spellLabel.canvas.rootCanvas.transform).GetWorldCorners(HudCorners);
            Vector3 corner = (HudCorners[0] + HudCorners[1]) * 0.5f + Vector3.right * size * Edge;
            float[] left = { 0f, Out + Tall - Beside + Out, Out };
            for (int i = 0; i < 3; i++)
            {
                UnityEngine.UI.Image icon = _spellIcons[i];
                icon.sprite = shown[i] != null ? Picture(shown[i].Id) : null;
                icon.gameObject.SetActive(icon.sprite != null);
                icon.color = i < 2 ? new Color(0.6f, 0.6f, 0.6f, 0.85f) : can ? Color.white : new Color(0.35f, 0.35f, 0.35f, 0.85f);
                ((RectTransform)icon.transform).sizeDelta = Vector2.one * _spellLabel.fontSize * (i < 2 ? Beside : Tall);
                icon.transform.position = corner + Vector3.right * size * left[i];
            }
            _spellLabel.transform.position = corner + Vector3.right * size * (2f * Out + Tall + 0.3f);
        }
    }
}
