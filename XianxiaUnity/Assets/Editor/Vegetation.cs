// 树木与草丛：从已导入的 Unity 官方地形示例（Unity URP Terrain | Terrain Sample Project）里取树和草的原型，
// 按我们自己的规则种到世界地形上——成片的林子（缓坡、林线以下、聚落周围留空地，高处针叶多、低处阔叶多），
// 草长在草地层上（岩石、积雪处不长），野花蕨类成小片。
// 生成世界场景时自动执行；没导入示例包时退而找项目里名字像树的预制体，都没有就跳过
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Xianxia.World;

namespace Xianxia.EditorTools
{
    public static class Vegetation
    {
        static readonly string[] ConiferWords = { "conifer", "pine", "fir", "spruce", "cedar" };
        static readonly string[] TreeWords = { "tree", "conifer", "broadleaf", "pine", "fir", "spruce", "oak", "birch", "maple" };
        const int MaxTrees = 20000, MaxDetailLayers = 7, DetailRes = 2048;
        const float DetailDist = 55f;          // 草的绘制距离（米）
        const float DetailTriBudget = 2.5e6f;  // 视野内草的三角形预算

        public struct Result { public int Trees, TreeKinds, DetailKinds; public long DetailInstances; public string Source, DetailInfo; }

        public static Result Plant(IList<Vector3> towns)
        {
            var res = new Result { Source = "无" };
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return res;
            var td = terrain.terrainData;
            string ourPath = AssetDatabase.GetAssetPath(td);

            // ---------- 1. 收集原型：示例地形里配好的树和草 ----------
            var trees = new List<TreePrototype>();
            var details = new List<DetailPrototype>();
            int sources = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:TerrainData"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == ourPath || path.StartsWith("Assets/Generated")) continue;
                var src = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                if (src == null) continue;
                int before = trees.Count + details.Count;
                foreach (var t in src.treePrototypes)
                    if (t.prefab != null && !trees.Any(x => x.prefab == t.prefab)) trees.Add(t);
                foreach (var d in src.detailPrototypes)
                {
                    bool ok = d.usePrototypeMesh ? d.prototype != null : d.prototypeTexture != null;
                    if (!ok || details.Any(x => x.prototype == d.prototype && x.prototypeTexture == d.prototypeTexture)) continue;
                    details.Add(d);
                }
                if (trees.Count + details.Count > before) res.Source = res.Source == "无" ? path : res.Source + " 等";
                if (trees.Count + details.Count > 0 && ++sources >= 4) break;   // 示例地形切成十几块，原型都差不多，读几块就够
            }
            // 没有示例地形：找名字像树的预制体或模型
            if (trees.Count == 0)
            {
                foreach (var guid in AssetDatabase.FindAssets("t:GameObject"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.StartsWith("Assets/Scans") || path.StartsWith("Assets/Generated") || path.Contains("Starter Assets")) continue;
                    string name = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    if (!TreeWords.Any(name.Contains)) continue;
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (go == null || go.GetComponentInChildren<Renderer>() == null) continue;
                    trees.Add(new TreePrototype { prefab = go });
                    if (res.Source == "无") res.Source = path;
                    if (trees.Count >= 8) break;
                }
            }
            if (trees.Count + details.Count == 0) return res;

            var size = td.size;
            var tp = terrain.transform.position;
            var rng = new System.Random(11);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            float TownDist(float x, float z)
            {
                float best = 1e9f;
                foreach (var t in towns) best = Mathf.Min(best, new Vector2(x - t.x, z - t.z).magnitude);
                return best;
            }

            // ---------- 2. 树：成片的林子 ----------
            var instances = new List<TreeInstance>();
            if (trees.Count > 0)
            {
                td.treePrototypes = trees.ToArray();
                td.RefreshPrototypes();
                int[] all = Enumerable.Range(0, trees.Count).ToArray();
                int[] con = all.Where(i => ConiferWords.Any(w => trees[i].prefab.name.ToLowerInvariant().Contains(w))).ToArray();
                if (con.Length == 0) con = all;

                const float Step = 7f;   // 林子里树距约 7 米
                for (float z = tp.z + 10; z < tp.z + size.z - 10 && instances.Count < MaxTrees; z += Step)
                    for (float x = tp.x + 10; x < tp.x + size.x - 10 && instances.Count < MaxTrees; x += Step)
                    {
                        float px = x + R(-0.45f, 0.45f) * Step, pz = z + R(-0.45f, 0.45f) * Step;
                        float u = (px - tp.x) / size.x, v = (pz - tp.z) / size.z;
                        float h = td.GetInterpolatedHeight(u, v);
                        float slope = td.GetSteepness(u, v);
                        float f = Forest(px, pz, h, slope, TownDist(px, pz));
                        if (rng.NextDouble() >= f * 0.6) continue;
                        // 高处只长松杉之类的针叶树，低处各种树混着长
                        var pool = rng.NextDouble() < Smooth((h - 50) / 70) ? con : all;
                        float s = R(0.8f, 1.25f);
                        instances.Add(new TreeInstance
                        {
                            position = new Vector3(u, h / size.y, v),
                            prototypeIndex = pool[rng.Next(pool.Length)],
                            widthScale = s * R(0.9f, 1.1f),
                            heightScale = s,
                            rotation = R(0, Mathf.PI * 2),
                            color = Color.white,
                            lightmapColor = Color.white,
                        });
                    }
                td.SetTreeInstances(instances.ToArray(), true);
            }

