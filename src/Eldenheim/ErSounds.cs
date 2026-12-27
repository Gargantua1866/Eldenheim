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
        private readonly List<(float At, int Tree, float Keep, Vector3? Where, float Gain, System.Func<bool> Over)> _effects = new List<(float, int, float, Vector3?, float, System.Func<bool>)>();

        /// <summary>
        /// One of a skill's effect sounds (tools: bake_sounds.EFFECT_SOUNDS, clip "s<id>"), after a delay,
        /// cut with a fade after keep seconds (several are long loops the game stops with their effect).
        /// At a point, or on the body. Every client plays its own. One marked as a loop (a spell's) goes on until `over`.
        /// </summary>
        public static void PlayEffect(Character who, int id, float delay = 0f, float keep = 3f, Vector3? at = null, float gain = 1f, System.Func<bool> over = null)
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
                    s._effects.Add((Time.time + delay + t, tree, keep, at, gain, over));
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
                    if (clip != null && !Twice(sound.Media, e.Where ?? transform.position))
                    {
                        AudioSource source = Emit(clip, Mathf.Pow(10f, Level(sound.Db, sound.DbFrom, sound.DbTo) / 20f) * e.Gain * Settings.SkillVolume.Value / 100f,
                            Mathf.Pow(2f, Level(sound.Cents, sound.CentsFrom, sound.CentsTo) / 1200f), e.Where, sound.Loops ? e.Over : null);
                        if (!sound.Loops || e.Over == null)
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
                    Mathf.Pow(2f, Level(sound.Cents, sound.CentsFrom, sound.CentsTo) / 1200f), null, sound.Loops ? over : null);
                if (clip.length > keep && !(sound.Loops && over != null))
                {
                    source.gameObject.AddComponent<FadeOut>().Begin(source, keep);
                }
            }
        }

        private AudioSource Emit(AudioClip clip, float volume, float pitch, Vector3? at = null, System.Func<bool> over = null)
        {
            var host = new GameObject("eldenheim-sound");
            host.transform.position = at ?? transform.position + Vector3.up * 1.2f;
            AudioSource source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 40f;
            // ER's recordings carry their own room; Valheim's reverb zones on top made them echo.
            source.bypassReverbZones = true;
            source.reverbZoneMix = 0f;
            source.outputAudioMixerGroup = SfxGroup();
            source.volume = Mathf.Clamp01(volume);
            source.pitch = pitch;
            source.Play();
            if (over == null)
            {
                Destroy(host, clip.length / Mathf.Max(0.05f, source.pitch) + 0.2f);
            }
            else
            {
                host.AddComponent<Loop>().Begin(source, over);
            }
            return source;
        }

        /// <summary>Goes on until what it belongs to is over (a minute at most), then fades.</summary>
        private sealed class Loop : MonoBehaviour
        {
            private AudioSource _source;
            private System.Func<bool> _over;
            private float _till, _volume, _since;
            private int _frames;

            public void Begin(AudioSource source, System.Func<bool> over)
            {
                (_source, _over, _volume, _till) = (source, over, source.volume, Time.time + 60f);
                source.loop = true;
            }

            private void Update()
            {
                // (Over for a moment only, between a spell's wind-up and its cast, isn't over; nor is it by one slow frame.)
                (_since, _frames) = _over != null && _over() ? (_since + Time.deltaTime, _frames + 1) : (0f, 0);
                if (_over != null && (_since > 0.1f && _frames > 2 || Time.time > _till))
                {
                    _over = null;
                }
                if (_over == null && (_source.volume -= _volume * Time.deltaTime / 0.35f) <= 0f)
                {
                    Destroy(gameObject);
                }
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
