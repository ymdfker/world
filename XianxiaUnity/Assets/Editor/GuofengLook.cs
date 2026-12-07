// 国风卡通 + 水墨画风：一键把当前场景换成这个风格（生成世界场景时也自动执行）
//   地形 → 青绿山水上色（Xianxia/ToonTerrain）
//   角色、石头、植物道具 → 卡通光照（Xianxia/Toon，原材质的贴图保留，可还原）
//   天空 → 宣纸色渐变 + 卡通云 + 水墨远山；四周群山外铺云海
//   全屏水墨：墨线、色阶、远景黛青、留白雾、宣纸纹理（URP 全屏渲染特性）
//   光照：暖色阳光、冷色阴影、平涂环境光；关掉写实用的环境光遮蔽和色调映射
// 菜单：Xianxia/国风水墨画风（作用于当前场景）；Xianxia/还原写实画风（作用于当前场景）
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xianxia.World;

namespace Xianxia.EditorTools
{
    public static class GuofengLook
    {
        const string Dir = "Assets/Settings/Guofeng";
        const string OrigTag = "XianxiaOrigShader";
        const string InkName = "InkWash";

        [MenuItem("Xianxia/国风水墨画风（作用于当前场景）")]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Xianxia] 请先停止运行"); return; }
            string report = Apply();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Xianxia] 国风水墨画风已应用：" + report);
        }

        [MenuItem("Xianxia/还原写实画风（作用于当前场景）")]
        public static void RevertMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Xianxia] 请先停止运行"); return; }
            int n = RevertMaterials();
            var t = Object.FindAnyObjectByType<Terrain>();
            if (t != null) { t.materialTemplate = null; t.drawInstanced = true; GuofengProps.RestoreTrees(t); EditorUtility.SetDirty(t); }
            var cloud = GameObject.Find("云海");
            if (cloud != null) Object.DestroyImmediate(cloud);
            SetInk(null, false);
            RealisticLook.Apply();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[Xianxia] 已还原写实画风（{n} 个材质换回原 Shader）");
        }

        public static string Apply()
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Settings", "Guofeng");
            var report = new List<string>();
            Pipeline(report);
            Scene();
            report.Add(TerrainLook());
            report.Add($"卡通材质 {ToonMaterials()} 个");
            report.Add($"草丛灌木 {DetailMaterials()} 种");
            report.Add(GuofengProps.ReplaceTrees(Object.FindAnyObjectByType<Terrain>()));
            report.Add(GuofengProps.ReplaceHouses());
            report.Add(CloudSea());
            Tune();
            AssetDatabase.SaveAssets();
            return string.Join("；", report);
        }

        static Material Mat(string name, string shader)
        {
            string path = $"{Dir}/{name}.mat";
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogError($"[Xianxia] 找不到 Shader {shader}（是不是还没导入完）"); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            return m;
        }

        // ---------- 渲染管线：深度图、阴影；关环境光遮蔽，挂水墨全屏特性 ----------
        static void Pipeline(List<string> report)
        {
            var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) { report.Add("当前不是 URP"); return; }
            var so = new SerializedObject(asset);
            Set(so, "m_RequireDepthTexture", true);
            Set(so, "m_SupportsHDR", true);
            Set(so, "m_SoftShadowsSupported", true);
            var sd = so.FindProperty("m_ShadowDistance"); if (sd != null) sd.floatValue = 220f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            var ink = Mat("InkWash", "Xianxia/InkWash");
            SetInk(ink, true);
            report.Add(ink != null ? "水墨后处理已挂上" : "水墨后处理缺 Shader");
        }

        static void SetInk(Material mat, bool on)
        {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/XianxiaRenderer.asset");
            if (data == null) return;
            foreach (var f in data.rendererFeatures)
                if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion") { f.SetActive(!on); EditorUtility.SetDirty(f); }
            var feat = data.rendererFeatures.OfType<FullScreenPassRendererFeature>().FirstOrDefault(f => f.name == InkName);
            if (feat == null && on)
            {
                feat = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                feat.name = InkName;
                AssetDatabase.AddObjectToAsset(feat, data);
                data.rendererFeatures.Add(feat);
                var mapField = typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mapField?.GetValue(data) is List<long> map && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out string _, out long id)) map.Add(id);
            }
            if (feat != null)
            {
                if (mat != null) feat.passMaterial = mat;
                // 在透明物体之前：水墨只作用于景物，灵气光点、法术光效画在它上面，不会被雾和色阶吃掉
                feat.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
                feat.requirements = ScriptableRenderPassInput.Depth;
                feat.fetchColorBuffer = true;
                feat.SetActive(on && feat.passMaterial != null);
                EditorUtility.SetDirty(feat);
            }
            data.SetDirty();
            EditorUtility.SetDirty(data);
        }

        // ---------- 天空、阳光、环境光、后期 ----------
        static void Scene()
        {
            var sky = Mat("GuofengSky", "Xianxia/GuofengSky");
            if (sky != null) RenderSettings.skybox = sky;

            var sun = RenderSettings.sun;
            if (sun == null) sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null) { var go = new GameObject("Directional Light"); sun = go.AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.transform.rotation = Quaternion.Euler(42, -35, 0);
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.05f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            RenderSettings.sun = sun;
            EditorUtility.SetDirty(sun);

            // 平涂环境光：天青、中间暖灰、地面赭
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.74f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.7f, 0.69f, 0.64f);
            RenderSettings.ambientGroundColor = new Color(0.5f, 0.46f, 0.4f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.25f;
            RenderSettings.fog = false;   // 雾在水墨后处理里做（留白）
            DynamicGI.UpdateEnvironment();

            // 后期：不做色调映射（颜色由水墨后处理决定），只留泛光给灵光
            string pp = $"{Dir}/GuofengPost.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(pp);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, pp); }
            Get<Tonemapping>(profile).mode.Override(TonemappingMode.None);
            var bloom = Get<Bloom>(profile); bloom.threshold.Override(1.05f); bloom.intensity.Override(0.5f); bloom.scatter.Override(0.6f);
            var ca = Get<ColorAdjustments>(profile); ca.postExposure.Override(0f); ca.contrast.Override(0f); ca.saturation.Override(0f);
            Get<Vignette>(profile).intensity.Override(0f);
            EditorUtility.SetDirty(profile);
            var volGo = GameObject.Find("Global Volume");
            if (volGo == null) volGo = new GameObject("Global Volume");
            var vol = volGo.GetComponent<Volume>();
            if (vol == null) vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = profile;
            EditorUtility.SetDirty(vol);

            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                cam.allowHDR = true;
                cam.farClipPlane = Mathf.Max(cam.farClipPlane, 4000);
                var d = cam.GetUniversalAdditionalCameraData();
                d.renderPostProcessing = true;
                d.requiresDepthOption = CameraOverrideOption.On;
                d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                d.antialiasingQuality = AntialiasingQuality.High;
                EditorUtility.SetDirty(d);
                EditorUtility.SetDirty(cam);
            }
        }

        // ---------- 地形：青绿山水 ----------
        static (float min, float max) HeightRange(TerrainData td)
        {
            int res = td.heightmapResolution, step = Mathf.Max(1, res / 128);
            var h = td.GetHeights(0, 0, res, res);
            float mn = float.MaxValue, mx = 0;
            for (int z = 0; z < res; z += step)
                for (int x = 0; x < res; x += step) { mn = Mathf.Min(mn, h[z, x]); mx = Mathf.Max(mx, h[z, x]); }
            return (mn * td.size.y, mx * td.size.y);
        }

        static string TerrainLook()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            if (t == null || t.terrainData == null) return "场景里没有旧地形（新地形由 TerrainStreamer 运行时生成，不走这里）";
            var m = Mat("ToonTerrain", "Xianxia/ToonTerrain");
            if (m == null) return "地形缺 Shader";
            var td = t.terrainData;
            var alpha = td.alphamapTextures;
            m.SetTexture("_Ctrl1", alpha.Length > 1 ? alpha[1] : Texture2D.blackTexture);
            m.SetTexture("_Ctrl2", alpha.Length > 2 ? alpha[2] : Texture2D.blackTexture);
            var (mn, mx) = HeightRange(td);
            float y0 = t.transform.position.y;
            m.SetFloat("_HeightLow", y0 + mn + 0.08f * (mx - mn));
            m.SetFloat("_HeightHigh", y0 + mn + 0.75f * (mx - mn));
            for (int e = 0; e < 5; e++) m.SetColor("_E" + e, Xianxia.Game.Fx.ElemColor(e));
            EditorUtility.SetDirty(m);
            t.materialTemplate = m;
            t.drawInstanced = false;   // 自写的地形 Shader 走普通网格路径
            EditorUtility.SetDirty(t);

            // 雾底：盆地最低处
            var ink = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/InkWash.mat");
            if (ink != null) { ink.SetFloat("_MistBase", y0 + mn); EditorUtility.SetDirty(ink); }
            return $"地形已换青绿山水（海拔 {mn:F0}–{mx:F0} 米）";
        }

        // ---------- 卡通材质：场景里和世界模拟要用到的预制体里所有 URP Lit 材质 ----------
        static readonly string[] LitShaders = { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Complex Lit", "Universal Render Pipeline/Baked Lit" };

        static IEnumerable<Material> SceneAndPrefabMaterials()
        {
            var rs = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).AsEnumerable();
            var rt = Object.FindAnyObjectByType<Xianxia.Game.WorldRuntime>();
            if (rt != null)
                foreach (var p in new[] { rt.npcPrefab, rt.herbPrefab, rt.orePrefab })
                    if (p != null) rs = rs.Concat(p.GetComponentsInChildren<Renderer>(true));
            return rs.Where(r => r != null && !(r is ParticleSystemRenderer)).SelectMany(r => r.sharedMaterials).Where(m => m != null && AssetDatabase.Contains(m)).Distinct();
        }

        static int ToonMaterials()
        {
            var toon = Shader.Find("Xianxia/Toon");
            if (toon == null) return 0;
            int n = 0;
            foreach (var m in SceneAndPrefabMaterials())
            {
                string path = AssetDatabase.GetAssetPath(m);
                if (path.StartsWith(Dir)) continue;
                if (m.shader != toon)
                {
                    if (!LitShaders.Contains(m.shader.name)) continue;
                    m.SetOverrideTag(OrigTag, m.shader.name);
                    bool clip = m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f;
                    bool emis = m.IsKeywordEnabled("_EMISSION");
                    m.shader = toon;
                    if (!emis) m.SetColor("_EmissionColor", Color.black);   // 原材质存着但没启用的自发光值不能带过来
                    if (clip) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
                }
                bool character = path.Contains("Starter Assets");
                m.SetFloat("_Flatten", character ? 0.15f : 0.55f);
                m.SetFloat("_FlattenMip", character ? 3f : 4f);
                m.SetFloat("_RimStrength", character ? 0.3f : 0.12f);
                m.SetFloat("_Cull", m.IsKeywordEnabled("_ALPHATEST_ON") ? 0f : 2f);
                EditorUtility.SetDirty(m);
                n++;
            }
            return n;
        }

        // 草丛、灌木（地形细节）：示例包的写实草换成卡通草——只取贴图的透明轮廓，颜色统一成青绿色，随风摆，远处缩进地面
        static int DetailMaterials()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            var toon = Shader.Find("Xianxia/Toon");
            if (t == null || toon == null) return 0;
            int n = 0;
            float fade = Mathf.Min(t.detailObjectDistance, 80f);
            foreach (var d in t.terrainData.detailPrototypes)
            {
                if (!d.usePrototypeMesh || d.prototype == null) continue;
                foreach (var r in d.prototype.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null || !AssetDatabase.Contains(m)) continue;
                        if (m.shader != toon)
                        {
                            Texture albedo = null;
                            foreach (var prop in m.GetTexturePropertyNames())
                            {
                                var tex = m.GetTexture(prop);
                                if (tex != null && (tex.name.Contains("BaseColor") || tex.name.Contains("Albedo") || tex.name.Contains("Diffuse"))) { albedo = tex; break; }
                            }
                            if (albedo == null) continue;
                            m.SetOverrideTag(OrigTag, m.shader.name);
                            m.shader = toon;
                            m.SetTexture("_BaseMap", albedo);
                        }
                        string nm = m.name.ToLowerInvariant();
                        bool grass = nm.Contains("grass");
                        Color tint = grass ? new Color(0.62f, 0.76f, 0.46f) : new Color(0.5f, 0.7f, 0.5f);
                        if (nm.Contains("dry")) tint = new Color(0.8f, 0.74f, 0.5f);
                        if (nm.Contains("red")) tint = new Color(0.78f, 0.46f, 0.36f);
                        if (nm.Contains("heather")) tint = new Color(0.66f, 0.52f, 0.7f);
                        m.SetColor("_BaseColor", tint);
                        m.SetColor("_EmissionColor", Color.black);   // 示例包的草材质存着白色自发光值，带过来会整片发白
                        m.EnableKeyword("_ALPHATEST_ON");
                        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.45f); m.SetFloat("_Cull", 0);
                        m.SetFloat("_TexColor", 0.3f); m.SetFloat("_Flatten", 0.5f);
                        m.SetFloat("_Wind", grass ? 0.12f : 0.05f); m.SetFloat("_FadeEnd", fade);
                        m.SetColor("_ShadeColor", new Color(0.64f, 0.72f, 0.82f));
                        m.SetFloat("_RimStrength", 0.05f); m.SetFloat("_AmbientK", 0.4f);
                        m.enableInstancing = true;
                        EditorUtility.SetDirty(m);
                        n++;
                    }
            }
            return n;
        }

        static int RevertMaterials()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.shader == null || m.shader.name != "Xianxia/Toon") continue;
                string orig = m.GetTag(OrigTag, false, "");
                var sh = Shader.Find(string.IsNullOrEmpty(orig) ? "Universal Render Pipeline/Lit" : orig);
                if (sh == null) continue;
                m.shader = sh;
                EditorUtility.SetDirty(m);
                n++;
            }
            return n;
        }

        // ---------- 云海：四周群山之外，盆地上方留空 ----------
        static string CloudSea()
        {
            var t = Object.FindAnyObjectByType<Terrain>();
            var mat = Mat("CloudSea", "Xianxia/CloudSea");
            if (t == null || mat == null) return "没铺云海";
            var go = GameObject.Find("云海");
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Plane);
                go.name = "云海";
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var size = t.terrainData.size;
            var p0 = t.transform.position;
            var center = p0 + new Vector3(size.x / 2, 0, size.z / 2);
            float y = p0.y + 78f;   // 盆地丘陵最高不到 40 米，四周环山 90 米以上：只有环山探出云面
            go.transform.position = new Vector3(center.x, y, center.z);
            go.transform.localScale = new Vector3(1000, 1, 1000);   // 10 公里见方
            // 盆地上方留空：留空矩形取地形内缩 9%（环山从这里开始隆起）
            float ix = size.x * 0.41f, iz = size.z * 0.41f;
            mat.SetVector("_Hole", new Vector4(center.x - ix, center.z - iz, center.x + ix, center.z + iz));
            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(go);
            return $"云海铺在海拔 {y:F0} 米";
        }

        // ---------- 画面参数（统一在这里调，重跑菜单生效） ----------
        static void Tune()
        {
            Set($"{Dir}/InkWash.mat", m =>
            {
                C(m, "_InkColor", 0.12f, 0.14f, 0.16f); C(m, "_InkShadow", 0.18f, 0.26f, 0.32f);
                F(m, "_ShadowLift", 0.18f);
                F(m, "_LineWidth", 1.8f); F(m, "_LineStrength", 0.85f);
                F(m, "_DepthThresh", 0.035f); F(m, "_CreaseThresh", 0.004f); F(m, "_CreaseStrength", 0.5f);
                F(m, "_LineFadeStart", 80); F(m, "_LineFadeEnd", 900); F(m, "_Wobble", 0.7f);
                F(m, "_Bands", 4); F(m, "_BandSoft", 0.12f); F(m, "_Posterize", 0.15f);
                F(m, "_Desat", 0.04f); F(m, "_Warm", 0.02f);
                C(m, "_FarInk", 0.42f, 0.53f, 0.58f); F(m, "_FarInkStart", 250); F(m, "_FarInkEnd", 1500); F(m, "_FarInkAmt", 0.5f);
                C(m, "_MistColor", 0.91f, 0.9f, 0.86f); F(m, "_MistStart", 150); F(m, "_MistDensity", 0.00045f);
                F(m, "_MistHeightFalloff", 0.012f); F(m, "_MistMax", 0.85f);
                F(m, "_Grain", 0.05f); F(m, "_Vignette", 0.3f); C(m, "_VignetteColor", 0.8f, 0.74f, 0.62f);
            });
            Set($"{Dir}/GuofengSky.mat", m =>
            {
                C(m, "_Zenith", 0.46f, 0.64f, 0.8f); C(m, "_Horizon", 0.93f, 0.91f, 0.85f); F(m, "_ZenithPow", 0.6f);
                C(m, "_CloudLit", 1f, 0.99f, 0.96f); C(m, "_CloudShade", 0.82f, 0.86f, 0.9f);
                F(m, "_CloudScale", 0.55f); F(m, "_CloudCover", 0.56f); F(m, "_CloudSoft", 0.1f);
                F(m, "_MtnHeight", 0.08f);
            });
            Set($"{Dir}/ToonTerrain.mat", m =>
            {
                C(m, "_GrassLow", 0.68f, 0.76f, 0.5f); C(m, "_GrassMid", 0.43f, 0.66f, 0.5f); C(m, "_GrassHigh", 0.3f, 0.56f, 0.66f);
                C(m, "_RockLow", 0.62f, 0.48f, 0.34f); C(m, "_RockHigh", 0.22f, 0.42f, 0.52f);
                C(m, "_Snow", 0.95f, 0.94f, 0.9f); C(m, "_Dirt", 0.7f, 0.6f, 0.45f);
                C(m, "_ShadeColor", 0.66f, 0.7f, 0.84f); F(m, "_ShadeStep", 0.15f); F(m, "_ShadeSoft", 0.06f);
                F(m, "_AmbientK", 0.25f); F(m, "_Detail", 0.35f); F(m, "_Patch", 0.2f);
            });
            Set($"{Dir}/CloudSea.mat", m =>
            {
                F(m, "_Scale", 0.0025f); F(m, "_Cover", 0.4f); F(m, "_Soft", 0.2f);
                C(m, "_Lit", 0.98f, 0.97f, 0.94f); C(m, "_Shade", 0.78f, 0.83f, 0.88f);
            });
        }

        static void Set(string path, System.Action<Material> f)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) return;
            f(m);
            EditorUtility.SetDirty(m);
        }
        static void F(Material m, string n, float v) { if (m.HasProperty(n)) m.SetFloat(n, v); }
        static void C(Material m, string n, float r, float g, float b) { if (m.HasProperty(n)) m.SetColor(n, new Color(r, g, b, 1)); }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet(out T c)) c = p.Add<T>(true);
            c.active = true;
            if (!AssetDatabase.Contains(c)) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, p); }
            return c;
        }

        static void Set(SerializedObject so, string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; }
    }
}
