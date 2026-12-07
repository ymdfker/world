// 国风道具：程序生成的卡通树和中式房屋（模型、材质、预制体存到 Assets/Settings/Guofeng/Props），
// 并替换场景里的写实树（地形树原型）和方块房子。由 GuofengLook.Apply 调用。
//   树：黄山松（横向层叠的松针团）、杉（层叠锥）、团簇阔叶树、秋色枫树
//   房：石台基、白墙、朱红柱、木梁、举折弧线的黛瓦屋顶（屋角起翘）、屋脊
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Xianxia.EditorTools
{
    public static class GuofengProps
    {
        const string Dir = "Assets/Settings/Guofeng/Props";
        const string OrigTrees = "Assets/Settings/Guofeng/Props/原始树原型.txt";

        // ================= 网格拼装 =================
        sealed class MB
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int>[] T;
            public MB(int subs) { T = Enumerable.Range(0, subs).Select(_ => new List<int>()).ToArray(); }

            public void Add(Vector3[] verts, Vector3[] norms, int[] tris, Matrix4x4 m, int sub, Vector3? normalCenter = null, float centerBias = 0.6f, Vector3 normalScale = default)
            {
                int b = V.Count;
                for (int i = 0; i < verts.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(verts[i]);
                    var n = m.MultiplyVector(norms[i]).normalized;
                    if (normalCenter.HasValue)
                    {
                        var d = p - normalCenter.Value;
                        if (normalScale != default) d = new Vector3(d.x / normalScale.x, d.y / normalScale.y, d.z / normalScale.z);
                        n = Vector3.Lerp(n, (d.normalized + Vector3.up * 0.35f).normalized, centerBias).normalized;
                    }
                    V.Add(p); N.Add(n);
                }
                // 三角形朝向自动校正：几何法线和顶点法线反了就翻过来（Unity 以顺时针为正面）
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int a = tris[i], c1 = tris[i + 1], c2 = tris[i + 2];
                    var geo = Vector3.Cross(V[b + c1] - V[b + a], V[b + c2] - V[b + a]);
                    var avg = N[b + a] + N[b + c1] + N[b + c2];
                    if (Vector3.Dot(geo, avg) < 0) { int tmp = c1; c1 = c2; c2 = tmp; }
                    T[sub].Add(b + a); T[sub].Add(b + c1); T[sub].Add(b + c2);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                if (V.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(V);
                mesh.SetNormals(N);
                mesh.subMeshCount = T.Length;
                for (int i = 0; i < T.Length; i++) mesh.SetTriangles(T[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static float Hash(Vector3 p) => Mathf.Abs(Mathf.Sin(Vector3.Dot(p, new Vector3(12.9898f, 78.233f, 37.719f))) * 43758.5453f) % 1f;

        // 低面数球（二十面体细分 1 次 = 80 个三角形），顶点带一点起伏，像一团叶子
        static int _lod;   // 0 = 近处精细模型，1 = 远处简化模型（同一棵树两个精度，布局完全相同）

        static (Vector3[] v, Vector3[] n, int[] t) Blob(float lumpy, int seed)
        {
            float g = (1 + Mathf.Sqrt(5)) / 2;
            var vs = new List<Vector3> {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1) };
            for (int i = 0; i < vs.Count; i++) vs[i] = vs[i].normalized;
            var fs = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var mid = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(key, out int r)) return r;
                vs.Add(((vs[a] + vs[b]) * 0.5f).normalized);
                return mid[key] = vs.Count - 1;
            }
            var f2 = new List<int>();
            if (_lod > 0) f2 = fs;
            else for (int i = 0; i < fs.Count; i += 3)
            {
                int a = fs[i], b = fs[i + 1], c = fs[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                f2.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            var n = vs.ToArray();
            var v = vs.Select(p => p * (1 + lumpy * (Hash(p * 3.1f + Vector3.one * seed) - 0.5f) * 2)).ToArray();
            return (v, n, f2.ToArray());
        }

        // 圆柱/圆锥（沿 y 从 0 到 1，底半径 r0，顶半径 r1）
        static (Vector3[] v, Vector3[] n, int[] t) Tube(int sides, float r0, float r1, bool cap = false)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            float slope = (r0 - r1);
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var nn = (d + Vector3.up * slope).normalized;
                v.Add(d * r0); n.Add(nn); v.Add(d * r1 + Vector3.up); n.Add(nn);
            }
            for (int s = 0; s < sides; s++) { int i = s * 2; t.AddRange(new[] { i, i + 1, i + 3, i, i + 3, i + 2 }); }
            if (cap && r0 > 0)
            {
                int c = v.Count; v.Add(Vector3.zero); n.Add(Vector3.down);
                for (int s = 0; s < sides; s++) t.AddRange(new[] { c, s * 2, s * 2 + 2 });
            }
            return (v.ToArray(), n.ToArray(), t.ToArray());
        }

        static (Vector3[] v, Vector3[] n, int[] t) Box()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                var u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up;
                var w = Vector3.Cross(d, u);
                int b = v.Count;
                foreach (var (a, c) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) { v.Add((d + u * a + w * c) * 0.5f); n.Add(d); }
                t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
            return (v.ToArray(), n.ToArray(), t.ToArray());
        }

        static Matrix4x4 TRS(Vector3 p, Quaternion r, Vector3 s) => Matrix4x4.TRS(p, r, s);

        // 一段弯曲的树干/树枝：从 a 到 b，粗细 r0→r1
        static void Limb(MB mb, Vector3 a, Vector3 b, float r0, float r1, int sub, int sides = 7)
        {
            var (v, n, t) = Tube(_lod > 0 ? 4 : sides, r0, r1);
            var dir = b - a;
            mb.Add(v, n, t, TRS(a, Quaternion.FromToRotation(Vector3.up, dir.normalized), new Vector3(1, dir.magnitude, 1)), sub);
        }

        // ================= 材质 =================
        static Material ToonMat(string name, Color c, Color shade, bool doubleSided = false, float wind = 0)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Xianxia/Toon")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c);
            m.SetColor("_ShadeColor", shade);
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_Flatten", 0); m.SetFloat("_TexColor", 0);
            m.SetFloat("_ShadeStep", 0.05f); m.SetFloat("_ShadeSoft", 0.05f);
            m.SetFloat("_RimStrength", 0.12f); m.SetFloat("_AmbientK", 0.35f);
            m.SetFloat("_Cull", doubleSided ? 0 : 2);
            m.SetFloat("_Wind", wind);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject SavePrefab(string name, Mesh mesh, Material[] mats, float colliderH = 0, float colliderR = 0)
        {
            string mp = $"{Dir}/{name}_mesh.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (old != null) { old.Clear(); EditorUtility.CopySerialized(mesh, old); mesh = old; }
            else AssetDatabase.CreateAsset(mesh, mp);
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            if (colliderH > 0) { var c = go.AddComponent<CapsuleCollider>(); c.height = colliderH; c.radius = colliderR; c.center = new Vector3(0, colliderH / 2, 0); }
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Dir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ================= 树 =================
        static Mesh Pine(string name, int seed)
        {
            var mb = new MB(2);
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            // 弯曲的主干
            var pts = new List<Vector3> { Vector3.zero };
            Vector3 lean = new Vector3(R(-0.25f, 0.25f), 1, R(-0.25f, 0.25f));
            for (int i = 1; i <= 5; i++) pts.Add(pts[i - 1] + new Vector3(lean.x * R(0.5f, 1.5f) * (i % 2 == 0 ? -1 : 1) * 0.6f, 2.0f, lean.z * R(0.5f, 1.5f)));
            for (int i = 0; i < 5; i++) Limb(mb, pts[i], pts[i + 1], Mathf.Lerp(0.38f, 0.1f, i / 5f), Mathf.Lerp(0.38f, 0.1f, (i + 1) / 5f), 0);
            // 横向层叠的松针团（黄山松的样子）：越往上越小，左右交替伸出
            int pads = 4 + rng.Next(2);
            for (int k = 0; k < pads; k++)
            {
                float f = k / (float)(pads - 1);
                var on = Vector3.Lerp(pts[2], pts[5], f);
                float ang = R(0, 360) + k * 137;
                var outDir = Quaternion.Euler(0, ang, 0) * Vector3.right;
                float reach = Mathf.Lerp(2.0f, 0.5f, f);
                var c = on + outDir * reach + Vector3.up * R(-0.2f, 0.3f);
                Limb(mb, on, c, 0.12f, 0.05f, 0, 5);
                var sc = new Vector3(Mathf.Lerp(2.8f, 1.3f, f), Mathf.Lerp(0.75f, 0.55f, f), Mathf.Lerp(2.1f, 1.1f, f));
                var (v, n, t) = Blob(0.18f, seed * 7 + k);
                mb.Add(v, n, t, TRS(c, Quaternion.Euler(0, ang, R(-6, 6)), sc), 1, c - Vector3.up * 0.4f, 0.7f, sc);
            }
            return mb.Build(name);
        }

        static Mesh Fir(string name, int seed)
        {
            var mb = new MB(2);
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            float h = R(10, 12);
            Limb(mb, Vector3.zero, Vector3.up * h, 0.3f, 0.06f, 0);
            int tiers = 4;
            for (int k = 0; k < tiers; k++)
            {
                float f = k / (float)tiers;
                float y = Mathf.Lerp(2.2f, h * 0.72f, f);
                float r = Mathf.Lerp(2.3f, 0.9f, f), th = Mathf.Lerp(3.6f, 2.6f, f);
                var (v, n, t) = Tube(_lod > 0 ? 6 : 9, r, 0.05f, true);
                var ctr = new Vector3(0, y + th * 0.4f, 0);
                mb.Add(v, n, t, TRS(new Vector3(0, y, 0), Quaternion.Euler(R(-4, 4), R(0, 360), R(-4, 4)), new Vector3(1, th, 1)), 1, ctr, 0.4f);
            }
            return mb.Build(name);
        }

        static Mesh Broad(string name, int seed)
        {
            var mb = new MB(2);
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var top = new Vector3(R(-0.4f, 0.4f), R(4.2f, 5.2f), R(-0.4f, 0.4f));
            Limb(mb, Vector3.zero, top, 0.34f, 0.18f, 0);
            var crown = top + Vector3.up * 1.8f;
            for (int k = 0; k < 3; k++)
            {
                var d = Quaternion.Euler(0, k * 120 + R(-20, 20), 0) * new Vector3(1.4f, 1.1f, 0);
                Limb(mb, top, top + d, 0.14f, 0.06f, 0, 5);
            }
            int clumps = 6 + rng.Next(3);
            for (int k = 0; k < clumps; k++)
            {
                var dir = new Vector3(R(-1, 1), R(-0.35f, 1f), R(-1, 1)).normalized;
                var c = crown + Vector3.Scale(dir, new Vector3(1.9f, 1.2f, 1.9f));
                float s = R(1.4f, 2.1f);
                var (v, n, t) = Blob(0.16f, seed * 11 + k);
                mb.Add(v, n, t, TRS(c, Quaternion.Euler(R(0, 360), R(0, 360), 0), new Vector3(s, s * 0.85f, s)), 1, crown, 0.75f, new Vector3(1, 0.8f, 1));
            }
            return mb.Build(name);
        }

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            string mp = $"{Dir}/{name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (old != null) { old.Clear(); EditorUtility.CopySerialized(mesh, old); return old; }
            AssetDatabase.CreateAsset(mesh, mp);
            return mesh;
        }

        // 一棵树 = 两个精度的模型 + LOD 组（近处精细、远处简化、很远不画）+ 树干碰撞体
        static GameObject Tree(string name, System.Func<string, int, Mesh> build, int seed, Material bark, Material leaf, float colH, float colR)
        {
            _lod = 0; var m0 = SaveMesh(name + "_近", build(name, seed));
            _lod = 1; var m1 = SaveMesh(name + "_远", build(name, seed));
            _lod = 0;
            var go = new GameObject(name);
            var rs = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                var c = new GameObject(i == 0 ? "近" : "远");
                c.transform.SetParent(go.transform, false);
                c.AddComponent<MeshFilter>().sharedMesh = i == 0 ? m0 : m1;
                var r = c.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { bark, leaf };
                rs[i] = r;
            }
            var lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.1f, new[] { rs[0] }), new LOD(0.006f, new[] { rs[1] }) });
            lg.RecalculateBounds();
            var col = go.AddComponent<CapsuleCollider>(); col.height = colH; col.radius = colR; col.center = new Vector3(0, colH / 2, 0);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Dir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        public static List<GameObject> TreePrefabs()
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Settings/Guofeng", "Props");
            var shade = new Color(0.6f, 0.66f, 0.8f);
            var bark = ToonMat("树皮", new Color(0.42f, 0.33f, 0.27f), shade);
            var pine = ToonMat("松针", new Color(0.27f, 0.45f, 0.4f), shade, false, 0.008f);
            var fir = ToonMat("杉叶", new Color(0.3f, 0.5f, 0.42f), shade, false, 0.006f);
            var broad = ToonMat("阔叶", new Color(0.46f, 0.66f, 0.42f), shade, false, 0.012f);
            var maple = ToonMat("枫叶", new Color(0.86f, 0.5f, 0.32f), new Color(0.72f, 0.62f, 0.78f), false, 0.012f);
            return new List<GameObject>
            {
                Tree("黄山松A", Pine, 11, bark, pine, 7, 0.35f), Tree("黄山松B", Pine, 23, bark, pine, 7, 0.35f), Tree("杉", Fir, 5, bark, fir, 7, 0.3f),
                Tree("阔叶树A", Broad, 3, bark, broad, 5, 0.35f), Tree("阔叶树B", Broad, 17, bark, broad, 5, 0.35f), Tree("枫树", Broad, 29, bark, maple, 5, 0.35f),
            };
        }

        static readonly string[] ConiferWords = { "conifer", "pine", "fir", "spruce", "cedar" };

        // 地形树原型逐个换成卡通树（下标不变，已种的树原地换样子）；原来的原型路径记到文件里，以便还原
        public static string ReplaceTrees(Terrain t)
        {
            if (t == null) return "无地形";
            var td = t.terrainData;
            var protos = td.treePrototypes;
            if (protos.Length == 0) return "地形上没有树";
            var ours = TreePrefabs();
            if (!protos.Any(p => p.prefab != null && AssetDatabase.GetAssetPath(p.prefab).StartsWith(Dir)))
                File.WriteAllLines(OrigTrees, protos.Select(p => p.prefab != null ? AssetDatabase.GetAssetPath(p.prefab) : ""));
            var origNames = File.Exists(OrigTrees) ? File.ReadAllLines(OrigTrees) : protos.Select(p => p.prefab != null ? p.prefab.name : "").ToArray();
            int ci = 0, bi = 0;
            var conifers = new[] { ours[0], ours[1], ours[2] };
            var broads = new[] { ours[3], ours[4], ours[3], ours[4], ours[5] };
            var np = new TreePrototype[protos.Length];
            for (int i = 0; i < protos.Length; i++)
            {
                string nm = (i < origNames.Length ? origNames[i] : "").ToLowerInvariant();
                bool con = ConiferWords.Any(nm.Contains);
                np[i] = new TreePrototype { prefab = con ? conifers[ci++ % conifers.Length] : broads[bi++ % broads.Length], bendFactor = 0 };
            }
            td.treePrototypes = np;
            td.RefreshPrototypes();
            t.treeDistance = 1500;
            t.treeBillboardDistance = 1500;   // 卡通树没有广告牌贴图，一直画模型（远处用 LOD 简化模型）
            t.Flush();
            EditorUtility.SetDirty(td);
            EditorUtility.SetDirty(t);
            return $"树换成卡通树（{protos.Length} 个原型，{td.treeInstanceCount} 棵）";
        }

        public static void RestoreTrees(Terrain t)
        {
            if (t == null || !File.Exists(OrigTrees)) return;
            var paths = File.ReadAllLines(OrigTrees);
            var td = t.terrainData;
            if (paths.Length != td.treePrototypes.Length) return;
            td.treePrototypes = paths.Select(p => new TreePrototype { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p) }).ToArray();
            td.RefreshPrototypes();
            EditorUtility.SetDirty(td);
        }

        // ================= 房屋 =================
        // 屋顶：沿 x 的两坡顶，剖面是"举折"弧线（屋脊陡、檐口平），四角起翘
        static (Vector3[] v, Vector3[] n, int[] t) Roof(float len, float depth, float height, float lift)
        {
            int nx = 14, nt = 7;
            var v = new List<Vector3>(); var t = new List<int>();
            foreach (int side in new[] { 1, -1 })
            {
                int b = v.Count;
                for (int j = 0; j <= nt; j++)
                    for (int i = 0; i <= nx; i++)
                    {
                        float x = (i / (float)nx - 0.5f) * len, tt = j / (float)nt;
                        float corner = Mathf.Pow(Mathf.Abs(x) / (len / 2), 4) * Mathf.Pow(tt, 2.5f);
                        float y = height * Mathf.Pow(1 - tt, 1.6f) + lift * corner + 0.12f * Mathf.Pow(tt, 4);
                        float z = side * (tt * depth + corner * lift * 0.5f);
                        v.Add(new Vector3(x * (1 + corner * 0.06f), y, z));
                    }
                for (int j = 0; j < nt; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int a = b + j * (nx + 1) + i, c = a + nx + 1;
                        if (side > 0) t.AddRange(new[] { a, c, a + 1, a + 1, c, c + 1 });
                        else t.AddRange(new[] { a, a + 1, c, a + 1, c + 1, c });
                    }
            }
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals();
            return (v.ToArray(), mesh.normals, t.ToArray());
        }

        static GameObject House(string name, float w, float d, float wallH, Material stone, Material wall, Material wood, Material pillar, Material tile)
        {
            var mb = new MB(5);   // 0 石 1 墙 2 木 3 柱 4 瓦
            var box = Box();
            void B(Vector3 c, Vector3 s, int sub) => mb.Add(box.v, box.n, box.t, TRS(c, Quaternion.identity, s), sub);
            float baseH = 0.45f;
            B(new Vector3(0, baseH / 2 - 0.2f, 0), new Vector3(w + 1.2f, baseH + 0.4f, d + 1.2f), 0);          // 台基
            B(new Vector3(0, baseH + wallH / 2, 0), new Vector3(w, wallH, d), 1);                               // 白墙
            float top = baseH + wallH;
            B(new Vector3(0, top + 0.15f, 0), new Vector3(w + 0.3f, 0.3f, d + 0.3f), 2);                        // 额枋
            B(new Vector3(0, baseH + 0.15f, d / 2 + 0.02f), new Vector3(w, 0.3f, 0.06f), 2);                    // 墙裙
            // 柱子：四角 + 正面两根
            var cyl = Tube(8, 0.2f, 0.18f);
            foreach (var p in new[] { new Vector3(-w / 2, 0, -d / 2), new Vector3(w / 2, 0, -d / 2), new Vector3(-w / 2, 0, d / 2), new Vector3(w / 2, 0, d / 2), new Vector3(-w / 6, 0, d / 2), new Vector3(w / 6, 0, d / 2) })
                mb.Add(cyl.v, cyl.n, cyl.t, TRS(p + Vector3.up * baseH, Quaternion.identity, new Vector3(1, wallH + 0.3f, 1)), 3);
            // 门窗（深色木）
            B(new Vector3(0, baseH + 1.05f, d / 2 + 0.03f), new Vector3(1.3f, 2.1f, 0.08f), 2);
            B(new Vector3(-w / 3, baseH + 1.6f, d / 2 + 0.03f), new Vector3(1.0f, 0.8f, 0.08f), 2);
            B(new Vector3(w / 3, baseH + 1.6f, d / 2 + 0.03f), new Vector3(1.0f, 0.8f, 0.08f), 2);
            // 屋顶
            float rl = w + 1.8f, rd = d / 2 + 1.2f, rh = d * 0.42f;
            var roof = Roof(rl, rd, rh, 0.55f);
            mb.Add(roof.v, roof.n, roof.t, TRS(new Vector3(0, top + 0.3f, 0), Quaternion.identity, Vector3.one), 4);
            // 屋脊和两端起翘的吻兽（简化成翘起的块）
            B(new Vector3(0, top + 0.3f + rh + 0.12f, 0), new Vector3(rl - 0.4f, 0.32f, 0.36f), 4);
            foreach (int s in new[] { -1, 1 })
                mb.Add(box.v, box.n, box.t, TRS(new Vector3(s * (rl / 2 - 0.2f), top + 0.3f + rh + 0.35f, 0), Quaternion.Euler(0, 0, -s * 35), new Vector3(0.7f, 0.25f, 0.3f)), 4);
            return SavePrefab(name, mb.Build(name), new[] { stone, wall, wood, pillar, tile });
        }

        public static string ReplaceHouses()
        {
            var towns = GameObject.Find("Towns");
            if (towns == null) return "没找到聚落";
            var shade = new Color(0.62f, 0.66f, 0.8f);
            var stone = ToonMat("台基石", new Color(0.66f, 0.64f, 0.6f), shade);
            var wall = ToonMat("白墙", new Color(0.93f, 0.91f, 0.85f), shade);
            var wood = ToonMat("深木", new Color(0.36f, 0.22f, 0.17f), shade);
            var pillar = ToonMat("朱红柱", new Color(0.66f, 0.2f, 0.16f), shade);
            var tile = ToonMat("黛瓦", new Color(0.3f, 0.34f, 0.4f), new Color(0.7f, 0.74f, 0.86f), true);
            var variants = new[]
            {
                House("民居A", 6f, 4.4f, 2.8f, stone, wall, wood, pillar, tile),
                House("民居B", 7.5f, 5f, 3.1f, stone, wall, wood, pillar, tile),
                House("民居C", 5f, 4f, 2.6f, stone, wall, wood, pillar, tile),
            };
            int n = 0;
            foreach (Transform town in towns.transform)
                foreach (Transform house in town)
                {
                    if (!house.name.StartsWith("屋")) continue;
                    for (int i = house.childCount - 1; i >= 0; i--) Object.DestroyImmediate(house.GetChild(i).gameObject);
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(variants[n % variants.Length], house);
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.Euler(0, -90, 0);   // 正门朝镇子中心
                    var col = inst.AddComponent<BoxCollider>();
                    n++;
                }
            return $"房屋换成国风民居 {n} 座";
        }
    }
}
