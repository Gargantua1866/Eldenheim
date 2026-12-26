// Checks the effect reader and player (Eldenheim.Fx) on the game's own effects.
//
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- GAME_DIR OUT_DIR              all effects: they must all read, play and end
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- GAME_DIR OUT_DIR ID [ID...]   copies these out for the viewer (tools/fxview)
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- dump FILE [FILE...]           prints effects as text
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eldenheim.Fx;
using Eldenheim.Maker;
using Eldenheim.Sim;

if (args[0] == "dump")
{
    foreach (string file in args.Skip(1))
    {
        Dump.Effect(new Fxr(File.ReadAllBytes(file)));
    }
    return 0;
}
string game = DataMaker.Folder(args[0]), into = args[1];
int[] ids = args.Skip(2).Select(int.Parse).ToArray();
List<string> missing = EffectFiles.Write(game, into, ids.Length > 0 ? ids : null);
missing.ForEach(m => Console.WriteLine("not in the game's effect packs: " + m));
var all = new ConcurrentDictionary<int, Fxr>();
var unplayed = new ConcurrentDictionary<int, int>();
int bad = 0, drawn = 0;
void Each<T>(IEnumerable<T> list, Func<T, string> name, Action<T> check) => Parallel.ForEach(list, x =>
{
    try
    {
        check(x);
    }
    catch (Exception e)
    {
        Interlocked.Increment(ref bad);
        Console.WriteLine($"WRONG {name(x)}: {e.GetType().Name} {e.Message} {e.StackTrace.Split('\n')[0].Trim()}");
    }
});
Each(Directory.GetFiles(into, "*.fxr"), Path.GetFileName, file =>
{
    var fx = new Fxr(File.ReadAllBytes(file));
    if (Path.GetFileName(file) != $"f{fx.Id:D9}.fxr")
    {
        throw new InvalidDataException("holds effect " + fx.Id);
    }
    all[fx.Id] = fx;
});
Each(all.Values, fx => fx.Id.ToString(), fx =>
{
    Play.Check(fx, id => all.GetValueOrDefault(id), ref drawn);
    foreach (int type in Play.Unknown(fx.Root).Distinct())
    {
        unplayed.AddOrUpdate(type, 1, (_, n) => n + 1);
    }
});
int models = 0;
Each(Directory.GetFiles(into, "*.flver"), Path.GetFileName, file =>
{
    var model = new Flver(File.ReadAllBytes(file));
    if (model.Parts.Any(p => p.Triangles.Length == 0 || p.Triangles.Max() >= model.At.Length) || model.At.Any(v => !(v.Length() < 1000f)))
    {
        throw new InvalidDataException("not a shape");
    }
    Interlocked.Increment(ref models);
});
int materials = 0;
Each(Directory.GetFiles(into, "*.matbin"), Path.GetFileName, file =>
{
    _ = new Matbin(File.ReadAllBytes(file));
    Interlocked.Increment(ref materials);
});
Console.WriteLine($"{models} models and {materials} materials read");
Console.WriteLine($"{all.Count} effects read, {drawn} of them show something, {bad} wrong");
Console.WriteLine("actions not played yet (in how many effects): " + string.Join(", ", unplayed.OrderByDescending(u => u.Value).Select(u => $"{u.Key} ({u.Value})")));
return bad > 0 || missing.Count > 0 ? 1 : 0;

internal static class Play
{
    // What the player acts on; and 130, 10100 and 10400, which every effect has and nobody knows the meaning of.
    private static readonly HashSet<int> Known = new HashSet<int>
    {
        0, 1, 15, 34, 35, 36, 55, 60, 64, 65, 75, 83, 84, 105, 106, 120, 121, 122, 123, 128, 129, 130, 131, 132, 133, 199, 200, 201, 300, 301, 399, 400, 401, 402, 403, 404, 405, 500, 501, 502, 503, 600, 602, 603, 604, 605, 606, 607, 608, 609, 700, 701, 702, 10000, 10012, 10014, 10015, 10100, 10400, 10500,
    };

    public static IEnumerable<int> Unknown(Fxr.Node n) =>
        n.Actions.Concat(n.Configs.SelectMany(c => c)).Select(a => a.Type).Where(t => !Known.Contains(t)).Concat(n.Nodes.SelectMany(Unknown));

    private static readonly Sorter Order = new Sorter();
    private static readonly List<int> Places = new List<int>();

    /// <summary>Everything but the lights is drawn once, solid things first, and nothing before what is well behind it.</summary>
    private static void Sorted(List<Drawn> all)
    {
        bool screen = Order.Order(all, Places);
        int Turn(Drawing look) => Sorter.Solid(look) ? 0 : screen && Sorter.Sees(look) ? 1 : 2;
        if (!Places.OrderBy(i => i).SequenceEqual(Enumerable.Range(0, all.Count).Where(i => all[i].Look.Kind != Kind.Light)))
        {
            throw new Exception("not everything is drawn once");
        }
        int turn = 0;
        float nearest = float.MaxValue;
        foreach (Drawn d in Places.Select(i => all[i]))
        {
            int now = Turn(d.Look);
            nearest = now == turn ? nearest : float.MaxValue;
            if (now < turn || d.Order > nearest + Sorter.Step + 0.01f)
            {
                throw new Exception($"drawn out of order: {d.Order} after {nearest}");
            }
            (turn, nearest) = (now, Math.Min(nearest, d.Order));
        }
    }

