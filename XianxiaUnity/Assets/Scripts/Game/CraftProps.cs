// 炼丹炼器的道具：青铜丹炉、石墩铁砧、按炼器规则尺寸生成的器物模型（剑 / 环 / 舟 / 阵墩）
// 全部用简单几何体拼，卡通材质；NPC 演示和玩家亲手炼制共用
using System.Collections.Generic;
using UnityEngine;
using Xianxia.Rules;

namespace Xianxia.Game
{
    public static class CraftProps
    {
        static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();

        public static Material Toon(string key, Color c, Color shade, bool twoSided = false)
        {
            if (key != null && _mats.TryGetValue(key, out var m) && m != null) return m;
            var sh = Shader.Find("Xianxia/Toon") ?? Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(sh);
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_ShadeColor")) m.SetColor("_ShadeColor", shade);
            if (m.HasProperty("_TexColor")) m.SetFloat("_TexColor", 0);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            if (twoSided && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0);
            if (key != null) _mats[key] = m;
            return m;
        }

        public static GameObject Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(t);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        // 青铜三足丹炉（scale=1 时约 1 米高）。子物体顺序固定：0 炉身、1 炉盖，其余是腰箍、足、耳
        public static GameObject Furnace(Vector3 at, Vector3 face, float scale = 1)
        {
            var root = new GameObject("丹炉").transform;
            root.SetPositionAndRotation(at, Quaternion.LookRotation(-face));
            root.localScale = Vector3.one * scale;
            var br = Toon("bronze", new Color(0.62f, 0.48f, 0.27f), new Color(0.55f, 0.5f, 0.55f));
            var dk = Toon("bronzeDark", new Color(0.36f, 0.3f, 0.2f), new Color(0.6f, 0.55f, 0.6f));
            Part(PrimitiveType.Sphere, root, new Vector3(0, 0.5f, 0), new Vector3(0.72f, 0.56f, 0.72f), br);
            var lid = Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.8f, 0), new Vector3(0.48f, 0.05f, 0.48f), dk);
            Part(PrimitiveType.Sphere, lid.transform, new Vector3(0, 2.2f, 0), new Vector3(0.28f, 2.4f, 0.28f), br);
            Part(PrimitiveType.Cylinder, root, new Vector3(0, 0.52f, 0), new Vector3(0.735f, 0.025f, 0.735f), dk);
            for (int k = 0; k < 3; k++)
            {
                float th = k / 3f * Mathf.PI * 2;
                Part(PrimitiveType.Cylinder, root, new Vector3(Mathf.Cos(th) * 0.22f, 0.15f, Mathf.Sin(th) * 0.22f), new Vector3(0.08f, 0.16f, 0.08f), dk);
            }
            foreach (float x in new[] { -0.36f, 0.36f }) Part(PrimitiveType.Cube, root, new Vector3(x, 0.8f, 0), new Vector3(0.05f, 0.2f, 0.12f), dk);
            return root.gameObject;
        }

        // 石墩铁砧（砧面高约 0.56 米）。子物体顺序：0 石墩、1 铁砧、2 悬空剑胚（blade=true 时）
        public static GameObject Forge(Vector3 at, Vector3 face, bool blade)
        {
            var root = new GameObject("炼器台").transform;
            root.SetPositionAndRotation(at, Quaternion.LookRotation(-face));
            var st = Toon("stone", new Color(0.55f, 0.54f, 0.5f), new Color(0.6f, 0.62f, 0.72f));
            var ir = Toon("iron", new Color(0.3f, 0.32f, 0.35f), new Color(0.55f, 0.58f, 0.7f));
            Part(PrimitiveType.Cube, root, new Vector3(0, 0.2f, 0), new Vector3(0.45f, 0.4f, 0.4f), st);
            Part(PrimitiveType.Cube, root, new Vector3(0, 0.48f, 0), new Vector3(0.6f, 0.16f, 0.26f), ir);
            if (blade)
            {
                var bl = Toon("blade", new Color(0.7f, 0.72f, 0.75f), new Color(0.6f, 0.62f, 0.72f));
                var b = Part(PrimitiveType.Cube, root, new Vector3(0, 1.1f, 0), new Vector3(0.09f, 0.03f, 0.95f), bl);
                Part(PrimitiveType.Cube, b.transform, new Vector3(0, 0, -0.42f), new Vector3(2.6f, 1.6f, 0.04f), ir);
            }
            return root.gameObject;
        }

        // 炼器材料的颜色（矿料飞上砧台、熔成合金时用）
        public static Color MatColor(string id) => id switch
        {
            "fantie" => new Color(0.45f, 0.45f, 0.48f),
            "jinggang" => new Color(0.72f, 0.74f, 0.78f),
            "hantie" => new Color(0.55f, 0.68f, 0.86f),
            "chitong" => new Color(0.82f, 0.46f, 0.26f),
            "jinjing" => new Color(0.96f, 0.78f, 0.3f),
            "qingmu" => new Color(0.45f, 0.7f, 0.4f),
            "leijimu" => new Color(0.38f, 0.32f, 0.48f),
            "lingyu" => new Color(0.6f, 0.9f, 0.76f),
            "xuangui" => new Color(0.3f, 0.42f, 0.36f),
            "huojing" => new Color(0.95f, 0.32f, 0.22f),
            _ => new Color(0.6f, 0.6f, 0.6f),
        };

        // 器物模型：长度沿本地 Z 轴。尺寸来自炼器规则（ForgeRules.Geometry，单位米）
        //   Rod 剑（剑身 + 护手 + 剑柄）　Disc 环（圆环）　Plate 舟（薄板，两头翘起）　Block 阵墩（方墩 + 阵盘）
        public static GameObject ArtModel(ShapeKind shape, float len, float rad, Material m)
        {
            var root = new GameObject("器物").transform;
            switch (shape)
            {
                case ShapeKind.Rod:
                {
                    float L = Mathf.Max(0.3f, len);
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0, L * 0.11f), new Vector3(Mathf.Max(0.04f, rad * 1.3f), 0.014f, L * 0.78f), m);
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0, L * 0.65f - 0.01f), new Vector3(Mathf.Max(0.04f, rad * 1.3f) * 0.6f, 0.012f, 0.04f), m, Quaternion.Euler(0, 45, 0));
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0, -L * 0.29f), new Vector3(0.16f, 0.035f, 0.03f), m);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, 0, -L * 0.39f), new Vector3(0.035f, L * 0.1f, 0.035f), m, Quaternion.Euler(90, 0, 0));
                    break;
                }
                case ShapeKind.Disc:
                {
                    var go = new GameObject("环");
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = Torus(Mathf.Max(0.12f, rad), Mathf.Max(0.02f, rad * 0.16f));
                    go.AddComponent<MeshRenderer>().sharedMaterial = m;
                    break;
                }
                case ShapeKind.Plate:
                {
                    float L = Mathf.Max(0.3f, len), Wd = Mathf.Max(0.12f, rad * 2);
                    Part(PrimitiveType.Cube, root, Vector3.zero, new Vector3(Wd, 0.025f, L * 0.8f), m);
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0.03f, L * 0.45f), new Vector3(Wd * 0.8f, 0.025f, L * 0.14f), m, Quaternion.Euler(-25, 0, 0));
                    Part(PrimitiveType.Cube, root, new Vector3(0, 0.03f, -L * 0.45f), new Vector3(Wd * 0.8f, 0.025f, L * 0.14f), m, Quaternion.Euler(25, 0, 0));
                    break;
                }
                default:
                {
                    float r = Mathf.Max(0.12f, rad);
                    Part(PrimitiveType.Cube, root, Vector3.zero, new Vector3(r * 1.5f, r * 0.6f, r * 1.5f), m);
                    Part(PrimitiveType.Cylinder, root, new Vector3(0, r * 0.31f, 0), new Vector3(r * 1.3f, 0.012f, r * 1.3f), m);
                    break;
                }
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return root.gameObject;
        }

        // 器物表面上的一个随机点（刻纹光点用），本地坐标
        public static Vector3 ArtSurface(ShapeKind shape, float len, float rad)
        {
            switch (shape)
            {
                case ShapeKind.Rod: { float L = Mathf.Max(0.3f, len); return new Vector3(Random.Range(-0.02f, 0.02f), 0.01f, Random.Range(-L * 0.27f, L * 0.5f)); }
                case ShapeKind.Disc: { float a = Random.value * Mathf.PI * 2, R = Mathf.Max(0.12f, rad); return new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0); }
                case ShapeKind.Plate: { float L = Mathf.Max(0.3f, len), Wd = Mathf.Max(0.12f, rad * 2); return new Vector3(Random.Range(-Wd, Wd) * 0.4f, 0.015f, Random.Range(-L, L) * 0.38f); }
                default: { float r = Mathf.Max(0.12f, rad), a = Random.value * Mathf.PI * 2; return new Vector3(Mathf.Cos(a) * r * 0.55f, r * 0.32f, Mathf.Sin(a) * r * 0.55f); }
            }
        }

        // 圆环网格：在 XY 平面内（面朝 Z）
        static readonly Dictionary<(int, int), Mesh> _tori = new Dictionary<(int, int), Mesh>();
        static Mesh Torus(float R, float r)
        {
            var key = (Mathf.RoundToInt(R * 100), Mathf.RoundToInt(r * 100));
            if (_tori.TryGetValue(key, out var cached) && cached != null) return cached;
            const int seg = 40, side = 12;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                for (int j = 0; j <= side; j++)
                {
                    float b = j / (float)side * Mathf.PI * 2;
                    var nn = c * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    v.Add(c * R + nn * r); n.Add(nn);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < side; j++)
                {
                    int a0 = i * (side + 1) + j, a1 = a0 + side + 1;
                    tri.Add(a0); tri.Add(a1); tri.Add(a0 + 1);
                    tri.Add(a0 + 1); tri.Add(a1); tri.Add(a1 + 1);
                }
            var m = new Mesh { name = "Torus" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0); m.RecalculateBounds();
            _tori[key] = m;
            return m;
        }
    }
}
