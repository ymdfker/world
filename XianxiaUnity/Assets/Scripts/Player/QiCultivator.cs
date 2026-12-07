// 修士的灵力：叠加在入门资源的第三人称控制器之上，不替换它
//   走、跑、跳、镜头：完全由标准第三人称控制器负责（正常 3D 游戏手感）
//   Q 神行（按住）：在标准控制器上提速；转向、朝向照旧由 WASD 和镜头决定；按规则耗灵力
//   E 御风（切换）：飞行。WASD 沿镜头方向飞（含俯仰），空格升、Ctrl 降，不按方向就悬停
//       推力上限 = 灵力强度 × 每单位灵力的力（规则：30 单位 = 托起自身体重）
//       推力用来抵消重力、改变速度；按实际用到的推力耗灵力；灵力耗尽就掉下来
//   关掉御风：带着惯性下落（可用方向键微调），落地后交还标准控制器
// 规则数值全部来自 Xianxia.Rules.QiRules
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Rules;

namespace Xianxia.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class QiCultivator : MonoBehaviour
    {
        [Header("灵根（36 窍穴的五行分布）")]
        public int[] lingGen = { 8, 7, 7, 7, 7 };
        [Header("神识容量")]
        public float shenshiCap = 100;
        [Header("神行")]
        public float shenxingFlow = 22;           // 灵力/秒
        public float shenxingSpeedPerFlow = 0.5f; // 每单位灵力多出的奔行速度（米/秒）
        [Header("御风")]
        public float flySpeed = 16;               // 巡航速度上限（米/秒）；神行同时按住再加倍
        public float flyResponse = 0.25f;         // 速度跟上操作所需的时间（秒）
        [Header("调试")]
        public bool infiniteQi;
        // 世界接入：灵力池总量随修为变化；回灵从天地灵气场里吸（不再凭空回）；打坐时定住身形；法宝加推力
        public float poolTotal = QiRules.PoolTotal;   // 只在没接入世界时用作默认池大小
        public System.Func<int, float, float> regenSource;   // (属性, 想回多少) → 实际吸到多少
        public bool Meditating;
        public float meditateRegenMul = 6;
        public float bonusFlow, speedMul = 1;
        public bool showHud = true;
        [Header("模拟按键（自动试玩用）")]
        public bool simShenxing, simAscend, simDescend;
        public bool simToggleYufeng;              // 置 true 等于按一下 E

        public enum Mode { Ground, Fly, Fall }
        public Mode Current { get; private set; }
        public bool SelfDriven => Current != Mode.Ground;
        public int ModeSwitches { get; private set; }

        public LingGen LG { get; private set; }
        public float[] Pool { get; private set; }
        public int CurElem { get; private set; }
        public float Flow { get; private set; } = 75;   // 御风强度（Z/X 调节；推力上限 2.5 倍体重）
        public float Load { get; private set; }
        public float Precision { get; private set; } = 1;
        public float CostRate { get; private set; }
        public float Spent { get; private set; }
        public bool ShenxingOn { get; private set; }
        public Vector3 Velocity { get; private set; }
        public Vector3 DesiredFacing { get; private set; } // 玩家想让身体朝向的方向（水平）
        public Vector3 DesiredMove { get; private set; }   // 玩家想去的方向

        CharacterController _cc;
        MonoBehaviour _tpc;            // 入门资源的第三人称控制器
        Component _inputs;             // 入门资源的输入（StarterAssetsInputs）
        Transform _camTarget;
        Animator _anim;
        Camera _cam;
        ParticleSystem _ps;
        float _baseMove = 3, _baseSprint = 7;
        float _yaw, _pitch, _turnVel;
        Vector3 _v;                    // 御风/下落时的速度
        InputAction _shenxing, _yufeng, _ascend, _descend, _flowUp, _flowDown, _cycleElem, _toggleInf;

        void Awake() => Init();

        // 运行中重新编译会清空未序列化的数据：发现被清空就重新初始化
        bool EnsureInit() { if (LG == null || _yufeng == null) Init(); return LG != null; }

        void Init()
        {
            _cc = GetComponent<CharacterController>();
            _anim = GetComponentInChildren<Animator>();
            foreach (var b in GetComponents<MonoBehaviour>())
                if (b != null && b.GetType().Name == "ThirdPersonController") _tpc = b;
            foreach (var c in GetComponents<Component>()) if (c != null && c.GetType().Name == "StarterAssetsInputs") _inputs = c;
            if (_tpc != null)
            {
                var go = Field<GameObject>(_tpc, "CinemachineCameraTarget"); if (go != null) _camTarget = go.transform;
                _baseMove = Field<float>(_tpc, "MoveSpeed"); _baseSprint = Field<float>(_tpc, "SprintSpeed");
            }
            if (LG == null) LG = new LingGen(lingGen != null && lingGen.Length == 5 ? lingGen : new[] { 8, 7, 7, 7, 7 });
            Pool = new float[5];
            if (CapSum <= 0) for (int e = 0; e < 5; e++) _caps[e] = poolTotal * LG.Counts[e] / (float)LingGen.Xue;   // 没接世界（单独测试场景）时的默认池
            for (int e = 0; e < 5; e++) Pool[e] = PoolCap(e);
            CurElem = (int)LG.Dominant;
            Current = Mode.Ground;

            _shenxing = new InputAction(binding: "<Keyboard>/q");
            _yufeng = new InputAction(binding: "<Keyboard>/e");
            _ascend = new InputAction(binding: "<Keyboard>/space");
            _descend = new InputAction(binding: "<Keyboard>/leftCtrl"); _descend.AddBinding("<Keyboard>/c");
            _flowUp = new InputAction(binding: "<Keyboard>/x");
            _flowDown = new InputAction(binding: "<Keyboard>/z");
            _cycleElem = new InputAction(binding: "<Keyboard>/t");
            _toggleInf = new InputAction(binding: "<Keyboard>/i");
            foreach (var a in Actions()) a.Enable();

            if (_ps == null) _ps = BuildParticles();
        }

        // 分属性灵力池上限（斗法单位），由世界按身体给定：caps[e] = 已开窍穴里亲近 e 的容量合计 × ManaToDuel
        float[] _caps = new float[5];
        // 接入世界 / 突破 / 开窍后调用：池上限换成身体的；装不下的（斗法单位）返回，由世界散回灵气场
        public float[] SetCaps(float[] caps, int[] lingGenCounts = null)
        {
            bool newLG = lingGenCounts != null;
            if (newLG) { lingGen = (int[])lingGenCounts.Clone(); LG = new LingGen(lingGen); }
            _caps = (float[])caps.Clone();
            if (Pool == null) Pool = new float[5];
            var spill = new float[5];
            for (int e = 0; e < 5; e++) if (Pool[e] > _caps[e]) { spill[e] = Pool[e] - _caps[e]; Pool[e] = _caps[e]; }
            if (newLG && !CanHold(CurElem)) CurElem = (int)LG.Dominant;
            FixElem();
            return spill;
        }
        // 世界那边的灵气直接写进池子（斗法单位）
        public void SetPools(float[] pools) { if (Pool == null) Pool = new float[5]; for (int e = 0; e < 5; e++) Pool[e] = Mathf.Clamp(pools[e], 0, _caps[e]); }
        public float PoolSum { get { float s = 0; if (Pool != null) foreach (var v in Pool) s += v; return s; } }
        public float CapSum { get { float s = 0; foreach (var v in _caps) s += v; return s; } }
        public float PoolShare(int e) { float t = CapSum; return t > 0 ? _caps[e] / t : 0; }
        public float PoolCap(int e) => _caps[e];
        public bool CanHold(int e) => _caps[e] > 0;
        void FixElem() { if (CanHold(CurElem)) return; for (int e = 0; e < 5; e++) if (CanHold(e)) { CurElem = e; return; } }
        public bool TrySpend(int e, float amount)
        {
            if (infiniteQi) { Spent += amount; return true; }
            if (Pool == null || Pool[e] < amount) return false;
            Pool[e] -= amount; Spent += amount; return true;
        }
        public void SetElem(int e) { if (CanHold(e)) CurElem = e; }

        InputAction[] Actions() => new[] { _shenxing, _yufeng, _ascend, _descend, _flowUp, _flowDown, _cycleElem, _toggleInf };
        void OnDestroy() { foreach (var a in Actions()) a?.Dispose(); }

        // ---------- 每帧 ----------
        void Update()
        {
            if (!EnsureInit()) return;
            if (_cam == null) _cam = Camera.main;
            float dt = Time.deltaTime;
            if (_flowUp.WasPressedThisFrame()) Flow = Mathf.Min(150, Flow + 5);
            if (_flowDown.WasPressedThisFrame()) Flow = Mathf.Max(30, Flow - 5);
            if (_toggleInf.WasPressedThisFrame()) infiniteQi = !infiniteQi;
            if (_cycleElem.WasPressedThisFrame())
            {
                int n = CurElem;
                for (int k = 0; k < 5; k++) { n = (n + 1) % 5; if (CanHold(n)) break; }
                CurElem = n;
            }

            // 玩家操作（相对镜头）
            var mv = _inputs != null ? Field<Vector2>(_inputs, "move") : Vector2.zero;
            float camYaw = Current == Mode.Ground ? (_cam != null ? _cam.transform.eulerAngles.y : transform.eulerAngles.y) : _yaw;
            var flat = Quaternion.Euler(0, camYaw, 0) * Vector3.forward;
            var right = Quaternion.Euler(0, camYaw, 0) * Vector3.right;
            var moveDir = mv.sqrMagnitude > 0.01f ? (flat * mv.y + right * mv.x).normalized : Vector3.zero;
            bool wantShenxing = _shenxing.IsPressed() || simShenxing;
            bool toggleFly = _yufeng.WasPressedThisFrame() || simToggleYufeng;
            simToggleYufeng = false;

            CostRate = 0; Load = 0; ShenxingOn = false;

            if (toggleFly)
            {
                if (Current == Mode.Fly) EnterFall();
                else if (HasQi()) EnterFly();
            }

            switch (Current)
            {
                case Mode.Ground: GroundUpdate(dt, moveDir, wantShenxing); break;
                case Mode.Fly: FlyUpdate(dt, mv, wantShenxing); break;
                case Mode.Fall: FallUpdate(dt, moveDir); break;
            }
        }

        bool HasQi() => infiniteQi || Pool[CurElem] > 0.5f;

        // 从当前属性的灵力池里扣；返回实际扣到的比例（0–1）
        float Spend(float rate, float dt)
        {
            CostRate += rate;
            if (infiniteQi || rate <= 0 || dt <= 0) { Spent += rate * dt; return 1; }
            float need = rate * dt, take = Mathf.Min(Pool[CurElem], need);
            Pool[CurElem] -= take; Spent += take;
            return take / need;
        }

        // ---------- 地面：标准控制器负责一切，神行只改速度 ----------
        void GroundUpdate(float dt, Vector3 moveDir, bool wantShenxing)
        {
            float speed = new Vector3(_cc.velocity.x, 0, _cc.velocity.z).magnitude;
            bool on = wantShenxing && moveDir != Vector3.zero && HasQi() && !Meditating;
            if (Meditating)
            {
                // 打坐：定住身形，周身灵气向内汇聚
                SetSpeeds(0, 0);
                Regen(QiRules.RegenMeditate * dt);   // 周身灵气汇聚的光效由 Game.QiFx 按实际吸纳量画
            }
            else if (on)
            {
                Load = shenxingFlow;
                Precision = QiRules.Precision(Load, shenshiCap);
                float ratio = Spend(QiRules.CostRate(shenxingFlow, speed), dt);
                float boost = _baseSprint + shenxingFlow * shenxingSpeedPerFlow * Precision * ratio;
                SetSpeeds(boost, boost);
                ShenxingOn = true;
                if (speed > _baseSprint) EmitTrail(transform.position + Vector3.up * 0.1f, moveDir);
            }
            else
            {
                SetSpeeds(_baseMove, _baseSprint);
                Precision = 1;
                // 恢复：静立更快
                bool still = _cc.isGrounded && speed < 0.2f;
                Regen((still ? QiRules.RegenMeditate * 0.5f : QiRules.Regen) * dt);
            }
            DesiredFacing = moveDir;
            DesiredMove = moveDir;
            Velocity = _cc.velocity;
        }

        // 回灵：接入世界时从灵气场里吸（灵脉旁快、荒地慢），否则按固定速度
        void Regen(float rate)
        {
            if (infiniteQi) return;
            rate *= Mathf.Max(1, CapSum / QiRules.PoolTotal) * (Meditating ? meditateRegenMul : 1);   // 池子越大回得越快；打坐时光阴加速
            for (int e = 0; e < 5; e++)
            {
                if (!CanHold(e)) continue;
                float cap = PoolCap(e), want = Mathf.Min(cap - Pool[e], rate * PoolShare(e));
                if (want <= 0) continue;
                Pool[e] += regenSource != null ? regenSource(e, want) : want;
            }
        }

        void SetSpeeds(float move, float sprint)
        {
            if (_tpc == null) return;
            SetField(_tpc, "MoveSpeed", move);
            SetField(_tpc, "SprintSpeed", sprint);
        }

        // ---------- 御风 ----------
        void EnterFly()
        {
            bool grounded = _cc.isGrounded || (_tpc != null && _tpc.enabled && Field<bool>(_tpc, "Grounded"));
            if (Current == Mode.Ground) TakeOverFromController();
            if (grounded) _v.y = Mathf.Max(_v.y, 5f);   // 离地
            Current = Mode.Fly;
            ModeSwitches++;
        }

        void EnterFall()
        {
            Current = Mode.Fall;
            ModeSwitches++;
        }

        void FlyUpdate(float dt, Vector2 mv, bool wantShenxing)
        {
            bool up = _ascend.IsPressed() || simAscend, down = _descend.IsPressed() || simDescend;
            // 想要的速度：W/S 沿镜头视线（含俯仰），A/D 横移，空格/Ctrl 升降
            var look = Quaternion.Euler(_pitch, _yaw, 0) * Vector3.forward;
            var right = Quaternion.Euler(0, _yaw, 0) * Vector3.right;
            var dir = look * mv.y + right * mv.x + Vector3.up * ((up ? 1 : 0) - (down ? 1 : 0));
            if (dir.sqrMagnitude > 1) dir.Normalize();
            float flow = Flow + (wantShenxing ? shenxingFlow : 0) + bonusFlow;
            // 需要的推力 = 改变速度所需 − 重力；推力上限由灵力强度决定（规则）
            Load = flow;
            Precision = QiRules.Precision(Load, shenshiCap);
            float aMax = flow * QiRules.ForcePerFlow / QiRules.BodyMass * Precision;
            // 推力弱（神识低、超载）时巡航速度跟着降，转向才跟得上手（练气慢飞，筑基后神识 100 恢复全速）
            float aRef = 75 * QiRules.ForcePerFlow / QiRules.BodyMass, g2 = QiRules.Gravity * QiRules.Gravity;
            float thrustRatio = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0, aMax * aMax - g2) / (aRef * aRef - g2)), 0.4f, 1f);   // 托住体重后还剩多少横向推力
            float maxSpeed = flySpeed * (wantShenxing ? 2f : 1f) * speedMul * thrustRatio;
            var vd = dir * maxSpeed;
            var g = Vector3.down * QiRules.Gravity;
            var a = LimitThrust((vd - _v) / flyResponse, -g, aMax);
            float usedFlow = a.magnitude * QiRules.BodyMass / QiRules.ForcePerFlow;
            float ratio = Spend(QiRules.CostRate(Mathf.Max(0, usedFlow - bonusFlow), a.sqrMagnitude > 1e-6f ? Vector3.Dot(_v, a.normalized) : 0), dt);
            if (ratio <= 0) { EnterFall(); return; }
            a *= ratio;

            _v += (a + g) * dt;
            MoveBody(dt);
            if (a.sqrMagnitude > 1) Emit(transform.position + Vector3.up * 0.9f, a.normalized, usedFlow);

            // 朝向：飞得快时朝飞行方向，慢时朝镜头方向
            var vh = new Vector3(_v.x, 0, _v.z);
            var face = vh.magnitude > 2f ? vh.normalized : Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
            TurnTowards(face);
            DesiredFacing = face;
            DesiredMove = dir;
            Velocity = _v;
            Animate(false, vh.magnitude);
        }

        // 推力先用来托住身体（抵消重力），剩下的再用来变速转向：转弯不会掉高度
        // 求最大的 s∈[0,1]，使 |s·机动 + 托举| ≤ 上限
        static Vector3 LimitThrust(Vector3 maneuver, Vector3 hold, float aMax)
        {
            var total = maneuver + hold;
            if (total.magnitude <= aMax) return total;
            if (hold.magnitude >= aMax) return total.normalized * aMax;   // 连自身都托不住：只能按比例
            float mm = maneuver.sqrMagnitude, mh = Vector3.Dot(maneuver, hold), c = hold.sqrMagnitude - aMax * aMax;
            float s = (-mh + Mathf.Sqrt(Mathf.Max(0, mh * mh - mm * c))) / Mathf.Max(1e-6f, mm);
            return maneuver * Mathf.Clamp01(s) + hold;
        }

        // ---------- 下落：保留惯性，方向键可微调，落地交还标准控制器 ----------
        void FallUpdate(float dt, Vector3 moveDir)
        {
            var vh = new Vector3(_v.x, 0, _v.z);
            if (moveDir != Vector3.zero)
            {
                var target = moveDir * Mathf.Max(vh.magnitude, _baseSprint);
                var ah = Vector3.ClampMagnitude((target - vh) / 0.5f, 6f);   // 空中只能小幅调整
                _v += ah * dt;
            }
            _v += Vector3.down * QiRules.Gravity * dt;
            MoveBody(dt);
            vh = new Vector3(_v.x, 0, _v.z);
            if (vh.magnitude > 1f) TurnTowards(vh.normalized);
            DesiredFacing = vh.magnitude > 1f ? vh.normalized : Vector3.zero;
            DesiredMove = moveDir;
            Velocity = _v;
            Animate(false, 0);
            if (_cc.isGrounded && _v.y <= 0.1f) ReturnToController();
        }

        void MoveBody(float dt)
        {
            if (dt <= 0) return;
            var flags = _cc.Move(_v * dt);
            // 撞到东西：沿碰撞面滑开（用实际位移修正速度）
            if ((flags & (CollisionFlags.Below | CollisionFlags.Sides | CollisionFlags.Above)) != 0) _v = _cc.velocity;
        }

        void TurnTowards(Vector3 face)
        {
            float target = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
            float y = Mathf.SmoothDampAngle(transform.eulerAngles.y, target, ref _turnVel, 0.12f);
            transform.rotation = Quaternion.Euler(0, y, 0);
        }

        // 停用标准控制器（镜头角度接过来）
        void TakeOverFromController()
        {
            _v = _cc.velocity;
            if (_tpc != null)
            {
                _yaw = Field<float>(_tpc, "_cinemachineTargetYaw");
                _pitch = Field<float>(_tpc, "_cinemachineTargetPitch");
                _tpc.enabled = false;
            }
            SetSpeeds(_baseMove, _baseSprint);
        }

        // 交还标准控制器（速度、朝向、镜头角度一并交接，避免一顿）
        void ReturnToController()
        {
            if (_tpc != null)
            {
                SetField(_tpc, "_cinemachineTargetYaw", _yaw);
                SetField(_tpc, "_cinemachineTargetPitch", Mathf.Clamp(_pitch, Field<float>(_tpc, "BottomClamp"), Field<float>(_tpc, "TopClamp")));
                SetField(_tpc, "_targetRotation", transform.eulerAngles.y);
                SetField(_tpc, "_rotationVelocity", 0f);
                SetField(_tpc, "_speed", Mathf.Min(new Vector3(_v.x, 0, _v.z).magnitude, _baseSprint));
                SetField(_tpc, "_verticalVelocity", -2f);
                if (_inputs != null) SetField(_inputs, "jump", false);
                _tpc.enabled = true;
            }
            _v = Vector3.zero;
            Current = Mode.Ground;
            ModeSwitches++;
        }

        // 御风/下落时由这里转镜头（写法与标准控制器一致）
        void LateUpdate()
        {
            if (!EnsureInit()) return;
            if (Current == Mode.Ground || _camTarget == null) return;
            var look = _inputs != null ? Field<Vector2>(_inputs, "look") : Vector2.zero;
            if (look.sqrMagnitude >= 0.01f) { _yaw += look.x; _pitch += look.y; }
            float top = _tpc != null ? Field<float>(_tpc, "TopClamp") : 70, bottom = _tpc != null ? Field<float>(_tpc, "BottomClamp") : -30;
            _pitch = Mathf.Clamp(_pitch, Mathf.Min(bottom, -60), top);   // 飞行时允许更大幅度抬头
            _camTarget.rotation = Quaternion.Euler(_pitch, _yaw, 0);
        }

        void Animate(bool grounded, float speed)
        {
            if (_anim == null) return;
            foreach (var p in _anim.parameters)
            {
                if (p.name == "Grounded") _anim.SetBool("Grounded", grounded);
                if (p.name == "FreeFall") _anim.SetBool("FreeFall", !grounded);
                if (p.name == "Jump") _anim.SetBool("Jump", false);
                if (p.name == "Speed") _anim.SetFloat("Speed", speed);
                if (p.name == "MotionSpeed") _anim.SetFloat("MotionSpeed", 1);
            }
        }

        static T Field<T>(object o, string name)
        {
            var f = o.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            return f != null ? (T)f.GetValue(o) : default;
        }
        static void SetField(object o, string name, object v)
        {
            var f = o.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            f?.SetValue(o, v);
        }

        // ---------- 灵力粒子 ----------
        static readonly Color[] ElemColors =
        {
            new Color32(230, 211, 138, 255), new Color32(111, 207, 127, 255), new Color32(90, 169, 255, 255),
            new Color32(255, 107, 90, 255), new Color32(196, 154, 108, 255),
        };
        ParticleSystem BuildParticles()
        {
            var go = new GameObject("灵力粒子");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.45f; main.startSize = 0.12f; main.startSpeed = 0; main.maxParticles = 2000;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            // 柔和的圆形光点贴图（中心亮、边缘透明）
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1 - d); a *= a;
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply();
            var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return ps;
        }
        // 御风喷出的灵力、神行拖出的灵气：都是一缕缕轻烟（灵气不画成一颗颗光点）
        float _jetAcc, _trailAcc;
        void Emit(Vector3 at, Vector3 dir, float flow)
        {
            var silk = Xianxia.Game.QiSilk.I; if (silk == null) return;
            _jetAcc += Time.deltaTime * (8 + flow * 0.25f);
            for (int i = 0; _jetAcc >= 1 && i < 4; i++)
            {
                _jetAcc -= 1;
                silk.Puff(at + Random.insideUnitSphere * 0.12f, -dir * Random.Range(2f, 5f) + Random.insideUnitSphere, ElemColors[CurElem],
                          Random.Range(0.1f, 0.18f), Random.Range(0.4f, 0.6f), 0.12f, 2f, 1.2f, 2f);
            }
        }
        void EmitTrail(Vector3 at, Vector3 dir)
        {
            var silk = Xianxia.Game.QiSilk.I; if (silk == null) return;
            _trailAcc += Time.deltaTime * 12;
            if (_trailAcc < 1) return;
            _trailAcc -= 1;
            silk.Puff(at + Random.insideUnitSphere * 0.15f, -dir * Random.Range(0.5f, 1.5f) + Vector3.up * 0.5f, ElemColors[CurElem],
                      Random.Range(0.12f, 0.2f), Random.Range(0.5f, 0.8f), 0.3f, 1.5f, 1.2f, 2f, -0.3f);
        }

        // ---------- 简易界面 ----------
        void OnGUI()
        {
            if (!EnsureInit() || !showHud) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            style.normal.textColor = Color.white;
            var lines = new List<string>();
            var pools = new List<string>();
            for (int e = 0; e < 5; e++) if (CanHold(e)) pools.Add($"{WuXing.Names[e]}{Pool[e]:F0}/{PoolCap(e):F0}");
            string mode = Current == Mode.Fly ? "【御风】" : Current == Mode.Fall ? "【下落】" : ShenxingOn ? "【神行】" : "【步行】";
            lines.Add($"{mode} {new Vector3(Velocity.x, 0, Velocity.z).magnitude:F1} 米/秒　灵力 {string.Join(" ", pools)}{(infiniteQi ? "（无限）" : "")}");
            lines.Add($"御风强度 {Flow}（Z/X）　神识负荷 {Load:F0}/{shenshiCap:F0}{(Precision < 1 ? $"（超载，出力 {Precision * 100:F0}%）" : "")}　消耗 {CostRate:F1}/秒");
            float y = 10;
            foreach (var l in lines) { GUI.Label(new Rect(12, y, Mathf.Max(300, Screen.width - 500), 24), l, style); y += 22; }
        }
    }
}
