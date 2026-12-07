using System.Collections.Generic;
// 开发诊断（只读）：由 DevBridge 的 probe 指令调用，返回一行文字
using System.Linq;
using System.Text;
using UnityEngine;

namespace Xianxia.EditorTools
{
    public static class DevProbe
    {
        // 运行中让玩家打坐 / 起身
        public static string SitOn() { var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行"; w.SetMeditating(true); return "打坐 " + w.PlayerT.position; }
        public static string SitOff() { var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行"; w.SetMeditating(false); return "起身"; }
        public static string Clock() => $"帧 {Time.frameCount} 时间 {Time.time:F1} 后台运行 {Application.runInBackground} 暂停 {UnityEditor.EditorApplication.isPaused}";
        // 编辑器失去焦点时运行模式也照常走（只对本次运行生效）
        public static string RunBg() { Application.runInBackground = true; return Clock(); }
        public static string PlayerPos()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var p = w.PlayerT.position; var f = w.PlayerT.forward;
            var sit = w.PlayerT.GetComponent<Xianxia.Game.SitPose>();
            return $"玩家 {p.x:F1} {p.y:F1} {p.z:F1} 朝向 {Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg:F0}° 盘坐权重 {(sit != null ? sit.Weight : -1):F2}";
        }

        // 盘坐调试：以玩家本地坐标（x 右 / y 上 / z 前）列出关键骨骼位置
        static string Loc(Transform root, Animator a, HumanBodyBones b)
        {
            var t = a.GetBoneTransform(b); if (t == null) return b + "=无";
            var p = root.InverseTransformPoint(t.position);
            return $"{b}=({p.x:F2},{p.y:F2},{p.z:F2})";
        }
        static readonly HumanBodyBones[] Key = { HumanBodyBones.Hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.Head };
        public static string Bones()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.PlayerT.GetComponentInChildren<Animator>();
            return string.Join(" ", Key.Select(b => Loc(w.PlayerT, a, b)));
        }
        // 每块腿/手臂肌肉从全 0 姿势单独推到 -1 / +1，看膝盖、脚、手往哪走
        public static string Sweep()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.PlayerT.GetComponentInChildren<Animator>();
            var h = new HumanPoseHandler(a.avatar, a.transform);
            var pose = new HumanPose(); h.GetHumanPose(ref pose);
            var names = HumanTrait.MuscleName;
            string[] test = { "Left Upper Leg Front-Back", "Left Upper Leg In-Out", "Left Upper Leg Twist In-Out", "Left Lower Leg Stretch", "Left Lower Leg Twist In-Out", "Left Arm Down-Up", "Left Arm Front-Back", "Left Forearm Stretch", "Spine Front-Back" };
            var sb = new StringBuilder();
            var root = w.PlayerT;
            foreach (var m in test)
            {
                int i = System.Array.IndexOf(names, m);
                sb.Append("\n").Append(m).Append(": ");
                foreach (float v in new[] { -1f, 0f, 1f })
                {
                    for (int k = 0; k < pose.muscles.Length; k++) pose.muscles[k] = 0;
                    pose.muscles[i] = v;
                    h.SetHumanPose(ref pose);
                    sb.Append($" [{v:+0;-0;0}] ").Append(Loc(root, a, HumanBodyBones.LeftLowerLeg)).Append(" ").Append(Loc(root, a, HumanBodyBones.LeftFoot)).Append(" ").Append(Loc(root, a, HumanBodyBones.LeftHand));
                }
            }
            h.Dispose();
            return sb.ToString();
        }

