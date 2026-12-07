// 扫描素材一键导入（Poly Haven / Megascans 等）：把下载的贴图、FBX 转成 URP 可用的材质、地形层、预制体
// 用法：每个素材一个文件夹，放进 Assets/Scans/ 下，然后点 Xianxia/导入扫描素材（生成世界场景时也会自动执行）
//   表面材质（只有贴图）→ URP 材质 + 地形层（TerrainLayer）；文件夹名含 grass/rock/snow/soil 等词会自动对应草地/岩石/积雪/泥土
//   三维模型（有 FBX）    → URP 材质 + 预制体（多级细节 LOD 自动组好；有透明贴图的按植物处理：镂空、双面）
// 贴图按文件名识别：Albedo/BaseColor、Normal、Roughness/Gloss、AO、Metallic、ORM、Opacity、Displacement/Height
// 生成的文件放在每个素材文件夹下的 _URP 子文件夹里，可以重复执行
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Xianxia.World;

namespace Xianxia.EditorTools
{
    public static class MegascansImporter
    {
        public const string Root = "Assets/Scans";
        const int PackSize = 2048;   // 合成贴图的分辨率上限

        enum Map { Albedo, Normal, Roughness, Gloss, AO, Metallic, ORM, Opacity, Height }

        // 文件名最后一段（去掉 LOD 编号后）→ 贴图类型
        static readonly Dictionary<string, Map> Tokens = new Dictionary<string, Map>
        {
            ["diff"] = Map.Albedo, ["gl"] = Map.Normal, ["albedo"] = Map.Albedo, ["basecolor"] = Map.Albedo, ["base"] = Map.Albedo, ["diffuse"] = Map.Albedo, ["color"] = Map.Albedo, ["col"] = Map.Albedo, ["b"] = Map.Albedo, ["bc"] = Map.Albedo, ["d"] = Map.Albedo,
            ["normal"] = Map.Normal, ["nrm"] = Map.Normal, ["n"] = Map.Normal, ["normalgl"] = Map.Normal,
            ["roughness"] = Map.Roughness, ["rough"] = Map.Roughness, ["r"] = Map.Roughness,
            ["gloss"] = Map.Gloss, ["glossiness"] = Map.Gloss,
            ["ao"] = Map.AO, ["occlusion"] = Map.AO, ["ambientocclusion"] = Map.AO,
            ["metallic"] = Map.Metallic, ["metalness"] = Map.Metallic, ["metal"] = Map.Metallic, ["m"] = Map.Metallic,
            ["orm"] = Map.ORM, ["arm"] = Map.ORM,
            ["opacity"] = Map.Opacity, ["alpha"] = Map.Opacity, ["o"] = Map.Opacity,
            ["displacement"] = Map.Height, ["height"] = Map.Height, ["disp"] = Map.Height, ["h"] = Map.Height,
        };
        static readonly string[] TexExt = { ".jpg", ".jpeg", ".png", ".tga", ".exr", ".tif", ".tiff" };
        static readonly string[] MeshExt = { ".fbx", ".obj", ".gltf", ".glb" };

        // 地形槽位关键词（按文件夹名匹配）
        static readonly (int slot, string[] words)[] SlotWords =
        {
            (WorldGen.SlotSnow, new[] { "snow", "ice", "frost" }),
            (WorldGen.SlotRock, new[] { "rock", "cliff", "stone", "slate", "granite", "boulder", "basalt", "limestone" }),
            (WorldGen.SlotDirt, new[] { "soil", "dirt", "mud", "ground", "forest_floor", "forestfloor", "gravel", "path", "earth" }),
            (WorldGen.SlotGrass, new[] { "grass", "meadow", "lawn", "moss", "turf" }),
        };

        [MenuItem("Xianxia/导入扫描素材（Assets∕Scans）")]
        public static void ImportAllMenu() => ImportAll(force: true);

