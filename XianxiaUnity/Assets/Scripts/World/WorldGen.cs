// 世界生成：把天地规则（WorldField）落成 Unity 场景
//   地形：与网页原型同一套噪声；四周群山；聚落处平整
//   地表：低处草、高处岩、更高积雪；按当地灵气的五行属性着色（浓处更明显）
//   灵脉：发光灵柱 + 灵光；聚落：几间屋子
using UnityEngine;
using Xianxia.Rules;

namespace Xianxia.World
{
    public static class WorldGen
    {
        public const float MaxHeight = 250f;
        public static float WalkableRatio;
        public static float[,] LastHeights;  // 最近一次生成的高度图（用于自检）

        /// 检查地形高度还在不在；变成平地了就重新写入。返回 true 表示做了修复
        public static bool EnsureHeights(TerrainData td)
        {
            if (LastHeights == null || td == null || td.heightmapResolution != LastHeights.GetLength(0)) return false;
            if (MaxSampledHeight(td) > 1f) return false;
            td.SetHeights(0, 0, LastHeights);
            return true;
        }
        public static float MaxSampledHeight(TerrainData td)
        {
            float max = 0; int res = td.heightmapResolution;
            for (int i = 0; i < res; i += 16) for (int j = 0; j < res; j += 16) max = Mathf.Max(max, td.GetHeight(j, i));
            return max;
        }   // 坡度 < 35° 的面积占比（生成时统计）
        public static readonly Color[] ElemColors =
        {
            new Color32(230, 211, 138, 255), new Color32(111, 207, 127, 255), new Color32(90, 169, 255, 255),
            new Color32(255, 107, 90, 255), new Color32(196, 154, 108, 255),
        };

