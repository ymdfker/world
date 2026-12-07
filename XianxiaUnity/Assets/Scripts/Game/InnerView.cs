// 内视：闭目内观自身——周围世界隐去，身体成淡墨虚影，36 窍穴、经脉、灵根串、丹田历历在目
//   V 进出（站着也能看、点选目标）；打坐时按住左键引导冲穴（压力进绿区加速，越过红线经脉受损）
//   右键拖动绕身体转（可转到背后），滚轮推拉；R 打坐 / 起身
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class InnerView : MonoBehaviour
    {
        public const int Layer = 30;                  // 内视时相机只看这一层：玩家身体 + 内视光点
        public const float PanelRight = 440;          // 左侧面板右沿（像素）：鼠标在面板上时不转镜头、不点穴
        public bool inkOff = true;                    // 内视时关掉全屏水墨（它会把深色背景洗成纸色）

        public bool On { get; private set; }
        public int Hover { get; private set; } = -1;
        public float Pressure { get; private set; }
        public bool Guiding { get; private set; }     // 这一帧压力在绿区、正在加速
        public string Msg { get; private set; }
        [System.NonSerialized] public float Yaw;      // 镜头绕身体的角度（0 = 正面）
        // 探针用：强制悬停某穴、强制按住左键、强制压力
        [System.NonSerialized] public int ForceHover = -1;
        [System.NonSerialized] public bool ForcePress;
        [System.NonSerialized] public float ForcePressure = -1;

        WorldRuntime W => WorldRuntime.I;
        Agent P => W.Player;

        float _pitch = 8, _dist = 2.2f, _shake;
        Vector3 _camVel;
        bool _pressArmed, _wasForce;                  // 这次按下是不是加压（按在别的可冲穴上是改目标，不加压）
        int _mask; CameraClearFlags _clear; Color _bg; bool _fog;   // 进来前的现场
        readonly List<(Renderer r, Material[] m, int layer)> _saved = new List<(Renderer, Material[], int)>();
        Material _ghost;
        UnityEngine.Rendering.Universal.FullScreenPassRendererFeature _ink; bool _inkWas;

        void Start()
        {
            var cam = Camera.main;
            if (cam != null) cam.cullingMask |= 1 << Layer;
        }

        public bool Enter(out string why)
        {
            why = null;
            if (W == null || W.PlayerDead) { why = "人已不在"; return false; }
            if (W.Combat.Active) { why = "斗法正酣，无暇内视"; return false; }
            if (W.Qi.Current != Xianxia.Player.QiCultivator.Mode.Ground) { why = "须落到地上才能内视"; return false; }
            var cam = Camera.main; if (cam == null) { why = "没有镜头"; return false; }
            if (On) return true;
            On = true; Msg = null; Pressure = 0; Yaw = 0; _pitch = 8; _camVel = Vector3.zero; _pressArmed = false;
            PlayerRig.LockInput(W.PlayerT, true);
            PlayerRig.TakeCamera(true);
            _mask = cam.cullingMask; _clear = cam.clearFlags; _bg = cam.backgroundColor; _fog = RenderSettings.fog;
            cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f); RenderSettings.fog = false;
            Ghost(true);
            Ink(false);
            _hud = W.Qi.showHud; W.Qi.showHud = false;   // 面板里已有灵力，左上角的行走 HUD 先收起
            _dist = FitDist(cam);
            W.QiFx.Neishi = true;
            // 还没选过目标（刚入仙途、没打坐过）：先按选路给一个，面板上才有东西可看
            if (!W.Sim.CanTarget(P, P.XueTarget)) W.Sim.SetTarget(P, W.Sim.CheapestTarget(P));
            return true;
        }

        bool _hud = true;
        public void Exit()
        {
            if (!On) return;
            On = false; Pressure = 0; Guiding = false; Hover = -1; ForcePress = false; ForceHover = -1; ForcePressure = -1;
            var cam = Camera.main;
            if (cam != null) { cam.cullingMask = _mask; cam.clearFlags = _clear; cam.backgroundColor = _bg; }
            RenderSettings.fog = _fog;
            Ghost(false);
            Ink(true);
            if (W != null)
            {
                if (W.Qi != null) W.Qi.showHud = _hud;
                PlayerRig.LockInput(W.PlayerT, false);
                if (W.QiFx != null) { W.QiFx.Neishi = false; W.QiFx.Hover = -1; W.QiFx.Guiding = false; }
            }
            PlayerRig.TakeCamera(false);
        }
        void OnDisable() => Exit();

        // 身体换成淡墨虚影，并挪到内视层；出去时换回原材质、原层
        void Ghost(bool on)
        {
            if (on)
            {
                if (_ghost == null) { var sh = Shader.Find("Xianxia/InkGhost"); _ghost = new Material(sh != null ? sh : Shader.Find("Sprites/Default")); }
                _saved.Clear();
                foreach (var r in W.PlayerT.GetComponentsInChildren<Renderer>())
                {
                    if (r is ParticleSystemRenderer) continue;
                    _saved.Add((r, r.sharedMaterials, r.gameObject.layer));
                    var ms = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < ms.Length; i++) ms[i] = _ghost;
                    r.sharedMaterials = ms;
                    r.gameObject.layer = Layer;
                }
            }
            else
            {
                foreach (var (r, m, layer) in _saved) if (r != null) { r.sharedMaterials = m; r.gameObject.layer = layer; }
                _saved.Clear();
            }
        }

        // 全屏水墨：进来时关、出去时还原
        void Ink(bool restore)
        {
            if (!inkOff) return;
            if (!restore)
            {
                _ink = null;
                foreach (var f in Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.FullScreenPassRendererFeature>())
                    if (f.name == "InkWash") _ink = f;
                if (_ink != null) { _inkWas = _ink.isActive; _ink.SetActive(false); }
            }
            else if (_ink != null) { _ink.SetActive(_inkWas); _ink = null; }
        }

        // 窍穴的上下跨度（世界坐标 y）
        (float lo, float hi) Span()
        {
            var b = W.QiFx.BodyOf(P);
            if (b == null) { float y = W.PlayerT.position.y; return (y, y + 1.6f); }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in b.P) { lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); }
            return (lo, hi);
        }
        // 让整个身体装进画面
        float FitDist(Camera cam)
        {
            var (lo, hi) = Span();
            return Mathf.Clamp(Mathf.Max(0.6f, hi - lo) * 0.72f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), 1.2f, 4f);
        }
        Vector3 Focus() { var (lo, hi) = Span(); var c = W.PlayerT.position; c.y = lo + (hi - lo) * 0.45f; return c; }   // 略偏下：盘起的膝盖比涌泉还低

        void Update()
        {
            if (!On) return;
            if (W.PlayerDead || W.Combat.Active) { W.UI.CloseNeishi(); return; }
            var kb = Keyboard.current; var m = Mouse.current;
            if (kb != null && kb.rKey.wasPressedThisFrame) W.SetMeditating(!P.Meditating);
            PlayerRig.ZeroInput(W.PlayerT);
            UpdateHover(m);
            UpdatePress(m, Time.deltaTime);
            var fx = W.QiFx; fx.Hover = Hover; fx.Guiding = Guiding;
        }

        // 悬停：鼠标 18 像素内最近的窍穴
        void UpdateHover(Mouse m)
        {
            Hover = -1;
            if (ForceHover >= 0) { Hover = ForceHover; return; }
            if (ForcePress) return;
            var cam = Camera.main; var b = W.QiFx.BodyOf(P);
            if (m == null || cam == null || b == null) return;
            var mp = m.position.ReadValue();
            if (mp.x < PanelRight) return;
            float best = 18 * 18;
            for (int i = 0; i < Meridians.N; i++)
            {
                var sp = cam.WorldToScreenPoint(b.P[i]);
                if (sp.z <= 0) continue;
                float d = ((Vector2)sp - mp).sqrMagnitude;
                if (d < best) { best = d; Hover = i; }
            }
        }

        // 点穴改目标；按住加压（0.6/秒上升，松开 0.8/秒回落），绿区里从灵力引导冲穴，过红线受损
        void UpdatePress(Mouse m, float dt)
        {
            Guiding = false;
            bool inView = m != null && m.position.ReadValue().x >= PanelRight;
            bool down = ForcePress || (inView && m.leftButton.isPressed);
            bool pressed = ForcePress ? !_wasForce : inView && m.leftButton.wasPressedThisFrame;
            _wasForce = ForcePress;
            if (pressed)
            {
                _pressArmed = true;
                if (Hover >= 0 && Hover != P.XueTarget)
                {
                    _pressArmed = false;
                    Msg = W.Sim.SetTarget(P, Hover) ? $"改冲「{Meridians.Names[Hover]}」" : WhyNot(Hover);
                }
            }
            if (!down) _pressArmed = false;
            bool push = down && _pressArmed;
            if (push && P.Opened == 0) { Msg = P.Mortal ? "凡人之躯，窍穴与灵气不亲近" : "尚未引气入体：先打坐，等脚下灵气灌开第一窍"; push = false; }
            else if (push && Meridians.Affine(P.XueElem) <= P.Opened) { Msg = "亲近灵气的窍穴已尽开"; push = false; }
            else if (push && !P.Meditating) { Msg = "打坐后才能引导冲穴（R 打坐）"; push = false; }
            Pressure = push && ForcePressure >= 0 ? ForcePressure : Mathf.Clamp01(Pressure + (push ? 0.6f : -0.8f) * dt);
            if (!push) return;
            int t = P.XueTarget;
            W.SyncManaToSim();
            var r = W.Sim.Guide(P, dt, Pressure, W.MonthsPerSec);
            if (r.Opened) W.SyncCaps(); else W.SyncManaFromSim();
            if (r.Hurt)
            {
                Pressure = 0; _pressArmed = false; _shake = 0.5f;
                Msg = $"用力过猛，「{Meridians.Names[t]}」经脉受损！积攒的灵气散了一半";
                W.QiFx.HurtAt(P, t);
                return;
            }
            if (r.Added > 0) Guiding = true;
            else if (Pressure >= WorldSim.GuideLow && P.Qi <= 0.01f) Msg = "灵力耗尽，推不动了";
            if (r.Opened) { Msg = $"开辟「{Meridians.Names[t]}」！"; }
        }

        string WhyNot(int i)
        {
            if (P.XueElem[i] < 0) return $"「{Meridians.Names[i]}」此窍与灵气不亲近";
            if (P.IsOpen(i)) return $"「{Meridians.Names[i]}」已开";
            if (P.Opened == 0) return "尚未引气入体，还冲不了窍穴";
            if (W.Sim.Hurt(P, i)) return $"「{Meridians.Names[i]}」经脉受损，还要 {P.XueHurtUntil[i] - W.Sim.Tick} 个月";
            return $"「{Meridians.Names[i]}」冲不过去";
        }

        void LateUpdate()
        {
            if (!On) return;
            var cam = Camera.main; if (cam == null) return;
            var m = Mouse.current;
            if (m != null && m.position.ReadValue().x >= PanelRight)
            {
                if (m.rightButton.isPressed) { var d = m.delta.ReadValue(); Yaw += d.x * 0.3f; _pitch = Mathf.Clamp(_pitch - d.y * 0.2f, -30, 60); }
                float sc = m.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) _dist = Mathf.Clamp(_dist * (sc > 0 ? 0.9f : 1.1f), 1.2f, 4f);
            }
            var c = Focus();
            var f0 = W.PlayerT.forward; f0.y = 0; f0 = f0.sqrMagnitude > 1e-4f ? f0.normalized : Vector3.forward;
            var h = Quaternion.Euler(0, Yaw, 0) * f0;
            var pos = c + (h * Mathf.Cos(_pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(_pitch * Mathf.Deg2Rad)) * _dist;
            var rgt = Vector3.Cross(Vector3.up, (c - pos).normalized).normalized;
            var look = c - rgt * _dist * 0.12f;   // 左边是面板：把人往画面右边挪
            if (_shake > 0) { _shake -= Time.deltaTime; pos += Random.insideUnitSphere * 0.03f * _shake; }
            var t = cam.transform;
            t.position = Vector3.SmoothDamp(t.position, pos, ref _camVel, 0.25f);
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(look - pos), 1 - Mathf.Exp(-Time.deltaTime * 8));
        }
    }
}