        // 盘坐拟合：给定膝、脚、肘、手在"臀部为原点、玩家朝向为轴"的目标位置，坐标下降搜肌肉值
        // 与 SitPose 运行时完全同一路径（改肌肉 → SetHumanPose → 放回根节点和臀部）
        public static string FitLotus() => Fit(1f);
        public static string FitLotusWide() => Fit(1.6f);
        static string Fit(float lim)
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.PlayerT.GetComponentInChildren<Animator>();
            var root = a.transform; var hips = a.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 rp = root.position; Quaternion rr = root.rotation; Vector3 hp = hips.position; Quaternion hr = hips.rotation;
            var h = new HumanPoseHandler(a.avatar, root);
            var pose = new HumanPose(); h.GetHumanPose(ref pose);
            var baseM = (float[])pose.muscles.Clone();
            var names = HumanTrait.MuscleName;
            int M(string n) => System.Array.IndexOf(names, n);
            // 固定值：脊柱正、头微低
            var fixedVals = new (string, float)[] { ("Spine Front-Back", 0f), ("Chest Front-Back", 0f), ("UpperChest Front-Back", 0f), ("Spine Left-Right", 0f), ("Chest Left-Right", 0f), ("Spine Twist Left-Right", 0f), ("Chest Twist Left-Right", 0f), ("Neck Nod Down-Up", 0f), ("Head Nod Down-Up", 0f), ("Head Turn Left-Right", 0f), ("Head Tilt Left-Right", 0f) };
            foreach (var (n, v) in fixedVals) { int i = M(n); if (i >= 0) baseM[i] = v; }
            Vector3 Rel(HumanBodyBones b) { var t = a.GetBoneTransform(b); return Quaternion.Inverse(rr) * (t.position - hp); }
            void Apply(float[] m)
            {
                System.Array.Copy(m, pose.muscles, m.Length);
                h.SetHumanPose(ref pose);
                root.SetPositionAndRotation(rp, rr); hips.SetPositionAndRotation(hp, hr);
            }
            var sb = new StringBuilder();
            foreach (var side in new[] { "Left", "Right" })
            {
                float sx = side == "Left" ? -1 : 1;
                var legs = new[] { $"{side} Upper Leg Front-Back", $"{side} Upper Leg In-Out", $"{side} Upper Leg Twist In-Out", $"{side} Lower Leg Stretch" };
                var arms = new[] { $"{side} Shoulder Down-Up", $"{side} Shoulder Front-Back", $"{side} Arm Down-Up", $"{side} Arm Front-Back", $"{side} Arm Twist In-Out", $"{side} Forearm Stretch" };
                var knee = side == "Left" ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
                var foot = side == "Left" ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                var elbow = side == "Left" ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
                var hand = side == "Left" ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
                // 目标（米）：膝盖向外向前贴地，脚收到对侧大腿下；左脚在前、右脚在后
                Vector3 tKnee = new Vector3(sx * 0.40f, -0.06f, 0.27f);
                Vector3 tFoot = new Vector3(-sx * 0.06f, -0.10f, side == "Left" ? 0.34f : 0.22f);
                Vector3 tElbow = new Vector3(sx * 0.21f, 0.20f, 0.06f);
                Vector3 tHand = new Vector3(sx * 0.07f, 0.07f, 0.24f);
                foreach (var (ms, cost) in new (string[], System.Func<float>)[] {
                    (legs, () => (Rel(knee) - tKnee).sqrMagnitude + (Rel(foot) - tFoot).sqrMagnitude),
                    (arms, () => 0.5f * (Rel(elbow) - tElbow).sqrMagnitude + (Rel(hand) - tHand).sqrMagnitude) })
                {
                    var idx = ms.Select(M).ToArray();
                    // 多个起点（防止卡在局部最优），取最好的
                    var starts = new List<float[]> { idx.Select(i => baseM[i]).ToArray() };
                    var rnd = new System.Random(7);
                    for (int s = 0; s < 10; s++) starts.Add(idx.Select(_ => (float)(rnd.NextDouble() * 2 - 1)).ToArray());
                    float best = float.MaxValue; float[] bestV = null;
                    foreach (var st in starts)
                    {
                        for (int j = 0; j < idx.Length; j++) baseM[idx[j]] = st[j];
                        Apply(baseM); float cur = cost();
                        foreach (float step in new[] { 0.4f, 0.2f, 0.1f, 0.05f, 0.02f, 0.01f })
                            for (int iter = 0; iter < 20; iter++)
                            {
                                bool improved = false;
                                foreach (int i in idx)
                                    foreach (float d in new[] { step, -step })
                                    {
                                        float old = baseM[i];
                                        baseM[i] = Mathf.Clamp(old + d, -lim, lim);
                                        Apply(baseM); float c = cost();
                                        if (c < cur - 1e-6f) { cur = c; improved = true; }
                                        else baseM[i] = old;
                                    }
                                if (!improved) break;
                            }
                        if (cur < best) { best = cur; bestV = idx.Select(i => baseM[i]).ToArray(); }
                    }
                    for (int j = 0; j < idx.Length; j++) baseM[idx[j]] = bestV[j];
                    sb.Append($"\n误差 {Mathf.Sqrt(best):F3}m: ");
                    foreach (int i in idx) sb.Append($"(\"{names[i]}\", {baseM[i]:F2}f), ");
                }
                Apply(baseM);
                sb.Append($"\n  {side} 膝{Rel(knee):F2} 脚{Rel(foot):F2} 肘{Rel(elbow):F2} 手{Rel(hand):F2}");
            }
            h.Dispose();
            return sb.ToString();
        }

        // 草的阴影 / 远处缩小 开关实验（改的是草材质，测试完要还原）
        static IEnumerable<Material> DetailMats()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            return t.terrainData.detailPrototypes.Where(d => d.prototype != null)
                .Select(d => d.prototype.GetComponentInChildren<Renderer>()?.sharedMaterial).Where(m => m != null).Distinct();
        }
        public static string DetailShadowOff() { foreach (var m in DetailMats()) m.SetShaderPassEnabled("ShadowCaster", false); return "草阴影关"; }
        public static string DetailShadowOn() { foreach (var m in DetailMats()) m.SetShaderPassEnabled("ShadowCaster", true); return "草阴影开"; }
        static readonly Dictionary<string, float> _fade = new Dictionary<string, float>();
        public static string DetailFadeOff() { foreach (var m in DetailMats()) { _fade[m.name] = m.GetFloat("_FadeEnd"); m.SetFloat("_FadeEnd", 0); } return "草缩小关 " + string.Join(",", _fade.Values); }
        public static string DetailFadeOn() { foreach (var m in DetailMats()) if (_fade.TryGetValue(m.name, out var v)) m.SetFloat("_FadeEnd", v); return "草缩小开"; }
        public static string TerrainInfo() { var t = Object.FindAnyObjectByType<Terrain>(); return $"detailDist={t.detailObjectDistance} density={t.detailObjectDensity} shadowDist={QualitySettings.shadowDistance} urpShadow={(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.shadowDistance} cascades={(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.shadowCascadeCount}"; }

        // 从镇中心往北采样地形高度和坡度，看镇台边缘
        public static string Profile()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            var sb = new StringBuilder($"basemapDist={t.basemapDistance} heightRes={t.terrainData.heightmapResolution} size={t.terrainData.size} |");
            for (float z = 200; z <= 330; z += 4)
            {
                var p = new Vector3(455, 0, z);
                float h = t.SampleHeight(p) + t.transform.position.y;
                var n = t.terrainData.GetInterpolatedNormal((p.x - t.transform.position.x) / t.terrainData.size.x, (p.z - t.transform.position.z) / t.terrainData.size.z);
                sb.Append($" z{z:F0}:{h:F2}/{(1 - n.y):F3}");
            }
            return sb.ToString();
        }

        // 水墨后处理 / 主光阴影 开关实验
        static UnityEngine.Rendering.Universal.FullScreenPassRendererFeature Ink() =>
            UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>("Assets/Settings/XianxiaRenderer.asset")
                .rendererFeatures.OfType<UnityEngine.Rendering.Universal.FullScreenPassRendererFeature>().FirstOrDefault(f => f.name == "InkWash");
        public static string QiState()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.Player; var b = w.QiFx.BodyOf(a);
            int cx = (int)a.X, cy = (int)a.Y;
            var here = string.Join(" ", Enumerable.Range(0, 5).Select(e => $"{Xianxia.Rules.WuXing.Names[e]}{w.Field.At(cx, cy, (Xianxia.Rules.Element)e):F1}"));
            return $"打坐 {a.Meditating} 境界 {a.RealmName} 已开 {a.Opened}/亲近 {Xianxia.Rules.Meridians.Affine(a.XueElem)} 灵气 {a.Qi:F1}/还需 {w.Sim.PushNeed(a, a.XueTarget):F1} 上月吸纳 {a.LastGain:F3} 光效速度 {(b != null ? b.Rate : -1):F3} 显示 {(b != null ? b.Show : -1):F2} 灵根 {a.TalentLabel} 脚下 {here} 年 {w.Sim.Year}";
        }
        // 把玩家传送到最近的灵脉旁（测试打坐光效），返回 "x y z" 方便截图脚本摆相机
        public static string GoVein()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.Player;
            var v = w.Field.Veins.Where(x => a.Eff[(int)x.E] > 0).OrderBy(x => (x.X - a.X) * (x.X - a.X) + (x.Y - a.Y) * (x.Y - a.Y)).FirstOrDefault();
            if (v == null) return "附近没有能吸的灵脉";
            var c = w.CellToWorld(v.X + 0.5f, v.Y + 0.5f);
            var p = w.CellToWorld(v.X + 0.5f, v.Y + 0.5f - 0.7f) + Vector3.up * 0.2f;   // 泉眼南边 7 米，面朝灵泉
            var cc = w.PlayerT.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            w.PlayerT.SetPositionAndRotation(p, Quaternion.identity);
            if (cc != null) cc.enabled = true;
            a.X = a.Tx = v.X + 0.5f; a.Y = a.Ty = v.Y + 0.5f;
            return $"POS {p.x:F1} {p.y:F1} {p.z:F1} 泉眼 {c.x:F1} {c.y:F1} {c.z:F1} 灵脉 {Xianxia.Rules.WuXing.Names[(int)v.E]} 产出 {v.Seep:F1}";
        }
        // 在玩家南边摆一排修士，各演一种行为（放慢 3 倍），返回每个位置方便截图
        static int _stage;
        public static string StageActs()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            Xianxia.Game.NpcActs.DurScale = 6;
            var me = w.Player;
            var pool = w.Sim.Agents.Where(a => a.Alive && !a.IsPlayer && !a.InRealtimeDuel)
                .OrderBy(a => (a.X - me.X) * (a.X - me.X) + (a.Y - me.Y) * (a.Y - me.Y)).Take(11).ToList();
            if (pool.Count < 11) return "人不够 " + pool.Count;
            var P = w.PlayerT.position;
            var c0 = w.CellToWorld(0, 0); var c1 = w.CellToWorld(1, 1);
            float sx = c1.x - c0.x, sz = c1.z - c0.z;
            var A = Xianxia.Sim.Act.Alchemy;
            var plan = new (Xianxia.Sim.Act act, int with, string note, float dx, float dz)[]
            {
                (Xianxia.Sim.Act.Alchemy, -1, "炼成「回春」丹 3 枚", -11f, 0),
                (Xianxia.Sim.Act.Forge, -1, "炼成青锋剑", -6.5f, 0),
                (Xianxia.Sim.Act.Harvest, -1, "120 年木属性灵药", -3f, 0),
                (Xianxia.Sim.Act.Mine, -1, "赤铜矿", -0.5f, 0),
                (Xianxia.Sim.Act.Trade, 5, "卖出灵药", 2.5f, 0), (Xianxia.Sim.Act.Trade, 4, "买入灵药", 4.6f, 0),
                (Xianxia.Sim.Act.Teach, 7, "传授丹方", 7.5f, 0), (Xianxia.Sim.Act.Apprentice, 6, "听师父讲丹道", 9.7f, 0),
                (Xianxia.Sim.Act.Fight, 9, "出手得手", 12.5f, 0), (Xianxia.Sim.Act.Fight, 8, "遭袭落败", 15.5f, 0),
                (Xianxia.Sim.Act.Insight, -1, "顿悟「青木长生诀」", 18.5f, 0),
            };
            _stage++; _stageP = P + new Vector3(0, 0, -6);
            var sb = new System.Text.StringBuilder("STAGE");
            for (int i = 0; i < plan.Length; i++)
            {
                var a = pool[i];
                var pos = P + new Vector3(plan[i].dx, 0, -6 + plan[i].dz);
                pos.y = w.GroundY(pos.x, pos.z);
                a.X = a.PX = a.Tx = (pos.x - c0.x) / sx; a.Y = a.PY = a.Ty = (pos.z - c0.z) / sz;
                var b = w.Avatars.Ensure(a);
                b.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, 180, 0));
                b.Vel = Vector3.zero;
                a.Doing = plan[i].act; a.DoingNote = plan[i].note; a.DoingWith = plan[i].with >= 0 ? pool[plan[i].with].Id : 0;
                a.DoingElem = plan[i].act == Xianxia.Sim.Act.Harvest ? 1 : plan[i].act == A ? 3 : -1;
                a.DoingTick = -1000 - _stage * 20 - i;
                b.ActUntil = 0;
                sb.Append($" {pos.x:F1},{pos.y:F1},{pos.z:F1}");
            }
            return sb.ToString();
        }
        static Vector3 _stageP; static int _camIdx;
        // 把主相机停在演示排的某一段前面（关掉跟随），用游戏画面截图就能拍到头顶标签；每调一次换下一段
        public static string CamStage()
        {
            var cam = Camera.main; if (cam == null) return "没相机";
            foreach (var mb in cam.GetComponents<Behaviour>()) if (mb.GetType().Name == "CinemachineBrain") mb.enabled = false;
            float[] xs = { 14.5f, 3.5f, -8.5f };
            float x = xs[_camIdx++ % xs.Length];
            var w = Xianxia.Game.WorldRuntime.I;
            var tgt = _stageP + new Vector3(x, 0, 0); tgt.y = w.GroundY(tgt.x, tgt.z) + 0.9f;
            var cp = tgt + new Vector3(0.5f, 2.4f, -8.5f); cp.y = Mathf.Max(cp.y, w.GroundY(cp.x, cp.z) + 1.5f);
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(tgt - cp));
            return $"相机 {cp} 看 {tgt}";
        }
        public static string CamFree()
        {
            var cam = Camera.main; if (cam == null) return "没相机";
            foreach (var mb in cam.GetComponents<Behaviour>()) if (mb.GetType().Name == "CinemachineBrain") mb.enabled = true;
            return "相机恢复跟随";
        }
        // 让所有正在演的事快进到快结束（下一帧触发成丹、炸炉之类的收尾光效）
        public static string ActsFF()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            int n = 0;
            foreach (var b in w.Avatars.Active.Values)
                if (b.Acting) { float D = b.ActUntil - b.ActStart; b.ActStart = Time.time - 0.84f * D; b.ActUntil = Time.time + 0.16f * D; n++; }
            return "快进 " + n;
        }
        public static string FxCount()
        {
            var fx = Xianxia.Game.QiFx.I; if (fx == null) return "没有 QiFx";
            var t = fx.GetType(); var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var motes = t.GetField("_motes", bf).GetValue(fx) as System.Collections.ICollection;
            return $"光点 {motes?.Count} 世界层 {t.GetField("_nW", bf)?.GetValue(fx)} 内视层 {t.GetField("_nI", bf)?.GetValue(fx)}";
        }
        // ---------- 玩家炼丹炼器测试 ----------
        static Xianxia.Game.PlayerCraft Craft => Xianxia.Game.WorldRuntime.I?.Craft;
        // 测试用：造一株药（所含灵气全放在药种的主属性上；调试工具凭空造物，不计守恒）
        static Xianxia.Sim.HerbItem MkHerb(string sp, float p, float age, int e = -1)
        {
            var h = new Xianxia.Sim.HerbItem { Sp = sp, Age = age, M = 1 };
            h.Q[e >= 0 ? e : (int)Xianxia.Rules.Herbs.Get(sp).Main] = p;
            return h;
        }
        public static string CraftKit()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var P = w.Player;
            foreach (var sp in new[] { "qingling", "qingling", "qingling", "chiyan", "chiyan", "hantan", "huangjing", "zizhi", "huolong" })
                P.Bag.Add(MkHerb(sp, 36, 50));
            foreach (var (id, n) in new[] { ("jinggang", 4), ("chitong", 3), ("fantie", 3), ("qingmu", 2), ("jinjing", 2), ("hantie", 2) })
                P.Ores.Add(new Xianxia.Sim.OreStack { Id = id, N = n });
            return $"灵药 {P.Bag.Count} 株 矿材 {P.Ores.Sum(o => o.N)} 份 神识 {P.Shenshi}";
        }
        public static string AlcStart()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            w.UI.OpenCraft(Xianxia.Game.PlayerCraft.Kind.Alchemy);
            var C = Craft; if (C.Mode != Xianxia.Game.PlayerCraft.Kind.Alchemy) return "没能进入炼丹";
            C.FireSet = 30; C.Speed = 4;
            C.StartFurnace(new List<(string, int)> { ("qingling", 4), ("chiyan", 2), ("hantan", 2) }, null);
            return AlcState();
        }
        public static string AlcState()
        {
            var C = Craft; if (C == null) return "没在运行";
            var f = C.Furnace;
            return f == null ? $"无炉 {C.AlcMsg}" : $"炉温 {f.T:F0} 火 {f.Fire:F0} 时 {f.Time:F1} 池 {string.Join(",", f.Pool.Select(x => x.ToString("F0")))} 负荷 {f.Load:F0}/{f.Shenshi:F0} 相克 {f.KeDone.Sum():F1} 焦 {f.Charred:F1} | {C.AlcMsg}";
        }
        public static string AlcCool() { Craft.FireSet = 10; return AlcState(); }
        public static string AlcCollect() { Craft.Collect(); return AlcState(); }
        public static string AlcBoom()
        {
            var C = Craft;
            if (!C.Burning) C.StartFurnace(new List<(string, int)> { ("qingling", 2), ("chiyan", 1) }, null);
            C.FireSet = 40; C.Furnace.T = 897;
            return AlcState();
        }
        public static string CraftExit() { Xianxia.Game.WorldRuntime.I?.UI.CloseCraft(); return "离开"; }
        static string Forge(Xianxia.Sim.Design d, string name)
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            w.UI.OpenCraft(Xianxia.Game.PlayerCraft.Kind.Forge);
            var C = Craft; if (C.Mode != Xianxia.Game.PlayerCraft.Kind.Forge) return "没能进入炼器";
            C.BeginForge(d, name);
            return $"开炉 {C.Forging} {C.FrgMsg}";
        }
        public static string ForgeSword() { var d = new Xianxia.Sim.Design { Shape = Xianxia.Rules.ShapeKind.Rod, Template = Xianxia.Sim.ArtTemplate.Emit, Power = 8 }; d.Parts.Add(("jinggang", 2)); d.Parts.Add(("chitong", 1)); return Forge(d, "青锋"); }
        public static string ForgeRing() { var d = new Xianxia.Sim.Design { Shape = Xianxia.Rules.ShapeKind.Disc, Template = Xianxia.Sim.ArtTemplate.None, Power = 4 }; d.Parts.Add(("jinjing", 1)); d.Parts.Add(("hantie", 2)); return Forge(d, "寒金环"); }
        public static string ForgeBurn() { var d = new Xianxia.Sim.Design { Shape = Xianxia.Rules.ShapeKind.Rod, Template = Xianxia.Sim.ArtTemplate.Emit, Power = 8 }; d.Parts.Add(("qingmu", 1)); d.Parts.Add(("jinjing", 1)); d.Parts.Add(("fantie", 1)); return Forge(d, null); }
        public static string ForgeCrack() { var d = new Xianxia.Sim.Design { Shape = Xianxia.Rules.ShapeKind.Rod, Template = Xianxia.Sim.ArtTemplate.Emit, Power = 30 }; d.Parts.Add(("fantie", 1)); return Forge(d, null); }
        public static string ForgeMsg() => Craft?.FrgMsg ?? "没在运行";
        public static string CraftCheck()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var pt = w.PlayerT;
            var pi = pt.GetComponent<UnityEngine.InputSystem.PlayerInput>();
            var cam = Camera.main;
            var brain = cam != null ? cam.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "CinemachineBrain") : null;
            var sit = pt.GetComponent<Xianxia.Game.SitPose>();
            return $"模式 {w.Craft.Mode} 输入 {(pi != null ? pi.enabled + " 设备" + pi.devices.Count + " 动作表" + pi.currentActionMap?.name + " 启用" + pi.currentActionMap?.enabled : "无")} 镜头跟随 {brain?.enabled} 坐姿 {sit?.sitting}/{sit?.preset} 光标 {Cursor.lockState} 炉 {w.Craft.Burning}";
        }
        public static string ActsNear()
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var P = w.PlayerT.position;
            return string.Join(" | ", w.Avatars.Active.Values.Where(b => b.A != null).OrderBy(b => (b.transform.position - P).sqrMagnitude).Take(12)
                .Select(b => $"{b.A.Name}{(int)(b.transform.position - P).magnitude}m {b.A.Doing}/{b.ShowAct}{(b.Acting ? "演" : "")}{(b.Cultivating ? "修" : "")}{(b.Prop != null ? "炉" : "")}"));
        }
        public static string InkBeforeTransparent() { var f = Ink(); f.injectionPoint = UnityEngine.Rendering.Universal.FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents; UnityEditor.EditorUtility.SetDirty(f); UnityEditor.AssetDatabase.SaveAssets(); return "水墨改到透明物体之前 " + f.injectionPoint; }
        public static string InkOff() { Ink().SetActive(false); return "水墨关"; }
        public static string InkOn() { Ink().SetActive(true); return "水墨开"; }
        static Light Sun() => Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
        public static string SunShadowOff() { Sun().shadows = LightShadows.None; return "阴影关"; }
        public static string SunShadowOn() { Sun().shadows = LightShadows.Soft; return "阴影开"; }
        public static string InkParams()
        {
            var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/Guofeng/InkWash.mat");
            if (m == null) return "无材质";
            var sb = new StringBuilder();
            for (int i = 0; i < m.shader.GetPropertyCount(); i++)
            {
                var n = m.shader.GetPropertyName(i); var ty = m.shader.GetPropertyType(i);
                sb.Append(n).Append('=').Append(ty == UnityEngine.Rendering.ShaderPropertyType.Color ? m.GetColor(n).ToString("F2") : ty == UnityEngine.Rendering.ShaderPropertyType.Texture ? "tex" : m.GetFloat(n).ToString("F4")).Append(' ');
            }
            return sb.ToString();
        }

        // 新放进 Packages/ 的内嵌包（UniVRM）让包管理器重新解析
        public static string ResolvePackages() { UnityEditor.PackageManager.Client.Resolve(); return "包管理器重新解析"; }
        public static string HasVrm()
        {
            var t = System.AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch { return new System.Type[0]; } })
                .Where(x => x.FullName == "VRM.VRMMeta" || x.FullName == "UniGLTF.GltfData" || x.FullName == "MToon.Utils").Select(x => x.FullName + "@" + x.Assembly.GetName().Name);
            var sh = Shader.Find("VRM/MToon");
            return "类型: " + string.Join(", ", t) + " | MToon shader: " + (sh != null ? sh.name + " supported=" + sh.isSupported : "无");
        }

        // 通用姿势拟合：squat（蹲下采药挖矿）/ cast（双掌前推，炼器斗法）。输出可直接贴进 SitPose 的表
        public static string FitSquat() => FitPose("squat");
        public static string FitCast() => FitPose("cast");
        static string FitPose(string kind)
        {
            var w = Xianxia.Game.WorldRuntime.I; if (w == null) return "没在运行";
            var a = w.PlayerT.GetComponentInChildren<Animator>();
            var root = a.transform; var hips = a.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 rp = root.position; Quaternion rr = root.rotation; Vector3 hp = hips.position; Quaternion hr = hips.rotation;
            var h = new HumanPoseHandler(a.avatar, root);
            var pose = new HumanPose(); h.GetHumanPose(ref pose);
            var names = HumanTrait.MuscleName;
            var baseM = new float[pose.muscles.Length];   // 从全 0（中立站姿）出发
            int M(string n) => System.Array.IndexOf(names, n);
            Vector3 Rel(HumanBodyBones b) { var t = a.GetBoneTransform(b); return Quaternion.Inverse(rr) * (t.position - hp); }
            void Apply(float[] m) { System.Array.Copy(m, pose.muscles, m.Length); h.SetHumanPose(ref pose); root.SetPositionAndRotation(rp, rr); hips.SetPositionAndRotation(hp, hr); }
            float Search(int[] idx, float[] lims, System.Func<float> cost)
            {
                var rnd = new System.Random(11);
                float best = float.MaxValue; float[] bestV = null;
                for (int st = 0; st < 12; st++)
                {
                    for (int j = 0; j < idx.Length; j++) baseM[idx[j]] = st == 0 ? 0 : (float)(rnd.NextDouble() * 2 - 1) * lims[j];
                    Apply(baseM); float cur = cost();
                    foreach (float step in new[] { 0.4f, 0.2f, 0.1f, 0.05f, 0.02f, 0.01f })
                        for (int it = 0; it < 20; it++)
                        {
                            bool imp = false;
                            for (int j = 0; j < idx.Length; j++)
                                foreach (float d in new[] { step, -step })
                                {
                                    int i = idx[j]; float old = baseM[i];
                                    baseM[i] = Mathf.Clamp(old + d, -lims[j], lims[j]);
                                    Apply(baseM); float c = cost();
                                    if (c < cur - 1e-6f) { cur = c; imp = true; } else baseM[i] = old;
                                }
                            if (!imp) break;
                        }
                    if (cur < best) { best = cur; bestV = idx.Select(i => baseM[i]).ToArray(); }
                }
                for (int j = 0; j < idx.Length; j++) baseM[idx[j]] = bestV[j];
                return Mathf.Sqrt(best);
            }
            var sb = new StringBuilder($"【{kind}】");
            var used = new List<int>();
            foreach (var side in new[] { "Left", "Right" })
            {
                float sx = side == "Left" ? -1 : 1;
                var L = side == "Left";
                var knee = L ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
                var foot = L ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                var elbow = L ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
                var hand = L ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
                if (kind == "squat")
                {
                    var legs = new[] { $"{side} Upper Leg Front-Back", $"{side} Upper Leg In-Out", $"{side} Upper Leg Twist In-Out", $"{side} Lower Leg Stretch", $"{side} Foot Up-Down" }.Select(M).ToArray();
                    Vector3 tK = new Vector3(sx * 0.17f, 0.10f, 0.36f), tF = new Vector3(sx * 0.15f, -0.26f, 0.06f);
                    float e = Search(legs, new[] { 1.6f, 1f, 1f, 1.2f, 1f }, () => (Rel(knee) - tK).sqrMagnitude + (Rel(foot) - tF).sqrMagnitude);
                    sb.Append($" 腿误差{e:F3}"); used.AddRange(legs);
                }
                var arms = new List<string> { $"{side} Shoulder Down-Up", $"{side} Shoulder Front-Back", $"{side} Arm Down-Up", $"{side} Arm Front-Back", $"{side} Arm Twist In-Out", $"{side} Forearm Stretch" };
                var lims = new List<float> { 0.6f, 0.6f, 1.2f, 1.2f, 1f, 1f };
                if (kind == "squat" && L) { arms.Add("Spine Front-Back"); arms.Add("Chest Front-Back"); lims.Add(1f); lims.Add(1f); }
                Vector3 tE = kind == "squat" ? new Vector3(sx * 0.2f, 0.18f, 0.28f) : new Vector3(sx * 0.22f, 0.42f, 0.22f);
                Vector3 tH = kind == "squat" ? new Vector3(sx * 0.12f, 0.0f, 0.45f) : new Vector3(sx * 0.13f, 0.5f, 0.48f);
                var ai = arms.Select(M).ToArray();
                float ea = Search(ai, lims.ToArray(), () => 0.5f * (Rel(elbow) - tE).sqrMagnitude + (Rel(hand) - tH).sqrMagnitude);
                sb.Append($" {side}臂误差{ea:F3}"); used.AddRange(ai);
            }
            sb.Append("\nTABLE ");
            foreach (var i in used.Distinct()) sb.Append($"(\"{names[i]}\", {baseM[i]:F2}f), ");
            h.Dispose();
            return sb.ToString();
        }

        public static string Details()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            if (t == null) return "无地形";
            var sb = new StringBuilder($"detailDist={t.detailObjectDistance} ");
            foreach (var d in t.terrainData.detailPrototypes)
            {
                var r = d.prototype != null ? d.prototype.GetComponentInChildren<Renderer>() : null;
                var m = r != null ? r.sharedMaterial : null;
                sb.Append($"| {(d.prototype != null ? d.prototype.name : "tex")} inst={d.useInstancing} mode={d.renderMode} mesh={d.usePrototypeMesh} healthy={d.healthyColor} dry={d.dryColor} mat={(m != null ? m.name + "/" + m.shader.name + " base=" + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-") + " inst=" + m.enableInstancing : "-")} ");
            }
            return sb.ToString();
        }

        // ---------- 内视 + 开窍（/tmp/xx_nstest.sh 用） ----------
        static Xianxia.Game.WorldRuntime Wr => Xianxia.Game.WorldRuntime.I;
        static Xianxia.Game.InnerView Nv => Wr.Neishi;
        static Xianxia.Sim.Agent Me => Wr.Player;
        public static string XueCheck()
        {
            var w = Wr; if (w == null) return "没在运行";
            for (int i = 0; i < Xianxia.Rules.Meridians.N; i++)
                if (Xianxia.Game.QiFx.PointName(i) != Xianxia.Rules.Meridians.Names[i]) return $"穴名不一致：{i} {Xianxia.Game.QiFx.PointName(i)} ≠ {Xianxia.Rules.Meridians.Names[i]}";
            int bad = w.Sim.Agents.Count(a => Xianxia.Rules.Meridians.Count(a.XueOpen) != a.Opened);
            return $"穴名一致；开窍数与位图不符 {bad} 人；玩家 开窍 {Me.Opened} 目标 {Me.XueTarget} 分池上限 {string.Join(",", Enumerable.Range(0, 5).Select(e => w.Qi.PoolCap(e).ToString("F0")))}";
        }
        // ---------- 以物易物（/tmp/xx_tradetest.sh 用） ----------
        static Xianxia.Sim.Agent _tnpc; static Xianxia.Sim.HerbItem _tCheap, _tDear, _tHis;
        public static string TradeTest()
        {
            var w = Wr; if (w == null) return "没在运行";
            w.peaceful = true;
            _tnpc = w.Sim.Agents.Where(a => a.Alive && !a.IsPlayer).OrderBy(a => w.DistToPlayer(a)).First();
            var n = _tnpc; int e = Enumerable.Range(0, 5).OrderByDescending(x => n.InnateCap(x)).First();
            string sp = Xianxia.Rules.Herbs.All.First(h => (int)h.Main == e).Id;
            Xianxia.Sim.WorldSim.AddTrust(n, Me, 0.3f); Xianxia.Sim.WorldSim.AddTrust(Me, n, 0.3f);
            _tHis = MkHerb(sp, 80, 120, e); n.Bag.Add(_tHis);
            _tCheap = MkHerb(sp, 12, 15, e); Me.Bag.Add(_tCheap);
            _tDear = MkHerb(sp, 160, 300, e); Me.Bag.Add(_tDear);
            var pill = new Xianxia.Rules.Pill { Count = 2, Imp = 1, Temp = 0 }; pill.Q[e] = 30; Me.Pills.Add(pill); Me.Pills.Add(pill); n.Pills.Add(pill);
            w.UI.OpenTrade(n);
            w.UI.TradePick(_tCheap, _tHis);
            return $"对 {n.Name}（{n.TalentLabel}）开交易：拿小的换他的大的";
        }
        public static string TradeGood()
        {
            // 测试中模拟时间照走，他可能已经把那株服掉了：补回去，免得测的不是交换本身
            bool had = _tnpc.Bag.Contains(_tHis);
            if (!had) _tnpc.Bag.Add(_tHis);
            if (!Me.Bag.Contains(_tDear)) Me.Bag.Add(_tDear);
            Wr.UI.TradePick(_tDear, _tHis);
            return $"改拿大的换（他那株{(had ? "还在" : "已被他用掉，补回")}）";
        }
        public static string TradeDo()
        {
            if (!_tnpc.Bag.Contains(_tHis)) _tnpc.Bag.Add(_tHis);
            float q0 = Me.Qi, q1 = _tnpc.Qi;
            bool ok = Wr.Sim.WouldSwap(_tnpc, Me, new List<Xianxia.Sim.HerbItem> { _tDear }, null, new List<Xianxia.Sim.HerbItem> { _tHis }, null, out float g, out float l)
                      && Wr.Sim.DoSwap(Me, _tnpc, new List<Xianxia.Sim.HerbItem> { _tDear }, null, new List<Xianxia.Sim.HerbItem> { _tHis }, null);
            return $"换成 {ok}（他得 {g:F0} 失 {l:F0}）你的灵气 {q0:F1}→{Me.Qi:F1} 他的灵气 {q1:F1}→{_tnpc.Qi:F1} 你有他那株 {Me.Bag.Contains(_tHis)}";
        }
        public static string NsMed() { Wr.peaceful = true; Wr.SetMeditating(true); return "打坐（太平：测试期间没人偷袭）"; }
        public static string NsMana() { for (int e = 0; e < 5; e++) Wr.Qi.Pool[e] = Wr.Qi.PoolCap(e); Wr.SyncManaToSim(); return NsState(); }
        public static string NsOn() { Wr.UI.OpenNeishi(); return NsState(); }
        public static string NsOff() { Wr.UI.CloseNeishi(); return "内视关"; }
        public static string UiClose() { bool before = Wr.Qi.showHud; Wr.UI.CloseAll(); return $"关窗：修行 HUD {before}→{Wr.Qi.showHud}"; }
        public static string NsBack() { Nv.Yaw = 180; return "转到背面"; }
        public static string NsFront() { Nv.Yaw = 0; return "转到正面"; }
        public static string NsHover()
        {
            Nv.ForceHover = Enumerable.Range(0, 36).Where(i => i != Me.XueTarget && Wr.Sim.CanTarget(Me, i)).DefaultIfEmpty(-1).First();
            return $"悬停 {Nv.ForceHover}";
        }
        public static string NsClick() { Nv.ForcePress = true; return "按下"; }
        public static string NsRelease() { Nv.ForcePress = false; Nv.ForceHover = -1; Nv.ForcePressure = -1; return NsState(); }
        public static string NsPush() { Nv.ForceHover = -1; Nv.ForcePressure = 0.6f; Nv.ForcePress = true; return "加压到 0.6"; }
        public static string NsHurt() { Nv.ForceHover = -1; Nv.ForcePressure = 0.99f; Nv.ForcePress = true; return "加压到 0.99"; }
        // 测试用：目标窍穴灌到差一点就满（调试作弊，不计守恒）
        public static string NsNearOpen() { int t = Me.XueTarget; if (Wr.Sim.CanTarget(Me, t)) Me.XueFill[t] = Me.XueCap0[t] * 0.995f; return NsState(); }
        public static string NsRealm1() => SetRealm(1);
        public static string NsRealm2() => SetRealm(2);
        public static string NsRealm3() => SetRealm(3);
        static string SetRealm(int r)
        {
            var a = Me; a.Realm = r;
            for (int i = 0; i < 36; i++) if (a.XueElem[i] >= 0 && !a.IsOpen(i)) Wr.Sim.OpenXue(a, i);   // 亲近窍穴全开（调试作弊）
            Wr.Sim.RecalcEff(a);
            a.Dantian = Xianxia.Sim.WorldSim.DanBase * 0.6f; Wr.SyncCaps();
            return NsState();
        }
        public static string NsState()
        {
            var a = Me; var nv = Nv; int t = a.XueTarget;
            int hurt = Enumerable.Range(0, 36).Count(i => Wr.Sim.Hurt(a, i));
            return $"内视 {nv.On} 打坐 {a.Meditating} 境界 {a.RealmName} 开窍 {a.Opened} 目标 {(t >= 0 ? Xianxia.Rules.Meridians.Names[t] : "无")} 灵气 {a.Qi:F2}/还需 {Wr.Sim.PushNeed(a, t):F2} 压力 {nv.Pressure:F2} 引导 {nv.Guiding} 灵力 {Wr.Qi.PoolSum / Xianxia.Sim.WorldSim.ManaToDuel:F2} 受损 {hurt} 提示 {nv.Msg}";
        }
        public static string NsCheck()
        {
            var w = Wr; var cam = Camera.main;
            var brain = cam.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "CinemachineBrain");
            var pin = w.PlayerT.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "PlayerInput");
            int ghost = w.PlayerT.GetComponentsInChildren<Renderer>().Count(r => r.sharedMaterials.Any(m => m != null && m.shader.name == "Xianxia/InkGhost"));
            int onLayer = w.PlayerT.GetComponentsInChildren<Renderer>().Count(r => r.gameObject.layer == Xianxia.Game.InnerView.Layer);
            return $"内视 {Nv.On} 相机层 {cam.cullingMask} 清屏 {cam.clearFlags} 雾 {RenderSettings.fog} 大脑 {brain?.enabled} 输入 {pin?.enabled} 墨影材质 {ghost} 留在内视层 {onLayer} 光标 {Cursor.lockState}";
        }
    }

}