        // ---------- 噪声（与网页原型 terrain.js 一致） ----------
        static int _seed = 7;
        static float Hash(int i, int j)
        {
            unchecked
            {
                int h = i * 374761393 + j * 668265263 + _seed * 1442695041;
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                h ^= (int)((uint)h >> 16);
                return (uint)h / 4294967295f;
            }
        }
        static float Noise(float x, float z)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(z);
            float fx = x - i, fz = z - j, u = fx * fx * (3 - 2 * fx), v = fz * fz * (3 - 2 * fz);
            float a = Hash(i, j), b = Hash(i + 1, j), c = Hash(i, j + 1), d = Hash(i + 1, j + 1);
            return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        }
        static float Fbm(float x, float z)
        {
            float s = 0, amp = 1, f = 1, norm = 0;
            for (int k = 0; k < 5; k++) { s += Noise(x * f, z * f) * amp; norm += amp; amp *= 0.5f; f *= 2; }
            return s / norm;
        }
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        // 模拟区（灵气场网格）1000×600 米；地形向外各扩 700 米，围山放在地形最外圈，聚落不会贴着山墙
        static float W => WorldField.GW * WorldField.CellMeters; static float D => WorldField.GH * WorldField.CellMeters;
        public const float Margin = 700;
        public static float TW => W + 2 * Margin; public static float TD => D + 2 * Margin;
        // 地形：大部分是平缓起伏的丘陵平原（人能走），高山集中成几条山脉，四周群山环绕
        //   聚落周围 150 米内不起高山，150–400 米逐渐过渡：聚落总在开阔平地上，远处见山
        static float RawHeight(float x, float z)
        {
            // 丘陵：尺度大、起伏小
            float hills = Mathf.Pow(Fbm(x / 320 + 50, z / 320 + 50), 1.4f) * 38;
            // 山脉：只在山脉带里隆起（脊状噪声 × 山脉带遮罩）
            float mask = Smooth((Fbm(x / 600 + 11, z / 600 + 7) - 0.52f) / 0.12f);
            if (_townXZ != null) mask *= Smooth((NearestTownDist(x, z) - 150) / 250);
            float ridge = 1 - Mathf.Abs(Fbm(x / 220 + 3, z / 220 + 9) * 2 - 1);
            float mountains = mask * Mathf.Pow(ridge, 2.2f) * 100;
            float ex = Mathf.Abs(x) / (TW / 2), ez = Mathf.Abs(z) / (TD / 2);
            float edge = Mathf.Max(0, Mathf.Max(ex, ez) - 0.88f) / 0.12f;
            return hills + mountains + edge * edge * 90;
        }
        static Vector2[] _townXZ;   // 聚落位置
        static float[] _townH;      // 聚落平台高度（取周围 120 米的平均地势，不挖坑也不堆台）
        static float NearestTownDist(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var t in _townXZ) best = Mathf.Min(best, Vector2.Distance(t, new Vector2(x, z)));
            return best;
        }
        public static float HeightAt(float x, float z)
        {
            float h = RawHeight(x, z);
            if (_townH != null)
                for (int i = 0; i < _townXZ.Length; i++)
                {
                    float d = Vector2.Distance(_townXZ[i], new Vector2(x, z));
                    // 60 米内完全平整，60–220 米缓缓过渡回原地势
                    if (d < 220) { float k = Smooth((d - 60) / 160); h = h * k + _townH[i] * (1 - k); }
                }
            return h;
        }

        // 从高度图数组双线性取高度（米）
        static float SampleH(float[,] heights, int res, float x, float z)
        {
            float fx = Mathf.Clamp((x + TW / 2) / TW * (res - 1), 0, res - 1.001f);
            float fz = Mathf.Clamp((z + TD / 2) / TD * (res - 1), 0, res - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            float a = Mathf.Lerp(heights[iz, ix], heights[iz, ix + 1], tx), b = Mathf.Lerp(heights[iz + 1, ix], heights[iz + 1, ix + 1], tx);
            return Mathf.Lerp(a, b, tz) * MaxHeight;
        }

        public static Vector3 TownCenter(WorldField wf, int i)
        {
            var (x, z) = WorldField.CellToWorld(wf.Towns[i].X + 0.5f, wf.Towns[i].Y + 0.5f);
            return new Vector3(x, HeightAt(x, z), z);
        }

        // ---------- 生成 ----------
        // 地表基础层槽位（baseLayers 按此顺序传入；某格为 null 就用程序生成的贴图）
        public const int SlotGrass = 0, SlotRock = 1, SlotSnow = 2, SlotDirt = 3, BaseSlots = 4;

        public static GameObject Build(WorldField wf, System.Func<string, Object, Object> saveAsset = null, TerrainLayer[] baseLayers = null)
        {
            _seed = wf.Seed;
            _townH = null;
            _townXZ = new Vector2[wf.Towns.Count];
            for (int i = 0; i < wf.Towns.Count; i++)
            {
                var (x, z) = WorldField.CellToWorld(wf.Towns[i].X + 0.5f, wf.Towns[i].Y + 0.5f);
                _townXZ[i] = new Vector2(x, z);
            }
            var townH = new float[wf.Towns.Count];
            for (int i = 0; i < townH.Length; i++)
            {
                float sum = RawHeight(_townXZ[i].x, _townXZ[i].y); int n = 1;
                for (int r = 40; r <= 120; r += 40)
                    for (int a = 0; a < 12; a++)
                    {
                        float ang = a * Mathf.PI / 6;
                        sum += RawHeight(_townXZ[i].x + r * Mathf.Cos(ang), _townXZ[i].y + r * Mathf.Sin(ang)); n++;
                    }
                townH[i] = sum / n;
            }
            _townH = townH;
            var root = new GameObject("World");

            // 地形
            const int RES = 1025;
            var td = new TerrainData { heightmapResolution = RES, size = new Vector3(TW, MaxHeight, TD) };
            var heights = new float[RES, RES];
            for (int zi = 0; zi < RES; zi++)
                for (int xi = 0; xi < RES; xi++)
                {
                    float x = xi / (float)(RES - 1) * TW - TW / 2, z = zi / (float)(RES - 1) * TD - TD / 2;
                    heights[zi, xi] = HeightAt(x, z) / MaxHeight;
                }
            td.SetHeights(0, 0, heights);
            LastHeights = heights;
            int walkCount = 0, sampleCount = 0;
            for (int zi = 2; zi < RES - 2; zi += 4)
                for (int xi = 2; xi < RES - 2; xi += 4)
                {
                    sampleCount++;
                    if (td.GetSteepness(xi / (float)(RES - 1), zi / (float)(RES - 1)) < 35f) walkCount++;
                }
            WalkableRatio = walkCount / (float)sampleCount;

            // 地表层：0 草地、1 岩石（陡坡、高处）、2 积雪、3 泥土（草地里的斑驳）、4–8 五行灵气（灵气浓处淡淡显现）
            Color[] baseCols = { new Color32(79, 107, 58, 255), new Color32(107, 100, 88, 255), new Color32(217, 221, 227, 255), new Color32(96, 80, 60, 255) };
            int nLayers = BaseSlots + 5;
            var layers = new TerrainLayer[nLayers];
            for (int i = 0; i < nLayers; i++)
            {
                if (i < BaseSlots && baseLayers != null && i < baseLayers.Length && baseLayers[i] != null) { layers[i] = baseLayers[i]; continue; }
                var col = i < BaseSlots ? baseCols[i] : Color.Lerp(ElemColors[i - BaseSlots], baseCols[0], 0.35f);
                // 带明暗变化的纹理（跑起来才有参照物和速度感）；透明通道 = 光滑度，设为 0 免得反光
                const int TS = 128;
                var tex = new Texture2D(TS, TS, TextureFormat.RGBA32, true) { name = "Layer" + i, wrapMode = TextureWrapMode.Repeat };
                var px = new Color[TS * TS];
                for (int ty = 0; ty < TS; ty++)
                    for (int tx = 0; tx < TS; tx++)
                    {
                        // 可平铺噪声：在圆环上采样
                        float u = tx / (float)TS * Mathf.PI * 2, v = ty / (float)TS * Mathf.PI * 2;
                        float n = 0.55f * Mathf.PerlinNoise(Mathf.Cos(u) * 2 + 10 + i, Mathf.Sin(u) * 2 + Mathf.Cos(v) * 2 + 10)
                                + 0.45f * Mathf.PerlinNoise(Mathf.Sin(v) * 6 + 30 + i, Mathf.Cos(u) * 6 + Mathf.Cos(v) * 6 + 30);
                        float k = 0.82f + 0.36f * n;
                        px[ty * TS + tx] = new Color(col.r * k, col.g * k, col.b * k, 0f);
                    }
                tex.SetPixels(px); tex.Apply();
                layers[i] = new TerrainLayer { diffuseTexture = tex, tileSize = new Vector2(6, 6), name = "Layer" + i, smoothness = 0f, metallic = 0f };
                if (saveAsset != null) { saveAsset("Layer" + i + "Tex.asset", tex); saveAsset("Layer" + i + ".terrainlayer", layers[i]); }
            }
            td.terrainLayers = layers;
            const int AR = 1024;
            td.alphamapResolution = AR;
            var alpha = new float[AR, AR, nLayers];
            float st = TW / (RES - 1);
            for (int zi = 0; zi < AR; zi++)
                for (int xi = 0; xi < AR; xi++)
                {
                    float x = xi / (float)(AR - 1) * TW - TW / 2, z = zi / (float)(AR - 1) * TD - TD / 2;
                    float h = SampleH(heights, RES, x, z);
                    float gxh = (SampleH(heights, RES, x + st, z) - SampleH(heights, RES, x - st, z)) / (2 * st);
                    float gzh = (SampleH(heights, RES, x, z + st) - SampleH(heights, RES, x, z - st)) / (2 * st);
                    float slope = Mathf.Atan(Mathf.Sqrt(gxh * gxh + gzh * gzh)) * Mathf.Rad2Deg;
                    // 陡坡露岩、高处露岩；高处且不太陡的地方积雪；草地里有成片的泥土
                    float rock = Mathf.Max(Smooth((slope - 27) / 13), Smooth((h - 115) / 35));
                    float snow = Smooth((h - 165) / 25) * (1 - Smooth((slope - 45) / 10));
                    float dirt = Smooth((Fbm(x / 70 + 21, z / 70 + 13) - 0.56f) / 0.08f) * 0.7f;
                    float rest = (1 - rock) * (1 - snow);
                    var (cx, cy) = WorldField.WorldToCell(x, z);
                    int gx = Mathf.Clamp((int)cx, 0, WorldField.GW - 1), gy = Mathf.Clamp((int)cy, 0, WorldField.GH - 1);
                    bool inSim = cx >= 0 && cy >= 0 && cx < WorldField.GW && cy < WorldField.GH;
                    float tot = inSim ? wf.Total(gx, gy) : 0;
                    float qiK = tot > 0.3f ? Mathf.Min(0.4f, Mathf.Log(1 + tot) / 8f) : 0;   // 写实风：灵气只淡淡染色
                    alpha[zi, xi, SlotGrass] = rest * (1 - dirt) * (1 - qiK);
                    alpha[zi, xi, SlotRock] = rock * (1 - snow) * (1 - qiK);
                    alpha[zi, xi, SlotSnow] = snow * (1 - qiK);
                    alpha[zi, xi, SlotDirt] = rest * dirt * (1 - qiK);
                    for (int e = 0; e < 5; e++) alpha[zi, xi, BaseSlots + e] = tot > 0 ? qiK * wf.At(gx, gy, (Element)e) / tot : 0;
                    float sum = 0;
                    for (int l = 0; l < nLayers; l++) sum += alpha[zi, xi, l];
                    for (int l = 0; l < nLayers; l++) alpha[zi, xi, l] /= Mathf.Max(1e-5f, sum);
                }
            td.SetAlphamaps(0, 0, alpha);
            // 高度和地表都写好之后再存成资源（地表着色图由 Unity 自动存为子资源）。
            // 不能在写高度之前就存：那样磁盘上留下的是一块平地，之后被重新读入时整个世界就变平了
            if (saveAsset != null) saveAsset("WorldTerrain.asset", td);
            var terrainGo = UnityEngine.Terrain.CreateTerrainGameObject(td);
            terrainGo.name = "Terrain";
            terrainGo.transform.position = new Vector3(-TW / 2, 0, -TD / 2);
            terrainGo.transform.SetParent(root.transform);
            var terrain = terrainGo.GetComponent<UnityEngine.Terrain>();
            terrain.heightmapPixelError = 3;       // 近处地形更精细
            terrain.basemapDistance = 1500;        // 远处也用完整材质，不糊
            terrain.drawInstanced = true;

            // 灵脉
            var veinRoot = new GameObject("Veins"); veinRoot.transform.SetParent(root.transform);
            for (int i = 0; i < wf.Veins.Count; i++)
            {
                var v = wf.Veins[i];
                var (x, z) = WorldField.CellToWorld(v.X + 0.5f, v.Y + 0.5f);
                float y = HeightAt(x, z);
                var col = ElemColors[(int)v.E];
                var vein = new GameObject($"{WuXing.Names[(int)v.E]}脉"); vein.transform.SetParent(veinRoot.transform);
                vein.transform.position = new Vector3(x, y, z);
                var mat = Glow(col, 1.2f, saveAsset, $"VeinMat{i}.mat");
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = "灵柱"; pillar.transform.SetParent(vein.transform, false);
                pillar.transform.localPosition = new Vector3(0, 20, 0); pillar.transform.localScale = new Vector3(2.5f, 20, 2.5f);
                Object.DestroyImmediate(pillar.GetComponent<Collider>());
                pillar.GetComponent<Renderer>().sharedMaterial = mat;
                var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                core.name = "灵核"; core.transform.SetParent(vein.transform, false);
                core.transform.localPosition = new Vector3(0, 1.5f, 0); core.transform.localScale = Vector3.one * 4.4f;
                core.GetComponent<Renderer>().sharedMaterial = mat;
                var lightGo = new GameObject("灵光"); lightGo.transform.SetParent(vein.transform, false);
                lightGo.transform.localPosition = new Vector3(0, 6, 0);
                var light = lightGo.AddComponent<Light>(); light.type = LightType.Point; light.color = col; light.range = 60; light.intensity = 8;
            }

            // 聚落
            var townRoot = new GameObject("Towns"); townRoot.transform.SetParent(root.transform);
            var wallMat = Lit(new Color32(185, 163, 126, 255), saveAsset, "WallMat.mat");
            var roofMat = Lit(new Color32(107, 58, 42, 255), saveAsset, "RoofMat.mat");
            for (int ti = 0; ti < wf.Towns.Count; ti++)
            {
                var c = new Vector3(_townXZ[ti].x, HeightAt(_townXZ[ti].x, _townXZ[ti].y), _townXZ[ti].y);
                var town = new GameObject(wf.Towns[ti].Name); town.transform.SetParent(townRoot.transform);
                town.transform.position = new Vector3(c.x, c.y, c.z);
                for (int k = 0; k < 8; k++)
                {
                    float ang = k / 8f * Mathf.PI * 2, r = 10 + (k % 3) * 5;
                    float x = c.x + Mathf.Cos(ang) * r, z = c.z + Mathf.Sin(ang) * r, y = HeightAt(x, z);
                    var house = new GameObject("屋"); house.transform.SetParent(town.transform);
                    house.transform.position = new Vector3(x, y, z);
                    house.transform.rotation = Quaternion.Euler(0, -ang * Mathf.Rad2Deg, 0);
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.SetParent(house.transform, false);
                    wall.transform.localPosition = new Vector3(0, 1.75f, 0); wall.transform.localScale = new Vector3(5, 3.5f, 4);
                    wall.GetComponent<Renderer>().sharedMaterial = wallMat;
                    var roof = GameObject.CreatePrimitive(PrimitiveType.Cube); roof.transform.SetParent(house.transform, false);
                    roof.transform.localPosition = new Vector3(0, 4.3f, 0); roof.transform.localRotation = Quaternion.Euler(0, 0, 45);
                    roof.transform.localScale = new Vector3(3.8f, 3.8f, 4.4f);
                    roof.GetComponent<Renderer>().sharedMaterial = roofMat;
                }
            }
            return root;
        }

        static Shader LitShader() => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        static Material Lit(Color c, System.Func<string, Object, Object> save, string name)
        {
            var m = new Material(LitShader()) { name = name, color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (save != null) save(name, m);
            return m;
        }
        static Material Glow(Color c, float intensity, System.Func<string, Object, Object> save, string name)
        {
            var m = new Material(LitShader()) { name = name, color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (save != null) save(name, m);
            return m;
        }
    }
}