        // force = false 时只处理还没导入过的素材文件夹（没有 _URP 子文件夹的）
        public static void ImportAll(bool force)
        {
            if (!AssetDatabase.IsValidFolder(Root))
            {
                AssetDatabase.CreateFolder("Assets", "Scans");
                Debug.Log($"[Xianxia] 已创建 {Root}。把素材放到这里（每个素材一个文件夹），再执行一次。");
                return;
            }
            int surfaces = 0, models = 0, skipped = 0;
            var dirs = Directory.GetDirectories(Root, "*", SearchOption.AllDirectories)
                .Where(d => !d.Replace('\\', '/').Contains("/_URP")).ToList();
            try
            {
                for (int i = 0; i < dirs.Count; i++)
                {
                    var dir = dirs[i].Replace('\\', '/');
                    if (!force && AssetDatabase.IsValidFolder(dir + "/_URP")) continue;
                    EditorUtility.DisplayProgressBar("导入扫描素材", dir, i / (float)dirs.Count);
                    var maps = FindMaps(dir);
                    if (!maps.ContainsKey(Map.Albedo) && !maps.ContainsKey(Map.ORM)) continue;
                    var meshes = Directory.GetFiles(dir).Where(f => MeshExt.Contains(Path.GetExtension(f).ToLowerInvariant())).Select(f => f.Replace('\\', '/')).ToList();
                    try
                    {
                        if (meshes.Count == 0) { ImportSurface(dir, maps); surfaces++; }
                        else { ImportModel(dir, maps, meshes); models++; }
                    }
                    catch (Exception e) { skipped++; Debug.LogWarning($"[Xianxia] 跳过 {dir}：{e.Message}"); }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            var slots = FindTerrainLayers();
            string[] slotNames = { "草地", "岩石", "积雪", "泥土" };
            var filled = Enumerable.Range(0, WorldGen.BaseSlots).Select(s => $"{slotNames[s]}：{(slots[s] != null ? slots[s].name : "（未找到，用程序贴图）")}");
            Debug.Log($"[Xianxia] 扫描素材导入完成：表面材质 {surfaces} 个，三维模型 {models} 个，跳过 {skipped} 个。地形将使用 —— {string.Join("　", filled)}。重新执行 Xianxia/生成世界场景 即可换上。");
        }

        // ---------- 识别贴图 ----------
        static Dictionary<Map, string> FindMaps(string dir)
        {
            var result = new Dictionary<Map, string>();
            foreach (var f in Directory.GetFiles(dir))
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (!TexExt.Contains(ext)) continue;
                var parts = Path.GetFileNameWithoutExtension(f).ToLowerInvariant().Split('_', '-', ' ', '.').Where(p => p.Length > 0).ToList();
                while (parts.Count > 1 && (Regex.IsMatch(parts[^1], @"^lod\d+$") || Regex.IsMatch(parts[^1], @"^\d+k?$"))) parts.RemoveAt(parts.Count - 1);
                if (parts.Count == 0 || !Tokens.TryGetValue(parts[^1], out var map)) continue;
                // 同类有多张时，优先 jpg/png（能直接读取），其次取文件名短的
                var path = f.Replace('\\', '/');
                if (!result.TryGetValue(map, out var old) || Better(path, old)) result[map] = path;
            }
            return result;
        }
        static bool Better(string a, string b)
        {
            bool ra = Readable(a), rb = Readable(b);
            if (ra != rb) return ra;
            return a.Length < b.Length;
        }
        static bool Readable(string p) { var e = Path.GetExtension(p).ToLowerInvariant(); return e == ".jpg" || e == ".jpeg" || e == ".png"; }

        // ---------- 表面材质 → 材质 + 地形层 ----------
        static void ImportSurface(string dir, Dictionary<Map, string> maps)
        {
            string name = Path.GetFileName(dir);
            string outDir = EnsureOut(dir);
            var albedo = PrepareColor(maps, Map.Albedo);
            var normal = PrepareNormal(maps);
            var lit = PackLitMetalSmooth(maps, outDir, name);
            var ao = PrepareLinear(maps, Map.AO);
            var mat = BuildLitMaterial($"{outDir}/{name}.mat", albedo, normal, lit, ao, cutout: false);

            // 地形层：遮罩图 R 金属度、G 环境光遮蔽、B 高度、A 光滑度
            var mask = PackTerrainMask(maps, outDir, name);
            var layerPath = $"{outDir}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            bool isNew = layer == null;
            if (isNew) layer = new TerrainLayer();
            layer.name = name;
            layer.diffuseTexture = albedo;
            layer.normalMapTexture = normal;
            layer.maskMapTexture = mask;
            layer.normalScale = 1;
            layer.tileSize = Vector2.one * PhysicalSize(dir);
            layer.smoothness = 0; layer.metallic = 0;
            if (isNew) AssetDatabase.CreateAsset(layer, layerPath); else EditorUtility.SetDirty(layer);
        }

        // ---------- 三维模型 → 材质 + 预制体 ----------
        static void ImportModel(string dir, Dictionary<Map, string> maps, List<string> meshes)
        {
            string name = Path.GetFileName(dir);
            string outDir = EnsureOut(dir);
            bool plant = maps.ContainsKey(Map.Opacity);
            var albedo = PrepareColor(maps, Map.Albedo, plant ? maps[Map.Opacity] : null, outDir, name);
            var normal = PrepareNormal(maps);
            var lit = PackLitMetalSmooth(maps, outDir, name);
            var ao = PrepareLinear(maps, Map.AO);
            var mat = BuildLitMaterial($"{outDir}/{name}.mat", albedo, normal, lit, ao, cutout: plant);

            foreach (var meshPath in meshes)
            {
                var mi = AssetImporter.GetAtPath(meshPath) as ModelImporter;
                if (mi != null && (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.isReadable || !mi.bakeAxisConversion))
                {
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.isReadable = false;
                    mi.bakeAxisConversion = true;   // Blender 导出的 Z 轴朝上，转成 Unity 的 Y 轴朝上
                    mi.SaveAndReimport();
                }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(meshPath);
                if (model == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                try
                {
                    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                    var baseName = meshes.Count == 1 ? name : $"{name}_{Path.GetFileNameWithoutExtension(meshPath)}";
                    var parts = SplitParts(go);
                    for (int k = 0; k < parts.Count; k++)
                    {
                        var part = parts[k];
                        SetupLods(part);
                        if (!plant)
                        {
                            // 岩石等实体：用最精细一级做碰撞
                            var lod0 = part.GetComponentsInChildren<MeshFilter>(true).OrderBy(f => LodIndex(f.name)).FirstOrDefault();
                            if (lod0 != null && lod0.GetComponent<MeshCollider>() == null) lod0.gameObject.AddComponent<MeshCollider>().sharedMesh = lod0.sharedMesh;
                        }
                        // 远处剔除：单一精度的高模，屏幕上占比太小就不画
                        if (part.GetComponent<LODGroup>() == null)
                        {
                            var lg = part.AddComponent<LODGroup>();
                            lg.SetLODs(new[] { new LOD(plant ? 0.04f : 0.015f, part.GetComponentsInChildren<Renderer>(true)) });
                            lg.RecalculateBounds();
                        }
                        PrefabUtility.SaveAsPrefabAsset(part, $"{outDir}/{baseName}{(parts.Count > 1 ? "_" + (k + 1) : "")}.prefab");
                        if (part != go) UnityEngine.Object.DestroyImmediate(part);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(go); }
            }
        }

        // 把模型拆成独立的块：根下每个带网格的子物体（不是 LOD 层级）各成一块，枢轴移到底部中心
        static List<GameObject> SplitParts(GameObject root)
        {
            var kids = Enumerable.Range(0, root.transform.childCount).Select(i => root.transform.GetChild(i).gameObject)
                .Where(c => c.GetComponentInChildren<Renderer>(true) != null).ToList();
            bool lodNamed = kids.Any(c => Regex.IsMatch(c.name, @"lod\d+", RegexOptions.IgnoreCase));
            if (kids.Count <= 1 || lodNamed) return new List<GameObject> { root };
            var result = new List<GameObject>();
            foreach (var c in kids)
            {
                var b = Bounds(c);
                var holder = new GameObject(c.name);
                holder.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
                c.transform.SetParent(holder.transform, true);
                holder.transform.position = Vector3.zero;
                result.Add(holder);
            }
            return result;
        }
        static Bounds Bounds(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(true);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static int LodIndex(string n) { var m = Regex.Match(n, @"lod(\d+)", RegexOptions.IgnoreCase); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

        static void SetupLods(GameObject root)
        {
            var rends = root.GetComponentsInChildren<Renderer>(true).Where(r => Regex.IsMatch(r.name, @"lod\d+", RegexOptions.IgnoreCase)).ToList();
            if (rends.Count < 2) return;
            var groups = rends.GroupBy(r => LodIndex(r.name)).OrderBy(g => g.Key).ToList();
            var lods = new LOD[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                float h = i == groups.Count - 1 ? 0.01f : 0.6f * Mathf.Pow(0.45f, i);
                lods[i] = new LOD(h, groups[i].ToArray());
            }
            var lg = root.GetComponent<LODGroup>();
            if (lg == null) lg = root.AddComponent<LODGroup>();
            lg.SetLODs(lods);
            lg.RecalculateBounds();
        }

        // ---------- 材质 ----------
        static Material BuildLitMaterial(string path, Texture2D albedo, Texture2D normal, Texture2D metalSmooth, Texture2D ao, bool cutout)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;
            if (isNew) mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.SetFloat("_BumpScale", 1); mat.EnableKeyword("_NORMALMAP"); }
            if (metalSmooth != null)
            {
                mat.SetTexture("_MetallicGlossMap", metalSmooth); mat.SetFloat("_Smoothness", 1); mat.SetFloat("_SmoothnessTextureChannel", 0);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else { mat.SetFloat("_Smoothness", 0.2f); mat.SetFloat("_Metallic", 0); }
            if (ao != null) { mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", 1); mat.EnableKeyword("_OCCLUSIONMAP"); }
            if (cutout)
            {
                mat.SetFloat("_AlphaClip", 1); mat.SetFloat("_Cutoff", 0.4f); mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cull", 0);                       // 叶片双面
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            mat.enableInstancing = true;
            if (isNew) AssetDatabase.CreateAsset(mat, path); else EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------- 贴图准备 ----------
        static Texture2D PrepareColor(Dictionary<Map, string> maps, Map key, string opacityPath = null, string outDir = null, string name = null)
        {
            if (!maps.TryGetValue(key, out var p))
            {
                // 只有 ORM 没有颜色贴图的情况极少，用灰色代替
                return null;
            }
            if (opacityPath != null && Readable(p) && Readable(opacityPath))
            {
                // 植物：把透明度合进颜色贴图的透明通道
                var outPath = $"{outDir}/{name}_BaseAlpha.png";
                var col = Load(p); var op = Load(opacityPath);
                var px = Resample(col, out int w, out int h);
                var oa = Resample(op, w, h);
                for (int i = 0; i < px.Length; i++) px[i].a = oa[i].r;
                Save(outPath, px, w, h);
                Configure(outPath, srgb: true, normal: false, alpha: true);
                UnityEngine.Object.DestroyImmediate(col); UnityEngine.Object.DestroyImmediate(op);
                return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            }
            Configure(p, srgb: true, normal: false, alpha: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        static Texture2D PrepareNormal(Dictionary<Map, string> maps)
        {
            if (!maps.TryGetValue(Map.Normal, out var p)) return null;
            Configure(p, srgb: false, normal: true, alpha: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        static Texture2D PrepareLinear(Dictionary<Map, string> maps, Map key)
        {
            if (!maps.TryGetValue(key, out var p)) return null;
            Configure(p, srgb: false, normal: false, alpha: false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        // 读取单通道：粗糙度（或 1−光滑度）、金属度、AO、高度；ORM 时从对应通道取
        static float[] Channel(Dictionary<Map, string> maps, Map key, int w, int h, float fallback)
        {
            string p;
            int ch = 0;
            if (maps.TryGetValue(key, out p) && Readable(p)) ch = 0;
            else if (maps.TryGetValue(Map.ORM, out p) && Readable(p) && (key == Map.AO || key == Map.Roughness || key == Map.Metallic)) ch = key == Map.AO ? 0 : key == Map.Roughness ? 1 : 2;
            else return Enumerable.Repeat(fallback, w * h).ToArray();
            var t = Load(p);
            var px = Resample(t, w, h);
            UnityEngine.Object.DestroyImmediate(t);
            var r = new float[w * h];
            for (int i = 0; i < r.Length; i++) r[i] = ch == 0 ? px[i].r : ch == 1 ? px[i].g : px[i].b;
            return r;
        }
        static float[] Smoothness(Dictionary<Map, string> maps, int w, int h)
        {
            if (maps.TryGetValue(Map.Gloss, out var g) && Readable(g)) return Channel(maps, Map.Gloss, w, h, 0.2f);
            var rough = Channel(maps, Map.Roughness, w, h, 0.8f);
            for (int i = 0; i < rough.Length; i++) rough[i] = 1 - rough[i];
            return rough;
        }
        static bool SizeFrom(Dictionary<Map, string> maps, out int w, out int h)
        {
            w = h = 0;
            foreach (var k in new[] { Map.Roughness, Map.Gloss, Map.ORM, Map.AO, Map.Albedo })
                if (maps.TryGetValue(k, out var p) && Readable(p))
                {
                    var t = Load(p); w = Mathf.Min(PackSize, t.width); h = Mathf.Min(PackSize, t.height); UnityEngine.Object.DestroyImmediate(t);
                    return true;
                }
            return false;
        }

        // URP Lit：R 金属度、A 光滑度
        static Texture2D PackLitMetalSmooth(Dictionary<Map, string> maps, string outDir, string name)
        {
            if (!maps.ContainsKey(Map.Roughness) && !maps.ContainsKey(Map.Gloss) && !maps.ContainsKey(Map.ORM)) return null;
            if (!SizeFrom(maps, out int w, out int h)) return null;
            var metal = Channel(maps, Map.Metallic, w, h, 0);
            var smooth = Smoothness(maps, w, h);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(metal[i], 0, 0, smooth[i]);
            var path = $"{outDir}/{name}_MetalSmooth.png";
            Save(path, px, w, h);
            Configure(path, srgb: false, normal: false, alpha: true);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // 地形遮罩：R 金属度、G AO、B 高度、A 光滑度
        static Texture2D PackTerrainMask(Dictionary<Map, string> maps, string outDir, string name)
        {
            if (!SizeFrom(maps, out int w, out int h)) return null;
            var metal = Channel(maps, Map.Metallic, w, h, 0);
            var ao = Channel(maps, Map.AO, w, h, 1);
            var height = Channel(maps, Map.Height, w, h, 0.5f);
            var smooth = Smoothness(maps, w, h);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(metal[i], ao[i], height[i], smooth[i]);
            var path = $"{outDir}/{name}_TerrainMask.png";
            Save(path, px, w, h);
            Configure(path, srgb: false, normal: false, alpha: true);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D Load(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }
        static Color[] Resample(Texture2D t, out int w, out int h)
        {
            w = Mathf.Min(PackSize, t.width); h = Mathf.Min(PackSize, t.height);
            return Resample(t, w, h);
        }
        static Color[] Resample(Texture2D t, int w, int h)
        {
            if (t.width == w && t.height == h) return t.GetPixels();
            var r = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    r[y * w + x] = t.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h);
            return r;
        }
        static void Save(string path, Color[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }
        static void Configure(string path, bool srgb, bool normal, bool alpha)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool changed = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; changed = true; }
            if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; changed = true; }
            if (ti.alphaIsTransparency != (alpha && srgb)) { ti.alphaIsTransparency = alpha && srgb; changed = true; }
            if (ti.maxTextureSize != PackSize) { ti.maxTextureSize = PackSize; changed = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (ti.mipmapEnabled != true) { ti.mipmapEnabled = true; changed = true; }
            if (changed) ti.SaveAndReimport();
        }

        static string EnsureOut(string dir)
        {
            var o = dir + "/_URP";
            if (!AssetDatabase.IsValidFolder(o)) AssetDatabase.CreateFolder(dir, "_URP");
            return o;
        }

        // 表面实际尺寸（米）：读素材自带的 json 说明里的 "2x2 m" 之类；读不到按 2.5 米
        static float PhysicalSize(string dir)
        {
            foreach (var j in Directory.GetFiles(dir, "*.json"))
            {
                var m = Regex.Match(File.ReadAllText(j), @"(\d+(?:\.\d+)?)\s*x\s*(\d+(?:\.\d+)?)\s*m\b", RegexOptions.IgnoreCase);
                if (m.Success && float.TryParse(m.Groups[1].Value, out float a)) return Mathf.Clamp(a, 0.5f, 20f);
            }
            return 2.5f;
        }

        // ---------- 供生成世界时使用：按文件夹名把地形层放进草地/岩石/积雪/泥土槽位 ----------
        public static TerrainLayer[] FindTerrainLayers()
        {
            var slots = new TerrainLayer[WorldGen.BaseSlots];
            if (!AssetDatabase.IsValidFolder(Root)) return slots;
            var all = AssetDatabase.FindAssets("t:TerrainLayer", new[] { Root })
                .Select(g => AssetDatabase.GUIDToAssetPath(g))
                .Select(p => (path: p, layer: AssetDatabase.LoadAssetAtPath<TerrainLayer>(p)))
                .Where(x => x.layer != null).OrderBy(x => x.path).ToList();
            foreach (var (path, layer) in all)
            {
                var key = path.ToLowerInvariant().Replace(" ", "_");
                foreach (var (slot, words) in SlotWords)
                    if (slots[slot] == null && words.Any(w => key.Contains(w))) { slots[slot] = layer; break; }
            }
            return slots;
        }
    }
}
