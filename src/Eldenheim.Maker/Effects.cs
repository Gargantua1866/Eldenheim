using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Eldenheim.Fx;

namespace Eldenheim.Maker
{
    /// <summary>
    /// Copies the game's own effects out of its effect packs, as they are (read by Eldenheim.Fx): each one's .fxr, those
    /// it refers to, and their textures (.dds) and models (.flver).
    /// </summary>
    public static class EffectFiles
    {
        private static readonly string[] Packs = { "/sfx/sfxbnd_commoneffects.ffxbnd.dcx", "/sfx/sfxbnd_commoneffects_dlc02.ffxbnd.dcx" };

        /// <summary>What the models are made of; of the same name, the later pack's counts.</summary>
        private static readonly string[] Materials = { "/material/allmaterial.matbinbnd.dcx", "/material/allmaterial_dlc01.matbinbnd.dcx", "/material/allmaterial_dlc02.matbinbnd.dcx" };

        /// <summary>Every file of the packs, by name in small letters.</summary>
        private static Dictionary<string, Blob> Open(Archives archives)
        {
            var files = new Dictionary<string, Blob>();
            foreach (string pack in Packs.Concat(Materials))
            {
                foreach (Packed f in Archives.Bnd4(archives.Unpack(archives.ReadFile(pack))))
                {
                    files[f.File.ToLowerInvariant()] = f.Data;
                }
            }
            return files;
        }

        public static List<string> Write(string game, string directory, IEnumerable<int> effects = null)
        {
            using (var archives = new Archives(game))
            {
                return Write(archives, directory, effects);
            }
        }

        /// <summary>Writes the effects (and other models' materials), or with none named all of them (only the .fxr files). Returns what isn't in the packs.</summary>
        internal static List<string> Write(Archives archives, string directory, IEnumerable<int> effects, HashSet<int> sounds = null, IEnumerable<string> materials = null)
        {
            Directory.CreateDirectory(directory);
            var missing = new List<string>();
            Dictionary<string, Blob> files = Open(archives);
            void Copy(string name, Blob data) => File.WriteAllBytes(Path.Combine(directory, name), data.ToArray());
            if (effects == null)
            {
                foreach (KeyValuePair<string, Blob> f in files.Where(f => f.Key.EndsWith(".fxr")))
                {
                    Copy(f.Key, f.Value);
                }
                return missing;
            }
            var todo = new Queue<string>(effects.Select(id => $"f{id:D9}.fxr").Concat(materials ?? new string[0]));
            var done = new HashSet<string>();
            while (todo.Count > 0)
            {
                string name = todo.Dequeue();
                if (!done.Add(name))
                {
                    continue;
                }
                if (!files.TryGetValue(name, out Blob data))
                {
                    missing.Add(name);
                    continue;
                }
                if (name.EndsWith(".anibnd"))
                {
                    Copy(name.Replace(".anibnd", ".poses"), new Blob(Poses(archives, data)));
                    continue;
                }
                if (name.EndsWith(".matbin"))
                {
                    Copy(name, data);
                    var material = new Matbin(data.ToArray());
                    foreach (string picture in new[] { material.Picture, material.Bumps, material.Glow }.Where(n => n != null))
                    {
                        todo.Enqueue(picture + ".tpf");
                    }
                    continue;
                }
                if (!name.EndsWith(".fxr"))
                {
                    Copy(name.Replace(".tpf", ".dds"), name.EndsWith(".tpf") ? IconFiles.Tpf(archives, data).Values.First() : data);
                    if (name.EndsWith(".flver"))
                    {
                        Textures(data, todo);
                    }
                    continue;
                }
                Copy(name, data);
                sounds?.UnionWith(new Fxr(data.ToArray()).Sounds());
                for (int i = 0; i < data.I32(0x74); i++)
                {
                    todo.Enqueue($"f{data.I32(data.I32(0x70) + i * 4):D9}.fxr");
                }
                // What it draws with: a path a line, each as its source file's name.
                Blob list = files[name.Replace(".fxr", ".ffxreslist")];
                foreach (string line in Encoding.ASCII.GetString(list.ToArray()).Split('\r', '\n', '\0'))
                {
                    string file = line.Substring(line.LastIndexOf('\\') + 1).Trim().ToLowerInvariant();
                    if (file != "")
                    {
                        todo.Enqueue(file.Replace(".tif", ".tpf").Replace(".sib", ".flver").Replace("_skeleton.hkt", ".anibnd"));
                    }
                }
            }
            return missing;
        }

        /// <summary>A pack's animations as Eldenheim.Fx.Poses reads them.</summary>
        private static byte[] Poses(Archives archives, Blob pack)
        {
            List<Packed> files = Archives.Bnd4(archives.Unpack(pack));
            var skeleton = new Skeleton(files.First(f => f.File.EndsWith("skeleton.hkx", StringComparison.OrdinalIgnoreCase)).Data);
            int[] all = Enumerable.Range(0, skeleton.Names.Length).ToArray();
            var wanted = new HashSet<int>(all);
            List<Packed> clips = files.Where(f => f.Stem.Contains("_a000_")).ToList();
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(all.Length);
                foreach (string name in skeleton.Names)
                {
                    w.Write(name);
                }
                w.Write(clips.Count);
                foreach (Packed clip in clips)
                {
                    var moves = new Animation(clip.Data);
                    w.Write(int.Parse(clip.Stem.Substring(clip.Stem.LastIndexOf('_') + 1)));
                    w.Write(moves.Frames + 1);
                    for (int i = 0; i <= moves.Frames; i++)
                    {
                        var pose = (Bone[])skeleton.Rest.Clone();
                        moves.Sample(i, wanted, pose);
                        var size = Enumerable.Repeat(new V3(1.0, 1.0, 1.0), all.Length).ToArray();
                        moves.Sizes(i, size);
                        foreach (int b in all.Where(b => skeleton.Parents[b] >= 0))
                        {
                            // As large as all it hangs on together, but no nearer or farther for it (Havok's own rule; the other way tears the wings).
                            V3 of = size[skeleton.Parents[b]];
                            size[b] = new V3(size[b].X * of.X, size[b].Y * of.Y, size[b].Z * of.Z);
                        }
                        skeleton.ToModel(all, pose);
                        foreach ((Bone b, V3 z) in pose.Zip(size, (b, z) => (b, z)))
                        {
                            foreach (double v in new[] { b.Pos.X, b.Pos.Y, b.Pos.Z, b.Rot.X, b.Rot.Y, b.Rot.Z, b.Rot.W, z.X, z.Y, z.Z })
                            {
                                w.Write((float)v);
                            }
                        }
                    }
                }
                return m.ToArray();
            }
        }

        /// <summary>A model's own textures (the lists don't have them all) and materials.</summary>
        private static void Textures(Blob d, Queue<string> todo)
        {
            // Past the dummies (64 bytes each), materials, bones, meshes, face sets, vertex buffers and layouts.
            int at = 0x80 + d.I32(0x14) * 64 + d.I32(0x18) * 32 + d.I32(0x1C) * 128 + d.I32(0x20) * 48 + d.I32(0x50) * 32 + d.I32(0x24) * 32 + d.I32(0x54) * 16;
            for (int i = 0; i < d.I32(0x58); i++)
            {
                string path = d.Text(d.I32(at + i * 32));
                todo.Enqueue(path.Substring(path.LastIndexOf('\\') + 1).ToLowerInvariant().Replace(".tif", ".tpf"));
            }
            foreach (Flver.Part part in new Flver(d.ToArray()).Parts)
            {
                todo.Enqueue(part.Material + ".matbin");
            }
        }
    }
}
