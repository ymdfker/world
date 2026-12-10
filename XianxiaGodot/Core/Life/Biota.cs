// 生物与养分（阶段 1b-3）：小而多的物种按 10 m 大格记量（干重、可吃部分、主属性灵气、三个平均性状），大而少的是 Body（见 Beast）。
//   养分：每 kg 有机干物质（生物、枯物、东西里的纤维糖脂、腐殖）都含 NutK kg 养分；土里另有游离养分 Nut。
//   账（全部可查）：
//     干物质：Σ生物 + Σ枯物 + 东西有机 + Matter.Humus + 大动物干重 − Added − Fixed + Respired = 常数
//     养分：Σ Nut + NutK × 上面那些干物质 + SeaNut − NutK × Added − Weathered = 常数（风化是唯一来源）
//     灵气：天地 + 地下 + 生物 Qi + 枯物 LitQi + 东西 + 身体 = 常数（吸放都经 WorldField.AddQi，细格同步）
//     水：Water.TotalVolume + 东西里的水 = 常数（蒸腾：地下水 → 海；尸体的水从海里来）
using System;
using Xianxia.Rules;
using Xianxia.Body;

namespace Xianxia.Life
{
    public sealed partial class Biota
    {
        public const float NutK = 0.02f;                 // 每 kg 有机干物质含养分（kg）
        public const float Area = WorldField.CellMeters * WorldField.CellMeters;
        public const float NutPerSoil = 2f;              // 开局土里养分：每格 NutPerSoil ×（1 + 土厚 m）
        public const float WeatherK = 0.01f;             // 风化：每格每月（岩层系数 × 气温 × 湿度 各 ≈1 时）
        public const float LeachK = 0.0005f;             // 径流带走：本月流过的水深（m）× LeachK 的比例，至多 0.3
        // 光合：满光、适宜、叶盖满时每格每月的总固定（毛，维持另扣）干物质 kg。夏季冠层总初级生产 GPP 峰值约 10–15 g C/m²/天（FLUXNET，Falge 2002）
        //   ≈ 25–37 g 干物/m²/天 ≈ 0.75–1.1 kg/m²/月 → 取 90 kg/格/月。（旧值 15 取自草地「年净」生产，把年均、净值当成了满光毛速率）
        public const float PhotoK = 90f;
        public const float Transp = 130f;                // 每 kg 毛固定干物蒸腾的水 kg：生态系统水分利用效率 GPP/蒸散 ≈ 2–4 g C/kg 水（Beer 2009）≈ 7.5 g 干物/kg → 约 130（旧 300 是「每 kg 净长成」的蒸腾系数，PhotoK 改按毛算后同改）
        public const float Dormant = 0.1f;               // 植物不长的月份（太冷、太干）维持耗能打折
        // 长身体的效率（维持已另扣，这里只是「付完维持后多余能量 → 新组织」的合成效率，不是生态的 生产/同化 比）：
        //   动物 k_g ≈ 0.45（长蛋白）–0.75（长脂肪），混合取 0.5（ARC 1980；Blaxter 1989）。Humphreys 1979 的 1–3 % 是 生产/同化，同化里含维持，此处若用它就把维持扣了两遍。
        //   植物 生长产率 ≈ 0.75（合成 1 kg 组织耗掉约 0.25–0.33 kg 糖作生长呼吸；Penning de Vries 1974、Amthor 2000）
        public const float GrowEff = 0.5f, PlantGrowEff = 0.75f;
        public const float Germ = 0.3f, EdRot = 0.03f, LitRot = 0.08f;   // 春（3 月）发芽比例；种子/果每月烂掉；枯物 20 °C 湿透时每月分解
        public const float AbsorbK = 0.05f, LeakK = 0.05f;               // 灵气：每月吸本格灵气的比例（按未满程度）；每月散回的比例
        public const float SelK = 0.3f, MutK = 0.02f;    // 自然选择漂移；变异 ±2%（按新长出部分占比）

