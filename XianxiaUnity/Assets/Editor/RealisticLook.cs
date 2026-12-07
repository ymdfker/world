// 写实光照与后期：天空、太阳、空气透视（雾）、远距离软阴影、环境光遮蔽、色调映射、泛光、调色、抗锯齿
// 菜单：Xianxia/写实光照与后期（作用于当前场景）；生成世界场景时也会自动执行
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Xianxia.EditorTools
{
    public static class RealisticLook
    {
        const string Dir = "Assets/Settings";

        [MenuItem("Xianxia/写实光照与后期（作用于当前场景）")]
        public static void ApplyMenu()
        {
            Apply();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Xianxia] 写实光照与后期已应用");
        }

        public static void Apply()
        {
            ConfigurePipeline();
            ConfigureScene();
            AssetDatabase.SaveAssets();
        }

        // ---------- 渲染管线：阴影、HDR、环境光遮蔽 ----------
        static void ConfigurePipeline()
        {
            var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) { Debug.LogWarning("[Xianxia] 当前不是 URP，先执行 Xianxia/配置渲染管线（URP）"); return; }
            var so = new SerializedObject(asset);
            // 阴影：300 米（原来只有 50 米，远处山体没有阴影）。实测 400 米 + 4096 分辨率时阴影占 3.4 毫秒/帧，树多了吃不消
            SetFloat(so, "m_ShadowDistance", 300f);
            SetInt(so, "m_ShadowCascadeCount", 4);
            SetVector3(so, "m_Cascade4Split", new Vector3(0.05f, 0.15f, 0.4f));
            SetInt(so, "m_MainLightShadowmapResolution", 2048);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_SupportsHDR", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            // 屏幕空间环境光遮蔽（URP 的这个渲染特性是内部类型，只能用反射创建）
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(Dir + "/XianxiaRenderer.asset");
            if (data == null) return;
            var ssaoType = typeof(ScriptableRendererFeature).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
            if (ssaoType == null) return;
            var feat = data.rendererFeatures.FirstOrDefault(f => f != null && f.GetType() == ssaoType);
            if (feat == null)
            {
                feat = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                feat.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(feat, data);
                data.rendererFeatures.Add(feat);
                var mapField = typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mapField?.GetValue(data) is List<long> map && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out string _, out long id)) map.Add(id);
            }
            // 省开销的设置（实测默认设置占 5 毫秒/帧）：只用深度（默认的“深度+法线”要把所有树和草多画一遍）、半分辨率、中等模糊
            var fso = new SerializedObject(feat);
            SetInt(fso, "m_Settings.Source", 0);        // Depth
            SetBool(fso, "m_Settings.Downsample", true);
            SetInt(fso, "m_Settings.Samples", 1);       // Medium，8 次采样
            SetInt(fso, "m_Settings.BlurQuality", 1);   // Medium（高斯）
            SetInt(fso, "m_Settings.NormalSamples", 1); // Medium
            fso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(feat);
            data.SetDirty();
            EditorUtility.SetDirty(data);

            // 细节层级：Ultra 档默认 2.0，远处的树一直用最精细的模型，改为 1.0
            QualitySettings.lodBias = 1f;
        }

        // ---------- 场景：天空、太阳、环境光、雾、后期、相机 ----------
        static void ConfigureScene()
        {
            // 天空（程序天空：大气散射 + 太阳光盘）
            var sky = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/XianxiaSky.mat");
            if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, Dir + "/XianxiaSky.mat"); }
            sky.SetFloat("_SunDisk", 2);
            sky.SetFloat("_SunSize", 0.03f);
            sky.SetFloat("_SunSizeConvergence", 6);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetColor("_SkyTint", new Color(0.5f, 0.58f, 0.7f));
            sky.SetColor("_GroundColor", new Color(0.36f, 0.37f, 0.35f));
            sky.SetFloat("_Exposure", 1.1f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;

            // 太阳：偏暖、斜射（拉出长影子，山体有明暗）
            var sun = RenderSettings.sun;
            if (sun == null) sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null) { var go = new GameObject("Directional Light"); sun = go.AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.transform.rotation = Quaternion.Euler(30, -40, 0);
            sun.color = new Color(1f, 0.93f, 0.83f);
            sun.intensity = 1.7f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
            RenderSettings.sun = sun;

            // 环境光与反射取自天空
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;

            // 空气透视：指数平方雾，300 米外开始泛蓝，1 千米外几乎融进天色
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0015f;
            RenderSettings.fogColor = new Color(0.66f, 0.74f, 0.83f);
            DynamicGI.UpdateEnvironment();

            // 后期
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Dir + "/XianxiaPost.asset");
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, Dir + "/XianxiaPost.asset"); }
            var tm = Get<Tonemapping>(profile); tm.mode.Override(TonemappingMode.ACES);
            var bloom = Get<Bloom>(profile); bloom.threshold.Override(1.0f); bloom.intensity.Override(0.35f); bloom.scatter.Override(0.65f);
            var ca = Get<ColorAdjustments>(profile); ca.postExposure.Override(0.25f); ca.contrast.Override(12f); ca.saturation.Override(-4f);
            var wb = Get<WhiteBalance>(profile); wb.temperature.Override(5f);
            var vig = Get<Vignette>(profile); vig.intensity.Override(0.18f); vig.smoothness.Override(0.5f);
            EditorUtility.SetDirty(profile);
            var volGo = GameObject.Find("Global Volume");
            if (volGo == null) volGo = new GameObject("Global Volume");
            var vol = volGo.GetComponent<Volume>();
            if (vol == null) vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 0; vol.sharedProfile = profile;

            // 相机：开后期、HDR、SMAA 抗锯齿、看得更远
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                cam.allowHDR = true;
                cam.farClipPlane = Mathf.Max(cam.farClipPlane, 3000);
                var d = cam.GetUniversalAdditionalCameraData();
                d.renderPostProcessing = true;
                d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                d.antialiasingQuality = AntialiasingQuality.High;
                d.renderShadows = true;
                EditorUtility.SetDirty(d);
                EditorUtility.SetDirty(cam);
            }
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet(out T c)) c = p.Add<T>(true);
            c.active = true;
            if (!AssetDatabase.Contains(c)) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, p); }
            return c;
        }

        static void SetFloat(SerializedObject so, string n, float v) { var p = so.FindProperty(n); if (p != null) p.floatValue = v; }
        static void SetInt(SerializedObject so, string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; }
        static void SetBool(SerializedObject so, string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; }
        static void SetVector3(SerializedObject so, string n, Vector3 v) { var p = so.FindProperty(n); if (p != null) p.vector3Value = v; }
    }
}
