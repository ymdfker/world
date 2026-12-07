// 接管玩家操控：炼丹炼器、内视时定住身形（停掉入门资源的输入组件、清空残留输入），接管镜头（停掉 Cinemachine 大脑）
// 入门资源的组件按类型名找（不直接引用它们的程序集）
using System.Linq;
using UnityEngine;

namespace Xianxia.Game
{
    public static class PlayerRig
    {
        static Transform _owner; static Behaviour _pin; static Component _sai;

        static void Find(Transform p)
        {
            if (_owner == p && _pin != null) return;
            _owner = p;
            _pin = p.GetComponents<Behaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "PlayerInput");
            _sai = p.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "StarterAssetsInputs");
        }

        // 定住 / 放开
        public static void LockInput(Transform player, bool on)
        {
            Find(player);
            if (_pin != null) _pin.enabled = !on;
            ZeroInput(player);
        }

        // 清空残留的移动、转镜头、跳、跑（定住期间每帧调用）
        public static void ZeroInput(Transform player)
        {
            Find(player);
            if (_sai == null) return;
            var t = _sai.GetType();
            t.GetField("move")?.SetValue(_sai, Vector2.zero);
            t.GetField("look")?.SetValue(_sai, Vector2.zero);
            t.GetField("jump")?.SetValue(_sai, false);
            t.GetField("sprint")?.SetValue(_sai, false);
        }

        // 接管 / 交还镜头
        public static void TakeCamera(bool take)
        {
            var cam = Camera.main; if (cam == null) return;
            var brain = cam.GetComponents<Behaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "CinemachineBrain");
            if (brain != null) brain.enabled = !take;
        }
    }
}
