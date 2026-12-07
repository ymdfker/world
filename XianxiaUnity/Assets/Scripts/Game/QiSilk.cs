// 灵气丝：肉眼看到的灵气是丝丝缕缕的轻烟（灵气的「粒子」只是微观本质，画面上不画成一颗颗光点）
// 每条丝是一串点（从尾到头 = 灵气流动的方向），每帧在这里拼成带子网格，由 Xianxia/QiSilk 在顶点着色器里朝相机展开
//   Strand(...)：调用方每帧给出整条丝的路径（吸纳盘旋、经脉流转、冲穴灌注、法术飞行）
//   Puff(...)：放出去就不管的一缕烟（迸散、上涌、御风、斗法、身死散灵），这里自己让它飘、弯、散、淡
// 两层：世界层（正常遮挡）和内视层（透过身体可见，只有内视镜头看得到）
using System.Collections.Generic;
using UnityEngine;

namespace Xianxia.Game
{
    [DefaultExecutionOrder(1100)]   // 在 QiFx（1000）把这一帧的丝都交上来之后再拼网格
    public sealed class QiSilk : MonoBehaviour
    {
        static QiSilk _i;
        public static QiSilk I
        {
            get
            {
                if (_i == null && Application.isPlaying) _i = new GameObject("灵气丝").AddComponent<QiSilk>();
                return _i;
            }
        }

        // ---------- 网格 ----------
        sealed class Layer
        {
            public Mesh Mesh;
            public readonly List<Vector3> V = new List<Vector3>(16000);
            public readonly List<Color> C = new List<Color>(16000);
            public readonly List<Vector3> N = new List<Vector3>(16000);   // 丝的走向（着色器里据此朝相机展开）
            public readonly List<Vector2> W = new List<Vector2>(16000);   // 半宽
            public readonly List<Vector4> U = new List<Vector4>(16000);
            public readonly List<int> T = new List<int>(48000);
        }
        Layer _world, _inner;
        Vector3 _camPos, _camRight = Vector3.right;
        const int MaxVerts = 60000;

        void Awake()
        {
            _i = this;
            _world = MakeLayer("灵气丝·世界", false);
            _inner = MakeLayer("灵气丝·内视", true);
        }