            // ---------- 3. 草丛、野花：长在草地层上 ----------
            if (details.Count > 0)
            {
                // 性能：草是最大的开销（实测 80 米内 1290 万个三角形，帧率砍半）。
                // 挑面数少的草（最多 4 种）和点缀植物（最多 3 种），再按三角形预算定密度
                var grassList = details.Where(IsGrass).OrderBy(Tris).Take(4).ToList();
                details = grassList.Concat(details.Where(d => !IsGrass(d)).OrderBy(Tris).Take(MaxDetailLayers - grassList.Count)).ToList();
                float avgTris = grassList.Count > 0 ? (float)grassList.Average(Tris) : 500f;
                float cellArea = size.x / DetailRes * (size.z / DetailRes);
                float lush = Mathf.Min(1.2f, DetailTriBudget / (Mathf.PI * DetailDist * DetailDist * avgTris));   // 草最茂处每平方米几株
                res.DetailInfo = string.Join("、", details.Select(d => $"{Name(d)}({Tris(d)}面)")) + $"；最茂处每平方米 {lush:F2} 株";
                // 示例包的草是给它自己的镜头调的，直接用会齐肩高：按模型实际高度缩到膝盖上下
                foreach (var d in details)
                {
                    FitHeight(d, IsGrass(d) ? 0.55f : Name(d).Contains("shrub") || Name(d).Contains("bush") ? 1.1f : 0.75f);
                    d.positionJitter = 100;   // 在格子里随机放，不然一行一行像庄稼地
                    d.alignToGround = 40;
                }
                // 数量由我们自己按“每格几株”控制（不用示例的覆盖率模式，那个密度是给小场景调的）
                td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
                td.SetDetailResolution(DetailRes, 32);
                td.detailPrototypes = details.ToArray();
                td.RefreshPrototypes();

                // 每格的“适合长草”程度：草地层权重（泥土斑块里少一些），聚落中心踩秃了
                int aw = td.alphamapWidth, ah = td.alphamapHeight, nl = td.alphamapLayers;
                var alpha = td.GetAlphamaps(0, 0, aw, ah);
                var baseW = new float[DetailRes, DetailRes];
                for (int zi = 0; zi < DetailRes; zi++)
                    for (int xi = 0; xi < DetailRes; xi++)
                    {
                        float u = (xi + 0.5f) / DetailRes, v = (zi + 0.5f) / DetailRes;
                        int ax = Mathf.Min((int)(u * aw), aw - 1), az = Mathf.Min((int)(v * ah), ah - 1);
                        float g = alpha[az, ax, WorldGen.SlotGrass];
                        if (nl > WorldGen.SlotDirt) g += 0.35f * alpha[az, ax, WorldGen.SlotDirt];
                        float wx = tp.x + u * size.x, wz = tp.z + v * size.z;
                        g *= 0.25f + 0.75f * Smooth((TownDist(wx, wz) - 15) / 30);
                        baseW[zi, xi] = Mathf.Clamp01(g);
                    }
                // 每格最多一种草（按大片噪声决定是哪种，形成一块块不同的草），每格 0–2 株；
                // 蕨、石楠、灌木只在小片区域里零星长。格子约 1.2 米见方，整体约每平方米 1 株
                int gN = grassList.Count;
                var map = new int[DetailRes, DetailRes];
                for (int l = 0; l < details.Count; l++)
                {
                    bool grass = l < gN;
                    for (int zi = 0; zi < DetailRes; zi++)
                        for (int xi = 0; xi < DetailRes; xi++)
                        {
                            map[zi, xi] = 0;
                            float w = baseW[zi, xi];
                            if (w <= 0.02f) continue;
                            float wx = tp.x + (xi + 0.5f) / DetailRes * size.x, wz = tp.z + (zi + 0.5f) / DetailRes * size.z;
                            float want;
                            if (grass)
                            {
                                float t = Mathf.Clamp01((Mathf.PerlinNoise(wx / 55f + 100.3f, wz / 55f + 40.1f) - 0.25f) / 0.5f);
                                if (Mathf.Min(gN - 1, (int)(t * gN)) != l) continue;
                                want = w * (0.3f + 0.7f * Mathf.PerlinNoise(wx / 23f + 3.1f, wz / 23f + 3.7f)) * lush * cellArea;
                            }
                            else
                                want = w * Smooth((Mathf.PerlinNoise(wx / 40f + l * 31.3f, wz / 40f + 5.9f) - 0.6f) / 0.1f) * 0.25f * Mathf.Min(1f, avgTris / Mathf.Max(1, Tris(details[l])));
                            int n = (int)want;
                            if (Hash01(xi, zi, l) < want - n) n++;   // 小数部分随机进位，稀的地方不会一刀切成 0
                            map[zi, xi] = n;
                            res.DetailInstances += n;
                        }
                    td.SetDetailLayer(0, 0, l, map);
                }
            }

