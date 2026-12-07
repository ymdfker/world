// 世界俯视图（B）：整张世界从天上往下看。底图全由模拟层数据画出——看到的就是生成规则和天地演化的结果。
//   图层（1/2/3）：地形（高低光影、海湖河）、灵气（五行着色，浓处亮）、岩层。
//   叠加：城镇、每个人（每月刷新，看人往哪聚、村镇怎么长）、玩家。
//   操作：滚轮缩放，右键拖动平移，左键点哪瞬移到哪（看地形用）。
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public class WorldMap : MonoBehaviour
    {
        public static bool IsOpen;
        public WorldRuntime W;
        Texture2D _tex; Color32[] _px;
        int _layer, _builtLayer = -1; long _builtTick = -999;
        float _zoom = 1; Vector2 _center = new Vector2(0.5f, 0.5f);   // 视野中心（0–1，相对整张图）
        Vector2 _dragFrom; bool _drag;
        GUIStyle _label, _title;
        static readonly string[] LayerNames = { "地形", "灵气", "岩层" };
        static readonly Color[] ElemCol = { new Color(1f, .92f, .6f), new Color(.3f, .9f, .35f), new Color(.3f, .6f, 1f), new Color(1f, .35f, .25f), new Color(.85f, .65f, .3f) };

        void Update()
        {
            var kb = Keyboard.current; if (kb == null || W == null || W.Field == null) return;
            if (kb.bKey.wasPressedThisFrame && (IsOpen || !W.UI.AnyWindow)) IsOpen = !IsOpen;
            if (!IsOpen) return;
            if (kb.escapeKey.wasPressedThisFrame) { IsOpen = false; return; }
            if (kb.digit1Key.wasPressedThisFrame) _layer = 0;
            if (kb.digit2Key.wasPressedThisFrame) _layer = 1;
            if (kb.digit3Key.wasPressedThisFrame) _layer = 2;
            // 地形只在开图或换层时画；灵气每年重画一次（地形一年里也会被水慢慢改，同样每年刷新）
            if (_layer != _builtLayer || W.Field.Tick - _builtTick >= 12) Build();
            var ms = Mouse.current;
            if (ms != null)
            {
                float s = ms.scroll.ReadValue().y;
                if (s != 0) _zoom = Mathf.Clamp(_zoom * (s > 0 ? 1.25f : 0.8f), 1, 40);
                if (ms.rightButton.wasPressedThisFrame) { _drag = true; _dragFrom = ms.position.ReadValue(); }
                if (ms.rightButton.wasReleasedThisFrame) _drag = false;
                if (_drag)
                {
                    var p = ms.position.ReadValue(); var d = p - _dragFrom; _dragFrom = p;
                    float size = MapRect().width;
                    _center -= new Vector2(d.x, d.y) / size;   // 屏幕 y 向上，与图的北向一致
                }
                float half = 0.5f / _zoom;
                _center.x = Mathf.Clamp(_center.x, half, 1 - half); _center.y = Mathf.Clamp(_center.y, half, 1 - half);
                if (ms.leftButton.wasPressedThisFrame)
                {
                    var p = ms.position.ReadValue(); var r = MapRect();
                    Vector2 g = new Vector2(p.x, Screen.height - p.y);
                    if (r.Contains(g)) Teleport(ScreenToCell(g, r));
                }
            }
        }

        Rect MapRect() { float s = Mathf.Min(Screen.width, Screen.height) - 60; return new Rect((Screen.width - s) / 2, 40, s, s); }
        // 图上 uv（0–1，y 向北）↔ 屏幕（GUI 坐标 y 向下）
        Vector2 CellToScreen(float cx, float cy, Rect r)
        {
            float u = (cx / WorldField.GW - _center.x) * _zoom + 0.5f, v = (cy / WorldField.GH - _center.y) * _zoom + 0.5f;
            return new Vector2(r.x + u * r.width, r.y + (1 - v) * r.height);
        }
        Vector2 ScreenToCell(Vector2 g, Rect r)
        {
            float u = (g.x - r.x) / r.width, v = 1 - (g.y - r.y) / r.height;
            return new Vector2(((u - 0.5f) / _zoom + _center.x) * WorldField.GW, ((v - 0.5f) / _zoom + _center.y) * WorldField.GH);
        }

        void Build()
        {
            var f = W.Field; var t = f.Terrain; var w = f.Water;
            int GW = WorldField.GW, GH = WorldField.GH, n = GW * GH;
            if (_tex == null || _tex.width != GW) { _tex = new Texture2D(GW, GH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; _px = new Color32[n]; }
            float qmax = 1e-6f;
            if (_layer == 1) for (int i = 0; i < n; i++) { float q = 0; for (int e = 0; e < 5; e++) q += f.Field[e][i]; if (q > qmax) qmax = q; }
            float lq = Mathf.Log(1 + qmax);
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < GW; x++)
                {
                    int i = y * GW + x; float h = t.Height[i];
                    // 光影：西北来光，按东西、南北坡算明暗
                    float hx = t.Height[y * GW + Mathf.Min(GW - 1, x + 1)] - t.Height[y * GW + Mathf.Max(0, x - 1)];
                    float hy = t.Height[Mathf.Min(GH - 1, y + 1) * GW + x] - t.Height[Mathf.Max(0, y - 1) * GW + x];
                    float shade = Mathf.Clamp(1 + (-hx + hy) * 0.02f, 0.55f, 1.35f);
                    Color c;
                    if (h <= 0) c = Color.Lerp(new Color(.12f, .3f, .5f), new Color(.05f, .12f, .3f), Mathf.Clamp01(-h / 60));   // 海：越深越暗
                    else if (_layer == 0)
                    {
                        c = Elev(h) * shade;
                        float depth = w.Fill[i] - h, flow = w.Flow[i];
                        if (depth > 0.3f) c = Color.Lerp(new Color(.3f, .55f, .8f), new Color(.12f, .3f, .6f), Mathf.Clamp01(depth / 30));   // 湖
                        else if (flow > 2e5f) c = Color.Lerp(c, new Color(.2f, .45f, .85f), Mathf.Clamp01((Mathf.Log10(flow) - 5.3f) / 1.5f));   // 河：流量越大越蓝
                    }
                    else if (_layer == 1)
                    {
                        float q = 0; int best = 0; float bq = -1;
                        for (int e = 0; e < 5; e++) { float v = f.Field[e][i]; q += v; if (v > bq) { bq = v; best = e; } }
                        float b = Mathf.Log(1 + q) / lq;
                        c = Color.Lerp(new Color(.08f, .08f, .1f), ElemCol[best], b) * Mathf.Lerp(0.8f, 1.1f, (shade - .55f) / .8f);
                    }
                    else
                    {
                        c = t.Rock[i] == RockKind.Igneous ? new Color(.75f, .3f, .25f) : t.Rock[i] == RockKind.Ore ? new Color(.95f, .85f, .45f) : new Color(.55f, .55f, .52f);
                        c = Color.Lerp(c, new Color(.45f, .35f, .2f), Mathf.Clamp01(t.Soil[i] / 3) * 0.6f) * shade;   // 表土厚处偏褐
                    }
                    c.a = 1; _px[i] = c;
                }
            _tex.SetPixels32(_px); _tex.Apply(false);
            _builtLayer = _layer; _builtTick = f.Tick;
        }

        // 海拔配色：低处绿、丘陵黄绿、山褐灰、高山白
        static Color Elev(float h)
        {
            if (h < 150) return Color.Lerp(new Color(.45f, .65f, .35f), new Color(.6f, .7f, .4f), h / 150);
            if (h < 500) return Color.Lerp(new Color(.6f, .7f, .4f), new Color(.6f, .52f, .38f), (h - 150) / 350);
            if (h < 1500) return Color.Lerp(new Color(.6f, .52f, .38f), new Color(.55f, .53f, .5f), (h - 500) / 1000);
            return Color.Lerp(new Color(.55f, .53f, .5f), new Color(.95f, .95f, .97f), Mathf.Clamp01((h - 1500) / 600));
        }

        void Teleport(Vector2 cell)
        {
            if (!WorldField.InMap((int)cell.x, (int)cell.y)) return;
            var (wx, wz) = WorldField.CellToWorld(cell.x, cell.y);
            var pos = new Vector3(wx, Mathf.Max(0, W.GroundY(wx, wz)) + 1.5f, wz);
            W.Streamer.BuildNearNow(pos);
            var cc = W.PlayerT.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            W.PlayerT.position = pos;
            if (cc != null) cc.enabled = true;
            IsOpen = false;
        }

        void OnGUI()
        {
            if (!IsOpen || _tex == null) return;
            _label ??= new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = Color.white } };
            _title ??= new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            GUI.color = new Color(0, 0, 0, .85f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
            var r = MapRect();
            float half = 0.5f / _zoom;
            GUI.DrawTextureWithTexCoords(r, _tex, new Rect(_center.x - half, _center.y - half, 2 * half, 2 * half));
            GUI.BeginGroup(r); var o = new Vector2(-r.x, -r.y);
            var f = W.Field;
            // 灵脉
            foreach (var v in f.Veins) Dot(CellToScreen(v.X + .5f, v.Y + .5f, r) + o, 4, ElemCol[(int)v.E]);
            // 人：凡人小白点，修士按境界大一点、偏金
            foreach (var a in W.Sim.Agents)
            {
                if (!a.Alive || a.IsPlayer) continue;
                Dot(CellToScreen(a.X, a.Y, r) + o, a.Realm >= 1 ? 4 : 2, a.Realm >= 1 ? new Color(1, .85f, .3f) : new Color(1, 1, 1, .9f));
            }
            // 城镇
            foreach (var tw in f.Towns)
            {
                var p = CellToScreen(tw.X + .5f, tw.Y + .5f, r) + o;
                Dot(p, 7, new Color(.9f, .2f, .2f));
                GUI.Label(new Rect(p.x + 6, p.y - 9, 120, 20), tw.Name, _label);
            }
            // 玩家
            if (W.Player != null && !W.PlayerDead) { var pp = CellToScreen(W.Player.X, W.Player.Y, r) + o; Dot(pp, 9, Color.black); Dot(pp, 7, new Color(1, 1, 0)); }
            GUI.EndGroup();
            int alive = 0, cult = 0; foreach (var a in W.Sim.Agents) if (a.Alive) { alive++; if (a.Realm >= 1) cult++; }
            GUI.Label(new Rect(r.x, 8, r.width, 26), $"世界俯视　{WorldField.GW * WorldField.CellMeters / 1000:F0} × {WorldField.GH * WorldField.CellMeters / 1000:F0} 千米　第 {f.Year} 年　图层：{LayerNames[_layer]}　人口 {alive}（修士 {cult}）　城镇 {f.Towns.Count}", _title);
            GUI.Label(new Rect(r.x, r.yMax + 4, r.width, 20), "1 地形　2 灵气　3 岩层　｜　滚轮缩放　右键拖动　左键点哪瞬移到哪　｜　B / Esc 关闭　｜　红点城镇　白点凡人　金点修士　彩点灵脉　黄点你", _label);
        }

        static void Dot(Vector2 p, float s, Color c) { var k = GUI.color; GUI.color = c; GUI.DrawTexture(new Rect(p.x - s / 2, p.y - s / 2, s, s), Texture2D.whiteTexture); GUI.color = k; }
    }
}