        readonly WorldField _f;
        public WorldField F => _f;
        public static readonly Species[] Sp = Species.All;
        public const int NS = Species.Grouped;
        public readonly Layer[] Mass = new Layer[NS], Ed = new Layer[NS], Qi = new Layer[NS];   // 干重 kg；种子/果/块根干重 kg；主属性灵气（稀疏：不在的地方不占内存）
        // Reach：植株上啃得着的那部分干重 kg（叶、嫩枝；根、木、茎基啃不着）。被啃掉的先由新长的补回（功能平衡，Brouwer 1963），所以啃光地上、根还在、能再发
        public readonly Layer[] Reach = new Layer[NS];
        public readonly Layer[] Cold = new Layer[NS], Grow = new Layer[NS], Size = new Layer[NS]; // 平均性状：耐寒 °C、生长速度倍数、体量倍数
        public readonly float[] Nut, Lit, Prod, Ground, WoodLit;   // …；WoodLit：枯物里木质的那部分（灌木、树死下的枝干；是 Lit 的一部分，不另记账）   // …；Ground：上月落到地面的光比例（0–1）          // 土里游离养分 kg；地上枯物干重 kg；本月该格固定的能量（只读）
        public readonly Layer[] LitQi = new Layer[5];
        public readonly Bodies Beasts = new Bodies();
        public double Weathered, Fixed, Respired, Added, SeaNut;
        readonly int[] _byHeight;
        float[] _go, _wg, _inM, _inQ, _inC, _inG, _inZ;   // 扩散用的缓冲（借 WorldField 的公用草稿，见 Biota.Spread）

        Climate Cl => _f.Climate; Water W => _f.Water; Shape S => _f.Shape;

        public Biota(WorldField f)
        {
            _f = f; int n = WorldField.GW * WorldField.GH;
            for (int s = 0; s < NS; s++)
            {
                Mass[s] = new Layer(n); Ed[s] = new Layer(n); Reach[s] = new Layer(n); Qi[s] = new Layer(n); Cold[s] = new Layer(n);
                Grow[s] = new Layer(n, 1); Size[s] = new Layer(n, 1);
            }
            for (int e = 0; e < 5; e++) LitQi[e] = new Layer(n);
            Nut = new float[n]; Lit = new float[n]; Prod = new float[n]; Ground = new float[n]; Array.Fill(Ground, 1f); WoodLit = new float[n];
            for (int i = 0; i < n; i++) if (f.Terrain.Height[i] >= 0) Nut[i] = NutPerSoil * (1 + f.Terrain.Soil[i]);
            _byHeight = new int[Species.Fish]; for (int s = 0; s < _byHeight.Length; s++) _byHeight[s] = s;
            Array.Sort(_byHeight, (a, b) => Sp[b].Height.CompareTo(Sp[a].Height));
            InitHerds();
            _acc = new Acc[WorldField.GH]; for (int y = 0; y < _acc.Length; y++) _acc[y] = new Acc();
        }

        public bool Wet(int i) => W.MeanDepth(i) > 0.5f;      // 平均水深超过半米算水里（积水 + 流过的河道，Water.MeanDepth）
        public bool Land(int i) => _f.Terrain.Height[i] >= 0 && !Wet(i);

        // 外面放进来的（开局、测试）：记 Added
        public void Add(int s, int i, float dry) { if (dry <= 0) return; if (Herds(s)) { Added += AddHerd(s, i, dry); return; } Added += dry; Mass[s][i] += dry; if (Sp[s].Plant) Reach[s][i] += Sp[s].EdibleFrac * dry; }
        // 植物长了 g（kg）：先补被啃掉的叶，补到平衡比例为止；其余按比例
        void Grew(int s, int i, float g)
        {
            if (!Sp[s].Plant || g <= 0) return;
            float M = Mass[s][i], r = Reach[s][i];
            Reach[s][i] = Math.Min(M, r + Math.Min(g, Math.Max(Sp[s].EdibleFrac * g, Sp[s].EdibleFrac * M - r)));
        }
        // 植物按比例少了 d（死、烧自身）：啃得着的同比例少（在减 Mass 之前调）
        void Shrink(int s, int i, float d)
        {
            float M = Mass[s][i]; if (!Sp[s].Plant || M <= 0) return;
            Reach[s][i] = Math.Max(0, Reach[s][i] * (1 - Math.Min(1, d / M)));
        }
        public void AddSeed(int s, int i, float dry) { if (dry <= 0) return; Ed[s][i] += dry; Added += dry; }

        // 开局铺物种：按地方冷暖、干湿放（不自动调用；游戏开天后调一次）
        public void Populate()
        {
            int n = WorldField.GW * WorldField.GH;
            for (int i = 0; i < n; i++)
            {
                if (_f.Terrain.Height[i] < 0) continue;
                if (Wet(i)) { Add(Species.Fish, i, 5); continue; }
                Add(Species.Grass, i, 30); AddSeed(Species.Grain, i, 1); Add(Species.Tuber, i, 2); Add(Species.Shrub, i, 10); Add(Species.Rabbit, i, 0.05f);   // 兔：野兔约 10 只/公顷 × 1.5 kg ≈ 每格 0.15 kg 活重 = 0.05 kg 干
                Add(Cl.Temp(i, 7) < 20 ? Species.Pine : Species.Broad, i, 300);
                if (i % 13 == 0) Add(Species.Fruit, i, 100);
            }
        }

