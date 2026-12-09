// 阶段 4a：历史。每年一行快照、每件大事一行；纯文本存文件，读回得同样的对象（4b 读来画，也作开局前「后台跑历史」）。
//   快照：Y 年 人口 年龄五段 各群(群:人数:x:y) 身上存粮可消化kg 大兽(种:只) 可摘草木干重kg 做法(会的人数:做法) 本年死因(数:因) 守恒四账
//   大事：E 月 类 甲 乙 说明（生、死、给、给亲、夺、新做法、初遇）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Xianxia.Worlds
{
    public sealed class Event
    {
        public long Tick; public string Kind; public int A, B; public string Text = "";
        public string Line() => $"E\t{Tick}\t{Kind}\t{A}\t{B}\t{History.Esc(Text)}";
    }
    public sealed class Snap
    {
        public int Year; public long Tick; public int Pop; public int[] Ages = new int[5];
        public List<(int g, int n, float x, float y)> Groups = new List<(int, int, float, float)>();
        public float Food; public SortedDictionary<string, int> Beasts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public double Ripe; public SortedDictionary<string, int> Know = new SortedDictionary<string, int>(StringComparer.Ordinal), Deaths = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public double[] Ledger = new double[4];   // 灵气、干物、养分、水（与开局之差）
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        static string D(SortedDictionary<string, int> d) => string.Join("|", d.Select(kv => $"{kv.Value}:{History.Esc(kv.Key)}"));
        static SortedDictionary<string, int> PD(string s)
        {
            var d = new SortedDictionary<string, int>(StringComparer.Ordinal); if (s.Length == 0) return d;
            foreach (var p in s.Split('|')) { int k = p.IndexOf(':'); d[History.Unesc(p.Substring(k + 1))] = int.Parse(p.Substring(0, k), I); }
            return d;
        }
        public string Line() => string.Join("\t", new[] { "Y", Year.ToString(I), Tick.ToString(I), Pop.ToString(I), string.Join(",", Ages.Select(a => a.ToString(I))),
            string.Join("|", Groups.Select(g => $"{g.g}:{g.n}:{g.x.ToString("F1", I)}:{g.y.ToString("F1", I)}")), Food.ToString("F1", I), D(Beasts), Ripe.ToString("F0", I), D(Know), D(Deaths),
            string.Join(",", Ledger.Select(v => v.ToString("G6", I))) });
        public static Snap Parse(string[] f)
        {
            var s = new Snap { Year = int.Parse(f[1], I), Tick = long.Parse(f[2], I), Pop = int.Parse(f[3], I), Ages = f[4].Split(',').Select(x => int.Parse(x, I)).ToArray() };
            if (f[5].Length > 0) foreach (var g in f[5].Split('|')) { var p = g.Split(':'); s.Groups.Add((int.Parse(p[0], I), int.Parse(p[1], I), float.Parse(p[2], I), float.Parse(p[3], I))); }
            s.Food = float.Parse(f[6], I); s.Beasts = PD(f[7]); s.Ripe = double.Parse(f[8], I); s.Know = PD(f[9]); s.Deaths = PD(f[10]);
            s.Ledger = f[11].Split(',').Select(x => double.Parse(x, I)).ToArray();
            return s;
        }
    }

    public sealed class History
    {
        public readonly List<Snap> Years = new List<Snap>();
        public readonly List<Event> Events = new List<Event>();
        public void Add(Event e) { lock (Events) Events.Add(e); }
        public static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("|", "\\p");
        public static string Unesc(string s) => s.Replace("\\p", "|").Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\\", "\\");
        public string Text()
        {
            var sb = new StringBuilder("# 4a 历史 v1\n");
            foreach (var y in Years) sb.Append(y.Line()).Append('\n');
            foreach (var e in Events) sb.Append(e.Line()).Append('\n');
            return sb.ToString();
        }
        public void Save(string path) => File.WriteAllText(path, Text(), new UTF8Encoding(false));
        public static History Parse(string text)
        {
            var h = new History();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                if (f[0] == "Y") h.Years.Add(Snap.Parse(f));
                else if (f[0] == "E") h.Events.Add(new Event { Tick = long.Parse(f[1], CultureInfo.InvariantCulture), Kind = f[2], A = int.Parse(f[3]), B = int.Parse(f[4]), Text = Unesc(f[5]) });
            }
            return h;
        }
        public static History Load(string path) => Parse(File.ReadAllText(path));
    }
}
