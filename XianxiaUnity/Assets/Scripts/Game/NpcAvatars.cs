// 修士化身：玩家周围 250 米内最近的 40 名修士显示为人形（用入门资源的角色模型，去掉控制脚本，按境界染色）
//   模拟每月移动一次，化身在两个月的位置之间平滑走过去；斗法时由 Combat 直接驱动
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class NpcAvatars : MonoBehaviour
    {
        public float radius = 250;
        public int max = 40;
        public readonly Dictionary<int, NpcBody> Active = new Dictionary<int, NpcBody>();
        readonly Stack<NpcBody> _pool = new Stack<NpcBody>();
        Transform _root, _stash;
        float _scanT;

        void Start()
        {
            _root = new GameObject("修士化身").transform;
            _stash = new GameObject("化身备用（未激活）").transform;
            _stash.SetParent(_root);
            _stash.gameObject.SetActive(false);
        }

        void Update()
        {
            long __t = Perf.Now();
            try {
            var W = WorldRuntime.I;
            if (W == null || W.Sim == null || W.npcPrefab == null) return;
            _scanT -= Time.deltaTime;
            if (_scanT <= 0) { _scanT = 0.5f; Rescan(W); }
            foreach (var b in Active.Values) b.Tick(Time.deltaTime);
                    } finally { Perf.Done("人物化身", __t); }
        }

        void Rescan(WorldRuntime W)
        {
            var p = W.PlayerT.position;
            var (pcx, pcy) = WorldField.WorldToCell(p.x, p.z);
            float rc = radius / WorldField.CellMeters;
            var want = W.Sim.Agents.Where(a => a.Alive && !a.IsPlayer)
                .Select(a => (a, d: (a.X - pcx) * (a.X - pcx) + (a.Y - pcy) * (a.Y - pcy)))
                .Where(x => x.d < rc * rc).OrderBy(x => x.d).Take(max).Select(x => x.a.Id).ToHashSet();
            foreach (var id in Active.Keys.ToList())
            {
                var b = Active[id];
                if (b.A == null || !b.A.Alive || (!want.Contains(id) && !b.A.InRealtimeDuel)) Release(id);
            }
            foreach (var id in want)
                if (!Active.ContainsKey(id) && W.Sim.ById.TryGetValue(id, out var a)) Ensure(a);
        }

        public NpcBody Ensure(Agent a)
        {
            if (Active.TryGetValue(a.Id, out var b)) return b;
            b = _pool.Count > 0 ? _pool.Pop() : Create();
            if (b == null) return null;
            b.transform.SetParent(_root, false);
            b.Bind(a);
            Active[a.Id] = b;
            var qb = QiFx.I?.Register(a, b.transform, false);
            if (qb != null) { var bb = b; qb.Cultivating = () => bb.Cultivating; }
            return b;
        }

        void Release(int id)
        {
            if (!Active.TryGetValue(id, out var b)) return;
            Active.Remove(id);
            NpcActs.I?.End(b);
            QiFx.I?.Unregister(b.A, b.transform);
            b.A = null; b.Driven = false;
            b.transform.SetParent(_stash, false);
            _pool.Push(b);
        }

        public NpcBody BodyOf(Agent a) => a != null && Active.TryGetValue(a.Id, out var b) ? b : null;

        public void OnAgentDeath(Agent a)
        {
            var b = BodyOf(a);
            if (b == null) return;
            // 身死：体内灵气散回天地（按灵根属性的烟缕四散上飘）
            var silk = QiSilk.I;
            for (int i = 0; silk != null && i < 40; i++)
            {
                int e = PickElem(a);
                silk.Puff(b.transform.position + Vector3.up * Random.Range(0.2f, 1.8f) + Random.insideUnitSphere * 0.3f,
                          Random.onUnitSphere * Random.Range(0.8f, 3f) + Vector3.up * 1.2f, Fx.ElemOrNeutral(e),
                          Random.Range(0.15f, 0.3f), Random.Range(1.2f, 2.5f), 0.5f, 0.8f, 1.5f, 1.8f, -0.6f);
            }
            Release(a.Id);
        }
        // 按已开窍穴的属性分布随机挑一个属性；一窍未开（凡人或未引气入体）返回 -1，用中性外观
        static int PickElem(Agent a)
        {
            var c = a.Counts; int n = 0; foreach (var v in c) n += v;
            if (n == 0) return -1;
            int r = Random.Range(0, n); for (int e = 0; e < 5; e++) { r -= c[e]; if (r < 0) return e; }
            return a.Dominant;
        }

        NpcBody Create()
        {
            var W = WorldRuntime.I;
            // 先放在未激活的父物体下实例化：入门资源的控制脚本不会被唤醒，再把它们拆掉
            var go = Instantiate(W.npcPrefab, _stash);
            go.name = "修士";
            go.tag = "Untagged";
            foreach (var n in new[] { "ThirdPersonController", "BasicRigidBodyPush", "StarterAssetsInputs", "PlayerInput", "QiCultivator" })
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && m.GetType().Name == n).ToList())
                    DestroyImmediate(mb);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true).ToList()) if (mb != null) DestroyImmediate(mb);
            foreach (var cc in go.GetComponentsInChildren<CharacterController>(true)) DestroyImmediate(cc);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            var cam = go.transform.Find("PlayerCameraRoot");
            if (cam != null) DestroyImmediate(cam.gameObject);
            return go.AddComponent<NpcBody>();
        }
    }

    public sealed class NpcBody : MonoBehaviour
    {
        public Agent A;
        public bool Driven;            // 斗法中由 Combat 驱动
        public Vector3 Vel, Face;      // Face：斗法中面朝的方向（为零则面朝走的方向）
        Animator _anim;
        Renderer[] _rends;
        MaterialPropertyBlock _mpb;
        int _tint = -1;
        Vector2 _jitter;
        SitPose _sit;
        float _still;   // 原地不动了多久：超过 2.5 秒就盘坐修炼

        // 正在演的事（由 NpcActs 填写）：模拟每月记一次 A.Doing，这里看到新的就开演
        public long SeenTick = -1;
        public Act ShowAct; public string ActNote; public int ActElem;
        public float ActStart, ActUntil, NextFx; public bool EndFxDone;
        public NpcBody Partner; public Vector3 ActFace, ActSpot; public GameObject Prop;
        public float PendingHit; public Vector3 HitAt; public Color HitCol;   // 斗法：光弹飞到对方身上时炸开
        public bool Acting => A != null && Time.time < ActUntil;
        public Vector3 LabelPos => Bone(HumanBodyBones.Head) + Vector3.up * 0.42f;   // 头顶标签：跟着头走（坐下、蹲下时跟着降）
        public bool Cultivating => A != null && !Acting && _sit != null && _sit.sitting && _sit.Current == SitPose.Preset.Lotus;
        readonly Dictionary<HumanBodyBones, Transform> _bones = new Dictionary<HumanBodyBones, Transform>();
        public Vector3 Bone(HumanBodyBones h)
        {
            if (!_bones.TryGetValue(h, out var t)) _bones[h] = t = _anim != null && _anim.isHuman ? _anim.GetBoneTransform(h) : null;
            return t != null ? t.position : transform.position + Vector3.up * (h == HumanBodyBones.Head ? 1.6f : 1.1f);
        }
        static readonly int HSpeed = Animator.StringToHash("Speed"), HGround = Animator.StringToHash("Grounded"), HMotion = Animator.StringToHash("MotionSpeed"), HFree = Animator.StringToHash("FreeFall"), HJump = Animator.StringToHash("Jump");
        static readonly Color[] RealmTint = { new Color(0.78f, 0.74f, 0.66f), new Color(0.45f, 0.72f, 0.95f), new Color(1f, 0.8f, 0.32f), new Color(0.82f, 0.5f, 1f) };

        void Awake()
        {
            _anim = GetComponentInChildren<Animator>();
            if (_anim != null) _anim.applyRootMotion = false;
            _rends = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
            _sit = gameObject.AddComponent<SitPose>();
        }

        public void Bind(Agent a)
        {
            A = a; Driven = false; Vel = Vector3.zero; _tint = -1; _still = 0;
            SeenTick = a.DoingTick; ActUntil = 0; Partner = null;   // 刚出现时不补演上个月的事
            if (_sit != null) { _sit.sitting = false; _sit.preset = SitPose.Preset.Lotus; }
            // 同一格里的人错开站
            uint h = (uint)a.Id * 2654435761u;
            _jitter = new Vector2((h & 1023) / 1023f - 0.5f, ((h >> 10) & 1023) / 1023f - 0.5f) * 0.7f;
            transform.position = Target();
            transform.rotation = Quaternion.Euler(0, (h >> 20) % 360, 0);
        }

        Vector3 Target()
        {
            var W = WorldRuntime.I;
            float f = W.TickFrac;
            return W.CellToWorld(Mathf.Lerp(A.PX, A.X, f) + _jitter.x, Mathf.Lerp(A.PY, A.Y, f) + _jitter.y);
        }

        public void Tick(float dt)
        {
            if (A == null) return;
            var W = WorldRuntime.I;
            if (A.DoingTick != SeenTick) { SeenTick = A.DoingTick; NpcActs.I?.Begin(this); }
            bool acting = Acting && !Driven;
            if (acting)
            {
                Vel = Vector3.zero;   // 做事时站定（交易、采药、炼丹……），做完再赶上模拟里的位置
                var p = transform.position; p.y = W.GroundY(p.x, p.z); transform.position = p;
            }
            else if (!Driven)
            {
                var target = Target();
                var d = target - transform.position; d.y = 0;
                float dist = d.magnitude;
                if (dist > 60) { transform.position = target; Vel = Vector3.zero; }
                else
                {
                    var v = dist > 0.4f ? d / dist * Mathf.Min(14f, dist * 1.5f) : Vector3.zero;
                    Vel = Vector3.Lerp(Vel, v, dt * 4);
                    var p = transform.position + Vel * dt;
                    p.y = W.GroundY(p.x, p.z);
                    transform.position = p;
                }
            }
            var hv = new Vector3(Vel.x, 0, Vel.z);
            _still = !Driven && hv.magnitude < 0.3f ? _still + dt : 0;
            if (_sit != null)
            {
                if (acting && NpcActs.HasPose(ShowAct)) { _sit.preset = NpcActs.PoseFor(ShowAct); _sit.sitting = true; }
                else { _sit.preset = SitPose.Preset.Lotus; _sit.sitting = !acting && _still > 2.5f; }
            }
            var look = Driven && Face.sqrMagnitude > 0.01f ? Face : acting ? ActFace : hv;
            if (look.sqrMagnitude > 0.05f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(new Vector3(look.x, 0, look.z)), dt * 6);
            if (_anim != null)
            {
                _anim.SetFloat(HSpeed, hv.magnitude);
                _anim.SetFloat(HMotion, 1);
                _anim.SetBool(HGround, true);
                _anim.SetBool(HFree, false);
                _anim.SetBool(HJump, false);
            }
            if (_tint != A.Realm) Tint();
        }

        void Tint()
        {
            _tint = A.Realm;
            foreach (var r in _rends)
            {
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor("_BaseColor", RealmTint[A.Realm]);
                r.SetPropertyBlock(_mpb);
            }
        }

        // 动画事件的接收者（入门资源的动画里带脚步声、落地事件）
        void OnFootstep(AnimationEvent e) { }
        void OnLand(AnimationEvent e) { }
    }

    // 小工具：粒子、发光材质、五行颜色
    public static class Fx
    {
        public static readonly Color[] Elem = { new Color(0.95f, 0.9f, 0.7f), new Color(0.35f, 0.9f, 0.35f), new Color(0.3f, 0.6f, 1f), new Color(1f, 0.38f, 0.2f), new Color(0.85f, 0.65f, 0.3f) };
        public static Color ElemColor(int e) => Elem[Mathf.Clamp(e, 0, 4)];
        // 中性外观（凡人、未开窍的人：身上没有哪一属性的灵气）
        public static readonly Color Neutral = new Color(0.82f, 0.82f, 0.8f);
        public static Color ElemOrNeutral(int e) => e < 0 ? Neutral : ElemColor(e);
        // 一个人身上灵气的主色：没开窍的用中性色
        public static Color AgentColor(Xianxia.Sim.Agent a) => a.Opened == 0 ? Neutral : ElemColor(a.Dominant);

        static Texture2D _dot;
        public static Texture2D Dot()
        {
            if (_dot != null) return _dot;
            const int N = 64;
            _dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1 - d); a *= a;
                    _dot.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            _dot.Apply();
            return _dot;
        }

        public static ParticleSystem MakeParticles(string name, float life, float size, int maxN)
        {
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = life; main.startSize = size; main.startSpeed = 0; main.maxParticles = maxN;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = Dot() };
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Play();
            return ps;
        }

        // 发光体：URP 不受光照着色器，颜色超过 1 会被泛光放大；alpha < 1 时半透明
        static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        public static Material Glow(int e, float intensity, float alpha = 1)
        {
            string key = $"{e}:{intensity:F2}:{alpha:F2}";
            if (_mats.TryGetValue(key, out var m)) return m;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            m = new Material(sh);
            var c = ElemColor(e) * intensity; c.a = alpha;
            m.SetColor("_BaseColor", c);
            m.color = c;
            if (alpha < 1)
            {
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            _mats[key] = m;
            return m;
        }
        public static GameObject Sphere(string name, Material m, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = Vector3.one * size;
            return go;
        }
        // 让一个预制体的尺寸大约为 size 米
        public static GameObject Prop(GameObject prefab, Transform parent, float size)
        {
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return go;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float ext = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (ext > 1e-3f) go.transform.localScale *= size / ext;
            return go;
        }
    }
}
