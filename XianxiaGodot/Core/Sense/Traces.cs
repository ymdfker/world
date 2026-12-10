// 感知（阶段 2a）之地面痕迹：力、东西落在地面细格上留下的形——压痕（脚印）、血、灰、翻动过的土。
//   世界只记「哪格、什么料、多深、多大、谁的身体留的、朝哪」；什么意思由看的人认。
//   消退只一条：痕迹的深浅每月被雨冲掉 RainK × 雨量、被植被长没 GrowK × 本格新长的干物质；再被踩一脚磨掉 TrampleK。到 0 删除。
//   脚印浅（几厘米），挖过的土深（挖多深就多深），所以自然一个几个月没、一个几年才平。屋里不淋雨。
using System;
using System.Collections.Generic;
using Xianxia.Rules;

namespace Xianxia.Sense
{
    public enum Stuff : byte { Print, Blood, Ash, Loose }   // 压痕、血、灰、翻动的土

    public sealed class Trace
    {
        public int Fx, Fy; public Stuff Is;
        public long Seq;             // 留下的先后编号（感知按此只收新的）
        public float Depth;          // 米
        public float Size;           // 看得见的大小（米）
        public int Src;              // 留下它的身体（脚印、血）；0 = 不是身体
        public int SrcKind = int.MinValue;
        public float Dx, Dy;         // 朝向（脚印）
        public long Tick;
    }

    public static class Traces
    {
        // ---------- 物理参数（起调） ----------
        public const float RainK = 1e-4f;      // 每 mm 雨冲掉的深浅（米）：一个月 100 mm 冲掉 1 cm
        public const float GrowK = 2e-4f;      // 每 kg/格 新长的干物质盖掉的深浅（米）
        public const float TrampleK = 0.005f;  // 再踩一脚磨掉的深浅（米）
        public const float PrintK = 0.02f;
        static long _seq; public static long LastSeq => System.Threading.Interlocked.Read(ref _seq);
        public static float MaxSize = 1;       // 世上最大的痕迹（米），定找痕迹的范围；留痕时更新     // 60 kg 的身体在土上踩出的深浅（米）

        public static void Leave(Shape s, Trace t)
        {
            if (s == null || t.Depth <= 0 || !Shape.InFine(t.Fx, t.Fy)) return;
            int big = Shape.BigOf(t.Fx, t.Fy);
            if (t.Size > MaxSize) MaxSize = t.Size;
            t.Seq = System.Threading.Interlocked.Increment(ref _seq);
            lock (s.Traces)
            {
                if (!s.Traces.TryGetValue(big, out var l)) s.Traces[big] = l = new List<Trace>();
                if (t.Is == Stuff.Print)   // 踩在旧痕迹上：旧的磨掉一些
                    for (int i = l.Count - 1; i >= 0; i--)
                        if (l[i].Fx == t.Fx && l[i].Fy == t.Fy && (l[i].Depth -= TrampleK) <= 0) l.RemoveAt(i);
                l.Add(t);
                float sz = Seen(t); if (!s.TraceMax.TryGetValue(big, out var mx0) || sz > mx0) s.TraceMax[big] = sz;
            }
        }

        public static float Seen(Trace t) => t.Size * Math.Min(1, t.Depth / Perception.TraceDepthSeen);   // 看上去多大（浅的按比例淡，同 Perception）
        public static IEnumerable<Trace> At(Shape s, int big) => s.Traces.TryGetValue(big, out var l) ? l : (IEnumerable<Trace>)Array.Empty<Trace>();

        // 这一格的地面软不软：还有土（天然土没挖穿，或上面堆了不是石头的料）才踩得出印
        public static bool Soft(Shape s, int fx, int fy)
        {
            int big = Shape.BigOf(fx, fy); var p = s.Get(big);
            if (p != null) { var pile = p.Pile[Shape.LocalOf(fx, fy)]; if (pile.Count > 0) { var m = pile[pile.Count - 1].m; return m != Mat.Stone && m != Mat.Igneous && m != Mat.Ore; } }
            float dug = p != null ? p.Dug[Shape.LocalOf(fx, fy)] : 0;
            return s.Land != null && s.Land.Soil[big] - dug > 0.01f;
        }

        public static void Month(WorldField w)
        {
            var s = w.Shape; if (s == null || s.Traces.Count == 0) return;
            int month = w.Month; var dead = new List<int>();
            foreach (var kv in s.Traces)
            {
                int big = kv.Key; float an = w.Anomaly != null ? w.Anomaly[big] : 0;
                float rain = s.Climate != null ? s.Climate.Rain(big, month, an) : 0;
                float grow = w.Biota != null ? w.Biota.Prod[big] : 0;
                var l = kv.Value;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    var t = l[i]; bool roofed = s.RoomAt(t.Fx, t.Fy) > 0;
                    t.Depth -= (roofed ? 0 : RainK * rain) + GrowK * grow;
                    if (t.Depth <= 0) l.RemoveAt(i);
                }
                if (l.Count == 0) dead.Add(big);
                else { float mx = 0; foreach (var t in l) mx = Math.Max(mx, Seen(t)); s.TraceMax[big] = mx; }
            }
            foreach (var b in dead) { s.Traces.Remove(b); s.TraceMax.Remove(b); }
        }
    }
}