    /// <summary>Plays it a second on the move, then lets it end: numbers stay numbers, and it does end.</summary>
    public static void Check(Fxr fx, Func<int, Fxr> load, ref int drawn)
    {
        var player = new EffectPlayer(fx, load, 1);
        var camera = new Camera { At = new Vec3(0f, 1f, -5f), Turn = Quat.Identity };
        var list = new List<Drawn>();
        int most = 0;
        for (int i = 0; i < 1800 && !player.Over; i++)
        {
            player.At = new Vec3(0f, 1f, Math.Min(i, 30) / 30f);
            if (i == 30)
            {
                player.Stop();
            }
            player.Update(1f / 30f);
            list.Clear();
            player.Draw(camera, list);
            most = Math.Max(most, list.Count);
            if (i == 20)
            {
                lock (Order)
                {
                    Sorted(list);
                }
            }
            foreach (Drawn d in list)
            {
                float sum = d.At.Length() + d.X.Length() + d.Y.Length() + d.Color.X + d.Color.Y + d.Color.Z + d.Color.W + d.Uv1.X + d.Uv1.Z + d.Light + d.Alpha + d.Order;
                if (float.IsNaN(sum) || float.IsInfinity(sum))
                {
                    throw new Exception($"{d.Look.Kind} (action {d.Look.Action.Type}) is not a number at step {i}");
                }
            }
        }
        if (!player.Over)
        {
            throw new Exception("still there a minute after it was stopped");
        }
        if (most > 0)
        {
            Interlocked.Increment(ref drawn);
        }
    }
}

internal static class Dump
{
    private static string P(Fxr.Property p)
    {
        string N(float v) => v.ToString("0.###");
        string V(int i, float[] v) => p.Size == 1 ? N(v[i]) : "(" + string.Join(" ", Enumerable.Range(i * p.Size, p.Size).Select(k => N(v[k]))) + ")";
        string s = p.Kind < 2 ? p.Kind.ToString() + (p.Size > 1 ? "x" + p.Size : "") : p.Kind == 2 ? V(0, p.Values)
            : (p.Loop ? "loop" : "") + "?????step line bez herm".Split(' ')[p.Kind - 3].Replace("?????", "") + "{" + string.Join(", ", p.Times.Select((t, i) => N(t) + ":" + V(i, p.Values))) + "}";
        foreach (Fxr.Modifier m in p.Modifiers)
        {
            s += m.Kind == Fxr.Modifier.Range ? $"+rnd[{string.Join(" ", m.Low.Select(N))}..{string.Join(" ", m.High.Select(N))}]"
                : m.Seeds != null ? (m.Kind == Fxr.Modifier.Delta ? "+-" : "+-%") + string.Join(" ", m.Low.Select(N)) : $"*ext{m.Id}{P(m.By)}";
        }
        return s;
    }

    private static void Act(Fxr.Action a, string pad)
    {
        string F(int[] v) => string.Join(" ", v.Select((x, i) => x == 0 ? "" : i + ":" + (Math.Abs((long)x) < 1000000 ? x.ToString() : BitConverter.Int32BitsToSingle(x).ToString("0.###") + "f")).Where(x => x != ""));
        string Ps(Fxr.Property[] p) => string.Join(" ", p.Select((x, i) => i + "=" + P(x)));
        if (a.Type != 10100 && a.Type != 10400 && a.Type != 130)
        {
            Console.WriteLine($"{pad}{a.Type} [{F(a.A)}] {Ps(a.P)}" + (a.B.Length > 0 ? $" | [{F(a.B)}]" : "") + (a.Q.Length > 0 ? $" {Ps(a.Q)}" : "")
                + (a.Lists.Length > 0 ? " lists " + string.Join(";", a.Lists.Select(l => string.Join(",", l))) : ""));
        }
    }

    private static void Node(Fxr.Node n, string pad)
    {
        Console.WriteLine($"{pad}NODE {n.Type}");
        foreach (Fxr.Action a in n.Actions)
        {
            Act(a, pad + "  . ");
        }
        for (int i = 0; i < n.Configs.Length; i++)
        {
            Console.WriteLine($"{pad}  config {i}");
            foreach (Fxr.Action a in n.Configs[i])
            {
                Act(a, pad + "    ");
            }
        }
        foreach (Fxr.Node c in n.Nodes)
        {
            Node(c, pad + "    ");
        }
    }

    public static void Effect(Fxr f)
    {
        Console.WriteLine($"==== effect {f.Id}");
        string O(Fxr.Operand o) => o.Type == -4 ? o.Value.ToString("0.###") : o.Type == -3 ? $"ext({o.Id})" : o.Type == -1 ? "time" : "minus2";
        for (int i = 0; i < f.States.Length; i++)
        {
            Console.WriteLine($"state {i}: " + string.Join("; ", f.States[i].Conditions.Select(c => $"{O(c.Left)} {new[] { "==", "!=", "<", "<=" }[c.Operator]} {O(c.Right)} -> {c.Target}")));
        }
        Node(f.Root, "");
    }
}
