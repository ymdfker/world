// 在地形上摆放扫描素材：岩石（陡坡、山脚多，偶有巨石）、植物（成丛，长在缓坡）、树桩枯枝（零星）
// 素材来自 Assets/Scans/*/_URP/*.prefab（由扫描素材导入工具生成）；按文件夹名分类
// 生成世界场景时自动执行；结果放在场景的 Props 物体下，随机种子固定，可重复生成
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Xianxia.World;

namespace Xianxia.EditorTools
{
    public static class ScatterProps
    {
        static readonly string[] RockWords = { "rock", "boulder", "stone", "cliff" };
        static readonly string[] PlantWords = { "fern", "shrub", "weed", "grass", "plant", "flower", "bush" };
        static readonly string[] DebrisWords = { "stump", "branch", "log", "trunk", "roots" };

        public static int Scatter(IList<Vector3> towns)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || !AssetDatabase.IsValidFolder(MegascansImporter.Root)) return 0;
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { MegascansImporter.Root })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/_URP/"))
                .Select(p => (path: p.ToLowerInvariant(), go: AssetDatabase.LoadAssetAtPath<GameObject>(p))).Where(x => x.go != null).ToList();
            var rocks = prefabs.Where(x => RockWords.Any(w => x.path.Contains(w))).Select(x => x.go).ToList();
            var plants = prefabs.Where(x => PlantWords.Any(w => x.path.Contains(w))).Select(x => x.go).ToList();
            var debris = prefabs.Where(x => DebrisWords.Any(w => x.path.Contains(w))).Select(x => x.go).ToList();
            if (rocks.Count + plants.Count + debris.Count == 0) return 0;

            var old = GameObject.Find("Props"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Props");
            var rng = new System.Random(7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var td = terrain.terrainData; var tp = terrain.transform.position;
            int placed = 0;

            bool Sample(float x, float z, out Vector3 pos, out Vector3 normal, out float slope)
            {
                pos = default; normal = Vector3.up; slope = 0;
                float u = (x - tp.x) / td.size.x, v = (z - tp.z) / td.size.z;
                if (u < 0.02f || v < 0.02f || u > 0.98f || v > 0.98f) return false;
                foreach (var t in towns) if (new Vector2(x - t.x, z - t.z).sqrMagnitude < 40 * 40) return false;   // 聚落里不摆
                pos = new Vector3(x, terrain.SampleHeight(new Vector3(x, 0, z)) + tp.y, z);
                normal = td.GetInterpolatedNormal(u, v);
                slope = td.GetSteepness(u, v);
                return true;
            }
            void Place(GameObject prefab, Vector3 pos, Vector3 normal, float alignToSlope, float scale, float sink, Transform parent)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                var up = Vector3.Slerp(Vector3.up, normal, alignToSlope);
                go.transform.SetPositionAndRotation(pos - up * sink * scale, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, R(0, 360), 0));
                go.transform.localScale = Vector3.one * scale;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                placed++;
            }

            // 聚落周围 600 米内摆得密，外面稀一些（玩家主要在聚落附近活动）
            Vector2 Pick(float nearRadius)
            {
                if (towns.Count > 0 && rng.NextDouble() < 0.7)
                {
                    var t = towns[rng.Next(towns.Count)];
                    float a = R(0, Mathf.PI * 2), r = Mathf.Sqrt((float)rng.NextDouble()) * nearRadius;
                    return new Vector2(t.x + Mathf.Cos(a) * r, t.z + Mathf.Sin(a) * r);
                }
                return new Vector2(R(tp.x, tp.x + td.size.x), R(tp.z, tp.z + td.size.z));
            }

            // 岩石：陡坡、山脚更多
            if (rocks.Count > 0)
            {
                var parent = new GameObject("岩石").transform; parent.SetParent(root.transform);
                for (int i = 0, tries = 0; i < 700 && tries < 20000; tries++)
                {
                    var p = Pick(600);
                    if (!Sample(p.x, p.y, out var pos, out var n, out float slope)) continue;
                    float chance = 0.15f + Mathf.Clamp01((slope - 10) / 30f) * 0.85f;
                    if (rng.NextDouble() > chance) continue;
                    bool big = rng.NextDouble() < 0.12;
                    Place(rocks[rng.Next(rocks.Count)], pos, n, 0.6f, big ? R(2.5f, 5f) : R(0.6f, 1.8f), 0.15f, parent);
                    i++;
                }
            }
            // 植物：成丛，长在缓坡
            if (plants.Count > 0)
            {
                var parent = new GameObject("植物").transform; parent.SetParent(root.transform);
                for (int c = 0, tries = 0; c < 150 && tries < 20000; tries++)   // 示例包的草、蕨已铺满地面，这里只零星点缀
                {
                    var p = Pick(500);
                    if (!Sample(p.x, p.y, out _, out _, out float slope) || slope > 25) continue;
                    var kind = plants[rng.Next(plants.Count)];
                    int count = rng.Next(4, 11);
                    for (int k = 0; k < count; k++)
                    {
                        float a = R(0, Mathf.PI * 2), r = R(0, 6);
                        if (!Sample(p.x + Mathf.Cos(a) * r, p.y + Mathf.Sin(a) * r, out var pos, out var n, out float s2) || s2 > 30) continue;
                        Place(rng.NextDouble() < 0.8 ? kind : plants[rng.Next(plants.Count)], pos, n, 0.3f, R(0.7f, 1.3f), 0.02f, parent);
                    }
                    c++;
                }
            }
            // 树桩、枯枝：零星
            if (debris.Count > 0)
            {
                var parent = new GameObject("枯木").transform; parent.SetParent(root.transform);
                for (int i = 0, tries = 0; i < 150 && tries < 5000; tries++)
                {
                    var p = Pick(500);
                    if (!Sample(p.x, p.y, out var pos, out var n, out float slope) || slope > 30) continue;
                    Place(debris[rng.Next(debris.Count)], pos, n, 0.7f, R(0.8f, 1.3f), 0.05f, parent);
                    i++;
                }
            }
            return placed;
        }
    }
}
