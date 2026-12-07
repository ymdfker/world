// 树木装饰（1b-1 暂行，1b-3 改成按植被生长）：玩家身边 3×3 区块里按地势、雨水、表土摆树。
//   规则：海里、水里、陡坡、林线以上不长；雨多土厚处密；低处湿润多阔叶、枫，坡上高处多松杉。
//   每格的随机由坐标算出（同一处每次都一样），一帧只种一个区块，免得卡。
using System.Collections.Generic;
using UnityEngine;
using Xianxia.Rules;

namespace Xianxia.Game
{
    public class TreeScatter : MonoBehaviour
    {
        public WorldRuntime W;
        public GameObject[] Pines, Broads;   // 松杉 / 阔叶枫
        public const float TreeLine = 1800, MaxSlope = 0.7f, MaxDensity = 0.45f;
        const int Ring = 1;   // 身边 (2·Ring+1)² 个区块

        readonly Dictionary<int, List<GameObject>> _live = new Dictionary<int, List<GameObject>>();
        readonly Dictionary<GameObject, Stack<GameObject>> _pool = new Dictionary<GameObject, Stack<GameObject>>();
        readonly Dictionary<GameObject, GameObject> _protoOf = new Dictionary<GameObject, GameObject>();
        readonly List<int> _want = new List<int>();
        Transform _root;

        void Start() { _root = new GameObject("树木").transform; }

        void Update()
        {
            if (W == null || W.Field == null || W.PlayerT == null || (Pines.Length + Broads.Length) == 0) return;
            var p = W.PlayerT.position;
            var (fx, fy) = WorldField.WorldToCell(p.x, p.z);
            int pcx = Mathf.Clamp((int)fx, 0, WorldField.GW - 1) / WorldField.ChunkCells, pcy = Mathf.Clamp((int)fy, 0, WorldField.GH - 1) / WorldField.ChunkCells;
            _want.Clear();
            for (int dy = -Ring; dy <= Ring; dy++)
                for (int dx = -Ring; dx <= Ring; dx++)
                {
                    int cx = pcx + dx, cy = pcy + dy;
                    if (cx >= 0 && cy >= 0 && cx < WorldField.CW && cy < WorldField.CH) _want.Add(cy * WorldField.CW + cx);
                }
            // 离开的区块：树收回池里
            var gone = new List<int>();
            foreach (var k in _live.Keys) if (!_want.Contains(k)) gone.Add(k);
            foreach (var k in gone) { foreach (var t in _live[k]) Release(t); _live.Remove(k); }
            // 新进的区块：一帧种一块（离得最近的先种）
            foreach (var k in _want) if (!_live.ContainsKey(k)) { Plant(k); break; }
        }

        void Plant(int key)
        {
            var list = new List<GameObject>(); _live[key] = list;
            var f = W.Field; var t = f.Terrain; var c = f.Climate; var w = f.Water;
            int C = WorldField.ChunkCells, x0 = key % WorldField.CW * C, y0 = key / WorldField.CW * C;
            for (int y = y0; y < Mathf.Min(WorldField.GH, y0 + C); y++)
                for (int x = x0; x < Mathf.Min(WorldField.GW, x0 + C); x++)
                {
                    int i = WorldField.Idx(x, y); float h = t.Height[i];
                    if (h <= 1 || h > TreeLine || t.Slope[i] > MaxSlope || w.Fill[i] - h > 0.1f || w.Surf[i] > 20) continue;
                    float density = Mathf.Clamp01(c.AnnualRain[i] / 1100f) * Mathf.Clamp01(t.Soil[i] / 1.2f) * MaxDensity * (1 - Mathf.Clamp01((h - TreeLine * 0.8f) / (TreeLine * 0.2f)));
                    uint r = Hash(x, y, f.Seed);
                    if (U(r, 0) >= density) continue;
                    bool conifer = h > 500 || t.Slope[i] > 0.3f || c.AnnualRain[i] < 700;
                    var arr = conifer && Pines.Length > 0 || Broads.Length == 0 ? Pines : Broads;
                    var proto = arr[(int)(U(r, 1) * arr.Length) % arr.Length];
                    float px = x + 0.15f + 0.7f * U(r, 2), py = y + 0.15f + 0.7f * U(r, 3);
                    var (wx, wz) = WorldField.CellToWorld(px, py);
                    var go = Get(proto);
                    go.transform.SetPositionAndRotation(new Vector3(wx, W.GroundY(wx, wz) - 0.1f, wz), Quaternion.Euler(0, U(r, 4) * 360, 0));
                    go.transform.localScale = Vector3.one * (0.8f + 0.5f * U(r, 5));
                    list.Add(go);
                }
        }

        GameObject Get(GameObject proto)
        {
            if (_pool.TryGetValue(proto, out var st) && st.Count > 0) { var g = st.Pop(); g.SetActive(true); return g; }
            var go = Instantiate(proto, _root); _protoOf[go] = proto; return go;
        }
        void Release(GameObject go)
        {
            go.SetActive(false);
            var proto = _protoOf[go];
            if (!_pool.TryGetValue(proto, out var st)) _pool[proto] = st = new Stack<GameObject>();
            st.Push(go);
        }

        static uint Hash(int x, int y, int seed)
        {
            unchecked { uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(seed * 83492791); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return h; }
        }
        static float U(uint h, int k) { unchecked { uint v = h + (uint)k * 0x9E3779B9u; v ^= v >> 16; v *= 0x7feb352d; v ^= v >> 15; v *= 0x846ca68b; v ^= v >> 16; return (v & 0xFFFFFF) / 16777216f; } }
    }
}
