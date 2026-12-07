// 灵气可视化：打坐吸纳天地灵气、36 窍穴内视、小周天、丹田、开窍与突破
//   肉眼看到的灵气是丝丝缕缕的轻烟（灵气的「粒子」只是微观本质）：流动的灵气一律画成烟缕（QiSilk），不画成一颗颗光点
//   一切由模拟数据驱动：吸得多烟缕就密（灵脉旁成股涌入，荒地零星几缕）；颜色 = 实际吸进来的五行属性
//   玩家：周身烟缕从地面盘旋升起，经百会、劳宫、涌泉入体；窍穴是柔和的光晕（按真实属性着色：已开亮、可冲呼吸、目标绕一圈烟环、受损暗红）；
//         已开经脉里灵气流转；正在冲的窍穴有几缕灵气拧成一股涌入；丹田里灵气盘旋（筑基道台、金丹、元婴）
//   修士（盘坐时）：只有吸纳烟缕，少一些
//   开窍：那个窍穴迸出一团烟缕；突破：烟缕冲天 + 地面一圈散开
// 窍穴光晕、丹田金丹元婴、灵泉地面微光仍是粒子（两个粒子系统：世界层正常遮挡、内视层透过身体可见）；烟缕交给 QiSilk 拼带子
// 内视（InnerView 打开时）：玩家身上画全套窍穴、经脉、灵根串、冲穴流光和随境界变化的丹田，都在内视层透过身体可见
using System.Collections.Generic;
using UnityEngine;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    [DefaultExecutionOrder(1000)]   // 在动画和盘坐姿势之后，骨骼位置才是最终的
    public sealed class QiFx : MonoBehaviour
    {
        public static QiFx I { get; private set; }

        [Header("光点数量（每秒）= 底数 + 系数 × √吸纳速度")]
        public float playerBase = 6, playerK = 45, playerMax = 160;
        public float npcBase = 2, npcK = 14, npcMax = 40;
        public float npcRange = 70;

        // 内视（InnerView 每帧设置）
        [System.NonSerialized] public bool Neishi;
        [System.NonSerialized] public int Hover = -1;
        [System.NonSerialized] public bool Guiding;

        // ---------- 窍穴：在人形骨骼上的位置 ----------
        // 两根骨骼之间按比例取点，再沿身体朝向偏移（米）；顺序与 Rules/Meridians 的编号一致
        struct Xue { public string Name; public HumanBodyBones A, B; public float T; public Vector3 Off; public float Depth; }
        static Xue X(string n, HumanBodyBones a, HumanBodyBones b, float t, float ox, float oy, float oz, float d) => new Xue { Name = n, A = a, B = b, T = t, Off = new Vector3(ox, oy, oz), Depth = d };
        static Xue X(string n, HumanBodyBones a, float ox, float oy, float oz, float d) => X(n, a, a, 0, ox, oy, oz, d);
        const HumanBodyBones Hd = HumanBodyBones.Head, Nk = HumanBodyBones.Neck, Ch = HumanBodyBones.Chest, Sp = HumanBodyBones.Spine, Hp = HumanBodyBones.Hips;
        static readonly Xue[] Points =
        {
            X("百会", Hd, 0, 0.14f, 0, 8), X("印堂", Hd, 0, 0.07f, 0.09f, 7), X("玉枕", Hd, 0, 0.04f, -0.09f, 7),
            X("天突", Nk, 0, -0.02f, 0.06f, 5), X("大椎", Nk, 0, -0.03f, -0.07f, 6),
            X("膻中", Ch, 0, 0.1f, 0.12f, 3), X("夹脊", Ch, 0, 0.05f, -0.11f, 5),
            X("中脘", Sp, 0, 0.08f, 0.12f, 2), X("命门", Sp, 0, 0, -0.1f, 4),
            X("神阙", Hp, 0, 0.12f, 0.12f, 1), X("气海", Hp, 0, 0.05f, 0.11f, 0), X("关元", Hp, 0, -0.01f, 0.1f, 1),
            X("尾闾", Hp, 0, -0.04f, -0.1f, 3), X("会阴", Hp, 0, -0.1f, 0, 2),
            X("左肩井", HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, 0.5f, 0, 0.04f, 0, 6),
            X("左极泉", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.3f, 0, 0, 0, 7),
            X("左曲池", HumanBodyBones.LeftLowerArm, 0, 0, 0, 8),
            X("左内关", HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.65f, 0, 0, 0, 9),
            X("左劳宫", HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, 0.5f, 0, 0, 0, 10),
            X("右肩井", HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, 0.5f, 0, 0.04f, 0, 6),
            X("右极泉", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.3f, 0, 0, 0, 7),
            X("右曲池", HumanBodyBones.RightLowerArm, 0, 0, 0, 8),
            X("右内关", HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.65f, 0, 0, 0, 9),
            X("右劳宫", HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 0.5f, 0, 0, 0, 10),
            X("左环跳", HumanBodyBones.LeftUpperLeg, 0, 0, 0, 4),
            X("左风市", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.5f, 0, 0, 0, 6),
            X("左犊鼻", HumanBodyBones.LeftLowerLeg, 0, 0, 0, 7),
            X("左足三里", HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.3f, 0, 0, 0, 8),
            X("左三阴交", HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.8f, 0, 0, 0, 9),
            X("左涌泉", HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, 0.6f, 0, -0.03f, 0, 10),
            X("右环跳", HumanBodyBones.RightUpperLeg, 0, 0, 0, 4),
            X("右风市", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.5f, 0, 0, 0, 6),
            X("右犊鼻", HumanBodyBones.RightLowerLeg, 0, 0, 0, 7),
            X("右足三里", HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.3f, 0, 0, 0, 8),
            X("右三阴交", HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.8f, 0, 0, 0, 9),
            X("右涌泉", HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 0.6f, 0, -0.03f, 0, 10),
        };
        const int Dantian = 10;   // 气海
        static readonly int[] Entries = { 0, 18, 23, 29, 35 };           // 百会、双劳宫、双涌泉
        static readonly float[] EntryW = { 0.4f, 0.2f, 0.2f, 0.1f, 0.1f };

        public static string PointName(int i) => Points[i].Name;   // 与 Meridians.Names 一致（DevProbe.XueCheck 核对）

        // ---------- 每个修士的灵气状态 ----------
        public sealed class Body
        {
            public Agent A; public Animator Anim; public Transform Root; public SitPose Sit; public bool Full;
            public float Show, Rate, EmitAcc;
            public readonly float[] W = new float[5];
            public readonly Vector3[] P = new Vector3[Points.Length];
            public Transform[] BA, BB;
            public ulong LastOpen; public int LastRealm = -1;
            public bool Active;
            public System.Func<bool> Cultivating;   // 修士：是不是正在原地盘坐修炼（不是在炼丹、听道之类）
        }
        readonly Dictionary<int, Body> _bodies = new Dictionary<int, Body>();

        // ---------- 飞行中的光点 ----------
        enum K { Absorb, Burst, Rise, Glow, Arc }
        struct Mote
        {
            public K Kind; public Body B; public float T, Dur, Size; public Color C; public bool Inner;
            public float R0, Th0, Y0, Swirl; public int Entry;   // 吸纳：起点（相对身体的极坐标）、盘旋圈数、入体窍穴
            public Vector3 Pos, Vel; public float Drag, Gravity;  // 迸散、上升：自由运动
            public Vector3 P0, P1; public float ArcH;             // 抛物线：从 P0 飞到 P1
            public float Seed;                                    // 烟缕的纹理种子
        }
        readonly List<Mote> _motes = new List<Mote>();

        // 灵脉：地下涌出的灵泉（光点上涌 + 远处可见的细光柱 + 地面微光）；取代早期的不透明圆球和柱子
        sealed class VeinVis { public Vector3 P; public int E; public int X, Y; public float Seep, Acc, AccBeam, AccGlow; }
        readonly List<VeinVis> _veins = new List<VeinVis>();
        public float veinNear = 250, veinFar = 1200;

        ParticleSystem _worldPs, _innerPs;
        ParticleSystem.Particle[] _bufW = new ParticleSystem.Particle[8000], _bufI = new ParticleSystem.Particle[4000];
        int _nW, _nI;

        void Awake()
        {
            I = this;
            _worldPs = MakePs("灵气光点", false);
            _innerPs = MakePs("灵气内视", true);
            _silk = QiSilk.I;
        }
        QiSilk _silk;
        readonly Vector3[] _path = new Vector3[16];   // 拼烟缕路径用
        const float SilkShare = 0.3f;                 // 吸纳：烟缕比原来的光点长得多，数量相应少

        static ParticleSystem MakePs(string name, bool inner)
        {
            var go = new GameObject(name);
            if (inner) go.layer = InnerView.Layer;   // 内视时相机只看这一层
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = inner ? 4000 : 8000;
            main.startLifetime = 1000; main.startSpeed = 0;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            var sh = Shader.Find("Xianxia/QiGlow");
            var m = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
            m.SetFloat("_Intensity", inner ? 3f : 2.6f);
            m.SetFloat("_ZTest", inner ? (float)UnityEngine.Rendering.CompareFunction.Always : (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            r.sharedMaterial = m;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.minParticleSize = 0.0005f;
            ps.Play();
            return ps;
        }

        // ---------- 登记 ----------
        public Body Register(Agent a, Transform root, bool full)
        {
            if (a == null || root == null) return null;
            if (_bodies.TryGetValue(a.Id, out var b) && b.Root == root) { b.Full = full; return b; }
            b = new Body { A = a, Root = root, Full = full, Anim = root.GetComponentInChildren<Animator>(), Sit = root.GetComponent<SitPose>() };
            if (b.Anim != null && b.Anim.isHuman)
            {
                b.BA = new Transform[Points.Length]; b.BB = new Transform[Points.Length];
                for (int i = 0; i < Points.Length; i++)
                {
                    b.BA[i] = b.Anim.GetBoneTransform(Points[i].A) ?? b.Anim.GetBoneTransform(HumanBodyBones.Hips);
                    b.BB[i] = b.Anim.GetBoneTransform(Points[i].B) ?? b.BA[i];
                }
            }
            b.LastOpen = a.XueOpen; b.LastRealm = a.Realm;
            _bodies[a.Id] = b;
            return b;
        }
        public void Unregister(Agent a, Transform root)
        {
            if (a != null && _bodies.TryGetValue(a.Id, out var b) && b.Root == root) _bodies.Remove(a.Id);
        }
        public Body BodyOf(Agent a) => a != null && _bodies.TryGetValue(a.Id, out var b) ? b : null;


        // ---------- 每帧 ----------
        void LateUpdate()
        {
            long __t = Perf.Now();
            try {
            var W = WorldRuntime.I;
            if (W == null || W.Sim == null) return;
            float dt = Time.deltaTime, now = Time.time;
            _nW = _nI = 0;
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            _silk.SyncCamera();

            var dead = new List<int>();
            foreach (var kv in _bodies)
            {
                var b = kv.Value;
                if (b.Root == null || b.A == null || !b.A.Alive) { dead.Add(kv.Key); continue; }
                if (!b.Full && (b.Root.position - camPos).sqrMagnitude > npcRange * npcRange) { b.Show = 0; continue; }
                UpdateBody(W, b, dt, now);
            }
            foreach (var id in dead) _bodies.Remove(id);

            if (_veins.Count == 0 && W.Field.Veins.Count > 0) InitVeins(W);
            foreach (var v in _veins) StepVein(W, v, dt, camPos);
            StepMotes(dt);
            _worldPs.SetParticles(_bufW, _nW);
            _innerPs.SetParticles(_bufI, _nI);
                    } finally { Perf.Done("灵气光效", __t); }
        }

        void InitVeins(WorldRuntime W)
        {
            foreach (var v in W.Field.Veins)
                _veins.Add(new VeinVis { P = W.CellToWorld(v.X + 0.5f, v.Y + 0.5f), E = (int)v.E, X = v.X, Y = v.Y, Seep = v.Seep });
            var root = GameObject.Find("Veins");
            if (root != null)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.enabled = false;
                foreach (var l in root.GetComponentsInChildren<Light>()) { l.intensity = 2.5f; l.range = 25; l.transform.localPosition = new Vector3(0, 2, 0); }
            }
        }

        void StepVein(WorldRuntime W, VeinVis v, float dt, Vector3 cam)
        {
            float d = Vector3.Distance(cam, v.P);
            if (d > veinFar) return;
            // 灵泉强弱：产出 × 泉眼处现存的灵气（被人吸干了就弱）
            float conc = W.Field.At(v.X, v.Y, (Element)v.E);
            float k = Mathf.Clamp(v.Seep / 1f * (0.4f + Mathf.Sqrt(conc / 40f)), 0.3f, 2.5f);
            var col = Fx.ElemColor(v.E);
            if (d < veinNear)
            {
                // 泉眼周围袅袅上升的烟缕
                v.Acc += 9 * k * dt;
                while (v.Acc >= 1)
                {
                    v.Acc -= 1;
                    var off = Random.insideUnitCircle * 2.8f;
                    var tang = new Vector3(-off.y, 0, off.x) * 0.25f;
                    _silk.Puff(v.P + new Vector3(off.x, Random.Range(0f, 0.3f), off.y), Vector3.up * Random.Range(1.2f, 3f) + tang, Color.Lerp(col, Color.white, Random.value * 0.3f),
                               Random.Range(0.25f, 0.5f), Random.Range(2.5f, 4.5f), 0.6f, 0.25f, 1.2f, 1.5f, -0.3f);
                }
                v.AccGlow += 1.2f * dt;
                while (v.AccGlow >= 1)
                {
                    v.AccGlow -= 1;
                    var off = Random.insideUnitCircle * 1.2f;
                    var c = col; c.a = 0.22f;
                    _motes.Add(new Mote { Kind = K.Glow, Dur = 4f, Size = Random.Range(3.5f, 5.5f), C = c, Pos = v.P + new Vector3(off.x, 0.4f, off.y), Vel = Vector3.zero });
                }
            }
            // 冲天的一股：远处也看得见，越远烟缕越宽才不至于消失
            v.AccBeam += 6 * k * dt;
            float far = Mathf.Lerp(1, 4f, Mathf.InverseLerp(60, veinFar, d));
            while (v.AccBeam >= 1)
            {
                v.AccBeam -= 1;
                var off = Random.insideUnitCircle * 0.8f;
                var c = Color.Lerp(col, Color.white, 0.25f); c.a = 0.8f;
                _silk.Puff(v.P + new Vector3(off.x, 0.5f, off.y), Vector3.up * Random.Range(9f, 15f), c, Random.Range(0.3f, 0.45f) * far, Random.Range(3f, 4.5f), 0.35f, 0.05f, 0.6f, 0.8f);
            }
        }

        void UpdateBody(WorldRuntime W, Body b, float dt, float now)
        {
            var a = b.A;
            // 位置：窍穴
            if (b.BA != null)
            {
                var rot = b.Root.rotation;
                for (int i = 0; i < Points.Length; i++)
                    b.P[i] = Vector3.Lerp(b.BA[i].position, b.BB[i].position, Points[i].T) + rot * Points[i].Off;
            }
            else for (int i = 0; i < Points.Length; i++) b.P[i] = b.Root.position + Vector3.up * 0.9f;

            // 在不在修炼：玩家看打坐；修士看是否盘坐着
            if (b.Sit == null) b.Sit = b.Root.GetComponent<SitPose>();
            float sitW = b.Sit != null ? b.Sit.Weight : 0;
            bool lotus = b.Sit != null && b.Sit.Current == SitPose.Preset.Lotus;
            b.Active = b.Full ? a.Meditating && sitW > 0.6f : sitW > 0.6f && lotus && (b.Cultivating == null || b.Cultivating());
            b.Show = Mathf.MoveTowards(b.Show, b.Active ? 1 : 0, dt / (b.Active ? 1.2f : 0.5f));

            // 吸纳速度（灵气场单位/秒）与五行占比：吸的是脚下格子里自己灵根能吸的那几种
            float monthsPerSec = 1f / W.secondsPerMonth * (b.Full && a.Meditating ? W.meditateSpeedup : 1);
            float rate = b.Active ? a.LastGain * monthsPerSec : 0;
            if (b.Full) rate += W.TakeDrawn(dt);
            b.Rate = Mathf.Lerp(b.Rate, rate, Mathf.Clamp01(dt * 1.5f));
            int cx = Mathf.Clamp((int)a.X, 0, WorldField.GW - 1), cy = Mathf.Clamp((int)a.Y, 0, WorldField.GH - 1);
            float ws = 0;
            for (int e = 0; e < 5; e++) { b.W[e] = a.Eff[e] * W.Field.At(cx, cy, (Element)e); ws += b.W[e]; }
            if (ws <= 1e-6f) { ws = 0; for (int e = 0; e < 5; e++) { b.W[e] = a.Counts[e]; ws += b.W[e]; } }
            for (int e = 0; e < 5; e++) b.W[e] /= Mathf.Max(1e-6f, ws);

            // 开窍、突破
            if (b.Full && a.XueOpen != b.LastOpen)
                for (int i = 0; i < Points.Length; i++) if (a.IsOpen(i) && !Meridians.Has(b.LastOpen, i)) BurstAt(b, i, 14);
            if (b.LastRealm >= 0 && a.Realm > b.LastRealm) Breakthrough(b);
            b.LastOpen = a.XueOpen; b.LastRealm = a.Realm;

            float vis = b.Full && Neishi ? 1 : b.Show;   // 内视时不论打坐与否都看得见
            if (vis <= 0.01f) return;

            // 吸纳光点
            float perSec = b.Full ? Mathf.Min(playerMax, playerBase + playerK * Mathf.Sqrt(b.Rate))
                                  : Mathf.Min(npcMax, npcBase + npcK * Mathf.Sqrt(b.Rate));
            b.EmitAcc += perSec * SilkShare * b.Show * dt;
            while (b.EmitAcc >= 1) { b.EmitAcc -= 1; SpawnAbsorb(W, b); }

            if (!b.Full) { DantianGlow(b, now, false); return; }
            DrawInner(W, b, now, vis);
        }

        // ---------- 玩家身上：窍穴、经脉、灵根串、周天流光、冲穴流光、丹田 ----------
        static Color Dim(Color c) { var d = Color.Lerp(c, new Color(0.55f, 0.57f, 0.65f), 0.55f); d.a = 0.45f; return d; }

        void DrawInner(WorldRuntime W, Body b, float now, float vis)
        {
            var a = b.A; var S = W.Sim;
            int tgt = S.CanTarget(a, a.XueTarget) ? a.XueTarget : -1;
            float prog = tgt >= 0 ? TargetProg(a, tgt) : 0;
            for (int i = 0; i < Points.Length; i++)
            {
                if (i == Dantian) continue;
                Color c; float s;
                if (a.XueElem[i] < 0)
                {
                    // 不亲近灵气的窍穴：灰、不发光
                    c = new Color(0.45f, 0.45f, 0.45f, 0.35f); s = 0.05f;
                    if (Neishi && i == Hover) s *= 1.6f;
                    c.a *= vis;
                    Put(true, b.P[i], s, c);
                    continue;
                }
                var ec = Fx.ElemColor(a.XueElem[i]);
                bool open = a.IsOpen(i), hurt = !open && S.Hurt(a, i);
                // 亮度/大小随容量（中位数 8 的两倍封顶）；已开的再随存量满不满
                float capK = Mathf.Clamp01((open ? a.XueCap[i] : a.XueCap0[i]) / 16f);
                float capF = 0.5f + 0.5f * capK;
                if (open)
                {
                    int e = a.XueElem[i]; float ce = a.CapOf(e);
                    float full = ce > 0 ? Mathf.Clamp01(a.QiE[e] / ce) : 0;
                    float k = 0.4f + 0.6f * full;
                    c = ec; c.a = Mathf.Lerp(0.35f, 1f, capK * k); s = 0.11f * capF * (0.7f + 0.3f * k) * (0.85f + 0.15f * Mathf.Sin(now * 3 + i));
                }
                else if (hurt) { c = new Color(0.75f, 0.12f, 0.1f, 0.6f + 0.4f * Mathf.Sin(now * 14)); s = 0.08f; }
                else if (i == tgt) { c = Color.Lerp(Dim(ec), ec, prog); c.a = 0.75f + 0.25f * prog; s = (0.07f + 0.08f * prog) * capF * (0.75f + 0.25f * Mathf.Sin(now * 9)); }
                else if (Neishi && S.CanTarget(a, i)) { c = ec; c.a = (0.45f + 0.35f * (0.5f + 0.5f * Mathf.Sin(now * 4 + i))) * (0.5f + 0.5f * capK); s = 0.075f * capF; }
                else { c = Dim(ec); c.a *= 0.5f + 0.5f * capK; s = 0.06f * capF; }
                if (Neishi && i == Hover) s *= 1.6f;
                c.a *= vis;
                Put(true, b.P[i], s, c);
            }
            if (tgt >= 0) Ring(b.P[tgt], 0.09f, now, Fx.ElemColor(a.XueElem[tgt]), vis);
            Channels(b, S, vis, now);
            if (tgt >= 0) Inflow(b, tgt, prog, now, vis);
            if (Neishi) DantianInner(b, now); else DantianGlow(b, now, true);
        }

        // 冲穴进度：目标窍穴已灌进的 / 天生容量
        static float TargetProg(Agent a, int t) => t >= 0 && a.XueCap0[t] > 0 ? Mathf.Clamp01(a.XueFill[t] / a.XueCap0[t]) : 0;
        // 练气期丹田（体内存量）满不满：存量 / 已开容量
        static float QiFill(Agent a) { float c = a.CapSum; return c > 0 ? Mathf.Clamp01(a.Qi / c) : 0; }

        // 目标窍穴外一圈缓慢旋转、留个缺口的烟环（朝着镜头）
        void Ring(Vector3 p, float r, float now, Color c, float vis)
        {
            c.a = 0.75f * vis;
            float st = now * 1.2f;
            _silk.Loop(true, p, r, r, st, st + Mathf.PI * 1.7f, 0.024f, c, 5.5f, 0.4f, 28, true);
        }

        // 经脉：40 条细丝。两端都开的里面灵气流转（同属性相连的是灵根，更粗更亮；流速随吸纳快慢，方向即 Edges 的 a → b）；
        //       一端开的淡，都没开的极淡，挨着受损窍穴的暗红
        void Channels(Body b, WorldSim S, float vis, float now)
        {
            var a = b.A; var edges = Meridians.Edges;
            float speed = 0.25f + Mathf.Min(1.2f, Mathf.Sqrt(b.Rate) * 0.3f);
            for (int e = 0; e < edges.Length; e++)
            {
                var (i0, i1) = edges[e];
                bool o0 = a.IsOpen(i0), o1 = a.IsOpen(i1);
                bool hurt = (!o0 && S.Hurt(a, i0)) || (!o1 && S.Hurt(a, i1));
                Color c0, c1; float w, flow;
                if (o0 && o1)
                {
                    bool root = a.XueElem[i0] == a.XueElem[i1];
                    c0 = Fx.ElemColor(a.XueElem[i0]); c1 = Fx.ElemColor(a.XueElem[i1]);
                    c0.a = c1.a = root ? 0.6f : 0.38f; w = root ? 0.065f : 0.045f; flow = speed;
                }
                else if (hurt) { c0 = c1 = new Color(0.65f, 0.1f, 0.08f, 0.6f); w = 0.024f; flow = 0.05f; }
                else if (o0 || o1) { c0 = c1 = new Color(0.7f, 0.72f, 0.8f, 0.28f); w = 0.018f; flow = 0.08f; }
                else { c0 = c1 = new Color(0.6f, 0.62f, 0.7f, 0.13f); w = 0.014f; flow = 0.04f; }
                c0.a *= vis; c1.a *= vis;
                var p0 = b.P[i0]; var p1 = b.P[i1];
                for (int k = 0; k < 6; k++) _path[k] = Vector3.Lerp(p0, p1, k / 5f);
                _silk.Strand(true, _path, 6, w, c0, c1, e * 1.37f, flow, 1, false);
            }
        }

        // 冲穴：几缕灵气从相邻已开的窍穴绕着经脉拧成一股涌向目标；进度越高越浓，引导加压时更多更快更亮
        void Inflow(Body b, int t, float prog, float now, float vis)
        {
            var a = b.A;
            int n = Guiding ? 5 : 2;
            float flow = Guiding ? 1.6f : 0.6f, r = Guiding ? 0.03f : 0.02f;
            // 灵气从已开窍穴涌来：相邻已开的；若都不相邻，画最省路线的起点
            _src.Clear();
            foreach (var j in Meridians.Adj[t]) if (a.IsOpen(j)) _src.Add(j);
            if (_src.Count == 0) { var rt = Meridians.BestRoute(a.XueElem, a.XueOpen, t); if (rt.Src >= 0) _src.Add(rt.Src); }
            foreach (var j in _src)
            {
                var p0 = b.P[j]; var p1 = b.P[t];
                var c = Color.Lerp(Fx.ElemColor(a.XueElem[j]), Color.white, Guiding ? 0.3f : 0.1f);
                c.a = (Guiding ? 1f : 0.45f + 0.4f * prog) * vis;
                var c0 = c; c0.a *= 0.3f;
                var dir = (p1 - p0).normalized;
                var s1 = Vector3.Cross(dir, _silk.CamUp); s1 = s1.sqrMagnitude > 1e-4f ? s1.normalized : _silk.CamRight;
                var s2 = Vector3.Cross(dir, s1);
                for (int k = 0; k < n; k++)
                {
                    float ph = k * Mathf.PI * 2 / n + now * (Guiding ? 3f : 1.2f);
                    for (int q = 0; q < 10; q++)
                    {
                        float u = q / 9f, th = ph + u * 5f;
                        _path[q] = Vector3.Lerp(p0, p1, u) + (s1 * Mathf.Cos(th) + s2 * Mathf.Sin(th)) * (r * Mathf.Sin(Mathf.PI * u));
                    }
                    _silk.Strand(true, _path, 10, Guiding ? 0.032f : 0.024f, c0, c, t * 3.1f + k, flow, 0.7f, true);
                }
            }
        }

        readonly System.Collections.Generic.List<int> _src = new System.Collections.Generic.List<int>();

        // 内视里的丹田：几缕灵气在里面盘旋（练气随积蓄变浓）；筑基下方一圈烟环道台（亮着的一段 = 离结丹多远），
        // 金丹一颗金球外绕金色烟环，元婴一个发光的打坐小人；都画在朝镜头的平面里（正面低角度看水平圆环会压成一条线）
        void DantianInner(Body b, float now)
        {
            var a = b.A; var S = WorldRuntime.I.Sim; var p = b.P[Dantian];
            var mix = MixColor(a.Counts);
            float fill = a.Realm == 0 ? QiFill(a) : 1;
            Vector3 R = _silk.CamRight, U = _silk.CamUp;
            for (int k = 0; k < 4; k++)
            {
                float r = 0.05f + 0.014f * k + 0.01f * Mathf.Sin(now * 0.9f + k);
                float st = now * (0.8f + 0.15f * k) + k * 1.57f;
                var c = Color.Lerp(mix, Color.white, 0.15f); c.a = 0.3f + 0.45f * fill;
                _silk.Loop(true, p, r, r * 0.55f, st, st + 3.6f, 0.03f, c, 11 + k, 0.3f, 18, true);
            }
            if (a.Realm == 1)
            {
                float dan = Mathf.Clamp01(a.Dantian / WorldSim.DanBase);
                var c = Color.Lerp(mix, new Color(1f, 0.92f, 0.7f), 0.6f);
                var lo = c; lo.a = 0.2f; c.a = 0.95f;
                var o = p - U * 0.04f; float a0 = -Mathf.PI * 0.5f;
                if (dan < 0.999f) _silk.Loop(true, o, 0.22f, 0.075f, a0 + dan * Mathf.PI * 2, a0 + Mathf.PI * 2, 0.03f, lo, 21, 0.15f, 40);
                if (dan > 0.01f) _silk.Loop(true, o, 0.22f, 0.075f, a0, a0 + dan * Mathf.PI * 2, 0.065f, c, 23, 0.5f, 40);
            }
            else if (a.Realm == 2)
            {
                float pulse = Mathf.Sin(now * 2.2f);
                Put(true, p, 0.36f + 0.03f * pulse, new Color(1f, 0.7f, 0.2f, 0.4f));
                Put(true, p, 0.17f + 0.015f * pulse, new Color(1f, 0.8f, 0.3f, 1));
                Put(true, p, 0.075f, new Color(1f, 0.97f, 0.85f, 1));
                float st = now * 0.9f;
                _silk.Loop(true, p, 0.21f, 0.07f, st, st + Mathf.PI * 2, 0.04f, new Color(1f, 0.8f, 0.35f, 0.9f), 31, 0.8f, 40);
                _silk.Loop(true, p, 0.16f, 0.12f, -st * 1.3f, -st * 1.3f + Mathf.PI * 1.4f, 0.03f, new Color(1f, 0.88f, 0.5f, 0.7f), 33, 0.6f, 28, true);
            }
            else if (a.Realm >= 3)
            {
                // 元婴：丹田里一个打坐的紫色小人，背后一圈金光，身周绕两缕紫烟
                var c = new Color(0.62f, 0.3f, 1f, 1);
                const float z = 1.7f;
                var o = p + U * (0.015f * Mathf.Sin(now * 1.4f));
                void Q(float x, float y, float size, Color col) => Put(true, o + R * (x * z) + U * (y * z), size * z, col);
                Q(0, 0.03f, 0.3f, new Color(1f, 0.8f, 0.4f, 0.3f));      // 周身金光
                Q(0, 0.115f, 0.06f, c);                                  // 头
                Q(0, 0.06f, 0.075f, c);                                  // 身
                Q(0, 0.02f, 0.06f, c);
                Q(0.05f, 0.045f, 0.035f, c);                              // 两臂
                Q(-0.05f, 0.045f, 0.035f, c);
                Q(0.055f, -0.005f, 0.045f, c);                            // 盘起的两膝
                Q(-0.055f, -0.005f, 0.045f, c);
                Q(0, 0.115f, 0.022f, new Color(1f, 0.95f, 1f, 1));       // 眉心一点亮
                float st = now * 1.1f; var cs = new Color(0.75f, 0.5f, 1f, 0.8f);
                _silk.Loop(true, o + U * 0.08f, 0.17f, 0.2f, st, st + Mathf.PI * 1.3f, 0.035f, cs, 41, 0.7f, 28, true);
                _silk.Loop(true, o + U * 0.08f, 0.2f, 0.16f, -st + 2f, -st + 2f + Mathf.PI * 1.2f, 0.03f, cs, 43, 0.7f, 28, true);
            }
        }

        static Vector3 AbsorbPos(Mote m, float u)
        {
            var b = m.B; var c0 = b.Root.position; var target = b.P[m.Entry];
            float e = Mathf.Pow(u, 1.6f);   // 越近越快（被吸进去）
            float r = m.R0 * (1 - e), th = m.Th0 + m.Swirl * e;
            var spiral = new Vector3(c0.x + Mathf.Cos(th) * r, Mathf.Lerp(m.Y0, target.y, e) + Mathf.Sin(Mathf.PI * e) * 0.7f, c0.z + Mathf.Sin(th) * r);
            return Vector3.Lerp(spiral, target, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.75f, 1f, u)));
        }

        // 丹田：练气看灵气积蓄、筑基看丹田灵气离结丹多远、金丹金色、元婴紫色
        void DantianGlow(Body b, float now, bool inner)
        {
            var a = b.A; var S = WorldRuntime.I.Sim;
            float fill; Color c;
            switch (a.Realm)
            {
                case 0: fill = QiFill(a); c = Color.Lerp(new Color(0.85f, 0.88f, 0.95f), MixColor(a.Counts), 0.6f); break;
                case 1: fill = Mathf.Clamp01(a.Dantian / WorldSim.DanBase); c = Color.Lerp(MixColor(a.Counts), new Color(1f, 0.9f, 0.6f), fill); break;
                case 2: fill = 0.6f + 0.4f * Mathf.Clamp01(a.Core / WorldSim.YingBase); c = new Color(1f, 0.82f, 0.32f); break;
                default: fill = 1; c = new Color(0.82f, 0.55f, 1f); break;
            }
            if (!inner && a.Realm < 2) return;   // 旁人只看得见金丹、元婴的光
            float s = (inner ? 0.14f + 0.18f * fill : 0.12f + 0.1f * fill) * (0.9f + 0.1f * Mathf.Sin(now * 2.2f));
            c.a = (0.45f + 0.55f * fill) * b.Show;
            Put(inner, b.P[Dantian], s, c);
        }

        static Color MixColor(int[] counts)
        {
            Color c = Color.black; float n = 0;
            for (int e = 0; e < 5; e++) { c += Fx.ElemColor(e) * counts[e]; n += counts[e]; }
            return n > 0 ? c / n : Color.white;
        }
        static int PickW(float[] w)
        {
            float r = Random.value;
            for (int e = 0; e < 5; e++) { r -= w[e]; if (r <= 0) return e; }
            return 4;
        }

        // 从身边地面（2.5–6 米）升起，盘旋着从入口窍穴入体
        void SpawnAbsorb(WorldRuntime W, Body b)
        {
            var c0 = b.Root.position;
            float r0 = Random.Range(2.5f, 6f) * (b.Full ? 1 : 0.7f), th = Random.Range(0, Mathf.PI * 2);
            float gx = c0.x + Mathf.Cos(th) * r0, gz = c0.z + Mathf.Sin(th) * r0;
            float y0 = W.GroundY(gx, gz) + Random.Range(0f, 1.2f);
            int entry = 0; float r = Random.value;
            for (int i = 0; i < Entries.Length; i++) { r -= EntryW[i]; if (r <= 0) { entry = Entries[i]; break; } }
            if (!b.Full) entry = Dantian;
            var c = Fx.ElemColor(PickW(b.W));
            _motes.Add(new Mote
            {
                Kind = K.Absorb, B = b, T = 0, Dur = Random.Range(1.6f, 2.8f), Size = Random.Range(0.09f, 0.16f) * (b.Full ? 1 : 0.8f),
                C = c, R0 = r0, Th0 = th, Y0 = y0, Swirl = Random.Range(0.6f, 1.2f) * Mathf.PI * (Random.value < 0.5f ? 1 : -1), Entry = entry, Seed = Random.value * 100,
            });
        }

        void BurstAt(Body b, int i, int n, Color? col = null)
        {
            var c = col ?? Fx.ElemColor(b.A.XueElem[i]);
            _silk.PuffBurst(b.P[i], c, n, 1.6f, 0.035f, 0.8f, 0, true, 1f);
        }

        // 经脉受损：那个窍穴迸出一团暗红
        public void HurtAt(Agent a, int i)
        {
            var b = BodyOf(a);
            if (b != null && i >= 0) BurstAt(b, i, 18, new Color(0.9f, 0.15f, 0.1f));
        }

        // 突破：烟缕冲天 + 地面一圈散开，窍穴齐涌
        public void Breakthrough(Body b)
        {
            var a = b.A; var p = b.Root.position;
            var c = a.Realm >= 3 ? new Color(0.82f, 0.55f, 1f) : a.Realm == 2 ? new Color(1f, 0.82f, 0.32f) : MixColor(a.Counts);
            for (int k = 0; k < 70; k++)
            {
                var off = Random.insideUnitCircle * Random.Range(0.1f, 1.1f);
                _silk.Puff(p + new Vector3(off.x, Random.Range(0f, 1.5f), off.y), Vector3.up * Random.Range(5f, 12f), Color.Lerp(c, Color.white, Random.value * 0.5f),
                           Random.Range(0.15f, 0.35f), Random.Range(1.4f, 2.8f), 0.35f, 0.4f, 0.8f, 1.2f);
            }
            for (int k = 0; k < 40; k++)
            {
                float th = k / 40f * Mathf.PI * 2;
                var d = new Vector3(Mathf.Cos(th), 0, Mathf.Sin(th));
                _silk.Puff(p + d * 0.5f + Vector3.up * 0.15f, d * Random.Range(7f, 9f), c, 0.25f, 1.1f, 0.15f, 1.2f, 0.6f, 2f);
            }
            if (b.Full) for (int i = 0; i < Points.Length; i++) BurstAt(b, i, 2);
        }

        void StepMotes(float dt)
        {
            for (int k = _motes.Count - 1; k >= 0; k--)
            {
                var m = _motes[k];
                m.T += dt;
                bool lost = m.Kind == K.Absorb && (m.B.Root == null || !_bodies.ContainsKey(m.B.A.Id));
                if (m.T >= m.Dur || lost)
                { _motes[k] = _motes[_motes.Count - 1]; _motes.RemoveAt(_motes.Count - 1); continue; }
                float u = m.T / m.Dur;
                Vector3 pos; float alpha;
                if (m.Kind == K.Absorb)
                {
                    // 一缕烟：同一条盘旋路径上的一段，远处飘摆、越近越被吸直
                    bool inner = Neishi && m.B.Full;
                    const int N = 10; const float Len = 0.3f;
                    float now = Time.time;
                    for (int j = 0; j < N; j++)
                    {
                        float uj = Mathf.Max(0, u - Len * (1 - j / (N - 1f))), ph = uj * 7 + now * 0.8f;
                        var sway = new Vector3(Mathf.PerlinNoise(m.Seed, ph) - 0.5f, Mathf.PerlinNoise(m.Seed + 3.3f, ph) - 0.5f, Mathf.PerlinNoise(m.Seed + 6.6f, ph) - 0.5f);
                        _path[j] = AbsorbPos(m, uj) + sway * (0.9f * (1 - uj));
                    }
                    float a = Mathf.SmoothStep(0, 1, u / 0.15f) * Mathf.Lerp(1, 0.3f, Mathf.InverseLerp(0.85f, 1f, u)) * 0.75f;
                    if (inner) a *= Mathf.InverseLerp(0.45f, 0.7f, u);   // 内视镜头贴着身体：只看快入体的那一段，免得远处的长丝横穿画面
                    var head = m.C; head.a *= a; var tail = head; tail.a *= 0.2f;
                    if (inner) head.a *= 0.6f;
                    _silk.Strand(inner, _path, N, m.Size * (inner ? 0.55f : 2.6f), tail, head, m.Seed, 1.2f, 0.4f, true);
                    _motes[k] = m;
                    continue;
                }
                else if (m.Kind == K.Arc)
                {
                    // 飞行中的一股灵气：抛物线上的一段烟缕，头粗尾细
                    float fade = Mathf.Min(1, (1 - u) * 6) * Mathf.SmoothStep(0, 1, u / 0.08f);
                    const int N = 9;
                    for (int j = 0; j < N; j++) _path[j] = ArcPos(m, Mathf.Max(0, u - 0.22f * (1 - j / (N - 1f))));
                    var head = m.C; head.a *= fade; var tail = head; tail.a *= 0.1f;
                    _silk.Strand(m.Inner, _path, N, m.Size * 1.2f, tail, head, m.Seed, 1.5f, 1.2f, true);
                    _motes[k] = m;
                    continue;
                }
                else
                {
                    m.Vel *= Mathf.Exp(-m.Drag * dt);
                    m.Vel += Vector3.down * m.Gravity * dt;
                    m.Pos += m.Vel * dt;
                    pos = m.Pos;
                    alpha = m.Kind == K.Glow ? Mathf.Sin(Mathf.PI * u) : 1 - u * u;
                }
                _motes[k] = m;
                var col = m.C; col.a *= alpha;
                float tw = 0.8f + 0.2f * Mathf.Sin(Time.time * 13 + k);
                Put(m.Inner, pos, m.Size * tw, col);
            }
        }

        static Vector3 ArcPos(Mote m, float u)
        {
            float s = Mathf.SmoothStep(0, 1, u);
            return Vector3.Lerp(m.P0, m.P1, s) + Vector3.up * Mathf.Sin(Mathf.PI * s) * m.ArcH;
        }

        // ---------- 给别的系统用的光效（修士行为：炼丹火星、炼器飞溅、交易、斗法、传道） ----------
        public void Spark(Vector3 pos, Vector3 vel, Color c, float size, float dur, float drag = 0.5f, float gravity = 0)
            => _motes.Add(new Mote { Kind = K.Rise, Pos = pos, Vel = vel, C = c, Size = size, Dur = dur, Drag = drag, Gravity = gravity });
        public void Arc(Vector3 from, Vector3 to, Color c, float size, float dur, float height)
            => _motes.Add(new Mote { Kind = K.Arc, P0 = from, P1 = to, C = c, Size = size, Dur = dur, ArcH = height, Seed = Random.value * 100 });
        public void Flash(Vector3 pos, Color c, float size, float dur)
            => _motes.Add(new Mote { Kind = K.Glow, Pos = pos, C = c, Size = size, Dur = dur });
        public void BurstAtPos(Vector3 pos, Color c, int n, float speed, float size = 0.08f, float gravity = 0)
        {
            for (int k = 0; k < n; k++) Spark(pos, Random.onUnitSphere * Random.Range(speed * 0.4f, speed), c, Random.Range(size * 0.6f, size * 1.3f), Random.Range(0.4f, 0.9f), 2f, gravity);
        }

        void Put(bool inner, Vector3 p, float size, Color c)
        {
            var q = new ParticleSystem.Particle { position = p, startSize = size, startColor = c, remainingLifetime = 1000, startLifetime = 1000 };
            if (inner) { if (_nI < _bufI.Length) _bufI[_nI++] = q; }
            else if (_nW < _bufW.Length) _bufW[_nW++] = q;
        }
    }
}
