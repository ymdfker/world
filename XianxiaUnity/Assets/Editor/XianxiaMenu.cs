// 编辑器菜单与命令行入口
//   Xianxia/配置渲染管线（URP） —— 也可命令行：-executeMethod Xianxia.EditorTools.XianxiaMenu.ConfigureURP
//   Xianxia/生成世界场景        —— 也可命令行：-executeMethod Xianxia.EditorTools.XianxiaMenu.GenerateWorld
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Rules;
using Xianxia.World;

namespace Xianxia.EditorTools
{
    public static class XianxiaMenu
    {
        const string GenDir = "Assets/Generated";
        const string ScenePath = "Assets/Scenes/World.unity";

        [MenuItem("Xianxia/配置渲染管线（URP）")]
        public static void ConfigureURP()
        {
            // 用反射创建，避免 URP 包未装时编译失败
            var dataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRendererData, Unity.RenderPipelines.Universal.Runtime");
            var assetType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            if (dataType == null || assetType == null) { Debug.LogError("[Xianxia] 未找到 URP 包"); return; }
            Directory.CreateDirectory("Assets/Settings");
            var data = (ScriptableObject)ScriptableObject.CreateInstance(dataType);
            AssetDatabase.CreateAsset(data, "Assets/Settings/XianxiaRenderer.asset");
            var create = assetType.GetMethod("Create", new[] { Type.GetType("UnityEngine.Rendering.Universal.ScriptableRendererData, Unity.RenderPipelines.Universal.Runtime") });
            var asset = (RenderPipelineAsset)create.Invoke(null, new object[] { data });
            AssetDatabase.CreateAsset(asset, "Assets/Settings/XianxiaURP.asset");
            GraphicsSettings.defaultRenderPipeline = asset;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = asset; }
            QualitySettings.SetQualityLevel(cur, false);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            // 输入：新旧输入系统都启用（第三人称入门资源用新输入系统）
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (ps.Length > 0)
            {
                var so = new SerializedObject(ps[0]);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null) { prop.intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Xianxia] URP 配置完成");
        }

        const string StarterPrefabs = "Assets/Starter Assets/Runtime/ThirdPersonController/Prefabs/";

