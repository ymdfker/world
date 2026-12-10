// 世界俯视观测窗：只为看清规则跑出来的结果。
//   1 地形  2 灵气  3 岩层   空格 推进一个月   R 连续推进开/关   滚轮缩放  右键拖动
using System;
using Godot;
using Xianxia.Rules;

public partial class WorldView : Control
{
    WorldField _w;
    TextureRect _map;
    Label _info;
    int _layer = 1;
    bool _run;
    double _acc;

    public override void _Ready()
    {
        // 命令行：-- seed=N size=WxH（不给就是默认；给了就不读写缓存）
        int seed = 4, gw = 1000, gh = 600; bool custom = false;   // 4a 起默认大图 10×6 km（同生成器、同种子，旧图 size=200x120）
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("seed=") && int.TryParse(a.Substring(5), out var s)) { seed = s; custom = true; }
            else if (a.StartsWith("size="))
            {
                var p = a.Substring(5).Split('x');
                if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h)) { gw = w; gh = h; custom = true; }
            }
        }
        WorldField.Configure(gw, gh);
        _w = new WorldField { Seed = seed };
        if (custom) _w.Init(); else _w.Init(ProjectSettings.GlobalizePath("user://world_cache.bin"));
        _map = new TextureRect { StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = TextureFilterEnum.Nearest };
        _map.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_map);
        _info = new Label { Position = new Vector2(10, 10) };
        AddChild(_info);
        Redraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Key1) _layer = 1;
            else if (k.Keycode == Key.Key2) _layer = 2;
            else if (k.Keycode == Key.Key3) _layer = 3;
            else if (k.Keycode == Key.Space) Month();
            else if (k.Keycode == Key.R) _run = !_run;
            Redraw();
        }
        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp) Zoom(1.15f, mb.Position);
            if (mb.ButtonIndex == MouseButton.WheelDown) Zoom(1 / 1.15f, mb.Position);
        }
        if (e is InputEventMouseMotion mm && (mm.ButtonMask & MouseButtonMask.Right) != 0) _map.Position += mm.Relative;
    }

    void Zoom(float f, Vector2 at)
    {
        var old = _map.Scale; _map.Scale = old * f;
        _map.Position = at - (at - _map.Position) * f;
    }

    public override void _Process(double dt)
    {
        if (!_run) return;
        _acc += dt; if (_acc < 0.2) return; _acc = 0;
        Month(); Redraw();
    }

    void Month() { _w.Step(); _w.Tick++; }

    void Redraw()
    {
        int W = WorldField.GW, H = WorldField.GH, n = W * H;
        var img = Image.CreateEmpty(W, H, false, Image.Format.Rgb8);
        float qmax = 1e-6f;
        if (_layer == 2) for (int i = 0; i < n; i++) qmax = Math.Max(qmax, Qi(i));
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = WorldField.Idx(x, y);
                img.SetPixel(x, H - 1 - y, _layer switch { 2 => QiColor(i, qmax), 3 => RockColor(i), _ => TerrainColor(i) });
            }
        _map.Texture = ImageTexture.CreateFromImage(img);
        string name = _layer switch { 2 => "灵气", 3 => "岩层", _ => "地形" };
        _info.Text = $"第 {_w.Year} 年 {_w.Month} 月　图层：{name}　[1 地形 2 灵气 3 岩层　空格 一个月　R 连续{(_run ? "（运行中）" : "")}　滚轮缩放 右键拖动]";
    }

    float Qi(int i) { float s = 0; for (int e = 0; e < 5; e++) s += _w.Field[e][i]; return s; }

    Color TerrainColor(int i)
    {
        float h = _w.Terrain.Height[i];
        if (h < 0) return new Color(0.10f, 0.20f, 0.45f).Lerp(new Color(0.25f, 0.45f, 0.70f), Mathf.Clamp(1 + h / 200f, 0, 1));
        if (_w.Water.Surf[i] > 50) return new Color(0.30f, 0.55f, 0.80f);
        float t = Mathf.Clamp(h / 2500f, 0, 1);
        var c = new Color(0.35f, 0.55f, 0.30f).Lerp(new Color(0.55f, 0.50f, 0.38f), Mathf.Clamp(t * 2, 0, 1));
        if (t > 0.5f) c = c.Lerp(new Color(0.95f, 0.95f, 0.95f), (t - 0.5f) * 2);
        return c;
    }

    static readonly Color[] Elem = { new Color(0.95f, 0.85f, 0.3f), new Color(0.3f, 0.85f, 0.35f), new Color(0.3f, 0.5f, 0.95f), new Color(0.95f, 0.3f, 0.25f), new Color(0.7f, 0.5f, 0.3f) };   // 金 木 水 火 土
    Color QiColor(int i, float qmax)
    {
        float tot = Qi(i); if (tot <= 0) return Colors.Black;
        var c = new Color(0, 0, 0);
        for (int e = 0; e < 5; e++) { float w = _w.Field[e][i] / tot; c = new Color(c.R + Elem[e].R * w, c.G + Elem[e].G * w, c.B + Elem[e].B * w); }
        return Colors.Black.Lerp(c, Mathf.Sqrt(tot / qmax));
    }

    Color RockColor(int i) => _w.Terrain.Height[i] < 0 ? new Color(0.1f, 0.15f, 0.3f) : _w.Terrain.Rock[i] switch
    {
        RockKind.Igneous => new Color(0.45f, 0.25f, 0.25f),
        RockKind.Ore => new Color(0.85f, 0.75f, 0.30f),
        _ => new Color(0.55f, 0.55f, 0.55f),
    };
}
