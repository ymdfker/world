// 灵药、矿材在 3D 里的样子：玩家周围 160 米内显示
//   灵药 = 一丛植物 + 顶上一点该属性的灵光（药力越足光越大；三十年以上的老药光晕缓缓流转）
//   矿材 = 一块石头 + 嵌着的属性晶簇
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class ItemMarkers : MonoBehaviour
    {
        public float radius = 160;
        readonly Dictionary<HerbItem, GameObject> _herbs = new Dictionary<HerbItem, GameObject>();
        readonly Dictionary<OreSpot, GameObject> _ores = new Dictionary<OreSpot, GameObject>();
        Transform _root;
        float _scanT;

        readonly List<HerbItem> _near = new List<HerbItem>();
        void Start() { _root = new GameObject("灵药与矿材").transform; }

        void Update()
        {
            long __t = Perf.Now();
            try {
            var W = WorldRuntime.I;
            if (W == null || W.Sim == null) return;
            _scanT -= Time.deltaTime;
            if (_scanT <= 0) { _scanT = 0.5f; Rescan(W); }
            float t = Time.time;
            foreach (var kv in _herbs)
            {
                var glow = kv.Value.transform.GetChild(0);
                glow.localPosition = new Vector3(0, 0.55f + Mathf.Sin(t * 1.7f + kv.Key.Id) * 0.06f, 0);
                if (kv.Key.Age >= 30) glow.Rotate(0, 40 * Time.deltaTime, 0);
            }
                    } finally { Perf.Done("灵药标记", __t); }
        }

        public Vector3 HerbPos(HerbItem h) => WorldRuntime.I.CellToWorld(h.X + h.Fx, h.Y + h.Fy);
        public Vector3 OrePos(OreSpot o) => WorldRuntime.I.CellToWorld(o.X + o.Fx, o.Y + o.Fy);

        void Rescan(WorldRuntime W)
        {
            var p = W.PlayerT.position;
            float r2 = radius * radius;
            bool Near(Vector3 q) => (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) < r2;

            var (pcx, pcy) = WorldField.WorldToCell(p.x, p.z);
            W.Sim.HerbsNear(pcx, pcy, radius / WorldField.CellMeters + 1, _near);   // 只查身边那一片格子（全图十几万株，逐株扫太慢）
            var herbSet = _near.Where(h => Near(HerbPos(h))).ToHashSet();
            foreach (var h in _herbs.Keys.Where(h => !herbSet.Contains(h)).ToList()) { Destroy(_herbs[h]); _herbs.Remove(h); }
            foreach (var h in herbSet) if (!_herbs.ContainsKey(h)) _herbs[h] = MakeHerb(W, h);
            // 药力在长：每次扫描更新灵光大小
            foreach (var kv in _herbs) kv.Value.transform.GetChild(0).localScale = Vector3.one * GlowSize(kv.Key);

            var oreSet = W.Sim.Ores.Where(o => Near(OrePos(o))).ToHashSet();
            foreach (var o in _ores.Keys.Where(o => !oreSet.Contains(o)).ToList()) { Destroy(_ores[o]); _ores.Remove(o); }
            foreach (var o in oreSet) if (!_ores.ContainsKey(o)) _ores[o] = MakeOre(W, o);
        }

        static float GlowSize(HerbItem h) => 0.16f + 0.3f * Mathf.Sqrt(Mathf.Clamp01(h.P / 300f));

        GameObject MakeHerb(WorldRuntime W, HerbItem h)
        {
            var go = new GameObject($"灵药 {h.Id}");
            go.transform.SetParent(_root, false);
            go.transform.position = HerbPos(h);
            var glow = Fx.Sphere("灵光", Fx.Glow((int)h.E, h.Age >= 30 ? 4f : 2.5f), GlowSize(h));
            glow.transform.SetParent(go.transform, false);   // 第 0 个子物体
            // 远处也看得见：一道淡淡的灵光柱（老药更高）
            var col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(col.GetComponent<Collider>());
            col.name = "灵光柱";
            var cr = col.GetComponent<MeshRenderer>();
            cr.sharedMaterial = Fx.Glow((int)h.E, 1.5f, 0.12f);
            cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float colH = h.Age >= 30 ? 6f : 3f;
            col.transform.SetParent(go.transform, false);
            col.transform.localPosition = new Vector3(0, colH / 2, 0);
            col.transform.localScale = new Vector3(0.12f, colH / 2, 0.12f);
            var plant = Fx.Prop(W.herbPrefab, go.transform, 0.7f);
            if (plant != null) plant.transform.localRotation = Quaternion.Euler(0, h.Id * 47 % 360, 0);
            return go;
        }

        GameObject MakeOre(WorldRuntime W, OreSpot o)
        {
            var go = new GameObject($"矿材 {o.Id}");
            go.transform.SetParent(_root, false);
            go.transform.position = OrePos(o);
            int e = (int)WorldSim.OreElem(o.MatId);
            var crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(crystal.GetComponent<Collider>());
            crystal.name = "晶簇";
            crystal.GetComponent<MeshRenderer>().sharedMaterial = Fx.Glow(e, 2.2f);
            crystal.transform.SetParent(go.transform, false);
            crystal.transform.localPosition = new Vector3(0, 0.45f, 0);
            crystal.transform.localRotation = Quaternion.Euler(35, o.Id * 31 % 360, 45);
            crystal.transform.localScale = new Vector3(0.18f, 0.4f, 0.18f) * (0.8f + 0.2f * o.N);
            var rock = Fx.Prop(W.orePrefab, go.transform, 0.9f + 0.25f * o.N);
            if (rock != null) rock.transform.localRotation = Quaternion.Euler(0, o.Id * 73 % 360, 0);
            return go;
        }

        // 玩家身边能采的（水平距离 r 米内最近的一个）
        public HerbItem NearestHerb(Vector3 p, float r)
        {
            HerbItem best = null; float bd = r * r;
            foreach (var h in _herbs.Keys) { var q = HerbPos(h); float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z); if (d < bd) { bd = d; best = h; } }
            return best;
        }
        public OreSpot NearestOre(Vector3 p, float r)
        {
            OreSpot best = null; float bd = r * r;
            foreach (var o in _ores.Keys) { var q = OrePos(o); float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z); if (d < bd) { bd = d; best = o; } }
            return best;
        }
        public void Remove(HerbItem h) { if (_herbs.TryGetValue(h, out var g)) { Destroy(g); _herbs.Remove(h); } }
        public void Refresh(OreSpot o) { if (_ores.TryGetValue(o, out var g)) { Destroy(g); _ores.Remove(o); } }
    }
}