        [MenuItem("Xianxia/放入角色（第三人称＋灵力）")]
        public static void PlacePlayer()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            if (PlacePlayerInScene()) EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        // 直接从 Assets/Starter Assets 取角色、主相机、跟随相机（入门资源自带的部署功能只认包形式安装的版本）
        static bool PlacePlayerInScene()
        {
            var armPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterPrefabs + "PlayerArmature.prefab");
            var camPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterPrefabs + "MainCamera.prefab");
            var vcamPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterPrefabs + "PlayerFollowCamera.prefab");
            if (armPrefab == null || camPrefab == null || vcamPrefab == null)
            {
                Debug.LogError("[Xianxia] 没找到入门资源的预制体，请确认已导入 Starter Assets - ThirdPerson（应在 Assets/Starter Assets）");
                return false;
            }
            // 清掉旧的角色和相机（可重复执行）
            foreach (var n in new[] { "PlayerArmature", "PlayerFollowCamera", "MainCamera", "Main Camera" })
                for (var o = GameObject.Find(n); o != null; o = GameObject.Find(n)) UnityEngine.Object.DestroyImmediate(o);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(armPrefab);
            var cam = (GameObject)PrefabUtility.InstantiatePrefab(camPrefab);
            var vcam = (GameObject)PrefabUtility.InstantiatePrefab(vcamPrefab);

            // 跟随相机对准角色的相机目标
            Transform target = null;
            var tpc = player.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "ThirdPersonController");
            if (tpc != null)
            {
                var p = new SerializedObject(tpc).FindProperty("CinemachineCameraTarget");
                if (p != null && p.objectReferenceValue is GameObject g) target = g.transform;
            }
            if (target == null) target = player.transform.Find("PlayerCameraRoot");
            var cmc = vcam.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "CinemachineCamera");
            if (cmc != null && target != null)
            {
                var so = new SerializedObject(cmc);
                var follow = so.FindProperty("Target.TrackingTarget") ?? so.FindProperty("m_Follow");
                if (follow != null) { follow.objectReferenceValue = target; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
            // 跟随距离 5 米
            var tpf = vcam.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "CinemachineThirdPersonFollow");
            if (tpf != null)
            {
                var so = new SerializedObject(tpf);
                var dist = so.FindProperty("CameraDistance");
                if (dist != null) { dist.floatValue = 5f; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
            // 步速：走 3 米/秒，跑 7 米/秒
            if (tpc != null)
            {
                var so = new SerializedObject(tpc);
                var mv = so.FindProperty("MoveSpeed"); if (mv != null) mv.floatValue = 3f;
                var sp = so.FindProperty("SprintSpeed"); if (sp != null) sp.floatValue = 7f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 出生点：第一个聚落旁
            var wf = new WorldField { Seed = 7 };
            wf.Init();
            var (x, z) = WorldField.CellToWorld(wf.Towns[0].X + 0.5f, wf.Towns[0].Y + 0.5f);
            z += 30;
            var terrain = Terrain.activeTerrain;
            float y = terrain != null ? terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y : 60;
            player.transform.position = new Vector3(x, y + 0.2f, z);
            vcam.transform.position = player.transform.position + new Vector3(0, 2, -4);

            if (player.GetComponent<Xianxia.Player.QiCultivator>() == null) player.AddComponent<Xianxia.Player.QiCultivator>();
            var camComp = cam.GetComponent<Camera>();
            if (camComp != null) camComp.farClipPlane = 2000;

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Selection.activeGameObject = player;
            Debug.Log($"[Xianxia] 角色已放在 {wf.Towns[0].Name} 旁 {player.transform.position}，已挂上灵力系统；跟随相机{(target != null && cmc != null ? "已对准角色" : "未能自动对准（需手动设置）")}。点运行（▶）开始试玩。");
            return true;
        }

        [MenuItem("Xianxia/自动试玩诊断（约 100 秒，期间别碰鼠标键盘）")]
        public static void AutoPlaytest()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Xianxia] 请先停止运行"); return; }
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
            }
            if (EnsureWorldRuntime()) EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            PlayerSettings.enableFrameTimingStats = true;   // 让诊断能分别读到 CPU、GPU 每帧耗时
            SessionState.SetBool(Xianxia.DevTools.AutoPlaytest.Flag, true);
            EditorApplication.EnterPlaymode();
        }

        // 世界模拟接入场景：挂上 WorldRuntime，填好修士模型、灵药、矿材用的预制体（已有就只更新引用）
        [MenuItem("Xianxia/接入世界模拟（当前场景）")]
        public static void AddWorldRuntimeMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Xianxia] 请先停止运行"); return; }
            EnsureWorldRuntime();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[Xianxia] 世界模拟已接入当前场景。点运行（▶）开始；按 H 看全部按键。");
        }

        static bool EnsureWorldRuntime()
        {
            var rt = UnityEngine.Object.FindAnyObjectByType<Xianxia.Game.WorldRuntime>();
            bool added = rt == null;
            if (added) rt = new GameObject("世界模拟").AddComponent<Xianxia.Game.WorldRuntime>();
            GameObject Load(params string[] paths) => paths.Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).FirstOrDefault(g => g != null);
            rt.npcPrefab = Load(StarterPrefabs + "PlayerArmature.prefab");
            rt.herbPrefab = Load("Assets/Scans/model_fern_02/_URP/model_fern_02_1.prefab", "Assets/Scans/model_weed_plant_02/_URP/model_weed_plant_02.prefab", "Assets/Scans/model_shrub_04/_URP/model_shrub_04.prefab");
            rt.orePrefab = Load("Assets/Scans/model_rock_09/_URP/model_rock_09.prefab", "Assets/Scans/model_boulder_01/_URP/model_boulder_01.prefab");
            EditorUtility.SetDirty(rt);
            EditorSceneManager.MarkSceneDirty(rt.gameObject.scene);
            if (rt.npcPrefab == null) Debug.LogWarning("[Xianxia] 没找到入门资源的角色预制体，修士将不显示人形");
            return added;
        }

        [MenuItem("Xianxia/生成世界场景")]
        public static void GenerateWorld()
        {
            MegascansImporter.ImportAll(force: false);   // 新放进 Assets/Scans 的素材先转好材质和预制体
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            AssetDatabase.CreateFolder("Assets", "Generated");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var wf = new WorldField { Seed = 7 };
            wf.Init();
            // 地表：有导入的 Megascans 写实材质就用（草地/岩石/积雪/泥土），没有的槽位用程序贴图
            var baseLayers = MegascansImporter.FindTerrainLayers();
            // 示例地形包里的地表层是和它的树、草配套调好的（10–25 米大尺寸平铺，远处不会糊成一片），有就优先用；积雪仍用扫描材质
            const string DemoLayers = "Assets/TerrainDemoScene_URP/Terrain/Layers/";
            void UseDemo(int slot, string name)
            {
                var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(DemoLayers + name + ".terrainlayer");
                if (l != null) baseLayers[slot] = l;
            }
            UseDemo(WorldGen.SlotGrass, "Grass_A");
            UseDemo(WorldGen.SlotRock, "Cliff_Mossy_E");
            UseDemo(WorldGen.SlotDirt, "Grass_Soil_A");
            WorldGen.Build(wf, (name, obj) => { AssetDatabase.CreateAsset(obj, $"{GenDir}/{name}"); return obj; }, baseLayers);

            // 相机先放在第一个聚落旁
            var town = WorldGen.TownCenter(wf, 0);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = town + new Vector3(0, 12, -40);
                cam.transform.LookAt(town + Vector3.up * 3);
                cam.farClipPlane = 2000;
            }

            // 地表着色图必须作为地形资源的子资源保存，否则重新加载会丢
            var terrainComp = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            if (terrainComp != null)
            {
                foreach (var tex in terrainComp.terrainData.alphamapTextures)
                    if (tex != null && !AssetDatabase.Contains(tex)) AssetDatabase.AddObjectToAsset(tex, terrainComp.terrainData);
                EditorUtility.SetDirty(terrainComp.terrainData);
            }
            // 自检：地形高度必须还在（以前出过存盘顺序错误导致整个世界变平的问题）
            if (terrainComp != null && WorldGen.EnsureHeights(terrainComp.terrainData))
                Debug.LogWarning("[Xianxia] 地形高度丢失（变成平地），已重新写入");
            // 摆放岩石、植物、枯木（避开聚落）
            var townCenters = Enumerable.Range(0, wf.Towns.Count).Select(i => WorldGen.TownCenter(wf, i)).ToList();
            int props = ScatterProps.Scatter(townCenters);
            var veg = Vegetation.Plant(townCenters);   // 树林、草丛（取自 Unity 官方地形示例包）
            if (AssetDatabase.LoadAssetAtPath<GameObject>(StarterPrefabs + "PlayerArmature.prefab") != null) PlacePlayerInScene();
            EnsureWorldRuntime();    // 世界模拟：修士、灵药、矿材、斗法、炼丹炼器
            RealisticLook.Apply();   // 阴影、抗锯齿等管线基础设置（放在角色之后，让相机也开上后期）
            GuofengLook.Apply();     // 国风卡通 + 水墨画风：地形上色、卡通材质、天空云海、水墨后处理

            float topH = terrainComp != null ? WorldGen.MaxSampledHeight(terrainComp.terrainData) : 0;
            if (terrainComp != null && topH < 1f) Debug.LogError("[Xianxia] 地形是平的：高度数据没写进去，请把这条日志发给开发者");
            if (terrainComp != null) EditorUtility.SetDirty(terrainComp.terrainData);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"[Xianxia] 世界场景已生成：灵脉 {wf.Veins.Count} 条，聚落 {wf.Towns.Count} 个，出生点 {wf.Towns[0].Name} {town}，坡度 < 35° 的可行走面积 {WorldGen.WalkableRatio * 100:F0}%；地表层 {string.Join("/", baseLayers.Select(l => l != null ? l.name : "程序贴图"))}；地形最高 {topH:F0} 米；摆放岩石植物 {props} 件；树 {veg.Trees} 棵（{veg.TreeKinds} 种）、草丛 {veg.DetailKinds} 种共 {veg.DetailInstances / 10000f:F0} 万株，来源 {veg.Source}");
            if (veg.DetailInfo != null) Debug.Log($"[Xianxia] 草丛：{veg.DetailInfo}");
        }
    }
}
