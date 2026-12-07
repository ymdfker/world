// 玩家亲手炼丹、炼器的 3D 场面（规则不变：丹炉规则在 Rules.Furnace，炼器规则在 Rules.ForgeRules）
//   炼丹（K）：身前落下青铜丹炉，盘坐掌火。W/S（或 ↑↓）调火力，E 收丹。
//     炉底火势随火力变化；炉身随炉温由暗红烧到橙白，650° 以上开始颤；炉口升起的灵气按炉中五行比例上色；
//     五行相克时炉口噼啪爆火星；神识压不住时灵气从炉腹外泄；收丹时丹药飞进手里；炸炉时炉盖崩飞、炉身焦黑。
//     离开丹炉（K / Esc）炉火照烧，走回来再按 K 接着炼；走出 30 米神识够不着，炉中灵气散回天地。
//   炼器（L）：身前出现铁砧。开炉后：投料 → 熔炼 → 成形 → 刻纹 → 成器，失败按真实原因演出来
//     （熔点相差太大：低熔点的料焚毁冒烟；纹路太繁复或神识不够：器身开裂碎掉）。
//   镜头：侧前方看人和炉；右键拖动转镜头，滚轮推拉。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class PlayerCraft : MonoBehaviour
    {
        public enum Kind { None, Alchemy, Forge }
        public Kind Mode { get; private set; }
        WorldRuntime W => WorldRuntime.I;
        Agent P => W.Player;
        WorldSim S => W.Sim;

        // ================= 炼丹 =================
        public Furnace Furnace;                 // 正在炼的一炉
        public float FireSet = 20;              // 火力 0–40
        public Recipe Auto;                     // 照丹方自动掌火
        public float Speed = 1;
        public string AlcMsg = "";
        public bool Burning => Furnace != null && !Furnace.Done && !Furnace.Exploded;
        List<(string sp, int n)> _herbs;
        // 投进炉里的药材（带着各自所含的灵气）与丹房表上的灵气：出炉、弃炉、炸炉时由世界按守恒结算一次
        List<HerbItem> _used; float _tableIn;
        void SettleBrew(Pill p) { if (_used == null) return; S.SettleBrew(P, _used, _tableIn, p); _used = null; }
        float _fire1, _t1 = -1;
        GameObject _furnaceGo; Transform _lid; bool _lidLoose; Vector3 _lidVel, _lidSpin;
        Vector3 _seat, _face;
        bool _charred;
        float _visT = Furnace.Ambient, _fireAcc, _qiAcc, _leakAcc, _glowT, _keSeen, _keAcc, _charSeen, _charAcc, _lidLift, _lidHop, _shake;
        readonly List<(float at, Color c)> _feeding = new List<(float, Color)>();
        MaterialPropertyBlock _mpb;

        // ================= 炼器 =================
        public string FrgMsg = "";
        public bool Forging => _seq != null;
        GameObject _forgeGo;
        Seq _seq;
        sealed class Seq
        {
            public float T, End;
            public bool SmeltFail, InsFail, HasIns;
            public string Msg, Banner;
            public Vector3 Center;
            public List<(Transform t, Color c, bool burnt, float a0)> Chunks = new List<(Transform, Color, bool, float)>();
            public Transform Blob, Model;
            public Material ModelMat, BlobMat;
            public Color AlloyCol, ElemCol;
            public ShapeKind Shape; public float Len, Rad;
            public float NextFx, Cx;
            public List<(Transform t, Vector3 v, Vector3 w)> Shards = new List<(Transform, Vector3, Vector3)>();
            public bool Flashed, Shattered, Burnt, Flew;
        }

        // ================= 镜头、操控 =================
        bool _camOwned;
        float _camYaw = 62, _camPitch = 22, _camDist = 3.4f;
        Vector3 _camVel;
        Animator _anim;
        Texture2D _white;

        void Awake() { _mpb = new MaterialPropertyBlock(); }

        // ---------- 进入 / 离开 ----------
        public bool Enter(Kind k, out string why)
        {
            why = null;
            if (W == null || W.PlayerDead) { why = "人已不在"; return false; }
            if (W.Combat.Active) { why = "斗法正酣，无暇开炉"; return false; }
            if (W.Qi.Current != Xianxia.Player.QiCultivator.Mode.Ground) { why = "须落到地上才能开炉"; return false; }
            if (Mode == k) return true;
            if (Mode != Kind.None) Exit();
            if (P.Meditating) W.SetMeditating(false);
            var pt = W.PlayerT;
            if (k == Kind.Alchemy)
            {
                if (_furnaceGo != null && (Burning || (pt.position - _seat).sqrMagnitude < 4 * 4))
                    MovePlayer(_seat, _face);   // 回到自己的丹炉旁
                else
                {
                    DestroyFurnace();
                    _face = Flat(pt.forward); _seat = pt.position;
                    BuildFurnace();
                }
                Sit(SitPose.Preset.Lotus, true);
            }
            else
            {
                _face = Flat(pt.forward); _seat = pt.position;
                var at = _seat + _face * 1.05f; at.y = W.GroundY(at.x, at.z);
                _forgeGo = CraftProps.Forge(at, _face, false);
            }
            Mode = k;
            Lock(true);
            TakeCamera();
            return true;
        }

        public void Exit()
        {
            if (Mode == Kind.None) return;
            if (Mode == Kind.Alchemy && !Burning) DestroyFurnace();
            if (Mode == Kind.Forge) { EndSeq(); if (_forgeGo != null) Destroy(_forgeGo); _forgeGo = null; }
            Sit(SitPose.Preset.Lotus, false);
            Lock(false);
            ReleaseCamera();
            Mode = Kind.None;
        }

        void BuildFurnace()
        {
            var at = _seat + _face * 1.2f; at.y = W.GroundY(at.x, at.z);
            _furnaceGo = CraftProps.Furnace(at, _face, 1.15f);
            _lid = _furnaceGo.transform.GetChild(1); _lidLoose = false; _lidLift = 0; _lidHop = 0;
            _charred = false; _visT = Furnace.Ambient;
        }

        void DestroyFurnace()
        {
            if (_furnaceGo != null) Destroy(_furnaceGo);
            if (_lidLoose && _lid != null) Destroy(_lid.gameObject);
            _furnaceGo = null; _lid = null; _lidLoose = false; _feeding.Clear();
        }

        void Sit(SitPose.Preset p, bool on)
        {
            var sp = W.PlayerT.GetComponent<SitPose>() ?? W.PlayerT.gameObject.AddComponent<SitPose>();
            sp.preset = p; sp.sitting = on;
        }

        // 定住身形：停掉入门资源的输入组件（不再走、不再跳），我们自己读键盘
        void Lock(bool on) => PlayerRig.LockInput(W.PlayerT, on);
        void ZeroInput() => PlayerRig.ZeroInput(W.PlayerT);

        void MovePlayer(Vector3 pos, Vector3 face)
        {
            var pt = W.PlayerT;
            var cc = pt.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            pt.SetPositionAndRotation(pos, Quaternion.LookRotation(face));
            if (cc != null) cc.enabled = true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        Vector3 Hands()
        {
            _anim ??= W.PlayerT.GetComponentInChildren<Animator>();
            if (_anim != null && _anim.isHuman)
            {
                var l = _anim.GetBoneTransform(HumanBodyBones.LeftHand); var r = _anim.GetBoneTransform(HumanBodyBones.RightHand);
                if (l != null && r != null) return (l.position + r.position) * 0.5f;
            }
            return W.PlayerT.position + Vector3.up * 0.9f + _face * 0.3f;
        }

        // ================= 炼丹：规则 =================
        public void StartFurnace(List<(string sp, int n)> herbs, Recipe auto)
        {
            if (Burning) return;
            if (_furnaceGo == null || _charred) { DestroyFurnace(); BuildFurnace(); }
            Furnace = new Furnace(P.Shenshi);
            foreach (var h in herbs) Furnace.AddHerb(h.sp, h.n);
            SettleBrew(null);   // 万一上一炉没结算（不该发生）
            _used = WorldSim.TakeHerbs(P, herbs);
            _tableIn = WorldSim.TableQi(herbs);
            _herbs = herbs;
            Auto = auto;
            if (auto != null) FireSet = auto.Fire1;
            Furnace.Fire = FireSet; _fire1 = FireSet; _t1 = -1;
            _keSeen = 0; _charSeen = 0;
            AlcMsg = auto != null ? "照丹方自动掌火……" : "开炉。W/S 掌火；炉温 200–600° 之间按 E 收丹。";
            // 药材化作光点一份份飞进炉里
            float t = Time.time + 0.2f;
            foreach (var h in herbs)
            {
                var c = Fx.ElemColor((int)Herbs.Get(h.sp).Main);
                for (int i = 0; i < h.n; i++) { _feeding.Add((t, c)); t += 0.16f; }
            }
        }

        void StepFurnace(float dt)
        {
            var f = Furnace;
            if (f == null || f.Done || f.Exploded) return;
            if (Auto != null)
            {
                if (f.Time >= Auto.T1 && _t1 < 0) { _t1 = f.Time; FireSet = Auto.Fire2; }
                if (f.Time >= Auto.T1 + Auto.Tc) { Collect(); return; }
            }
            else if (Mathf.Abs(FireSet - f.Fire) > 0.5f && _t1 < 0) _t1 = f.Time;   // 第一次改火候 = 转入第二段
            f.Fire = FireSet;
            f.Step(dt * Speed);
            if (f.Exploded) Boom(f);
        }

        public void Collect()
        {
            var f = Furnace;
            if (f == null || f.Done || f.Exploded) return;
            var pill = f.Condense(out var reason);
            if (pill == null) { AlcMsg = "收丹失败：" + reason; return; }
            SettleBrew(pill);   // 丹药按药材实际所含灵气折算，其余散回当地
            for (int i = 0; i < pill.Count; i++) P.Pills.Add(pill);
            var eff = Furnace.Take(pill, P.LG);
            var r = new Recipe { Fire1 = Mathf.RoundToInt(_fire1), T1 = Mathf.RoundToInt(_t1 >= 0 ? _t1 : f.Time), Fire2 = Mathf.RoundToInt(f.Fire), Origin = P.Name };
            r.Tc = Mathf.Max(0, Mathf.RoundToInt(f.Time - r.T1));
            r.Herbs.AddRange(_herbs);
            float score = eff.Net * pill.Count;
            bool learned = score > 0 && S.LearnRecipe(P, r, score);
            AlcMsg = $"成丹 {pill.Count} 颗「{pill.Kind}」：每颗灵气 {pill.Total:F0}，杂质 {pill.Imp:F1}；对你每颗净得 {eff.Net:F0}{(eff.Harm > 0 ? $"（寒热伤经脉 {eff.Harm:F0}）" : "")}{(learned ? "。已记下丹方" : "")}";
            S.Log($"{P.Name} 炼成 {pill.Count} 颗「{pill.Kind}」丹", P, true);
            W.UI.Banner($"丹成！{pill.Count} 颗「{pill.Kind}」", 3);
            // 丹药出炉：炉盖一跳，丹药一颗颗飞进手里
            var fx = QiFx.I; var c = Fx.ElemColor((int)pill.Main);
            if (fx != null && _furnaceGo != null)
            {
                var mouth = Mouth();
                for (int i = 0; i < Mathf.Min(pill.Count, 9); i++) fx.Arc(mouth + Vector3.up * 0.1f, Hands() + Random.insideUnitSphere * 0.04f, c, 0.24f, 1.0f + i * 0.14f, 0.9f);
                fx.Flash(mouth, c, 1.8f, 1.0f);
                fx.BurstAtPos(mouth, c, 30, 1.6f, 0.08f, -0.5f);
            }
            _lidHop = 0.6f;
            Furnace = null;
        }

        public void Abandon(string why = "弃炉，炉中灵气散回天地")
        {
            var f = Furnace;
            if (f == null) return;
            SettleBrew(null);   // 药材所含灵气全部散回当地
            var fx = QiFx.I;
            if (fx != null && _furnaceGo != null)
            {
                var mouth = Mouth();
                int n = Mathf.Clamp((int)(f.PoolTotal * 1.5f), 10, 140);
                for (int k = 0; k < n; k++)
                    fx.Spark(mouth + Random.insideUnitSphere * 0.1f, Random.onUnitSphere * Random.Range(1f, 3f) + Vector3.up, Fx.ElemColor(PickElem(f.Pool)), Random.Range(0.1f, 0.2f), Random.Range(1f, 2f), 0.8f);
            }
            Furnace = null;
            AlcMsg = why;
            _lidHop = 0.6f;
            if (Mode != Kind.Alchemy) { W.UI.Banner(why, 4); DestroyFurnace(); }
        }

        void Boom(Furnace f)
        {
            SettleBrew(null);   // 药材所含灵气全部散回当地
            W.SyncManaToSim();
            S.LoseQi(P, 0.15f);   // 反震：体内灵气散掉 15%，回到当地
            W.SyncManaFromSim();
            AlcMsg = "炸炉了！药材尽毁，你被反震，元气受损（灵气 −15%）";
            S.Log($"{P.Name} 开炉炼丹，炸炉", P, true);
            W.UI.Banner("炸炉！", 2.5f);
            var fx = QiFx.I;
            if (fx != null && _furnaceGo != null)
            {
                var mouth = Mouth();
                fx.BurstAtPos(mouth, new Color(1f, 0.55f, 0.2f), 170, 7f, 0.17f, 3f);
                fx.BurstAtPos(mouth, new Color(1f, 0.9f, 0.6f), 60, 4f, 0.1f);
                fx.Flash(mouth, new Color(1f, 0.6f, 0.25f), 5f, 0.8f);
                int n = Mathf.Clamp((int)(f.PoolTotal * 1.2f), 0, 120);
                for (int k = 0; k < n; k++) fx.Spark(mouth, Random.onUnitSphere * Random.Range(2f, 6f), Fx.ElemColor(PickElem(f.Pool)), Random.Range(0.1f, 0.2f), Random.Range(0.8f, 1.6f), 1.2f, 2f);
            }
            if (_lid != null && !_lidLoose)
            {
                _lid.SetParent(null, true); _lidLoose = true;
                _lidVel = Vector3.up * 6.5f + Random.insideUnitSphere * 2.5f; _lidSpin = Random.insideUnitSphere * 720;
            }
            _charred = true; _shake = 0.7f; _visT = 420;   // 一炸热气散尽，只剩焦黑炉身里的余烬
            Furnace = null;
        }

        static int PickElem(float[] pool)
        {
            float tot = pool.Sum(); if (tot <= 0) return 0;
            float r = Random.value * tot;
            for (int e = 0; e < 5; e++) { r -= pool[e]; if (r <= 0) return e; }
            return 4;
        }

        Vector3 Mouth() => _furnaceGo.transform.position + Vector3.up * 0.95f * _furnaceGo.transform.localScale.y;

        // ================= 炼丹：光效 =================
        void FurnaceFx(float dt)
        {
            var fx = QiFx.I; if (fx == null) return;
            var root = _furnaceGo.transform; float sc = root.localScale.y;
            var f = Burning ? Furnace : null;
            float targetT = f != null ? f.T : Furnace.Ambient;
            _visT = f != null ? targetT : Mathf.MoveTowards(_visT, targetT, 120 * dt);
            float fire = f != null ? f.Fire : 0;
            var basePos = root.position; var mouth = Mouth();
            var cp = Camera.main != null ? Camera.main.transform.position : basePos;
            bool near = (cp - basePos).sqrMagnitude < 120 * 120;

            // 投药
            for (int i = _feeding.Count - 1; i >= 0; i--)
                if (Time.time >= _feeding[i].at) { fx.Arc(Hands(), mouth + Vector3.up * 0.05f, _feeding[i].c, 0.26f, 0.7f, 0.55f); _feeding.RemoveAt(i); }
            float lidT = _feeding.Count > 0 ? 0.28f : 0;
            _lidLift = Mathf.MoveTowards(_lidLift, lidT, dt * 1.2f);

            if (near)
            {
                // 炉底火：火力越大火苗越多越高
                if (fire > 0.5f)
                {
                    _fireAcc += fire * 1.6f * dt;
                    float k = 0.55f + fire / 40f;
                    while (_fireAcc >= 1)
                    {
                        _fireAcc -= 1;
                        var a = Random.value * Mathf.PI * 2; var off = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(0.12f, 0.36f) * sc;
                        fx.Spark(basePos + off + Vector3.up * 0.06f * sc, Vector3.up * Random.Range(0.6f, 1.4f) * k + off * 0.6f, new Color(1f, Random.Range(0.3f, 0.62f), 0.12f), Random.Range(0.12f, 0.22f) * k, Random.Range(0.45f, 0.75f), 1f);
                    }
                    _glowT -= dt;
                    if (_glowT <= 0) { _glowT = 0.18f; fx.Flash(basePos + Vector3.up * 0.14f * sc, new Color(1f, 0.42f, 0.1f), 0.5f + fire / 40f * 1.3f, 0.4f); }
                }
                if (f != null)
                {
                    // 炉口升起炉中灵气：颜色按五行比例
                    float pt = f.PoolTotal;
                    if (pt > 0.3f)
                    {
                        _qiAcc += Mathf.Min(45, 3 + pt * 0.6f) * dt;
                        while (_qiAcc >= 1)
                        {
                            _qiAcc -= 1;
                            var c = Color.Lerp(Fx.ElemColor(PickElem(f.Pool)), Color.white, 0.15f);
                            var sw = Random.insideUnitCircle * 0.25f;
                            fx.Spark(mouth + Random.insideUnitSphere * 0.07f, Vector3.up * Random.Range(0.5f, 1.1f) + new Vector3(sw.x, 0, sw.y), c, Random.Range(0.12f, 0.22f), 1.5f, 0.8f);
                        }
                    }
                    // 神识压不住：灵气从炉腹外泄
                    if (f.Overload)
                    {
                        _leakAcc += 30 * Mathf.Clamp((f.Load - f.Shenshi) / f.Shenshi, 0.15f, 1f) * dt;
                        while (_leakAcc >= 1)
                        {
                            _leakAcc -= 1;
                            var a = Random.value * Mathf.PI * 2; var dir = new Vector3(Mathf.Cos(a), Random.Range(-0.1f, 0.4f), Mathf.Sin(a));
                            fx.Spark(basePos + Vector3.up * 0.5f * sc + dir * 0.4f * sc, dir * Random.Range(0.8f, 1.6f), Fx.ElemColor(PickElem(f.Pool)), 0.12f, 1.1f, 0.6f);
                        }
                    }
                    // 五行相克：炉口噼啪爆火星
                    float ke = f.KeDone.Sum();
                    _keAcc += Mathf.Max(0, ke - _keSeen); _keSeen = ke;
                    if (_keAcc > 0.4f) { _keAcc = 0; fx.BurstAtPos(mouth, new Color(1f, 0.85f, 0.6f), 12, 2.6f, 0.09f); fx.Flash(mouth, new Color(1f, 0.8f, 0.5f), 0.7f, 0.25f); }
                    // 焦糊：冒暗烟
                    _charAcc += Mathf.Max(0, f.Charred - _charSeen); _charSeen = f.Charred;
                    while (_charAcc > 0.25f) { _charAcc -= 0.25f; fx.Spark(mouth + Random.insideUnitSphere * 0.1f, Vector3.up * 0.5f, new Color(0.3f, 0.24f, 0.2f, 0.6f), 0.35f, 2f, 0.6f); }
                }
            }

            // 炉身：随炉温发光、颤动；炸过的焦黑
            float shake = _visT > 650 ? 0.004f + (_visT - 650) / 250f * 0.028f : 0;
            var body = root.GetChild(0);
            body.localPosition = new Vector3(0, 0.5f, 0) + Random.insideUnitSphere * shake;
            var heat = HeatColor(_visT);
            SetLook(body.GetComponent<Renderer>(), heat, _charred);
            if (!_lidLoose && _lid != null)
            {
                _lidHop = Mathf.Max(0, _lidHop - dt);
                float hop = _lidHop > 0 ? Mathf.Sin(_lidHop / 0.6f * Mathf.PI) * 0.18f : 0;
                _lid.localPosition = new Vector3(0, 0.8f + _lidLift + hop, 0) + Random.insideUnitSphere * shake;
                SetLook(_lid.GetComponent<Renderer>(), heat * 0.8f, _charred);
            }
            else if (_lid != null)
            {
                // 炸飞的炉盖：抛物线落地
                float gy = W.GroundY(_lid.position.x, _lid.position.z) + 0.03f;
                if (_lid.position.y > gy || _lidVel.y > 0)
                {
                    _lidVel += Vector3.down * 9.8f * dt;
                    _lid.position += _lidVel * dt;
                    _lid.Rotate(_lidSpin * dt, Space.World);
                    if (_lid.position.y < gy) { var p = _lid.position; p.y = gy; _lid.position = p; _lidVel = Vector3.zero; _lid.rotation = Quaternion.Euler(Random.Range(-15f, 15f), _lid.eulerAngles.y, 180); }
                }
                SetLook(_lid.GetComponent<Renderer>(), Color.black, true);
            }
        }

        void SetLook(Renderer r, Color emission, bool charred)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor("_EmissionColor", emission);
            if (charred) _mpb.SetColor("_BaseColor", new Color(0.16f, 0.13f, 0.11f));
            else _mpb.SetColor("_BaseColor", r.sharedMaterial.GetColor("_BaseColor"));
            r.SetPropertyBlock(_mpb);
        }

        // 炉身自发光：300° 起隐隐发红，600° 橙红，800° 以上发白
        static Color HeatColor(float T)
        {
            if (T < 300) return Color.black;
            float u = Mathf.Clamp01((T - 300) / 600f);
            var c = Color.Lerp(new Color(0.22f, 0.02f, 0f), new Color(0.75f, 0.2f, 0.03f), Mathf.Clamp01(u * 1.8f));
            if (u > 0.55f) c = Color.Lerp(c, new Color(1.9f, 1.15f, 0.6f), (u - 0.55f) / 0.45f);
            return c * Mathf.Clamp01((T - 300) / 100f);
        }

        // ================= 炼器 =================
        public void BeginForge(Design d, string name)
        {
            if (_seq != null || _forgeGo == null) return;
            if (d.Parts.Count == 0) { FrgMsg = "先选材料"; return; }
            S.UseOres(P, d.Parts);
            var art = WorldSim.Realize(P.Shenshi, d, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), out var reason);
            var q = new Seq();
            if (art == null)
            {
                q.Msg = $"失败：{reason}。材料已毁。"; q.Banner = "炼器失败";
                if (reason != null && reason.Contains("熔点")) q.SmeltFail = true; else q.InsFail = true;
            }
            else
            {
                var it = S.AddArt(P, art, d.Template);
                S.LearnDesign(P, d, 1);
                q.Msg = $"炼成{it.Label}！品质 {art.Quality * 100:F0}%，可存{WuXing.Names[P.Dominant]}灵力 {art.CapByElem[P.Dominant]:F0}。去储物袋灌注灵力{(d.Template == ArtTemplate.Formation ? "，并选地方布阵" : "")}。";
                q.Banner = $"炼成{it.Label}！";
                S.Log($"{P.Name} 炼成一件{it.Label}（{WorldSim.DesignText(d)}）", P, true);
                q.Cx = art.Complexity;
            }
            q.HasIns = d.Template != ArtTemplate.None;
            FrgMsg = "炼制中……";
            // 合金颜色：按质量加权；器形尺寸：规则里的长度、半径
            float hi = d.Parts.Max(p => Materials.Get(p.id).Melt);
            Color sum = Color.black; float mass = 0;
            foreach (var (id, n) in d.Parts) { var m = Materials.Get(id); sum += MatColor(id) * m.Density * n; mass += m.Density * n; }
            q.AlloyCol = mass > 0 ? sum / mass : Color.gray; q.AlloyCol.a = 1;
            var alloy = ForgeRules.Smelt(d.Parts, out _);
            int dom = 0;
            if (alloy != null) { for (int e = 1; e < 5; e++) if (alloy.Aff[e] > alloy.Aff[dom]) dom = e; ForgeRules.Geometry(d.Shape, alloy.Vol, out q.Len, out q.Rad); }
            q.ElemCol = Fx.ElemColor(dom);
            q.Shape = d.Shape;
            var root = _forgeGo.transform;
            q.Center = root.position + Vector3.up * 0.86f;   // 砧面上方 0.3 米
            // 矿料：每份一块（最多 14 块）
            int total = d.Parts.Sum(p => p.n), shown = 0;
            foreach (var (id, n) in d.Parts)
            {
                var m = Materials.Get(id);
                bool burnt = q.SmeltFail && d.Parts.Count > 1 && m.Melt < hi - ForgeRules.MeltGap;
                int k = Mathf.Max(1, Mathf.RoundToInt(n * Mathf.Min(1f, 14f / total)));
                for (int i = 0; i < k && shown < 14; i++, shown++)
                {
                    var mat = CraftProps.Toon("mat_" + id, MatColor(id), new Color(0.6f, 0.62f, 0.72f));
                    var c = CraftProps.Part(PrimitiveType.Cube, null, Hands(), Vector3.one * Random.Range(0.08f, 0.12f), mat, Random.rotation);
                    c.name = "矿料";
                    q.Chunks.Add((c.transform, MatColor(id), burnt, shown * 0.45f));
                }
            }
            for (int i = 0; i < q.Chunks.Count; i++) { var ch = q.Chunks[i]; ch.a0 = i / (float)q.Chunks.Count * Mathf.PI * 2; q.Chunks[i] = ch; }
            q.BlobMat = CraftProps.Toon(null, new Color(1f, 0.6f, 0.25f), new Color(0.9f, 0.5f, 0.3f));
            q.Blob = CraftProps.Part(PrimitiveType.Sphere, null, q.Center, Vector3.zero, q.BlobMat).transform;
            if (art != null || q.InsFail)
            {
                q.ModelMat = CraftProps.Toon(null, q.AlloyCol, new Color(0.6f, 0.62f, 0.72f), true);
                if (q.Len <= 0 && q.Rad <= 0) ForgeRules.Geometry(d.Shape, d.Parts.Sum(p => p.n), out q.Len, out q.Rad);
                q.Model = CraftProps.ArtModel(d.Shape, q.Len, q.Rad, q.ModelMat).transform;
                q.Model.position = q.Center; q.Model.localScale = Vector3.zero;
            }
            q.End = q.SmeltFail ? 4.2f : q.InsFail ? 7.6f : q.HasIns ? 8.4f : 6.6f;
            _seq = q;
            Sit(SitPose.Preset.Cast, true);
        }

        static Color MatColor(string id) => CraftProps.MatColor(id);

        void StepSeq(float dt)
        {
            var q = _seq; var fx = QiFx.I;
            q.T += dt;
            float t = q.T;
            var hands = Hands();
            var right = _forgeGo != null ? _forgeGo.transform.right : Vector3.right;
            // 一、投料（0–1.2）与二、熔炼（1.2–3.2）：矿料飞上砧台，绕圈，烧红，熔进铁水
            float spin = 1.2f + Mathf.Clamp01((t - 1.2f) / 2f) * 5f;
            float ringR = t < 2.2f ? 0.42f : Mathf.Lerp(0.42f, 0f, (t - 2.2f) / 0.9f);
            for (int i = 0; i < q.Chunks.Count; i++)
            {
                var (tr, col, burnt, a0) = q.Chunks[i];
                if (tr == null) continue;
                float ang = a0 + t * spin;
                var ring = q.Center + new Vector3(Mathf.Cos(ang), 0.08f * Mathf.Sin(ang * 2), Mathf.Sin(ang)) * ringR;
                float u = Mathf.Clamp01((t - i * 0.07f) / 0.7f);
                var p = u < 1 ? Vector3.Lerp(hands, ring, Mathf.SmoothStep(0, 1, u)) + Vector3.up * Mathf.Sin(Mathf.PI * u) * 0.45f : ring;
                tr.position = p;
                tr.Rotate(new Vector3(90, 140, 60) * dt);
                float heat = Mathf.Clamp01((t - 1.2f) / 1.4f);
                if (burnt && t > 2.0f)
                {
                    // 熔点太低：在高温炉里焚毁
                    SetLook(tr.GetComponent<Renderer>(), Color.black, true);
                    if (t > 2.5f) { fx?.BurstAtPos(tr.position, new Color(0.35f, 0.3f, 0.28f, 0.7f), 10, 1.2f, 0.18f, -0.3f); fx?.Flash(tr.position, new Color(1f, 0.4f, 0.15f), 0.6f, 0.3f); Destroy(tr.gameObject); q.Chunks[i] = (null, col, burnt, a0); q.Burnt = true; continue; }
                }
                else SetLook(tr.GetComponent<Renderer>(), new Color(1.5f, 0.55f, 0.12f) * heat, false);
                float shrink = t < 2.3f ? 1 : Mathf.Clamp01(1 - (t - 2.3f) / 0.8f);
                if (!q.SmeltFail || burnt) tr.localScale = Vector3.one * 0.1f * shrink;
                else tr.localScale = Vector3.one * 0.1f * Mathf.Max(0.5f, shrink);
                if (shrink <= 0) { Destroy(tr.gameObject); q.Chunks[i] = (null, col, burnt, a0); }
            }
            // 炉火（砧下的火星）
            if (t > 1.0f && t < 3.4f && fx != null && t >= q.NextFx)
            {
                q.NextFx = t + 0.05f;
                var a = Random.value * Mathf.PI * 2;
                fx.Spark(q.Center + new Vector3(Mathf.Cos(a), -0.35f, Mathf.Sin(a)) * 0.3f, Vector3.up * Random.Range(0.8f, 1.6f), new Color(1f, Random.Range(0.35f, 0.6f), 0.12f), Random.Range(0.1f, 0.18f), 0.6f, 1f);
                if (Random.value < 0.4f) fx.Arc(hands, q.Center, Fx.ElemColor(P.Dominant), 0.1f, 0.4f, 0.1f);
            }
            // 铁水
            if (q.Blob != null)
            {
                float grow = Mathf.SmoothStep(0, 1, (t - 1.8f) / 1.2f);
                float shrink = q.SmeltFail ? Mathf.Clamp01(1 - (t - 3.2f) / 0.6f) : Mathf.Clamp01(1 - (t - 3.3f) / 0.9f);
                float s = 0.26f * grow * shrink;
                q.Blob.localScale = Vector3.one * s * (1 + 0.06f * Mathf.Sin(t * 13));
                q.Blob.position = q.Center + Vector3.up * 0.03f * Mathf.Sin(t * 5);
                var glow = q.SmeltFail && t > 3.0f ? new Color(0.6f, 0.15f, 0.05f) * shrink : new Color(2.2f, 1.1f, 0.4f);
                SetLook(q.Blob.GetComponent<Renderer>(), glow, q.SmeltFail && t > 3.2f);
                if (q.SmeltFail && t > 3.2f && !q.Burnt) { q.Burnt = true; fx?.BurstAtPos(q.Center, new Color(0.35f, 0.3f, 0.28f, 0.7f), 30, 1.5f, 0.22f, -0.3f); }
            }
            // 三、成形（3.3–4.8）：铁水拉成器形，红热
            if (q.Model != null && !q.Shattered)
            {
                float form = Mathf.SmoothStep(0, 1, (t - 3.3f) / 1.3f);
                q.Model.localScale = Vector3.one * form;
                float lift = q.Flew ? 0 : Mathf.Clamp01((t - (q.End - 1.6f)) / 0.8f) * 0.35f;
                q.Model.position = q.Center + Vector3.up * lift;
                q.Model.rotation = Quaternion.LookRotation(right) * Quaternion.Euler(0, t * 25f, 0) * (q.Shape == ShapeKind.Disc ? Quaternion.Euler(0, 0, 0) : Quaternion.identity);
                // 热度：成形时橙红，刻纹时慢慢冷却泛出五行光
                float hot = Mathf.Clamp01(1 - (t - 4.6f) / 2f);
                var emis = new Color(1.6f, 0.55f, 0.12f) * hot + q.ElemCol * 0.6f * (1 - hot);
                // 刻纹失败：器身通红闪烁、开裂
                if (q.InsFail && t > 6.0f) emis = new Color(2f, 0.2f, 0.1f) * (0.6f + 0.4f * Mathf.Sin(t * 40));
                foreach (var r in q.Model.GetComponentsInChildren<Renderer>()) SetLook(r, emis, false);
                if (fx != null && t > 3.4f && t < 4.8f && t >= q.NextFx)
                {
                    q.NextFx = t + 0.22f;
                    fx.BurstAtPos(q.Model.TransformPoint(CraftProps.ArtSurface(q.Shape, q.Len, q.Rad)), new Color(1f, 0.65f, 0.25f), 9, 3f, 0.08f, 8f);
                    fx.Arc(hands, q.Center, Fx.ElemColor(P.Dominant), 0.12f, 0.35f, 0.05f);
                }
                // 四、刻纹（4.8–6.8）：金色纹路沿器身流转，神识从双手注入
                if (fx != null && q.HasIns && t > 4.8f && t < (q.InsFail ? 6.6f : 6.8f) && t >= q.NextFx)
                {
                    q.NextFx = t + Mathf.Lerp(0.07f, 0.025f, Mathf.Clamp01(q.Cx / 60f));
                    var sp = q.Model.TransformPoint(CraftProps.ArtSurface(q.Shape, q.Len, q.Rad));
                    fx.Spark(sp, Random.insideUnitSphere * 0.08f, new Color(1f, 0.85f, 0.45f), Random.Range(0.1f, 0.17f), 1.1f, 2f);
                    if (Random.value < 0.35f) fx.Arc(hands + Vector3.up * 0.1f, sp, new Color(1f, 0.86f, 0.5f), 0.13f, 0.5f, 0.2f);
                }
                // 碎裂
                if (q.InsFail && t > 6.6f)
                {
                    q.Shattered = true;
                    var c0 = q.Model.position;
                    q.Model.gameObject.SetActive(false);
                    for (int k = 0; k < 14; k++)
                    {
                        var sh = CraftProps.Part(PrimitiveType.Cube, null, c0 + Random.insideUnitSphere * 0.15f, new Vector3(Random.Range(0.03f, 0.09f), 0.015f, Random.Range(0.05f, 0.16f)), q.ModelMat, Random.rotation);
                        q.Shards.Add((sh.transform, Random.onUnitSphere * Random.Range(1.5f, 3.5f) + Vector3.up * 1.5f, Random.insideUnitSphere * 720));
                    }
                    fx?.BurstAtPos(c0, new Color(1f, 0.4f, 0.2f), 50, 4f, 0.1f, 6f);
                    fx?.Flash(c0, new Color(1f, 0.4f, 0.2f), 1.8f, 0.5f);
                }
                // 五、成器：一闪，升起，飞进手里
                if (!q.InsFail && t > q.End - 1.6f && !q.Flashed)
                {
                    q.Flashed = true;
                    fx?.Flash(q.Model.position, Color.Lerp(q.ElemCol, Color.white, 0.4f), 2.6f, 0.9f);
                    fx?.BurstAtPos(q.Model.position, Color.Lerp(q.ElemCol, Color.white, 0.3f), 40, 2f, 0.09f, -0.4f);
                }
                if (!q.InsFail && t > q.End - 0.6f)
                {
                    float u = Mathf.Clamp01((t - (q.End - 0.6f)) / 0.5f);
                    q.Flew = true;
                    q.Model.position = Vector3.Lerp(q.Center + Vector3.up * 0.35f, hands, Mathf.SmoothStep(0, 1, u));
                    q.Model.localScale = Vector3.one * (1 - 0.8f * u);
                    if (u >= 1 && q.Model.gameObject.activeSelf) { q.Model.gameObject.SetActive(false); fx?.BurstAtPos(hands, Color.Lerp(q.ElemCol, Color.white, 0.4f), 24, 1.2f, 0.07f); }
                }
            }
            // 碎片：抛落
            for (int i = 0; i < q.Shards.Count; i++)
            {
                var (tr, v, w) = q.Shards[i];
                if (tr == null) continue;
                float gy = W.GroundY(tr.position.x, tr.position.z) + 0.01f;
                if (tr.position.y > gy) { v += Vector3.down * 9.8f * dt; tr.position += v * dt; tr.Rotate(w * dt, Space.World); if (tr.position.y < gy) { var p = tr.position; p.y = gy; tr.position = p; v = Vector3.zero; w = Vector3.zero; } }
                q.Shards[i] = (tr, v, w);
            }
            if (t >= q.End) { FrgMsg = q.Msg; W.UI.Banner(q.Banner, 3); EndSeq(); Sit(SitPose.Preset.Cast, false); }
        }

        void EndSeq()
        {
            var q = _seq; if (q == null) return;
            if (FrgMsg == "炼制中……") FrgMsg = q.Msg;
            foreach (var c in q.Chunks) if (c.t != null) Destroy(c.t.gameObject);
            foreach (var s in q.Shards) if (s.t != null) Destroy(s.t.gameObject);
            if (q.Blob != null) Destroy(q.Blob.gameObject);
            if (q.Model != null) Destroy(q.Model.gameObject);
            if (q.ModelMat != null) Destroy(q.ModelMat);
            if (q.BlobMat != null) Destroy(q.BlobMat);
            _seq = null;
        }

        // ================= 每帧 =================
        void Update()
        {
            if (W == null || W.Sim == null || W.Player == null) return;
            float dt = Time.deltaTime;
            if (Mode != Kind.None && (W.PlayerDead || W.Combat.Active)) W.UI.CloseCraft();
            StepFurnace(dt);
            if (_furnaceGo != null) FurnaceFx(dt);
            if (Burning && Mode != Kind.Alchemy && _furnaceGo != null && (W.PlayerT.position - _furnaceGo.transform.position).sqrMagnitude > 30 * 30)
                Abandon("离炉太远，神识约束不住，炉中灵气散回天地");
            if (Mode == Kind.Alchemy) AlchemyKeys(dt);
            if (_seq != null) StepSeq(dt);
            if (Mode != Kind.None) ZeroInput();
        }

        void AlchemyKeys(float dt)
        {
            var kb = Keyboard.current; if (kb == null) return;
            if (Auto == null || !Burning)
            {
                float d = 0;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) d += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) d -= 1;
                if (d != 0) FireSet = Mathf.Clamp(FireSet + d * 14 * dt, 0, 40);
            }
            if (Burning && kb.eKey.wasPressedThisFrame) Collect();
        }

        // ================= 镜头 =================
        void TakeCamera()
        {
            var cam = Camera.main; if (cam == null) return;
            PlayerRig.TakeCamera(true);
            _camOwned = true; _camVel = Vector3.zero;
            _camYaw = 68; _camPitch = 20; _camDist = Mode == Kind.Forge ? 4.4f : 4.6f;
        }

        void ReleaseCamera()
        {
            if (!_camOwned) return;
            _camOwned = false;
            PlayerRig.TakeCamera(false);
        }

        Vector3 Focus()
        {
            var pp = W.PlayerT.position;
            var prop = Mode == Kind.Alchemy && _furnaceGo != null ? _furnaceGo.transform.position : _forgeGo != null ? _forgeGo.transform.position : pp + _face;
            return (pp + prop) * 0.5f + Vector3.up * (Mode == Kind.Alchemy ? 0.6f : 0.95f);
        }

        void LateUpdate()
        {
            if (!_camOwned) return;
            var cam = Camera.main; if (cam == null) return;
            var m = Mouse.current;
            if (m != null && m.position.ReadValue().x > 440)
            {
                if (m.rightButton.isPressed) { var d = m.delta.ReadValue(); _camYaw += d.x * 0.25f; _camPitch = Mathf.Clamp(_camPitch - d.y * 0.2f, 4, 75); }
                float sc = m.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) _camDist = Mathf.Clamp(_camDist * (sc > 0 ? 0.9f : 1.1f), 1.6f, 9f);
            }
            var c = Focus();
            var h = Quaternion.Euler(0, _camYaw, 0) * _face;
            var pos = c + (h * Mathf.Cos(_camPitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(_camPitch * Mathf.Deg2Rad)) * _camDist;
            pos.y = Mathf.Max(pos.y, W.GroundY(pos.x, pos.z) + 0.4f);
            var fwd = (c - pos).normalized;
            var rgt = Vector3.Cross(Vector3.up, fwd).normalized;
            var look = c - rgt * _camDist * 0.1f;   // 左边是面板：把人和炉往画面右边挪一点
            var rot = Quaternion.LookRotation(look - pos);
            if (_shake > 0) { _shake -= Time.deltaTime; pos += Random.insideUnitSphere * 0.08f * _shake; }
            var t = cam.transform;
            t.position = Vector3.SmoothDamp(t.position, pos, ref _camVel, 0.3f);
            t.rotation = Quaternion.Slerp(t.rotation, rot, 1 - Mathf.Exp(-Time.deltaTime * 7));
        }

        // ================= 炉旁读数：温度计、火力、炉中五行 =================
        void OnGUI()
        {
            if (Mode != Kind.Alchemy || _furnaceGo == null) return;
            var cam = Camera.main; if (cam == null) return;
            if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply(); }
            // 放在炉子右侧，不压住炉身
            var fr = _furnaceGo.transform; float sc = fr.localScale.y;
            var sp = cam.WorldToScreenPoint(fr.position + Vector3.up * 0.5f * sc + cam.transform.right * 0.5f * sc);
            var sb = cam.WorldToScreenPoint(fr.position);
            if (sp.z <= 0) return;
            float x = Mathf.Clamp(sp.x + 26, 460, Screen.width - 130), yb = Mathf.Clamp(Screen.height - sb.y, 250, Screen.height - 130);
            const float H = 200, Wd = 16;
            float y0 = yb - H;
            var f = Burning ? Furnace : null;
            float T = f != null ? f.T : _visT;
            // 温度计
            Fill(new Rect(x - 3, y0 - 3, Wd + 6, H + 6), new Color(0, 0, 0, 0.55f));
            float Y(float temp) => yb - Mathf.Clamp01(temp / 900f) * H;
            Fill(new Rect(x, Y(600), Wd, Y(200) - Y(600)), new Color(0.3f, 0.8f, 0.35f, 0.35f));
            Fill(new Rect(x, y0, Wd, Y(650) - y0), new Color(0.9f, 0.25f, 0.2f, 0.25f));
            var hc = HeatColor(Mathf.Max(T, 300)); hc.a = 1;
            Fill(new Rect(x + 3, Y(T), Wd - 6, yb - Y(T)), Color.Lerp(new Color(1f, 0.6f, 0.3f), hc, 0.5f));
            Fill(new Rect(x - 6, Y(T) - 1, Wd + 12, 3), Color.white);
            Label(new Rect(x + Wd + 8, Y(T) - 11, 120, 22), $"<b>{T:F0}°</b>", 15);
            Label(new Rect(x + Wd + 8, Y(600) - 9, 120, 18), "<color=#9be09b>600 收丹</color>", 11);
            Label(new Rect(x + Wd + 8, Y(200) - 9, 120, 18), "<color=#9be09b>200</color>", 11);
            Label(new Rect(x + Wd + 8, y0 - 9, 120, 18), "<color=#ff8070>900 炸炉</color>", 11);
            // 火力
            float fy = yb + 14;
            Label(new Rect(x - 60, fy, 140, 20), $"火力 {(f != null ? f.Fire : FireSet):F0}", 13);
            Fill(new Rect(x - 60, fy + 20, 120, 6), new Color(0, 0, 0, 0.55f));
            Fill(new Rect(x - 60, fy + 20, 120 * (f != null ? f.Fire : FireSet) / 40f, 6), new Color(1f, 0.55f, 0.2f));
            if (f == null) return;
            // 炉中五行
            float tot = f.PoolTotal, bx = x - 60, by = fy + 36, bw = 180;
            Label(new Rect(bx, by, 260, 20), $"炉中灵气 {tot:F0}　杂质 {f.Imp:F0}", 13);
            Fill(new Rect(bx, by + 20, bw, 8), new Color(0, 0, 0, 0.55f));
            float acc = 0, scale = bw / Mathf.Max(tot, 40);
            for (int e = 0; e < 5; e++) { if (f.Pool[e] <= 0) continue; var c = Fx.ElemColor(e); Fill(new Rect(bx + acc, by + 20, f.Pool[e] * scale, 8), c); acc += f.Pool[e] * scale; }
            Label(new Rect(bx, by + 30, 280, 20), $"神识 {f.Load:F0}/{f.Shenshi:F0}{(f.Overload ? "　<color=#ff7060>压不住，灵气外泄</color>" : "")}", 12);
            if (f.T >= Furnace.CondenseTMin && f.T <= Furnace.CondenseTMax && tot >= 5)
                Label(new Rect(bx, by + 50, 280, 22), "<color=#ffe08a><b>可以收丹：按 E</b></color>", 14);
            else if (f.T > 650) Label(new Rect(bx, by + 50, 280, 22), "<color=#ff7060><b>炉温过高，当心炸炉！</b></color>", 14);
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, _white); GUI.color = o; }
        GUIStyle _gs;
        void Label(Rect r, string s, int size)
        {
            _gs ??= new GUIStyle(GUI.skin.label) { richText = true };
            _gs.fontSize = size;
            var o = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", ""), _gs);
            GUI.color = o;
            GUI.Label(r, s, _gs);
        }
    }
}
