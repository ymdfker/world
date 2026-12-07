// 按区块加载地形与水面：高度全取模拟层（WorldField.Terrain.Height），不依赖 Unity Terrain
//   近：玩家所在区块周围 3×3，顶点间距 2.5 m，带 MeshCollider
//   中：7×7 里其余区块，顶点间距 10 m
//   远：整张世界一张粗网格（40 m 一个顶点，按条拆成 ≤65k 顶点），下沉 0.5 m 防穿插
//   水：近 3×3 区块里地表水 Surf > 5 m³ 的格子出水面（高 = 地势 + Surf/100）；海 = y=0 大平面
//   玩家跨区块时增量增删（对象池复用），每帧最多建 2 块
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Rules;

namespace Xianxia.Game
{
    public sealed class TerrainStreamer : MonoBehaviour
    {
        public const int NearR = 1, MidR = 3, BuildsPerFrame = 2;
        const float NearStep = 2.5f, MidStep = 10f, FarStep = 40f, FarSink = 0.5f, WaterMin = 5f;

        WorldField _f;
        Material _ground, _water;
        Transform _root;
        readonly Dictionary<int, Chunk> _live = new Dictionary<int, Chunk>();
        readonly Stack<Chunk> _pool = new Stack<Chunk>();
        readonly List<int> _want = new List<int>();
        readonly List<int> _tmp = new List<int>();
        int _cx = int.MinValue, _cy = int.MinValue;

        sealed class Chunk
        {
            public GameObject Go, WaterGo;
            public Mesh Mesh, WaterMesh;
            public MeshCollider Col;
            public int Key, Lod = -1;   // 0 近，1 中
        }

        public void Init(WorldField f)
        {
            _f = f;
            _root = new GameObject("TerrainChunks").transform;
            _ground = MakeGroundMat();
            _water = MakeWaterMat();
            BuildFar();
            BuildSea();
        }