        // ---------- 账 ----------
        public double DryTotal()
        {
            double t = 0;
            for (int s = 0; s < NS; s++) { var m = Mass[s]; var e = Ed[s]; for (int i = 0; i < m.Length; i++) t += (double)m[i] + e[i]; }
            foreach (var v in Lit) t += v;
            var mt = _f.Matter;
            if (mt != null) { foreach (var th in mt.All) t += (double)th.C[1] + th.C[2] + th.C[3] + th.C[(int)Comp.Protein] + th.C[(int)Comp.Humus]; foreach (var v in mt.Humus) t += v; }
            foreach (var b in Beasts.All) if (b.Mass > 0) t += BodyRules.OrgDry(b);   // 一切身体（含人）的有机干物
            return t;
        }
        public double NutTotal() { double t = SeaNut + NutK * DryTotal(); foreach (var v in Nut) t += v; return t; }
        public double QiTotal() { double t = 0; foreach (var a in Qi) for (int i = 0; i < a.Length; i++) t += a[i]; foreach (var a in LitQi) for (int i = 0; i < a.Length; i++) t += a[i]; return t; }
        // 应保持不变的两个数（干物质、养分）
        public (double dry, double nut) Balance() => (DryTotal() - Added - Fixed + Respired, NutTotal() - NutK * Added - Weathered);
        public double Sum(int s) => Mass[s].Sum();

        // ---------- 每月 ----------
        sealed class Acc { public double Fixed, Resp, Weather, Sea; public void Clear() { Fixed = Resp = Weather = Sea = 0; } }
        readonly Acc[] _acc;

        public static readonly double[] Prof = new double[3];   // 诊断耗时 ms：群的预算、各格、扩散
        public void StepMonth(int m)
        {
            int GW = WorldField.GW;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            HerdPre(); Prof[0] += sw.Elapsed.TotalMilliseconds; sw.Restart();
            Par.For(0, WorldField.GH, y => { var a = _acc[y]; a.Clear(); for (int i = y * GW, e = i + GW; i < e; i++) Cell(i, m, a); });
            Prof[1] += sw.Elapsed.TotalMilliseconds; sw.Restart();
            foreach (var a in _acc) { Fixed += a.Fixed; Respired += a.Resp; Weathered += a.Weather; W.Sea += a.Sea; }
            _go = _f.Scratch(0); _wg = _f.Scratch(1); _inM = _f.Scratch(2); _inQ = _f.Scratch(3); _inC = _f.Scratch(4); _inG = _f.Scratch(5); _inZ = _f.Scratch(6);
            if (m == 3) Germinate();
            sw.Restart(); for (int s = 0; s < NS; s++) if (Herds(s)) MoveHerd(s); Prof[2] += sw.Elapsed.TotalMilliseconds;
            Leach();
        }

        // ---------- 共用的物理小函数 ----------
        public static float TempFit(Species sp, float T, float cold)
        {
            if (T <= 0 && sp.Plant) return 0;          // 冻土不长
            float d = (T - (sp.TOpt - cold)) / sp.TWidth; return Math.Max(0, 1 - d * d);
        }
        public static float ColdF(Species sp, float T, float cold) => 1 + Math.Max(0, Math.Abs(T - (sp.TOpt - cold)) - 0.5f * sp.TWidth) / sp.TWidth;
        public static float SeasonLight(int m) => 0.6f - 0.4f * MathF.Cos(2 * MathF.PI * (m - 1) / 12f);
        static float RockWeather(RockKind r) => r == RockKind.Igneous ? 1.5f : r == RockKind.Ore ? 0.8f : 1f;
        static float Noise(int i, long t, int k)
        {
            unchecked
            {
                uint h = (uint)i * 0x9E3779B1u ^ (uint)t * 0x85EBCA77u ^ (uint)k * 0xC2B2AE3Du;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h / 2147483648f - 1;
            }
        }
        // 屋顶、墙柱挡掉的光：细格里有顶或实心构件的比例
        float Roofed(int i)
        {
            if (S == null || !S.Owned[i]) return 0;
            var p = S.Get(i); if (p == null) return 0;
            int c = 0; for (int k = 0; k < Patch.NN; k++) if (p.Parts[k].Kind == PartKind.Roof || Shape.Solid(p.Parts[k])) c++;
            return c / (float)Patch.NN;
        }
    }
}
