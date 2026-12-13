// Makes the data with the in-game maker and compares it with the Python tools' (README, "Build from source"):
// every file must be the same to the byte, but the icons, whose PNGs are only listed as there or not.
//
//     dotnet run --project tests/Eldenheim.Maker.Check -c Release -- GAME_DIR OUT_DIR [PYTHON_BUILD_DIR PLAYER_SOUNDS_BIN]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Eldenheim.Maker;

string game = DataMaker.Folder(args[0]), made = Path.GetFullPath(args[1]);
if (game == null || DataMaker.Problem(game) is string problem && problem != null)
{
    Console.WriteLine("not Elden Ring's folder: " + args[0]);
    return 2;
}
var clock = Stopwatch.StartNew();
string doing = null;
List<string> problems = DataMaker.Make(game, made, (what, share) =>
{
    if (what != doing)
    {
        Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:0.0}s {share,4:0%} {doing = what}");
    }
});
Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:0.0}s made, peak {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB");
problems.ForEach(p => Console.WriteLine("PROBLEM " + p));
int wrong = problems.Count;
void Check(bool ok, string what)
{
    wrong += ok ? 0 : 1;
    Console.WriteLine((ok ? "ok    " : "WRONG ") + what);
}
Check(DataMaker.UpToDate(made, game), "stamp");
if (args.Length > 3)
{
    string python = args[2];
    foreach ((string name, string theirs) in new[] { "eldenheim_data.bin", "eldenheim_anims_all.bin", "hyperarmor.txt", "skill_text.txt" }
        .Select(n => (n, Path.Combine(python, n))).Append(("player_sounds.bin", args[3])))
    {
        byte[] a = File.ReadAllBytes(Path.Combine(made, name)), b = File.ReadAllBytes(theirs);
        if (name.EndsWith(".txt"))
        {
            b = b.Where(c => c != '\r').ToArray();  // Python writes Windows line ends
        }
        int at = a.AsSpan().CommonPrefixLength(b);
        Check(at == a.Length && at == b.Length, $"{name}: {a.Length} bytes, {b.Length} by Python" + (at < Math.Max(a.Length, b.Length) ? $", different from {at}" : ""));
    }
    foreach (string folder in new[] { "sounds", "skill_icons" })
    {
        Dictionary<string, byte[]> Files(string root) => Directory.GetFiles(Path.Combine(root, folder)).ToDictionary(Path.GetFileName, File.ReadAllBytes);
        Dictionary<string, byte[]> a = Files(made), b = Files(python);
        string[] only = a.Keys.Except(b.Keys).Concat(b.Keys.Except(a.Keys)).ToArray();
        Check(only.Length == 0, $"{folder}: {a.Count} files, {b.Count} by Python" + (only.Length > 0 ? ", only one has " + string.Join(", ", only.Take(5)) : ""));
        if (folder == "sounds")
        {
            string[] other = a.Keys.Intersect(b.Keys).Where(k => !a[k].AsSpan().SequenceEqual(b[k])).ToArray();
            Check(other.Length == 0, $"{folder}: {other.Length} different" + (other.Length > 0 ? ": " + string.Join(", ", other.Take(5)) : ""));
        }
    }
}
Console.WriteLine(wrong == 0 ? "PASS" : $"FAIL: {wrong}");
return wrong == 0 ? 0 : 1;
