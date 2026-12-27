using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Eldenheim.Maker
{
    /// <summary>What an event plays: a recording, one of several, or several at once.</summary>
    internal sealed class SoundTree
    {
        public const byte Recording = 0, Random = 1, All = 2;

        public byte Kind;
        public uint Media;
        /// <summary>A recording's level (dB) and pitch (cents), each with the range of its random offset; then its low-pass and high-pass filters (Wwise's 0 to 100).</summary>
        public double[] Mix;
        public List<SoundTree> Children;
        /// <summary>A recording that goes on until it is told to stop.</summary>
        public bool Loops;

        public IEnumerable<uint> Every() => Kind == Recording ? new[] { Media } : Children.SelectMany(c => c.Every());

        /// <summary>These as one tree: null for none, the only one itself.</summary>
        public static SoundTree Of(byte kind, IEnumerable<SoundTree> trees)
        {
            List<SoundTree> some = trees.Where(t => t != null).ToList();
            return some.Count == 0 ? null : some.Count == 1 ? some[0] : new SoundTree { Kind = kind, Children = some };
        }

        /// <summary>Without the recordings that aren't there.</summary>
        public SoundTree Prune(HashSet<uint> have) => Kind != Recording ? Of(Kind, Children.Select(c => c.Prune(have))) : have.Contains(Media) ? this : null;
    }

    /// <summary>A Wwise sound bank (2019.2), as much of it as playing an event needs (sandbox/tools/wwise.py).</summary>
    internal sealed class Bank
    {
        private const int Sound = 2, Action = 3, Container = 5, Switch = 6, Mixer = 7, Layer = 9, ActionPlay = 0x0403, ActionPost = 0x2103;

        private sealed class Node
        {
            public int Kind;
            public uint Id, Parent, Media;
            public bool Loops;
            public Blob Body;
            public readonly List<uint> Children = new List<uint>();
            // As SoundTree.Mix, relative to the parent.
            public readonly double[] Mix = new double[8];
        }

        private readonly Dictionary<uint, Node> _nodes = new Dictionary<uint, Node>();
        public readonly Dictionary<uint, Blob> Media = new Dictionary<uint, Blob>();

        public Bank(Blob d)
        {
            Blob index = default, data = default;
            for (long at = 0; at + 8 <= d.Length;)
            {
                string tag = d.Ascii(at, 4);
                long size = d.U32(at + 4);
                Blob body = d.Slice(at + 8, Math.Min(size, d.Length - at - 8));
                if (tag == "DIDX")
                {
                    index = body;
                }
                else if (tag == "DATA")
                {
                    data = body;
                }
                else if (tag == "HIRC")
                {
                    long q = 4;
                    for (uint n = body.U32(0); n > 0; n--)
                    {
                        long length = body.U32(q + 1);
                        uint id = body.U32(q + 5);
                        _nodes[id] = new Node { Kind = body.U8(q), Id = id, Body = body.Slice(q + 9, length - 4) };
                        q += 5 + length;
                    }
                }
                at += 8 + size;
            }
            for (int i = 0; data.Data != null && i < index.Length / 12; i++)
            {
                Media[index.U32(i * 12)] = data.Slice(index.U32(i * 12 + 4), index.U32(i * 12 + 8));
            }
            foreach (Node n in _nodes.Values)
            {
                try
                {
                    Link(n);
                }
                catch (InvalidDataException)
                {
                    // Cut short: what was read of it stands.
                }
            }
            foreach (Node n in _nodes.Values)
            {
                if (_nodes.TryGetValue(n.Parent, out Node parent))
                {
                    parent.Children.Add(n.Id);
                }
            }
        }

        private static void Link(Node n)
        {
            Blob b = n.Body;
            int at = 0;
            if (n.Kind == Sound)
            {
                uint plugin = b.U32(0);
                at = 14;
                if ((plugin & 15) == 2)
                {
                    at += 4 + b.I32(at);  // a source plugin's parameters
                }
                // (Anything but a codec is a generator: silence, a tone.)
                n.Media = (plugin & 15) == 1 ? b.U32(5) : 0;
            }
            else if (n.Kind != Container && n.Kind != Switch && n.Kind != Layer && n.Kind != Mixer)
            {
                return;
            }
            // The base parameters: effects, the parent, then fixed properties and random ones.
            int effects = b.U8(at + 1);
            at += 3 + (effects > 0 ? 1 + 7 * effects : 0);
            n.Parent = b.U32(at + 4);
            at += 9;
            int count = b.U8(at);
            for (int i = 0; i < count; i++)
            {
                int property = b.U8(at + 1 + i);
                if (property == 0 || property == 2)
                {
                    n.Mix[property == 0 ? 0 : 3] = b.F32(at + 1 + count + 4 * i);
                }
                if (property == 3 || property == 4)
                {
                    n.Mix[property + 3] = b.F32(at + 1 + count + 4 * i);
                }
                n.Loops |= property == 58 && b.U32(at + 1 + count + 4 * i) == 0;  // (how often: 0 without end)
            }
            at += 1 + 5 * count;
            count = b.U8(at);
            for (int i = 0; i < count; i++)
            {
                int property = b.U8(at + 1 + i);
                if (property == 0 || property == 2)
                {
                    int into = property == 0 ? 1 : 4;
                    (n.Mix[into], n.Mix[into + 1]) = (b.F32(at + 1 + count + 8 * i), b.F32(at + 5 + count + 8 * i));
                }
            }
        }

        /// <summary>Wwise's hash of a name: 32-bit FNV-1, lower case.</summary>
        public static uint Hash(string name) => name.ToLowerInvariant().Aggregate(2166136261u, (h, c) => h * 16777619 ^ c);

        /// <summary>What the event plays and after how many seconds, with each switch group set to its option here, else its default.</summary>
        public (double At, SoundTree Tree)[] Event(string name, Dictionary<uint, uint> switches) =>
            Targets(Hash(name), 0.0, 0).GroupBy(t => t.At).OrderBy(g => g.Key).Select(g => (At: g.Key, Tree: SoundTree.Of(SoundTree.All, g.Select(t => Tree(t.Id, switches, 0))))).Where(t => t.Tree != null).ToArray();

        /// <summary>The event's own sounds and those of the events it posts (Tibia's Summons's skeletons: four, one after another), each action with its delay.</summary>
        private IEnumerable<(double At, uint Id)> Targets(uint id, double at, int depth)
        {
            const int delay = 0x0F;
            if (depth > 4 || !_nodes.TryGetValue(id, out Node e) || e.Kind != Action + 1)
            {
                yield break;
            }
            for (int i = 0; i < e.Body.U8(0); i++)
            {
                if (!_nodes.TryGetValue(e.Body.U32(1 + 4 * i), out Node a) || a.Kind != Action || a.Body.U16(0) != ActionPlay && a.Body.U16(0) != ActionPost)
                {
                    continue;
                }
                int count = a.Body.U8(7), late = Enumerable.Range(0, count).Where(p => a.Body.U8(8 + p) == delay).Select(p => a.Body.I32(8 + count + 4 * p)).FirstOrDefault();  // (ms)
                if (a.Body.U16(0) == ActionPlay)
                {
                    yield return (at + late / 1000.0, a.Body.U32(2));
                    continue;
                }
                foreach ((double, uint) t in Targets(a.Body.U32(2), at + late / 1000.0, depth + 1))
                {
                    yield return t;
                }
            }
        }

        private SoundTree Tree(uint id, Dictionary<uint, uint> switches, int depth)
        {
            if (depth > 16 || !_nodes.TryGetValue(id, out Node n))
            {
                return null;
            }
            switch (n.Kind)
            {
                case Sound:
                    return n.Media == 0 ? null : new SoundTree { Media = n.Media, Mix = MixOf(id), Loops = n.Loops };
                case Container:
                case Layer:
                case Mixer:
                    return SoundTree.Of(n.Kind == Container ? SoundTree.Random : SoundTree.All, n.Children.Select(c => Tree(c, switches, depth + 1)));
                case Switch:
                    return SoundTree.Of(SoundTree.All, Chosen(n, switches).Select(c => Tree(c, switches, depth + 1)));
                default:
                    return null;
            }
        }

        /// <summary>A node's level and pitch with every ancestor's.</summary>
        private double[] MixOf(uint id)
        {
            var mix = new double[8];
            var seen = new HashSet<uint>();
            for (; _nodes.TryGetValue(id, out Node n) && seen.Add(id); id = n.Parent)
            {
                for (int i = 0; i < mix.Length; i++)
                {
                    mix[i] += n.Mix[i];
                }
            }
            return mix;
        }

        /// <summary>The children a switch container plays for the option chosen.</summary>
        private static IEnumerable<uint> Chosen(Node n, Dictionary<uint, uint> switches)
        {
            uint[] children = n.Children.OrderBy(c => c).ToArray();
            Blob b = n.Body;
            // The children's list sits just before the switches': a count, then the ids in order.
            int at = 0;
            bool Found() => b.U32(at) == children.Length && Enumerable.Range(0, children.Length).All(i => b.U32(at + 4 + 4 * i) == children[i]);
            int size = 4 + 4 * children.Length;
            while (at + size <= b.Length && !Found())
            {
                at++;
            }
            if (children.Length == 0 || at < 9 || at + size > b.Length)
            {
                return children.Take(1);
            }
            uint option = switches.TryGetValue(b.U32(at - 9), out uint chosen) ? chosen : b.U32(at - 5);
            IEnumerable<uint> first = null;
            int q = at + size + 4;
            for (uint groups = b.U32(at + size); groups > 0; groups--)
            {
                int from = q + 8, items = b.I32(q + 4);
                uint[] ids = Enumerable.Range(0, items).Select(i => b.U32(from + 4 * i)).ToArray();
                if (b.U32(q) == option)
                {
                    return ids;
                }
                first = first ?? ids;
                q = from + 4 * items;
            }
            return first ?? children.Take(1);
        }
    }

    /// <summary>Writes player_sounds.bin and sounds/ (bake_sounds.py and pick_sounds.py; read by ErSounds.cs).</summary>
    internal static class SoundFiles
    {
        // Which event a TAE sound is: its type's letter. Floor sounds take the floor's material (5: dirt) as their
        // last digits, armour's add the armour's (55: leather, then the others).
        private const int SoundEvent = 129, Character = 1, Effect = 5, Floor = 8, Armour = 15, FloorMaterial = 5;
        private static readonly int[] ArmourMaterials = { 55, 56, 57, 58, 59 };

        public static void Write(string directory, Archives archives, Source src, Actions actions, List<(string File, int Id)> wanted) =>
            Write(directory, archives, src, actions, wanted.Concat(Tables.SoundClips), Tables.EffectSounds.Select(s => ('s', s)).Concat(Tables.CharacterSounds.Select(s => ('c', s))),
                Tables.FixedMedia, Tables.AllSounds.Contains);

        /// <summary>(What loops is marked in the spells' file only: the skills' sounds are each cut to length.) The sounds of these clips and of these ids; recordings only for the ids', the clips' that `whole` picks, and the media named.</summary>
        public static void Write(string directory, Archives archives, Source src, Actions actions, IEnumerable<(string File, int Id)> wanted,
            IEnumerable<(char Letter, int Sound)> alone, IEnumerable<uint> fixedMedia, Func<string, bool> whole, bool loops = false)
        {
            Blob? main = archives.Sound("/enus/cs_main.bnk"), small = archives.Sound("/cs_smain.bnk");
            if (main == null || small == null)
            {
                return;  // without the banks, Eldenheim plays Valheim's sounds only
            }
            // (Among the spells' own: Giantsflame Take Thee and Flame of the Fell God sound as the Fire Giant's, the Oracular Bubble as an Oracle's.)
            Bank[] banks = new[] { main, small }.Concat(loops ? new[] { archives.Sound("/cs_c4760.bnk"), archives.Sound("/cs_c3750.bnk") } : new Blob?[0]).Where(b => b != null).Select(b => new Bank(b.Value)).ToArray();
            // The feet are armoured: the soft steps, not the banks' hard default.
            var switches = new Dictionary<uint, uint> { [Bank.Hash("PlayerShoes")] = Bank.Hash("Cloth") };

            // EquipParamWeapon.wepSeIdOffset moves a class's swings by 100 each.
            var offsets = new Dictionary<string, int>();
            for (int i = 0; i < actions.Weapons.Length; i++)
            {
                string file = actions.Weapons[i].File;
                if (!offsets.ContainsKey(file))
                {
                    offsets[file] = src.Weapons[Tables.Weapons[i].Row].I8(0x237);
                }
            }

            var trees = new List<SoundTree>();
            var known = new Dictionary<string, (double At, int Tree)[]>();
            // When, in frames, and which of the trees; empty: silent.
            (double At, int Tree)[] Resolve(char letter, int sound)
            {
                string name = $"Play_{letter}{sound:000000000}";
                if (!known.TryGetValue(name, out (double, int)[] plays))
                {
                    known[name] = plays = (banks.Select(b => b.Event(name, switches)).FirstOrDefault(t => t.Length > 0) ?? new (double, SoundTree)[0]).Select(t =>
                    {
                        trees.Add(t.Tree);
                        return (t.At * 30.0, trees.Count - 1);
                    }).ToArray();
                }
                return plays;
            }

            // (Until: when one that goes on is told to stop; Zamor Ice Storm's hum ends with its wind-up, not with the whole motion.)
            var clips = new List<(string Name, (double At, int Tree, double Until)[] Events)>();
            foreach ((string file, int id) in wanted)
            {
                offsets.TryGetValue(file, out int offset);
                var events = new List<(double At, int Tree, double Until)>();
                foreach (Event e in src.Anim(file, id)?.Events ?? new List<Event>())
                {
                    if (e.Type != SoundEvent || e.Params.Length < 8 || e.S32(1) < 0)
                    {
                        continue;
                    }
                    int kind = e.S32(0), sound = e.S32(1);
                    IEnumerable<int> candidates;
                    switch (kind)
                    {
                        // (The bows' own draws and shots exist by their surfaces only, from 1 on.)
                        case Character: candidates = (offset != 0 ? new[] { sound + offset * 100, sound } : new[] { sound }).Concat(new[] { sound + 1 }); break;
                        case Floor: candidates = new[] { sound - sound % 100 + FloorMaterial, sound }; break;
                        case Armour: candidates = ArmourMaterials.Select(m => sound + m).Concat(new[] { sound + FloorMaterial, sound + 1 }); break;
                        case Effect: candidates = new[] { sound }; break;
                        default: continue;
                    }
                    events.AddRange((candidates.Select(c => Resolve(kind == Effect ? 's' : 'c', c)).FirstOrDefault(p => p.Length > 0) ?? new (double, int)[0]).Select(p => (e.Start * 30.0 + p.At, p.Tree, e.End * 30.0)));
                }
                if (events.Count > 0)
                {
                    clips.Add((Source.ClipName(file, id), events.OrderBy(e => e.At).ThenBy(e => e.Tree).ToArray()));
                }
            }
            // The skills' effect sounds, which ErSounds plays by id.
            foreach ((char letter, int sound) in alone)
            {
                if (Resolve(letter, sound) is var plays && plays.Length > 0)
                {
                    clips.Add((letter.ToString() + sound, plays.Select(p => (p.At, p.Tree, 0.0)).ToArray()));
                }
            }

            Blob? Wems(uint media) => banks.Where(b => b.Media.ContainsKey(media)).Select(b => (Blob?)b.Media[media]).FirstOrDefault();
            byte[] Convert(uint media)
            {
                Blob? wem = Wems(media);
                try
                {
                    return wem == null ? null : Wem.ToOgg(wem.Value);
                }
                catch (InvalidDataException)
                {
                    return null;  // streamed from elsewhere, or another format
                }
            }
            // A tree keeps only the recordings that can be converted.
            uint[] media = trees.SelectMany(t => t.Every()).Distinct().ToArray();
            var can = new bool[media.Length];
            Parallel.For(0, media.Length, i => can[i] = Convert(media[i]) != null);
            var have = new HashSet<uint>(media.Where((_, i) => can[i]));
            trees = trees.Select(t => t.Prune(have) ?? new SoundTree { Kind = SoundTree.All, Children = new List<SoundTree>() }).ToList();

            using (var w = new BinaryWriter(File.Create(Path.Combine(directory, "player_sounds.bin"))))
            {
                void Tree(SoundTree t)
                {
                    w.Write(loops && t.Loops ? (byte)3 : t.Kind);
                    if (t.Kind == SoundTree.Recording)
                    {
                        w.Write(t.Media);
                        foreach (double v in t.Mix.Take(loops && t.Loops ? 8 : 6))
                        {
                            w.Write((float)v);
                        }
                        if (loops && t.Loops)
                        {
                            (int from, int to) = Wem.Loop(Wems(t.Media).Value);
                            w.Write(from);
                            w.Write(to);
                        }
                        return;
                    }
                    w.Write((ushort)t.Children.Count);
                    t.Children.ForEach(Tree);
                }
                w.Write(Encoding.ASCII.GetBytes("ERSD"));
                w.Write(loops ? 4 : 2);
                w.Write(trees.Count);
                trees.ForEach(Tree);
                w.Write(clips.Count);
                foreach ((string name, (double At, int Tree, double Until)[] events) in clips)
                {
                    w.Write(name);
                    w.Write((ushort)events.Length);
                    foreach ((double at, int tree, double until) in events)
                    {
                        w.Write((float)at);
                        w.Write(tree);
                        if (loops)
                        {
                            w.Write((float)until);
                        }
                    }
                }
            }

            string into = Path.Combine(directory, "sounds");
            Directory.CreateDirectory(into);
            foreach (uint m in Played(trees, clips, fixedMedia, whole))
            {
                if (Convert(m) is byte[] ogg)
                {
                    File.WriteAllBytes(Path.Combine(into, m + ".ogg"), ogg);
                }
            }
        }

        /// <summary>The recordings the mod plays: the skills' effect sounds, whole clips', and each guard counter's own.</summary>
        private static HashSet<uint> Played(List<SoundTree> trees, List<(string Name, (double At, int Tree, double Until)[] Events)> clips, IEnumerable<uint> fixedMedia, Func<string, bool> whole)
        {
            string Family(string clip) => clip.Substring(clip.Length - 3);
            var families = clips.SelectMany(c => c.Events.SelectMany(e => trees[e.Tree].Every()).Select(m => (Media: m, Family: Family(c.Name))))
                .ToLookup(x => x.Media, x => x.Family);
            var played = new HashSet<uint>(fixedMedia);
            foreach ((string name, (double At, int Tree, double Until)[] events) in clips)
            {
                bool all = whole(name) || (name[0] == 's' || name[0] == 'c') && name.Skip(1).All(char.IsDigit);
                foreach (uint[] sounds in events.Select(e => trees[e.Tree].Every().ToArray()))
                {
                    if (all || Family(name) == "700" && name.EndsWith("700") && sounds.All(m => families[m].All(f => f == "700")))
                    {
                        played.UnionWith(sounds);
                    }
                }
            }
            return played;
        }
    }
}
