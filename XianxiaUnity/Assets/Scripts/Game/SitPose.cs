// 程序姿势（盘坐 / 蹲下 / 双掌前推）：不需要额外动画文件，直接改人形骨骼的"肌肉值"——
// 两腿盘起、双手叠放在小腹前、身体下沉坐到地上。sitting 打开后 0.5 秒内平滑过渡，关掉再平滑站起。
// 任何人形角色（入门资源的机器人、以后换的 VRoid 角色）都能用。
using UnityEngine;

namespace Xianxia.Game
{
    [DisallowMultipleComponent]
    public sealed class SitPose : MonoBehaviour
    {
        public bool sitting;
        public float blendTime = 0.6f;
        [Tooltip("盘坐时脚踝骨离地多高（米）；臀部下沉量按这个自动算，换模型也不用调")] public float footClear = 0.06f;
        [Tooltip("臀部骨最低离地（米）")] public float minSeat = 0.12f;
        public float Weight => _w;
        public Preset Current => _cur;

        // 散盘：肌肉值是 Unity 人形的归一化角度（-1..1 对应最小/最大角度，可略超出）。
        // 注意方向：Front-Back 负值 = 向前，In-Out 正值 = 向外，Twist 正值 = 外旋，Stretch 负值 = 弯曲。
        // 腿和手臂的数值由 DevProbe.FitLotus 按目标点（膝盖贴地向外、脚收在对侧大腿下、双手叠放小腹前）拟合得到
        static readonly (string muscle, float value)[] Lotus =
        {
            ("Left Upper Leg Front-Back", -0.61f), ("Right Upper Leg Front-Back", -0.60f),
            ("Left Upper Leg In-Out", 0.91f), ("Right Upper Leg In-Out", 0.82f),
            ("Left Upper Leg Twist In-Out", 1.6f), ("Right Upper Leg Twist In-Out", 1.6f),
            ("Left Lower Leg Stretch", -0.53f), ("Right Lower Leg Stretch", -0.72f),
            ("Left Lower Leg Twist In-Out", 0f), ("Right Lower Leg Twist In-Out", 0f),
            ("Left Foot Up-Down", 0f), ("Right Foot Up-Down", 0f),
            ("Left Foot Twist In-Out", 0f), ("Right Foot Twist In-Out", 0f),
            ("Spine Front-Back", 0f), ("Chest Front-Back", 0f), ("UpperChest Front-Back", 0f),
            ("Spine Left-Right", 0f), ("Chest Left-Right", 0f), ("Spine Twist Left-Right", 0f), ("Chest Twist Left-Right", 0f),
            ("Neck Nod Down-Up", 0.1f), ("Head Nod Down-Up", 0.1f), ("Head Turn Left-Right", 0f), ("Head Tilt Left-Right", 0f),
            ("Left Shoulder Down-Up", 0.17f), ("Right Shoulder Down-Up", 0.17f),
            ("Left Shoulder Front-Back", -0.15f), ("Right Shoulder Front-Back", -0.15f),
            ("Left Arm Down-Up", -0.6f), ("Right Arm Down-Up", -0.6f),
            ("Left Arm Front-Back", -0.05f), ("Right Arm Front-Back", -0.05f),
            ("Left Arm Twist In-Out", -0.18f), ("Right Arm Twist In-Out", -0.18f),
            ("Left Forearm Stretch", 0.36f), ("Right Forearm Stretch", 0.36f),
            ("Left Forearm Twist In-Out", 0f), ("Right Forearm Twist In-Out", 0f),
            ("Left Hand Down-Up", 0f), ("Right Hand Down-Up", 0f),
            ("Left Hand In-Out", 0f), ("Right Hand In-Out", 0f),
        };

