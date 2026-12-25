using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Eldenheim.Maker
{
    /// <summary>Writes skill_text.txt (tools/skill_text.py) and hyperarmor.txt (tools/hyperarmor.py).</summary>
    internal static class Texts
    {
        /// <summary>An FMG v2 text table.</summary>
        internal static Dictionary<int, string> Fmg(Blob d)
        {
            var texts = new Dictionary<int, string>();
            long table = d.I64(0x18);
            for (int g = 0; g < d.I32(0x0C); g++)
            {
                int index = d.I32(0x28 + g * 16), first = d.I32(0x2C + g * 16), last = d.I32(0x30 + g * 16);
                for (int k = 0; k <= last - first; k++)
                {
                    long at = d.I64(table + (index + k) * 8L);
                    if (at > 0)
                    {
                        texts[first + k] = d.Text(at);
                    }
                }
            }
            return texts;
        }

        /// <summary>Each skill's description, one a line, in Elden Ring's own order (its Ashes of War's).</summary>
        public static void Skills(string path, Archives archives, Source src)
        {
            var captions = new Dictionary<int, string>();
            var names = new Dictionary<string, int>();
            var weapons = new Dictionary<int, string>();
            string none = null;
            foreach (Packed f in Archives.Bnd4(archives.Unpack(archives.ReadFile("/msg/engus/item_dlc02.msgbnd.dcx"))))
            {
                if (f.File.StartsWith("ArtsCaption"))
                {
                    foreach (var t in Fmg(f.Data).Where(t => t.Value.Trim().Length > 0))
                    {
                        captions[t.Key] = t.Value;
                        // ("No Skill": the DLC's table has a dummy there.)
                        none = t.Key == 10 && f.File == "ArtsCaption.fmg" ? t.Value : none;
                    }
                }
                else if (f.File.StartsWith("ArtsName"))
                {
                    foreach (var t in Fmg(f.Data))
                    {
                        names[t.Value] = t.Key;
                    }
                }
                else if (f.File.StartsWith("WeaponCaption"))
                {
                    foreach (var t in Fmg(f.Data).Where(t => t.Value.Trim().Length > 0))
                    {
                        weapons[t.Key] = t.Value;
                    }
                }
            }
            var order = new Dictionary<int, int>();
            foreach (var gem in src.Gems.Where(g => g.Key >= 10000))
            {
                int arts = gem.Value.I32(24);
                if (!order.ContainsKey(arts))
                {
                    order[arts] = gem.Value.I32(40);
                }
            }

            string Line(string name, string body) => name + "\t" + body.Trim().Replace("\r", "").Replace("\n", "\\n");
            // The caption opens with its own heading ("Skill: Lion's Claw"), which the wheel shows as the title.
            string Body(string text, bool always) => text.IndexOf("\n\n", StringComparison.Ordinal) is int cut && cut >= 0 && (always || text.StartsWith("Skill:")) ? text.Substring(cut + 2) : text;

            var lines = new List<string>();
            foreach ((string name, int row, string _) in Tables.Skills.OrderBy(s =>
                order.TryGetValue(Tables.TextOrderRow.TryGetValue(s.Name, out int r) ? r : s.Row, out int at) ? at : 1 << 30))
            {
                // A unique weapon's skill has its text under another id: found by its name.
                if (!captions.TryGetValue(row, out string text) && !(names.TryGetValue(name, out int id) && captions.TryGetValue(id, out text)))
                {
                    continue;
                }
                string body = Body(text, false);
                if (Tables.TextReword.TryGetValue(name, out var changes))
                {
                    body = changes.Aggregate(body, (b, c) => b.Replace(c.Old, c.New));
                }
                if (Tables.TextNotes.TryGetValue(name, out string note))
                {
                    body = body.TrimEnd() + "\n\n" + note;
                }
                lines.Add(Line(name, body));
            }
            if (none != null)
            {
                lines.Add(Line("No Skill", Body(none, true)));
            }
            foreach (var moveset in Tables.WeaponText.Where(m => weapons.ContainsKey(m.Value)))
            {
                lines.Add(Line("moveset " + moveset.Key, weapons[moveset.Value]));
            }
            File.WriteAllText(path, string.Concat(lines.Select(l => l + "\n")));
        }

        /// <summary>
        /// The frames each skill's animation (and the roars' heavies) holds hyperarmor: TAE event 795 (extra poise)
        /// or action flag 24 (never staggered).
        /// </summary>
        public static void Hyperarmor(string path, Source src, Actions actions)
        {
            var used = actions.Skills.Select(s => s.Def).Concat(actions.Attacks.Where(a => a.Kind.StartsWith("RoarHeavy") || a.Kind.StartsWith("BarbHeavy")).Select(a => a.Def))
                .GroupBy(d => d.Source).Select(g => g.First()).OrderBy(d => d.Source, StringComparer.Ordinal);
            var lines = new List<string>();
            foreach (ActionDef d in used)
            {
                string file = $"a{int.Parse(d.Source.Substring(1, 3)):00}";
                var held = new List<(int From, int To)>();
                foreach ((int from, int to) in (src.Anim(file, int.Parse(d.Source.Substring(5)))?.Events ?? new List<Event>())
                    .Where(e => e.Type == 795 && e.Params.U8(1) != 0 || e.Type == 0 && e.S32(0) == 24)
                    .Select(e => (From: (int)Math.Round(e.Start * 30), To: (int)Math.Round(Math.Min(e.End * 30, d.Total))))
                    .OrderBy(w => w.From).ThenBy(w => w.To))
                {
                    int last = held.Count - 1;
                    if (last >= 0 && from <= held[last].To)
                    {
                        held[last] = (held[last].From, Math.Max(to, held[last].To));
                    }
                    else
                    {
                        held.Add((from, to));
                    }
                }
                if (held.Count > 0)
                {
                    lines.Add(d.Source + string.Concat(held.Select(h => $" {h.From}-{h.To}")) + "\n");
                }
            }
            File.WriteAllText(path, string.Concat(lines));
        }
    }
}