        // ---------- 材质 ----------
        static Material MakeGroundMat()
        {
            // 国风卡通 Shader（Xianxia/Toon）不读顶点色，地表颜色靠顶点色，先用 URP 带顶点色的粒子 Lit
            var sh = Shader.Find("Xianxia/ToonVertex");
            if (sh == null)
            {
                sh = Shader.Find("Universal Render Pipeline/Particles/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Debug.Log("[Xianxia] 地形：未找到读顶点色的国风地面 Shader（Xianxia/ToonVertex），暂用 " + (sh != null ? sh.name : "默认") + "；以后可在 Assets/Shaders/Guofeng 加一个读顶点色的卡通地面 Shader");
            }
            var m = new Material(sh) { name = "StreamedGround" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            return m;
        }

        static Material MakeWaterMat()
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = "StreamedWater" };
            var c = new Color(0.22f, 0.45f, 0.55f, 0.75f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.85f);
            if (m.HasProperty("_Surface"))
            {   // 半透明
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        // ---------- 采样 ----------
        // 地势双线性插值（世界坐标 → 米）
        public float HeightAt(float x, float z)
        {
            if (_f == null || _f.Terrain == null) return 0;
            return SampleHeight(_f, x, z);
        }

        public static float SampleHeight(WorldField f, float x, float z)
        {
            var (cx, cy) = WorldField.WorldToCell(x, z);
            // 格子中心在 (i+0.5)
            float gx = Mathf.Clamp(cx - 0.5f, 0, WorldField.GW - 1.001f), gy = Mathf.Clamp(cy - 0.5f, 0, WorldField.GH - 1.001f);
            int x0 = (int)gx, y0 = (int)gy;
            int x1 = Mathf.Min(x0 + 1, WorldField.GW - 1), y1 = Mathf.Min(y0 + 1, WorldField.GH - 1);
            float tx = gx - x0, ty = gy - y0;
            var h = f.Terrain.Height;
            float a = Mathf.Lerp(h[WorldField.Idx(x0, y0)], h[WorldField.Idx(x1, y0)], tx);
            float b = Mathf.Lerp(h[WorldField.Idx(x0, y1)], h[WorldField.Idx(x1, y1)], tx);
            return Mathf.Lerp(a, b, ty);
        }

        float SlopeAt(float x, float z)
        {
            var (cx, cy) = WorldField.WorldToCell(x, z);
            int ix = Mathf.Clamp((int)cx, 0, WorldField.GW - 1), iy = Mathf.Clamp((int)cy, 0, WorldField.GH - 1);
            return _f.Terrain.Slope[WorldField.Idx(ix, iy)];
        }

        static readonly Color Grass = new Color(0.42f, 0.6f, 0.3f), Sand = new Color(0.78f, 0.72f, 0.52f),
            Rock = new Color(0.52f, 0.5f, 0.47f), Snow = new Color(0.95f, 0.96f, 0.98f);
        Color ColorAt(float h, float slope)
        {
            Color c = h < 2 ? Sand : Color.Lerp(Grass, Rock, Mathf.InverseLerp(600, 1400, h));
            c = Color.Lerp(c, Rock, Mathf.InverseLerp(0.5f, 1.0f, slope));
            c = Color.Lerp(c, Snow, Mathf.InverseLerp(1800, 2300, h) * (1 - Mathf.InverseLerp(0.9f, 1.4f, slope)));
            return c;
        }

        // ---------- 网格 ----------
        // 以 (x0,z0) 为左下角、n×n 个顶点、间距 step 的高度网格
        void FillGrid(Mesh mesh, float x0, float z0, int nx, int nz, float step, float sink)
        {
            var v = new Vector3[nx * nz];
            var c = new Color[nx * nz];
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    float x = x0 + i * step, z = z0 + j * step;
                    float h = SampleHeight(_f, x, z);
                    v[j * nx + i] = new Vector3(x, h - sink, z);
                    c[j * nx + i] = ColorAt(h, SlopeAt(x, z));
                }
            var t = new int[(nx - 1) * (nz - 1) * 6];
            int k = 0;
            for (int j = 0; j < nz - 1; j++)
                for (int i = 0; i < nx - 1; i++)
                {
                    int a = j * nx + i;
                    t[k++] = a; t[k++] = a + nx; t[k++] = a + 1;
                    t[k++] = a + 1; t[k++] = a + nx; t[k++] = a + nx + 1;
                }
            mesh.Clear();
            mesh.indexFormat = v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = v; mesh.colors = c; mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void BuildFar()
        {
            float ww = WorldField.GW * WorldField.CellMeters, wh = WorldField.GH * WorldField.CellMeters;
            var (x0, z0) = WorldField.CellToWorld(0, 0);
            int nx = Mathf.CeilToInt(ww / FarStep) + 1, nzAll = Mathf.CeilToInt(wh / FarStep) + 1;
            int rowsPer = Mathf.Max(2, 65000 / nx);
            for (int r0 = 0, part = 0; r0 < nzAll - 1; r0 += rowsPer - 1, part++)
            {
                int nz = Mathf.Min(rowsPer, nzAll - r0);
                var go = new GameObject("FarTerrain" + part);
                go.transform.SetParent(_root, false);
                var mesh = new Mesh { name = go.name };
                FillGrid(mesh, x0, z0 + r0 * FarStep, nx, nz, FarStep, FarSink);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = _ground; mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void BuildSea()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = "Sea";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_root, false);
            go.transform.position = Vector3.zero;
            float s = Mathf.Max(WorldField.GW, WorldField.GH) * WorldField.CellMeters * 0.3f;   // Plane 原始 10 m
            go.transform.localScale = new Vector3(s, 1, s);
            go.GetComponent<MeshRenderer>().sharedMaterial = _water;
        }

        // ---------- 区块 ----------
        void Update()
        {
            long __t = Perf.Now();
            try {
            if (_f == null) return;
            var rt = WorldRuntime.I;
            Vector3 p = rt != null && rt.PlayerT != null ? rt.PlayerT.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            var (fx, fy) = WorldField.WorldToCell(p.x, p.z);
            int pcx = Mathf.Clamp((int)fx, 0, WorldField.GW - 1) / WorldField.ChunkCells;
            int pcy = Mathf.Clamp((int)fy, 0, WorldField.GH - 1) / WorldField.ChunkCells;
            if (pcx != _cx || pcy != _cy) { _cx = pcx; _cy = pcy; Retarget(); }

            int built = 0;
            for (int i = 0; i < _want.Count && built < BuildsPerFrame; i++)
            {
                int key = _want[i];
                int lod = LodOf(key);
                if (_live.TryGetValue(key, out var ch) && ch.Lod == lod) continue;
                if (ch == null) { ch = _pool.Count > 0 ? _pool.Pop() : NewChunk(); ch.Key = key; _live[key] = ch; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Build(ch, lod);
                float ms = (float)sw.Elapsed.TotalMilliseconds; _dbgBuilt++; if (ms > _dbgWorst) _dbgWorst = ms;
                built++;
            }
                    } finally { Perf.Done("地形加载", __t); }
        }
        int _dbgBuilt; float _dbgWorst;
        // 卡顿体检用：上次取走以来建了几块、最慢一块几毫秒
        public string DebugStats() { var r = $"建块 {_dbgBuilt}，最慢 {_dbgWorst:F0} ms"; _dbgBuilt = 0; _dbgWorst = 0; return r; }

        // 同步建好某点周围 3×3 近景区块（带碰撞体），出生/传送前调用，防止掉穿
        public void BuildNearNow(Vector3 p)
        {
            if (_f == null) return;
            var (fx, fy) = WorldField.WorldToCell(p.x, p.z);
            _cx = Mathf.Clamp((int)fx, 0, WorldField.GW - 1) / WorldField.ChunkCells;
            _cy = Mathf.Clamp((int)fy, 0, WorldField.GH - 1) / WorldField.ChunkCells;
            Retarget();
            foreach (int key in _want)
            {
                if (LodOf(key) != 0) continue;
                if (_live.TryGetValue(key, out var ch) && ch.Lod == 0) continue;
                if (ch == null) { ch = _pool.Count > 0 ? _pool.Pop() : NewChunk(); ch.Key = key; _live[key] = ch; }
                Build(ch, 0);
            }
            Physics.SyncTransforms();
        }

        int LodOf(int key)
        {
            int kx = key % WorldField.CW, ky = key / WorldField.CW;
            return Mathf.Max(Mathf.Abs(kx - _cx), Mathf.Abs(ky - _cy)) <= NearR ? 0 : 1;
        }

        void Retarget()
        {
            _want.Clear();
            // 近的先建
            for (int r = 0; r <= MidR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int x = _cx + dx, y = _cy + dy;
                        if (x < 0 || y < 0 || x >= WorldField.CW || y >= WorldField.CH) continue;
                        _want.Add(y * WorldField.CW + x);
                    }
            _tmp.Clear();
            foreach (var k in _live.Keys) if (!_want.Contains(k)) _tmp.Add(k);
            foreach (var k in _tmp) { var ch = _live[k]; _live.Remove(k); ch.Go.SetActive(false); ch.WaterGo.SetActive(false); ch.Lod = -1; _pool.Push(ch); }
        }

        Chunk NewChunk()
        {
            var ch = new Chunk();
            ch.Go = new GameObject("Chunk");
            ch.Go.transform.SetParent(_root, false);
            ch.Mesh = new Mesh { name = "ChunkMesh" };
            ch.Go.AddComponent<MeshFilter>().sharedMesh = ch.Mesh;
            ch.Go.AddComponent<MeshRenderer>().sharedMaterial = _ground;
            ch.Col = ch.Go.AddComponent<MeshCollider>();
            ch.WaterGo = new GameObject("ChunkWater");
            ch.WaterGo.transform.SetParent(_root, false);
            ch.WaterMesh = new Mesh { name = "ChunkWaterMesh" };
            ch.WaterGo.AddComponent<MeshFilter>().sharedMesh = ch.WaterMesh;
            var wr = ch.WaterGo.AddComponent<MeshRenderer>(); wr.sharedMaterial = _water; wr.shadowCastingMode = ShadowCastingMode.Off;
            return ch;
        }

        void Build(Chunk ch, int lod)
        {
            int kx = ch.Key % WorldField.CW, ky = ch.Key / WorldField.CW;
            int c0x = kx * WorldField.ChunkCells, c0y = ky * WorldField.ChunkCells;
            int cellsX = Mathf.Min(WorldField.ChunkCells, WorldField.GW - c0x), cellsY = Mathf.Min(WorldField.ChunkCells, WorldField.GH - c0y);
            var (x0, z0) = WorldField.CellToWorld(c0x, c0y);
            float step = lod == 0 ? NearStep : MidStep;
            int per = Mathf.RoundToInt(WorldField.CellMeters / step);
            FillGrid(ch.Mesh, x0, z0, cellsX * per + 1, cellsY * per + 1, step, 0);
            ch.Go.name = $"Chunk {kx},{ky} {(lod == 0 ? "近" : "中")}";
            ch.Go.SetActive(true);
            ch.Lod = lod;
            if (lod == 0) { ch.Col.sharedMesh = null; ch.Col.sharedMesh = ch.Mesh; ch.Col.enabled = true; }
            else { ch.Col.enabled = false; ch.Col.sharedMesh = null; }
            bool hasWater = lod == 0 && BuildWater(ch.WaterMesh, c0x, c0y, cellsX, cellsY);
            ch.WaterGo.SetActive(hasWater);
        }

        // 每格一个方块水面（地表水够深的格子）
        bool BuildWater(Mesh mesh, int c0x, int c0y, int cellsX, int cellsY)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            var surf = _f.Water.Surf; var h = _f.Terrain.Height;
            float m = WorldField.CellMeters;
            for (int y = c0y; y < c0y + cellsY; y++)
                for (int x = c0x; x < c0x + cellsX; x++)
                {
                    int i = WorldField.Idx(x, y);
                    if (surf[i] <= WaterMin) continue;
                    float wy = h[i] + surf[i] / 100f;
                    if (wy <= 0.05f) continue;   // 海平面以下交给海
                    var (wx, wz) = WorldField.CellToWorld(x, y);
                    int b = v.Count;
                    v.Add(new Vector3(wx, wy, wz)); v.Add(new Vector3(wx, wy, wz + m)); v.Add(new Vector3(wx + m, wy, wz + m)); v.Add(new Vector3(wx + m, wy, wz));
                    t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
                }
            mesh.Clear();
            if (v.Count == 0) return false;
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return true;
        }
    }
}