        // 蹲下（采药、挖矿：双手伸向身前地面）
        static readonly (string muscle, float value)[] Squat =
        {
            ("Left Upper Leg Front-Back", -0.85f), ("Left Upper Leg In-Out", 0.48f), ("Left Upper Leg Twist In-Out", 0.10f), ("Left Lower Leg Stretch", -0.84f), ("Left Foot Up-Down", 0.35f), ("Left Shoulder Down-Up", 0.29f), ("Left Shoulder Front-Back", -0.60f), ("Left Arm Down-Up", -0.31f), ("Left Arm Front-Back", -0.23f), ("Left Arm Twist In-Out", 0.03f), ("Left Forearm Stretch", 0.60f), ("Spine Front-Back", -1.00f), ("Chest Front-Back", 0.44f), ("Right Upper Leg Front-Back", -0.88f), ("Right Upper Leg In-Out", 0.20f), ("Right Upper Leg Twist In-Out", -0.05f), ("Right Lower Leg Stretch", -0.83f), ("Right Foot Up-Down", 0.41f), ("Right Shoulder Down-Up", 0.00f), ("Right Shoulder Front-Back", -0.25f), ("Right Arm Down-Up", -0.26f), ("Right Arm Front-Back", -0.39f), ("Right Arm Twist In-Out", -0.31f), ("Right Forearm Stretch", 0.78f),
        };
        // 双掌前推（炼器、斗法施法）：只动手臂，腿照常
        static readonly (string muscle, float value)[] Cast =
        {
            ("Left Shoulder Down-Up", 0.60f), ("Left Shoulder Front-Back", -0.23f), ("Left Arm Down-Up", 0.07f), ("Left Arm Front-Back", -0.41f), ("Left Arm Twist In-Out", 0.36f), ("Left Forearm Stretch", 0.43f), ("Right Shoulder Down-Up", 0.60f), ("Right Shoulder Front-Back", -0.59f), ("Right Arm Down-Up", 0.10f), ("Right Arm Front-Back", -0.48f), ("Right Arm Twist In-Out", 0.29f), ("Right Forearm Stretch", 0.49f),
        };
        public enum Preset { Lotus, Squat, Cast }
        [Tooltip("想摆的姿势；换姿势时先回到站姿再过渡过去")] public Preset preset;
        Preset _cur;
        static (string, float)[] Table(Preset p) => p == Preset.Squat ? Squat : p == Preset.Cast ? Cast : Lotus;

        static readonly HumanBodyBones[] Low = { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };

        Animator _anim;
        HumanPoseHandler _handler;
        HumanPose _pose;
        int[] _idx;
        float[] _val;
        float _w;

        void Awake()
        {
            _anim = GetComponentInChildren<Animator>();
            if (_anim == null || _anim.avatar == null || !_anim.avatar.isHuman) { enabled = false; return; }
            _handler = new HumanPoseHandler(_anim.avatar, _anim.transform);
            Build(_cur = preset);
        }

        void Build(Preset p)
        {
            var names = HumanTrait.MuscleName;
            var t = Table(p);
            int n = 0;
            _idx = new int[t.Length];
            _val = new float[t.Length];
            foreach (var (m, v) in t)
            {
                int i = System.Array.IndexOf(names, m);
                if (i < 0) continue;
                _idx[n] = i; _val[n] = v; n++;
            }
            System.Array.Resize(ref _idx, n);
            System.Array.Resize(ref _val, n);
        }

        void OnDestroy() => _handler?.Dispose();

        void LateUpdate()
        {
            if (_cur != preset && _w <= 0) Build(_cur = preset);
            float target = sitting && _cur == preset ? 1 : 0;
            _w = Mathf.MoveTowards(_w, target, Time.deltaTime / Mathf.Max(0.05f, blendTime));
            if (_w <= 0 || _handler == null) return;
            float k = Mathf.SmoothStep(0, 1, _w);
            // SetHumanPose 会按它自己的坐标系重摆根节点和臀部（会把人挪走），所以只借它改关节角度：
            // 先记下动画摆好的根节点和臀部位置，改完再放回去，臀部原地下沉
            var root = _anim.transform;
            Vector3 rp = root.position; Quaternion rr = root.rotation;
            var hips = _anim.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 hp = hips != null ? hips.position : rp;
            Quaternion hr = hips != null ? hips.rotation : rr;
            _handler.GetHumanPose(ref _pose);
            for (int j = 0; j < _idx.Length; j++)
                _pose.muscles[_idx[j]] = Mathf.Lerp(_pose.muscles[_idx[j]], _val[j], k);
            _handler.SetHumanPose(ref _pose);
            root.SetPositionAndRotation(rp, rr);
            if (hips != null && _cur == Preset.Cast) hips.SetPositionAndRotation(hp, hr);   // 只动手臂：腿和身高不变
            else if (hips != null)
            {
                hips.SetPositionAndRotation(hp, hr);
                // 先按站姿臀高摆好，再整体下沉到"最低的脚踝/膝盖离地 footClear"
                float low = float.MaxValue;
                foreach (var b in Low) { var t = _anim.GetBoneTransform(b); if (t != null) low = Mathf.Min(low, t.position.y); }
                float hipsH = hp.y - rp.y;
                float seat = Mathf.Max(minSeat, hipsH - (low - rp.y) + footClear);
                hips.position = hp - Vector3.up * Mathf.Max(0, hipsH - seat) * k;
            }
        }
    }
}
