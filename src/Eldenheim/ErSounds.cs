using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Eldenheim
{
    /// <summary>
    /// The Elden Ring sounds Eldenheim plays: the guard counter's own, and
    /// the guard break's (the break clip's frame-0 event, baked with the rest).
    /// Everything else (swings, steps, rolls) is Valheim's. Reads the
    /// sandbox's baked sound table (player_sounds.bin, ERSD v2, from
    /// tools/bake_sounds.py) and its recordings (sounds/*.ogg), and plays only
    /// the recordings no other action family uses. Ported from the earlier
    /// Krom port's ErSounds.
    /// </summary>
    internal sealed class ErSounds : MonoBehaviour
    {
        private sealed class Recording
        {
            public int Media;
            public float Db, DbFrom, DbTo, Cents, CentsFrom, CentsTo;
            public bool Loops;
        }

        private abstract class Tree
        {
            public abstract IEnumerable<Recording> Pick();
            public abstract IEnumerable<int> All();
        }

        private sealed class Leaf : Tree
        {
            public Recording Sound;
            public override IEnumerable<Recording> Pick() { yield return Sound; }
            public override IEnumerable<int> All() { yield return Sound.Media; }
        }

        private sealed class Choice : Tree
        {
            public Tree[] Children;
            public bool Random;

            public override IEnumerable<Recording> Pick()
            {
                if (Children.Length == 0)
                {
                    yield break;
                }
                IEnumerable<Tree> picked = Random ? new[] { Children[UnityEngine.Random.Range(0, Children.Length)] } : (IEnumerable<Tree>)Children;
                foreach (Tree child in picked)
                {
                    foreach (Recording sound in child.Pick())
                    {
                        yield return sound;
                    }
                }
            }

            public override IEnumerable<int> All()
            {
                foreach (Tree child in Children)
                {
                    foreach (int media in child.All())
                    {
                        yield return media;
                    }
                }
            }
        }

        private static Tree[] _trees;
        private static readonly Dictionary<string, List<(float At, int Tree, float Until)>> Clips = new Dictionary<string, List<(float, int, float)>>();
        private static readonly Dictionary<int, HashSet<string>> Families = new Dictionary<int, HashSet<string>>();
        private static readonly Dictionary<string, AudioClip> Loaded = new Dictionary<string, AudioClip>();
        private static readonly HashSet<string> Pending = new HashSet<string>();
        // a000_019500 (and the other shields' breaks) play Play_c999999985 on
        // frame 0: this one recording, at -2 dB. The other reactions don't.
        private const string GuardBreakFile = "599687853.ogg";
        private const float GuardBreakGain = 0.79f;
        // Being parried (a000_005800) plays Play_c999999991 on frame 0: the parry's ring, at 0 dB.
        private const string ParryFile = "842851583.ogg";
        private static bool _tried;

        // (Volume: a share, its setting's when queued.)
        private readonly List<(float At, int Tree, float Volume, float Keep, System.Func<bool> Over)> _due = new List<(float, int, float, float, System.Func<bool>)>();
        // A skill's effect sounds, due at their times: (when, tree, seconds kept, where; null: on the body).
        private readonly List<(float At, int Tree, float Keep, Vector3? Where, float Gain, System.Func<Vector3?> On)> _effects = new List<(float, int, float, Vector3?, float, System.Func<Vector3?>)>();

        /// <summary>
        /// One of a skill's effect sounds (tools: bake_sounds.EFFECT_SOUNDS, clip "s<id>"), after a delay,
        /// cut with a fade after keep seconds (several are long loops the game stops with their effect).
        /// At a point, or on the body. Every client plays its own. One marked as a loop (a spell's), or a long one, goes on until `on` says null, there.
        /// </summary>
        public static void PlayEffect(Character who, int id, float delay = 0f, float keep = 3f, Vector3? at = null, float gain = 1f, System.Func<Vector3?> on = null)
        {
            // A negative id is a character sound (bake_sounds.EFFECT_CHARACTER_SOUNDS, clip "c<id>").
            if (who == null || !Load() || !Clips.TryGetValue(id >= 0 ? "s" + id : "c" + -id, out var events))
            {
                return;
            }
            ErSounds s = who.GetComponent<ErSounds>() ?? who.gameObject.AddComponent<ErSounds>();
            foreach ((float t, int tree, _) in events)
            {
                if (tree >= 0 && tree < _trees.Length)
                {
                    s._effects.Add((Time.time + delay + t, tree, keep, at, gain, on));
                    foreach (int media in _trees[tree].All())
                    {
                        s.Clip(media + ".ogg");
                    }
                }
            }
        }

        /// <summary>Plays the sounds only this clip's action family has (the guard counter's), as if the clip began <paramref name="late"/> seconds ago.</summary>
        public static void PlaySignature(Character who, string clip, float late = 0f)
        {
            if (!Settings.GuardCounterSound.Value || who == null || !Load() || !Clips.TryGetValue(clip, out var events))
            {
                return;
            }
            ErSounds s = who.GetComponent<ErSounds>() ?? who.gameObject.AddComponent<ErSounds>();
            int queued = 0;
            foreach ((float at, int tree, _) in events)
            {
                if (Own(tree, clip))
                {
                    s._due.Add((Time.time + at - late, tree, Settings.GuardCounterVolume.Value / 100f, float.MaxValue, null));
                    queued++;
                    foreach (int media in _trees[tree].All())
                    {
                        s.Clip(media + ".ogg");
                    }
                }
            }
            if (Settings.EventLog.Value)
            {
                Plugin.Report($"sound: {clip}: {queued} of {events.Count} sounds are its own");
            }
        }

        /// <summary>Seconds a bow skill's sound is kept, then faded: Igon's and Radahn's winds are 7 s, loops the game stops with their effects.</summary>
        private const float LongestShotSound = 2.5f;

        /// <summary>
        /// Plays every sound of a clip up to a frame (tools/pick_sounds.py ships them: ALL_SOUNDS), from now as
        /// the clip's start: the Stamp's stomp and brace, a607_040000. With a frame it is played from, only those due since
        /// (called as the clip goes on: a bow skill's shot, which may be broken off). Any it can play start loading.
        /// A spell's: `now`, the clip's frame (below 0: over); `on`, it goes on from another part of the same cast.
        /// </summary>
        public static void PlayAll(Character who, string clip, float toFrame = float.MaxValue, float? since = null, float gain = 1f, float keep = LongestShotSound, System.Func<float> now = null, bool on = false)
        {
            if (who == null || !Load() || !Clips.TryGetValue(clip, out var events))
            {
                return;
            }
            ErSounds s = who.GetComponent<ErSounds>() ?? who.gameObject.AddComponent<ErSounds>();
            if (since < 0f && !on)
            {
                s._sung.Clear();
            }
            foreach ((float at, int tree, float until) in events)
            {
                if (tree >= 0 && tree < _trees.Length)
                {
                    System.Func<bool> over = now == null ? (System.Func<bool>)null : () => now() is float frame && (frame < 0f || frame / 30f > until);
                    if (over != null && at <= 0f && since < 0f && s._sung.TryGetValue(tree, out Sung was))
                    {
                        // The parts of one cast each start what sounds through all of them: Crucible Breath's was heard twice. It goes on for as long as this part says.
                        was.Over = over;
                        continue;
                    }
                    if (at * 30f <= toFrame && (since == null || at * 30f > since))
                    {
                        System.Func<bool> ends = null;
                        if (over != null)
                        {
                            Sung sung = s._sung[tree] = new Sung { Over = over };
                            ends = () => sung.Over();
                        }
                        s._due.Add((Time.time + (since == null ? at : 0f), tree, gain * Settings.SkillVolume.Value / 100f, since == null ? float.MaxValue : keep, ends));
                        Plugin.Trace($"skill sound: {clip} at {at * 30f:0}, {_trees[tree].All().Count(m => Loaded.ContainsKey(m + ".ogg"))} of {_trees[tree].All().Count()} recordings loaded");
                    }
                    foreach (int media in _trees[tree].All())
                    {
                        s.Clip(media + ".ogg");
                    }
                }
            }
        }

        /// <summary>What the parts of the cast that is on have started, by the sound: until when it goes on may change.</summary>
        private sealed class Sung
        {
            public System.Func<bool> Over;
        }

        private readonly Dictionary<int, Sung> _sung = new Dictionary<int, Sung>();
        private static bool _preloading;

        /// <summary>
        /// Loads every recording (the folder has only those Eldenheim plays), so the first of each isn't silent.
        /// A few at a time, not all asked for in one frame.
        /// </summary>
        public static void Preload()
        {
            if (_preloading || Application.isBatchMode)
            {
                return;
            }
            _preloading = true;
            Load(); // (the table too: read at the first sound, it was a hitch)
            // (Several at a time, from the main menu on: one after another, from the first staff in the hand, the spells' four hundred went on for minutes into the game.)
            string[] all = new[] { "sounds", Path.Combine("spells", "sounds") }.Select(f => Path.Combine(GameData.Dir, f)).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.ogg")).ToArray();
            for (int i = 0; i < Lanes; i++)
            {
                int lane = i;
                Plugin.Instance.StartCoroutine(LoadAll(all.Where((_, n) => n % Lanes == lane)));
            }
        }

        private const int Lanes = 4;
        /// <summary>How many recordings are in memory.</summary>
        internal static int Ready => Loaded.Count;

        private static IEnumerator LoadAll(IEnumerable<string> paths)
        {
            foreach (string path in paths)
            {
                string file = Path.GetFileName(path);
                if (Pending.Add(file))
                {
                    yield return Fetch(file, path);
                }
            }
        }

        /// <summary>Elden Ring's guard-break sound, at GuardBreakVolumePercent.</summary>
        public static void PlayGuardBreak(Character who)
        {
            if (who == null || Settings.GuardBreakVolume.Value <= 0)
            {
                return;
            }
            ErSounds s = who.GetComponent<ErSounds>() ?? who.gameObject.AddComponent<ErSounds>();
            AudioClip clip = s.Clip(GuardBreakFile);
            if (clip != null)
            {
                s.Emit(clip, Settings.GuardBreakVolume.Value / 100f * GuardBreakGain, 1f);
            }
        }

        /// <summary>Elden Ring's parry sound, in place of Valheim's (ParrySound).</summary>
        public static void PlayParry(Character who)
        {
            if (who == null)
            {
                return;
            }
            ErSounds s = who.GetComponent<ErSounds>() ?? who.gameObject.AddComponent<ErSounds>();
            AudioClip clip = s.Clip(ParryFile);
            if (clip != null)
            {
                s.Emit(clip, Settings.ParryVolume.Value / 100f, 1f);
            }
        }

        private void Update()
        {
            for (int i = _due.Count - 1; i >= 0; i--)
            {
                if (_due[i].At > Time.time)
                {
                    continue;
                }
                var due = _due[i];
                _due.RemoveAt(i);
                foreach (Recording sound in _trees[due.Tree].Pick())
                {
                    Play(sound, due.Volume, due.Keep, due.Over);
                }
            }
            for (int i = _effects.Count - 1; i >= 0; i--)
            {
                if (_effects[i].At > Time.time)
                {
                    continue;
                }
                var e = _effects[i];
                _effects.RemoveAt(i);
                foreach (Recording sound in _trees[e.Tree].Pick())
                {
                    AudioClip clip = Clip(sound.Media + ".ogg");
                    if (clip != null && (sound.Loops && e.On != null || !Twice(sound.Media, e.Where ?? transform.position)))
                    {
                        AudioSource source = Emit(clip, Mathf.Pow(10f, Level(sound.Db, sound.DbFrom, sound.DbTo) / 20f) * e.Gain * Settings.SkillVolume.Value / 100f,
                            Mathf.Pow(2f, Level(sound.Cents, sound.CentsFrom, sound.CentsTo) / 1200f), e.Where, sound, e.On);
                        if (source != null && (e.On == null || !Held(sound, clip)))
                        {
                            source.gameObject.AddComponent<FadeOut>().Begin(source, Mathf.Min(e.Keep, clip.length / Mathf.Max(0.05f, source.pitch)));
                        }
                    }
                }
            }
        }

        /// <summary>Whether every recording the sound can play belongs to this clip's family alone (the id's last three digits).</summary>
        private static bool Own(int tree, string clip)
        {
            if (tree < 0 || tree >= _trees.Length)
            {
                return false;
            }
            string family = clip.Substring(clip.Length - 3);
            foreach (int media in _trees[tree].All())
            {
                if (!Families.TryGetValue(media, out HashSet<string> used) || used.Count != 1 || !used.Contains(family))
                {
                    return false;
                }
            }
            return true;
        }

        private static readonly List<(int Media, Vector3 At, float When)> Heard = new List<(int, Vector3, float)>();

        /// <summary>
        /// Whether this recording has only just begun near there: two of a kind at once are no other sound, only a louder one (a bubble's burst was
        /// its shot's and its effect's, a volley of crystals thirteen times the same crack).
        /// </summary>
        private static bool Twice(int media, Vector3 at)
        {
            Heard.RemoveAll(h => Time.time - h.When > 0.08f);
            if (Heard.Exists(h => h.Media == media && Vector3.Distance(h.At, at) < 8f))
            {
                return true;
            }
            Heard.Add((media, at, Time.time));
            return false;
        }

        private void Play(Recording sound, float volume, float keep = float.MaxValue, System.Func<bool> over = null)
        {
            AudioClip clip = Clip(sound.Media + ".ogg");
            if (clip != null)
            {
                AudioSource source = Emit(clip, Mathf.Pow(10f, Level(sound.Db, sound.DbFrom, sound.DbTo) / 20f) * volume,
                    Mathf.Pow(2f, Level(sound.Cents, sound.CentsFrom, sound.CentsTo) / 1200f), null, sound, over == null ? (System.Func<Vector3?>)null : () => over() || this == null ? (Vector3?)null : transform.position + Vector3.up * 1.2f);
                if (source != null && clip.length > keep && (over == null || !Held(sound, clip)))
                {
                    source.gameObject.AddComponent<FadeOut>().Begin(source, keep);
                }
            }
        }

        /// <summary>Null: one that sounds already goes on for this too.</summary>
        private AudioSource Emit(AudioClip clip, float volume, float pitch, Vector3? at = null, Recording sound = null, System.Func<Vector3?> on = null)
        {
            Vector3 place = at ?? transform.position + Vector3.up * 1.2f;
            bool held = on != null && Held(sound, clip);
            if (held && sound.Loops && Loop.Joins(sound.Media, Mathf.Clamp01(volume), place, on))
            {
                return null;
            }
            var host = new GameObject("eldenheim-sound");
            host.transform.position = place;
            AudioSource source = host.AddComponent<AudioSource>();
            Place(source, clip);
            source.volume = Mathf.Clamp01(volume);
            source.pitch = pitch;
            source.Play();
            if (!held)
            {
                Destroy(host, clip.length / Mathf.Max(0.05f, source.pitch) + 0.2f);
            }
            else
            {
                host.AddComponent<Loop>().Begin(source, sound, on);
            }
            return source;
        }

        private static void Place(AudioSource source, AudioClip clip)
        {
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 40f;
            // ER's recordings carry their own room; Valheim's reverb zones on top made them echo.
            source.bypassReverbZones = true;
            source.reverbZoneMix = 0f;
            source.outputAudioMixerGroup = SfxGroup();
        }

        /// <summary>A recording longer than this (the holy chimes' 8 s, the lightning's 7) also stops with what it belongs to; the shorter ring out.</summary>
        private const float Long = 4.5f;

        /// <summary>Whether this one stops with what it belongs to.</summary>
        private static bool Held(Recording sound, AudioClip clip) => sound.Loops || clip.length > Long;

        /// <summary>
        /// Goes on until all it belongs to is over, heard from where that is, then fades. One recording near one place is one sound, as loud as the loudest that asks for
        /// it: three fires at once, or a spell's hand and its shot, were the same roar two and three times over.
        /// </summary>
        private sealed class Loop : MonoBehaviour
        {
            private sealed class Claim
            {
                public System.Func<Vector3?> On;
                public float Volume, Since;
                public int Frames;
            }

            private static readonly List<Loop> All = new List<Loop>();
            private const float Most = 180f, Near = 8f;

            private readonly List<Claim> _claims = new List<Claim>();
            private AudioSource[] _voices;
            private int _media, _voice;
            private bool _loops;
            private float _till, _volume, _pitch, _fades, _next, _least, _mix = 1f;

            /// <summary>One that is on already near there takes this up; false: none.</summary>
            public static bool Joins(int media, float volume, Vector3 at, System.Func<Vector3?> on)
            {
                All.RemoveAll(l => l == null);
                Loop same = All.Find(l => l._loops && l._media == media && l._claims.Count > 0 && Vector3.Distance(l.transform.position, at) < Near);
                same?._claims.Add(new Claim { On = on, Volume = volume });
                return same != null;
            }

            public void Begin(AudioSource source, Recording sound, System.Func<Vector3?> on)
            {
                (_voices, _media, _loops, _volume, _pitch, _till) = (new[] { source, null }, sound.Media, sound.Loops, source.volume, source.pitch, Time.time + Most);
                _fades = _loops ? 0.35f : 1.5f;
                _least = Time.time + (_loops ? 0f : 1.5f);  // (what is said to last a moment only still begins)
                _claims.Add(new Claim { On = on, Volume = source.volume });
                source.loop = _loops;
                _next = Time.time + 0.6f * source.clip.length / Mathf.Max(0.05f, _pitch);
                All.Add(this);
            }

            private void Update()
            {
                // (Over for a moment only, between a spell's wind-up and its cast, isn't over; nor is it by one slow frame.)
                float most = 0f;
                for (int i = _claims.Count - 1; i >= 0; i--)
                {
                    Claim c = _claims[i];
                    Vector3? at = c.On();
                    (c.Since, c.Frames) = at == null ? (c.Since + Time.deltaTime, c.Frames + 1) : (0f, 0);
                    if (c.Since > 0.1f && c.Frames > 2 && Time.time > _least || Time.time > _till)
                    {
                        _claims.RemoveAt(i);
                    }
                    else if (c.Volume > most)
                    {
                        most = c.Volume;
                        transform.position = at ?? transform.position;
                    }
                }
                _volume = _claims.Count > 0 ? Mathf.MoveTowards(_volume, most, Time.deltaTime / 0.35f) : _volume - _start * Time.deltaTime / _fades;
                _start = _claims.Count > 0 ? _volume : _start;
                if (_volume <= 0f || !_loops && !_voices[0].isPlaying)
                {
                    Destroy(gameObject);
                    return;
                }
                Vary();
                _voices[_voice].volume = _volume * Mathf.Sin(_mix * Mathf.PI / 2f);
                if (_voices[1 - _voice] != null)
                {
                    _voices[1 - _voice].volume = _volume * Mathf.Cos(_mix * Mathf.PI / 2f);
                }
            }

            private float _start;

            /// <summary>Never the same stretch twice running: from one to another of it, each its own length and a little higher or lower. (Two seconds of fire over and over are heard as that.)</summary>
            private void Vary()
            {
                AudioClip clip = _voices[0].clip;
                if (!_loops || clip.length < 1.5f)
                {
                    return;
                }
                _mix = Mathf.Min(1f, _mix + Time.deltaTime * _pitch / (0.15f * clip.length));
                if (Time.time < _next)
                {
                    return;
                }
                _voice = 1 - _voice;
                _mix = 0f;
                if (_voices[_voice] == null)
                {
                    _voices[_voice] = gameObject.AddComponent<AudioSource>();
                    Place(_voices[_voice], clip);
                }
                AudioSource voice = _voices[_voice];
                voice.loop = true;
                voice.volume = 0f;
                voice.pitch = _pitch * Random.Range(0.96f, 1.04f);
                voice.time = Random.Range(0f, 0.35f) * clip.length;
                voice.Play();
                _next = Time.time + Random.Range(0.3f, 0.45f) * clip.length / Mathf.Max(0.05f, _pitch);
            }
        }

        private static UnityEngine.Audio.AudioMixerGroup _sfx;

        /// <summary>Valheim's sound-effects mixer group, so the game's SFX volume applies.</summary>
        private static UnityEngine.Audio.AudioMixerGroup SfxGroup()
        {
            if (_sfx == null && AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                var groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                _sfx = groups.Length > 0 ? groups[0] : null;
            }
            return _sfx;
        }

        private static float Level(float value, float from, float to) => from == to ? value : value + Random.Range(from, to);

        /// <summary>The recording, or null while it loads (Unity decodes Vorbis only through a web request).</summary>
        private AudioClip Clip(string file)
        {
            if (Loaded.TryGetValue(file, out AudioClip c))
            {
                return c;
            }
            if (GameData.Dir == null)
            {
                return null;  // another player's parry, heard without the data
            }
            string path = Path.Combine(GameData.Dir, "sounds", file);
            if (!File.Exists(path))
            {
                path = Path.Combine(GameData.Dir, "spells", "sounds", file);
            }
            if (Pending.Add(file) && File.Exists(path))
            {
                // (Not on the player: gone before it has loaded, the recording was never asked for again and stayed silent.)
                Plugin.Instance.StartCoroutine(Fetch(file, path));
            }
            return null;
        }

        private static IEnumerator Fetch(string file, string path)
        {
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(path).AbsoluteUri, AudioType.OGGVORBIS))
            {
                // (Those of the spells stay packed in memory: unpacked they are some 200 MB.)
                ((DownloadHandlerAudioClip)request.downloadHandler).compressed = path.Contains("spells");
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null)
                    {
                        Loaded[file] = clip;
                    }
                }
                else
                {
                    Plugin.Report($"sound: could not read {path}: {request.error}");
                }
            }
        }

        private static bool Load()
        {
            if (_trees != null)
            {
                return true;
            }
            if (_tried || GameData.Dir == null)
            {
                return false;
            }
            _tried = true;
            string path = Path.Combine(GameData.Dir, "player_sounds.bin");
            if (!File.Exists(path))
            {
                Plugin.Report("sound: no Elden Ring sounds were made (the log says why); the guard counter plays Valheim's swing only");
                return false;
            }
            try
            {
                Read(path);
                foreach (var entry in Clips)
                {
                    string family = entry.Key.Substring(entry.Key.Length - 3);
                    foreach ((float _, int tree, float _) in entry.Value)
                    {
                        if (tree < 0 || tree >= _trees.Length)
                        {
                            continue;
                        }
                        foreach (int media in _trees[tree].All())
                        {
                            if (!Families.TryGetValue(media, out HashSet<string> used))
                            {
                                Families[media] = used = new HashSet<string>();
                            }
                            used.Add(family);
                        }
                    }
                }
                // (After: what the skills' own sounds are isn't the spells' to say.)
                string spells = Path.Combine(GameData.Dir, "spells", "player_sounds.bin");
                if (File.Exists(spells))
                {
                    Read(spells);
                }
                return true;
            }
            catch (System.Exception e)
            {
                Plugin.Report($"sound: could not read {path}: {e.Message}");
                return false;
            }
        }

        /// <summary>Adds a file's sounds to those there are.</summary>
        private static void Read(string path)
        {
            using (var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8))
            {
                // (3, the spells' file: each of a clip's also has the frame it is told to stop at.)
                uint version = new string(r.ReadChars(4)) == "ERSD" ? r.ReadUInt32() : 0;
                if (version != 2 && version != 3)
                {
                    throw new InvalidDataException("not an ERSD v2 or v3 file");
                }
                var trees = new Tree[r.ReadUInt32()];
                for (int i = 0; i < trees.Length; i++)
                {
                    trees[i] = ReadTree(r);
                }
                int before = _trees?.Length ?? 0;
                uint clips = r.ReadUInt32();
                for (int i = 0; i < clips; i++)
                {
                    string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                    int n = r.ReadUInt16();
                    var list = new List<(float, int, float)>(n);
                    for (int e = 0; e < n; e++)
                    {
                        float at = r.ReadSingle() / 30f;
                        int tree = (int)r.ReadUInt32();
                        list.Add((at, tree < 0 ? tree : tree + before, version == 3 ? r.ReadSingle() / 30f : float.MaxValue));
                    }
                    if (!Clips.ContainsKey(name))
                    {
                        Clips[name] = list;
                    }
                }
                _trees = (_trees ?? new Tree[0]).Concat(trees).ToArray();
            }
        }

        private static Tree ReadTree(BinaryReader r)
        {
            byte kind = r.ReadByte();
            if (kind == 0 || kind == 3)  // (3: one that loops, in the spells' file)
            {
                return new Leaf
                {
                    Sound = new Recording
                    {
                        Loops = kind == 3,
                        Media = (int)r.ReadUInt32(),
                        Db = r.ReadSingle(), DbFrom = r.ReadSingle(), DbTo = r.ReadSingle(),
                        Cents = r.ReadSingle(), CentsFrom = r.ReadSingle(), CentsTo = r.ReadSingle(),
                    },
                };
            }
            var kids = new Tree[r.ReadUInt16()];
            for (int i = 0; i < kids.Length; i++)
            {
                kids[i] = ReadTree(r);
            }
            return new Choice { Children = kids, Random = kind == 1 };
        }
    }
}
