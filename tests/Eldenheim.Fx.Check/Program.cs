// Checks the effect reader and player (Eldenheim.Fx) on the game's own effects.
//
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- GAME_DIR OUT_DIR              all effects: they must all read
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- GAME_DIR OUT_DIR ID [ID...]   copies these out for the viewer (tools/fxview)
//     dotnet run --project tests/Eldenheim.Fx.Check -c Release -- dump FILE [FILE...]           prints effects as text
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eldenheim.Fx;
using Eldenheim.Maker;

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
int bad = 0, read = 0;
foreach (string file in Directory.GetFiles(into, "*.fxr"))
{
    try
    {
        var fx = new Fxr(File.ReadAllBytes(file));
        if (Path.GetFileName(file) != $"f{fx.Id:D9}.fxr")
        {
            throw new InvalidDataException("holds effect " + fx.Id);
        }
        read++;
    }
    catch (Exception e)
    {
        bad++;
        Console.WriteLine($"WRONG {Path.GetFileName(file)}: {e.GetType().Name} {e.Message}");
    }
}
Console.WriteLine($"{read} effects read, {bad} not");
return bad > 0 || missing.Count > 0 ? 1 : 0;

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