            // ---------- 4. 远近显示、风 ----------
            terrain.treeDistance = 2000;
            terrain.treeBillboardDistance = 300;
            terrain.treeCrossFadeLength = 40;
            terrain.treeMaximumFullLODCount = 200;
            terrain.detailObjectDistance = DetailDist;    // 草只在近处画，再远的地面靠地表贴图
            terrain.detailObjectDensity = 1;
            terrain.Flush();
            EditorUtility.SetDirty(td);
            EditorUtility.SetDirty(terrain);

            var wind = Object.FindAnyObjectByType<WindZone>();
            if (wind == null) wind = new GameObject("Wind").AddComponent<WindZone>();
            wind.mode = WindZoneMode.Directional;
            wind.transform.rotation = Quaternion.Euler(0, 30, 0);
            wind.windMain = 0.4f;
            wind.windTurbulence = 0.3f;
            wind.windPulseMagnitude = 0.4f;
            wind.windPulseFrequency = 0.08f;

            res.Trees = instances.Count; res.TreeKinds = trees.Count; res.DetailKinds = details.Count;
            return res;
        }

        // 林地分布：成片（低频噪声）、坡太陡不长、林线以上不长、聚落周围留出空地；零星孤树
        static float Forest(float x, float z, float h, float slope, float townDist)
        {
            float n = 0.5f * Mathf.PerlinNoise(x / 260f + 3.1f, z / 260f + 7.7f)
                    + 0.3f * Mathf.PerlinNoise(x / 110f + 17.3f, z / 110f + 2.9f)
                    + 0.2f * Mathf.PerlinNoise(x / 45f + 41.1f, z / 45f + 29.3f);
            float f = Mathf.Max(0.04f, Smooth((n - 0.45f) / 0.15f));
            f *= 1 - Smooth((slope - 28) / 10);
            f *= 1 - Smooth((h - 125) / 30);
            f *= Smooth((townDist - 60) / 80);
            return f;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        static float Hash01(int x, int z, int s)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(s * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xffffff) / 16777216f;
        }

        // 把草的最大高度缩到 target 米（只缩不放）；宽度按平方根缩，草丛矮而不细
        static void FitHeight(DetailPrototype d, float target)
        {
            float meshH = 1f;
            if (d.usePrototypeMesh && d.prototype != null)
            {
                var mf = d.prototype.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) meshH = mf.sharedMesh.bounds.size.y * mf.transform.lossyScale.y;
            }
            float k = target / Mathf.Max(0.01f, meshH * d.maxHeight);
            if (k >= 1) return;
            float kw = Mathf.Sqrt(k);
            d.minHeight *= k; d.maxHeight *= k; d.minWidth *= kw; d.maxWidth *= kw;
        }

        static string Name(DetailPrototype d)
        {
            var o = d.usePrototypeMesh ? (Object)d.prototype : d.prototypeTexture;
            return o != null ? o.name.ToLowerInvariant() : "";
        }
        static bool IsGrass(DetailPrototype d) => Name(d).Contains("grass");
        static int Tris(DetailPrototype d)
        {
            if (!d.usePrototypeMesh || d.prototype == null) return 2;   // 贴图草是一块面片
            int n = 0;
            foreach (var mf in d.prototype.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) n += (int)mf.sharedMesh.GetIndexCount(i) / 3;
            return Mathf.Max(2, n);
        }
    }
}
