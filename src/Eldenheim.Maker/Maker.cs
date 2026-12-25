using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Eldenheim.Maker
{
    /// <summary>
    /// Makes the mod's data from an installed Elden Ring: what the Python tools make (README, "Build from source"),
    /// to the byte, except the icons' PNGs. Reads the game's files and writes only to the folder given.
    /// </summary>
    public static class DataMaker
    {
        private const string StampFile = "made.txt";
        /// <summary>Where the spells' data is, in the data's folder; not there if it couldn't be made.</summary>
        public const string SpellFolder = "spells";

        /// <summary>What's wrong with this as Elden Ring's Game folder, or null.</summary>
        public static string Problem(string game)
        {
            if (!File.Exists(Path.Combine(game, "eldenring.exe")))
            {
                return "eldenring.exe isn't in it";
            }
            string[] missing = new[] { Archives.OodleDll, "regulation.bin", "Data0.bhd", "Data0.bdt", "Data3.bhd", "Data3.bdt" }
                .Where(f => !File.Exists(Path.Combine(game, f))).ToArray();
            return missing.Length > 0 ? string.Join(", ", missing) + " missing from it (is the game fully installed?)" : null;
        }

        /// <summary>
        /// Elden Ring's Game folder from what was pasted: the folder itself, the ELDEN RING folder or its parent, or
        /// the exe, quoted or not. Null where there's no Elden Ring.
        /// </summary>
        public static string Folder(string pasted)
        {
            try
            {
                string path = pasted.Trim().Trim('"').Trim();
                if (path.Length == 0)
                {
                    return null;
                }
                path = File.Exists(path) ? Path.GetDirectoryName(path) : path;
                return new[] { path, Path.Combine(path, "Game"), Path.Combine(path, "ELDEN RING", "Game") }
                    .Where(p => File.Exists(Path.Combine(p, "eldenring.exe"))).Select(Path.GetFullPath).FirstOrDefault();
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
            {
                return null;  // not a path
            }
        }

        /// <summary>This maker's id: another one's data is made again.</summary>
        private static string Id => typeof(DataMaker).Module.ModuleVersionId.ToString();

        /// <summary>Changes when a patch changes the files the data is made from.</summary>
        private static string Fingerprint(string game) =>
            string.Join(" ", new[] { "Data0.bhd", "Data1.bhd", "Data2.bhd", "Data3.bhd", "regulation.bin", Path.Combine("sd", "sd.bhd") }
                .Select(f => new FileInfo(Path.Combine(game, f))).Select(f => f.Exists ? f.Length + ":" + f.LastWriteTimeUtc.Ticks : "-"));

        private static string[] Stamp(string directory)
        {
            string path = Path.Combine(directory, StampFile);
            return File.Exists(path) ? File.ReadAllLines(path) : new string[0];
        }

        /// <summary>Whether the folder holds whole data of this version's.</summary>
        public static bool Made(string directory) => Stamp(directory).FirstOrDefault() == Id;

        /// <summary>Whether it was made from the game as it is now.</summary>
        public static bool UpToDate(string directory, string game) => Made(directory) && Stamp(directory).ElementAtOrDefault(1) == Fingerprint(game);

        /// <summary>
        /// Makes the data, replacing the folder's once all of it is there. `progress` gets what is being done and how
        /// far along it all is (0 to 1), from other threads too. Returns what went wrong with the parts the mod can do without.
        /// </summary>
        public static List<string> Make(string game, string directory, Action<string, double> progress)
        {
            string fingerprint = Fingerprint(game), making = directory + ".new";
            var problems = new List<string>();
            void Optional(string what, Action write)
            {
                try
                {
                    write();
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    problems.Add(what + ": " + (e is AggregateException a ? a.Flatten().InnerException : e));
                }
            }

            Delete(making);
            Directory.CreateDirectory(making);
            try
            {
                progress("Opening Elden Ring's archives", 0.0);
                using (var archives = new Archives(game))
                {
                    var src = new Source(archives);
                    // (The icons first: their large pictures are gone before the animations fill the memory.)
                    progress("Converting icons", 0.2);
                    Optional("icons", () => IconFiles.Write(making, archives, src, p => progress("Converting icons", 0.2 + 0.3 * p)));
                    Optional("skill descriptions", () => Texts.Skills(Path.Combine(making, "skill_text.txt"), archives, src));
                    progress("Reading attacks", 0.5);
                    src.LoadAnimations(archives);
                    var actions = new Actions(src);
                    List<(string File, int Id)> wanted = AnimsFile.Wanted(src, actions);
                    progress("Reading weapon skills", 0.55);
                    actions.GatherRest();
                    progress("Writing attacks and skills", 0.65);
                    DataFile.Write(Path.Combine(making, "eldenheim_data.bin"), src, actions);
                    Texts.Hyperarmor(Path.Combine(making, "hyperarmor.txt"), src, actions);
                    progress("Converting animations", 0.7);
                    AnimsFile.Write(Path.Combine(making, "eldenheim_anims_all.bin"), src, wanted, p => progress("Converting animations", 0.7 + 0.15 * p));
                    progress("Converting sounds", 0.85);
                    Optional("sounds", () => SoundFiles.Write(making, archives, src, actions, wanted));
                    progress("Converting spells", 0.87);
                    Optional("spells", () => SpellFiles.Write(Path.Combine(making, SpellFolder), archives, src, actions, p => progress("Converting spells", 0.87 + 0.13 * p)));
                }
                File.WriteAllLines(Path.Combine(making, StampFile), new[] { Id, fingerprint });
                Delete(directory);
                Directory.Move(making, directory);
            }
            catch
            {
                try
                {
                    Delete(making);
                }
                catch (IOException)
                {
                    // The first error is the one to tell; the next try clears this away.
                }
                throw;
            }
            return problems;
        }

        private static void Delete(string directory)
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
