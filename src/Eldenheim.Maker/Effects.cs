using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Eldenheim.Maker
{
    /// <summary>
    /// Copies the game's own effects out of its effect packs, as they are (read by Eldenheim.Fx): each one's .fxr, those
    /// it refers to, and their textures (.dds) and models (.flver).
    /// </summary>
    public static class EffectFiles
    {
        private static readonly string[] Packs = { "/sfx/sfxbnd_commoneffects.ffxbnd.dcx", "/sfx/sfxbnd_commoneffects_dlc02.ffxbnd.dcx" };

        /// <summary>Every file of the packs, by name in small letters.</summary>
        private static Dictionary<string, Blob> Open(Archives archives)
        {
            var files = new Dictionary<string, Blob>();
            foreach (string pack in Packs)
            {
                foreach (Packed f in Archives.Bnd4(archives.Unpack(archives.ReadFile(pack))))
                {
                    files[f.File.ToLowerInvariant()] = f.Data;
                }
            }
            return files;
        }

        /// <summary>Writes the effects, or with none named all of them (only the .fxr files). Returns what isn't in the packs.</summary>
        public static List<string> Write(string game, string directory, IEnumerable<int> effects = null)
        {
            Directory.CreateDirectory(directory);
            var missing = new List<string>();
            using (var archives = new Archives(game))
            {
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
                var todo = new Queue<string>(effects.Select(id => $"f{id:D9}.fxr"));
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
                            todo.Enqueue(file.Replace(".tif", ".tpf").Replace(".sib", ".flver"));
                        }
                    }
                }
            }
            return missing;
        }

        /// <summary>A model's own textures (the lists don't have them all).</summary>
        private static void Textures(Blob d, Queue<string> todo)
        {
            // Past the dummies (64 bytes each), materials, bones, meshes, face sets, vertex buffers and layouts.
            int at = 0x80 + d.I32(0x14) * 64 + d.I32(0x18) * 32 + d.I32(0x1C) * 128 + d.I32(0x20) * 48 + d.I32(0x50) * 32 + d.I32(0x24) * 32 + d.I32(0x54) * 16;
            for (int i = 0; i < d.I32(0x58); i++)
            {
                string path = d.Text(d.I32(at + i * 32));
                todo.Enqueue(path.Substring(path.LastIndexOf('\\') + 1).ToLowerInvariant().Replace(".tif", ".tpf"));
            }
        }
    }
}