        Layer MakeLayer(string name, bool inner)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            if (inner) go.layer = InnerView.Layer;
            var l = new Layer { Mesh = new Mesh { name = name } };
            l.Mesh.MarkDynamic();
            l.Mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            go.AddComponent<MeshFilter>().sharedMesh = l.Mesh;
            var r = go.AddComponent<MeshRenderer>();
            var sh = Shader.Find("Xianxia/QiSilk");
            var m = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
            m.SetFloat("_ZTest", inner ? (float)UnityEngine.Rendering.CompareFunction.Always : (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.SetFloat("_Intensity", inner ? 1.8f : 1.5f);
            m.SetVector("_Near", inner ? new Vector4(0.5f, 0.6f, 0, 0) : new Vector4(1.2f, 3f, 0, 0));
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return l;
        }

        // ---------- 每帧给出整条丝 ----------
        // p[0..n-1] 从尾到头；width 米；c0 尾色、c1 头色（含透明度）；headW 头部宽度相对尾部；taper 两端收细并淡出（闭合的环、经脉线不收）
        public void Strand(bool inner, Vector3[] p, int n, float width, Color c0, Color c1, float seed, float flow, float headW = 0.6f, bool taper = true)
        {
            if (n < 2) return;
            var L = inner ? _inner : _world;
            if (L.V.Count + n * 2 > MaxVerts) return;
            int v0 = L.V.Count;
            float s = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) s += Vector3.Distance(p[i], p[i - 1]);
                float t = i / (float)(n - 1);
                var tan = p[Mathf.Min(n - 1, i + 1)] - p[Mathf.Max(0, i - 1)];
                float tm = tan.magnitude;
                tan = tm > 1e-6f ? tan / tm : Vector3.up;
                float env = taper ? Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp(t, 0.03f, 0.97f)), 0.6f) : 1;
                float w = width * Mathf.Lerp(1, headW, t) * env * 0.5f;
                var c = Color.Lerp(c0, c1, t);
                if (taper) c.a *= Mathf.SmoothStep(0, 1, t / 0.25f) * Mathf.SmoothStep(0, 1, (1 - t) / 0.08f);
                L.V.Add(p[i]); L.V.Add(p[i]);
                L.N.Add(tan); L.N.Add(tan);
                L.W.Add(new Vector2(w, 0)); L.W.Add(new Vector2(w, 0));
                L.C.Add(c); L.C.Add(c);
                L.U.Add(new Vector4(s, 0, seed, flow)); L.U.Add(new Vector4(s, 1, seed, flow));
            }
            for (int i = 0; i < n - 1; i++)
            {
                int a = v0 + i * 2;
                L.T.Add(a); L.T.Add(a + 1); L.T.Add(a + 2);
                L.T.Add(a + 1); L.T.Add(a + 3); L.T.Add(a + 2);
            }
        }

        // 朝镜头的圆环 / 椭圆（闭合）：内视里冲穴目标的光环、丹田道台
        public void Loop(bool inner, Vector3 center, float rx, float ry, float from, float to, float width, Color c, float seed, float flow, int n = 32, bool taper = false)
        {
            var R = _camRight; var U = _camUp;
            n = Mathf.Clamp(n, 3, Buf.Length);
            for (int k = 0; k < n; k++)
            {
                float th = Mathf.Lerp(from, to, k / (float)(n - 1));
                Buf[k] = center + R * (Mathf.Cos(th) * rx) + U * (Mathf.Sin(th) * ry);
            }
            Strand(inner, Buf, n, width, c, c, seed, flow, 1, taper);
        }
        public Vector3 CamRight => _camRight;
        public Vector3 CamUp => _camUp;
        Vector3 _camUp = Vector3.up;
        public readonly Vector3[] Buf = new Vector3[64];   // 调用方拼路径用的临时数组（用完即交，不跨帧）

        // ---------- 放出去不管的一缕烟 ----------
        sealed class PuffS
        {
            public Vector3 Pos, Vel; public Color C; public bool Inner;
            public float T, Dur, Width, Seed, Drag, Gravity, Curl, Spread, Step, Acc;
            public readonly Vector3[] H = new Vector3[10]; public int HN;
        }
        readonly List<PuffS> _puffs = new List<PuffS>();
        readonly Stack<PuffS> _pool = new Stack<PuffS>();
        const int MaxPuffs = 1500;

        // trail：拖尾多长（秒）；curl：飘摆力度；spread：随时间变宽的倍数；gravity 负值 = 上浮
        public void Puff(Vector3 pos, Vector3 vel, Color c, float width, float dur, float trail = 0.2f, float drag = 1.5f, float curl = 1f, float spread = 1.5f, float gravity = 0, bool inner = false)
        {
            if (_puffs.Count >= MaxPuffs) return;
            var q = _pool.Count > 0 ? _pool.Pop() : new PuffS();
            q.Pos = pos; q.Vel = vel; q.C = c; q.Inner = inner; q.T = 0; q.Dur = Mathf.Max(0.05f, dur); q.Width = width;
            q.Seed = Random.value * 100; q.Drag = drag; q.Gravity = gravity; q.Curl = curl; q.Spread = spread;
            q.Step = Mathf.Max(0.008f, trail / (q.H.Length - 1)); q.Acc = 0;
            q.H[0] = pos; q.HN = 1;
            _puffs.Add(q);
        }

        // 一团向四面散开的烟缕（开穴、斗法、身死散灵）
        public void PuffBurst(Vector3 pos, Color c, int n, float speed, float width, float dur, float rise = 0, bool inner = false, float curl = 1.2f)
        {
            for (int k = 0; k < n; k++)
            {
                var d = Random.onUnitSphere;
                Puff(pos + d * width * 0.5f, d * Random.Range(speed * 0.4f, speed) + Vector3.up * rise, Color.Lerp(c, Color.white, Random.value * 0.25f),
                     width * Random.Range(0.7f, 1.3f), dur * Random.Range(0.7f, 1.3f), Mathf.Min(0.3f, dur * 0.35f), 2.5f, curl, 1.8f, 0, inner);
            }
        }

        void StepPuffs(float dt, float now)
        {
            for (int k = _puffs.Count - 1; k >= 0; k--)
            {
                var q = _puffs[k];
                q.T += dt;
                if (q.T >= q.Dur) { _puffs[k] = _puffs[_puffs.Count - 1]; _puffs.RemoveAt(_puffs.Count - 1); _pool.Push(q); continue; }
                // 飘：阻尼 + 重力（负 = 上浮）+ 噪声扰动（让烟缕弯曲摆动）
                float ph = q.Seed + now * 1.7f;
                var curl = new Vector3(Mathf.PerlinNoise(ph, 0.3f) - 0.5f, Mathf.PerlinNoise(ph, 7.1f) - 0.5f, Mathf.PerlinNoise(ph, 13.9f) - 0.5f);
                q.Vel *= Mathf.Exp(-q.Drag * dt);
                q.Vel += (Vector3.down * q.Gravity + curl * (q.Curl * 6f)) * dt;
                q.Pos += q.Vel * dt;
                // 拖尾：每隔一小段时间记一个点
                q.Acc += dt;
                if (q.Acc >= q.Step)
                {
                    q.Acc = 0;
                    if (q.HN < q.H.Length) q.HN++;
                    for (int j = q.HN - 1; j > 0; j--) q.H[j] = q.H[j - 1];
                }
                q.H[0] = q.Pos;
                if (q.HN < 2) continue;
                float u = q.T / q.Dur;
                float a = Mathf.SmoothStep(0, 1, u / 0.12f) * (1 - u) * (1 - u);
                var head = q.C; head.a *= a; var tail = head; tail.a *= 0.15f;
                // 拖尾从尾到头
                int n = q.HN;
                for (int j = 0; j < n; j++) Buf[j] = q.H[n - 1 - j];
                float flow = Mathf.Min(3f, q.Vel.magnitude * 0.5f) + 0.3f;
                Strand(q.Inner, Buf, n, q.Width * (1 + q.Spread * u), tail, head, q.Seed, flow, 0.55f, true);
            }
        }

        // ---------- 拼网格 ----------
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) { _camPos = cam.transform.position; _camRight = cam.transform.right; _camUp = cam.transform.up; }
            StepPuffs(Time.deltaTime, Time.time);
            Upload(_world);
            Upload(_inner);
        }

        // QiFx 在自己的 LateUpdate 里先用到镜头方向（它在本组件之前运行），这里给它提前刷新一次
        public void SyncCamera()
        {
            var cam = Camera.main;
            if (cam != null) { _camPos = cam.transform.position; _camRight = cam.transform.right; _camUp = cam.transform.up; }
        }

        void Upload(Layer l)
        {
            var m = l.Mesh;
            m.Clear();
            if (l.V.Count > 0)
            {
                m.SetVertices(l.V);
                m.SetNormals(l.N);
                m.SetColors(l.C);
                m.SetUVs(0, l.U);
                m.SetUVs(1, l.W);
                m.SetTriangles(l.T, 0, false);
                m.bounds = new Bounds(_camPos, Vector3.one * 4000);
            }
            l.V.Clear(); l.N.Clear(); l.W.Clear(); l.C.Clear(); l.U.Clear(); l.T.Clear();
        }

        void OnDestroy() { if (_i == this) _i = null; }
    }
}
