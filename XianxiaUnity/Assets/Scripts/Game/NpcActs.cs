// 修士行为的 3D 表现：世界模拟每月记下每人做了什么（Agent.Doing），这里把它演出来
//   采药：蹲下，灵药的光飞进手里，草叶光点四散        采矿：蹲下，矿石火星飞溅
//   炼丹：身前摆出铜丹炉，炉底火光、炉顶丹气，最后丹药飞出（或炸炉）
//   炼器：双掌前推，铁砧上悬着一柄烧红的剑胚，火星四溅
//   交易：两人相向而立，灵药的光在两人之间飞过        斗法：双掌前推，属性光弹对轰
//   拜师 / 传道：相对盘坐，金光从师父飞向弟子          顿悟：盘坐，头顶一圈金光
//   头顶标签：近处显示"姓名 · 境界"，正在做事时显示做什么、结果如何
using System.Collections.Generic;
using UnityEngine;
using Xianxia.Rules;
using Xianxia.Sim;

namespace Xianxia.Game
{
    public sealed class NpcActs : MonoBehaviour
    {
        public static NpcActs I { get; private set; }
        public float fxRange = 120, labelRange = 45;
        public static float DurScale = 1;   // 测试时放慢，方便截图

        GUIStyle _style;

        void Awake() { I = this; }

        public static SitPose.Preset PoseFor(Act a) => a switch
        {
            Act.Harvest or Act.Mine => SitPose.Preset.Squat,
            Act.Forge or Act.Fight => SitPose.Preset.Cast,
            _ => SitPose.Preset.Lotus,
        };
        public static bool HasPose(Act a) => a is Act.Harvest or Act.Mine or Act.Alchemy or Act.Forge or Act.Fight or Act.Apprentice or Act.Teach or Act.Insight or Act.Breakthrough;
        static float Duration(Act a) => a switch
        {
            Act.Harvest => 3f, Act.Mine => 3.2f, Act.Trade => 4f, Act.Fight => 3f, Act.Alchemy => 8f, Act.Forge => 8f,
            Act.Apprentice => 5f, Act.Teach => 5f, Act.Insight => 4.5f, Act.Breakthrough => 4f, _ => 0f,
        };
        public static string ActName(Act a) => a switch
        {
            Act.Harvest => "采药", Act.Mine => "采矿", Act.Trade => "交易", Act.Fight => "斗法", Act.Alchemy => "炼丹", Act.Forge => "炼器",
            Act.Apprentice => "求道", Act.Teach => "传道", Act.Insight => "顿悟", Act.Breakthrough => "突破", Act.Cultivate => "修炼", Act.Travel => "赶路", _ => "",
        };

        // ---------- 开始 / 结束 ----------
        public void Begin(NpcBody b)
        {
            var W = WorldRuntime.I; var a = b.A;
            var act = a.Doing;
            float d = Duration(act) * DurScale;
            if (d <= 0) return;   // 赶路、修炼：没有额外道具（修炼时盘坐 + 灵气吸纳光点）
            if (b.Acting && act != Act.Fight && act != Act.Breakthrough) return;   // 正在演的事不被小事打断
            End(b);
            b.ShowAct = act; b.ActNote = a.DoingNote; b.ActElem = a.DoingElem >= 0 ? a.DoingElem : a.Opened > 0 ? a.Dominant : -1;
            b.ActStart = Time.time; b.ActUntil = Time.time + d; b.NextFx = 0; b.EndFxDone = false;
            b.Partner = a.DoingWith != 0 && W.Sim.ById.TryGetValue(a.DoingWith, out var o) ? W.Avatars.BodyOf(o) : null;
            var me = b.transform.position;
            if (b.Partner != null) { var f = b.Partner.transform.position - me; f.y = 0; b.ActFace = f.sqrMagnitude > 0.01f ? f.normalized : b.transform.forward; }
            else b.ActFace = b.transform.forward;
            var front = me + b.ActFace * 1.25f; front.y = W.GroundY(front.x, front.z);
            if (act == Act.Alchemy) b.Prop = CraftProps.Furnace(front, b.ActFace);
            else if (act == Act.Forge) b.Prop = CraftProps.Forge(front, b.ActFace, true);
            b.ActSpot = act == Act.Harvest || act == Act.Mine ? me + b.ActFace * 0.55f : front;
        }

        public void End(NpcBody b)
        {
            if (b.Prop != null) Destroy(b.Prop);
            b.Prop = null;
            b.ActUntil = 0;
        }

        // ---------- 每帧：光效 ----------
        void Update()
        {
            long __t = Perf.Now();
            try {
            var W = WorldRuntime.I; var fx = QiFx.I;
            if (W == null || W.Avatars == null || fx == null) return;
            var cam = Camera.main; if (cam == null) return;
            var cp = cam.transform.position;
            float now = Time.time;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null) continue;
                if (!b.Acting) { if (b.Prop != null) End(b); continue; }
                if ((b.transform.position - cp).sqrMagnitude > fxRange * fxRange) continue;
                float u = Mathf.InverseLerp(b.ActStart, b.ActUntil, now);
                var col = Fx.ElemOrNeutral(b.ActElem);
                var hands = (b.Bone(HumanBodyBones.LeftHand) + b.Bone(HumanBodyBones.RightHand)) * 0.5f;
                var head = b.Bone(HumanBodyBones.Head);
                var chest = b.Bone(HumanBodyBones.Chest);
                bool tick = now >= b.NextFx;
                if (b.PendingHit > 0 && now >= b.PendingHit)
                {
                    b.PendingHit = 0;
                    fx.BurstAtPos(b.HitAt, b.HitCol, 22, 3.5f, 0.12f);
                    fx.Flash(b.HitAt, b.HitCol, 1.3f, 0.4f);
                }
                switch (b.ShowAct)
                {
                    case Act.Harvest:
                        if (tick) { b.NextFx = now + 0.1f; fx.Spark(b.ActSpot + Random.insideUnitSphere * 0.25f, Vector3.up * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.4f, new Color(0.45f, 0.95f, 0.4f), Random.Range(0.1f, 0.18f), 1.3f, 1f, 0.5f); }
                        if (u > 0.55f && !b.EndFxDone) { b.EndFxDone = true; fx.Arc(b.ActSpot + Vector3.up * 0.1f, hands, col, 0.3f, 0.8f, 0.4f); fx.Flash(b.ActSpot, col, 1.4f, 1f); }
                        break;
                    case Act.Mine:
                        if (tick) { b.NextFx = now + 0.4f; fx.BurstAtPos(b.ActSpot + Vector3.up * 0.1f, Color.Lerp(col, new Color(1f, 0.7f, 0.35f), 0.4f), 18, 3.5f, 0.11f, 7f); fx.Flash(b.ActSpot + Vector3.up * 0.1f, new Color(1f, 0.7f, 0.35f), 0.8f, 0.3f); }
                        if (u > 0.7f && !b.EndFxDone) { b.EndFxDone = true; fx.Arc(b.ActSpot + Vector3.up * 0.1f, hands, col, 0.3f, 0.8f, 0.4f); }
                        break;
                    case Act.Alchemy: AlchemyFx(b, fx, u, now, tick, col, hands); break;
                    case Act.Forge: ForgeFx(b, fx, u, now, tick, col, hands); break;
                    case Act.Trade:
                        // 以物易物：把手里的灵药、丹药递过去（递的是东西，不是灵气——灵气给不了人）
                        if (tick && b.Partner != null && b.Partner.A != null)
                        {
                            b.NextFx = now + 1.1f;
                            var to = (b.Partner.Bone(HumanBodyBones.LeftHand) + b.Partner.Bone(HumanBodyBones.RightHand)) * 0.5f;
                            fx.Spark(hands, (to - hands) / 0.8f, col, 0.1f, 0.8f, 0f);
                        }
                        break;
                    case Act.Fight:
                        if (tick && b.Partner != null && b.Partner.A != null)
                        {
                            b.NextFx = now + Random.Range(0.3f, 0.5f);
                            var target = b.Partner.Bone(HumanBodyBones.Chest);
                            var c = Fx.AgentColor(b.A);
                            fx.Arc(hands, target, c, 0.4f, 0.4f, Random.Range(-0.2f, 0.5f));
                            fx.Flash(hands, c, 0.9f, 0.35f);
                            b.PendingHit = now + 0.4f; b.HitAt = target; b.HitCol = c;
                        }
                        break;
                    case Act.Teach:
                        if (tick && b.Partner != null && b.Partner.A != null)
                        {
                            b.NextFx = now + 0.12f;
                            fx.Arc(head + Vector3.up * 0.1f, b.Partner.Bone(HumanBodyBones.Head), new Color(1f, 0.85f, 0.45f), 0.16f, 1.2f, 0.6f);
                        }
                        break;
                    case Act.Insight:
                        if (tick)
                        {
                            b.NextFx = now + 0.025f;
                            for (int k = 0; k < 2; k++)
                            {
                                float th = now * 3f + k * Mathf.PI + Random.value * 0.3f;
                                var p = head + Vector3.up * 0.38f + new Vector3(Mathf.Cos(th), 0, Mathf.Sin(th)) * 0.45f;
                                fx.Spark(p, Vector3.up * 0.2f, new Color(1f, 0.86f, 0.4f), 0.13f, 0.8f, 0.5f);
                            }
                            if (Random.value < 0.06f) fx.Flash(head + Vector3.up * 0.2f, new Color(1f, 0.85f, 0.45f), 1.6f, 0.8f);
                        }
                        break;
                }
            }
                    } finally { Perf.Done("人物动作", __t); }
        }

        // 炼丹：炉底火光、炉顶丹气、双手灵力注入炉中；最后丹成飞出，或炸炉
        void AlchemyFx(NpcBody b, QiFx fx, float u, float now, bool tick, Color col, Vector3 hands)
        {
            if (b.Prop == null) return;
            var fp = b.Prop.transform.position;
            if (tick)
            {
                b.NextFx = now + 0.05f;
                var off = Random.insideUnitCircle.normalized * Random.Range(0.25f, 0.4f);
                fx.Spark(fp + new Vector3(off.x, 0.08f, off.y), Vector3.up * Random.Range(0.6f, 1.3f) + new Vector3(off.x, 0, off.y), new Color(1f, Random.Range(0.35f, 0.6f), 0.15f), Random.Range(0.12f, 0.22f), 0.7f, 1f);
                if (Random.value < 0.15f) fx.Flash(fp + Vector3.up * 0.15f, new Color(1f, 0.45f, 0.12f), 1.1f, 0.5f);
                if (Random.value < 0.25f) fx.Spark(fp + Vector3.up * 1.02f + Random.insideUnitSphere * 0.05f, Vector3.up * Random.Range(0.4f, 0.8f) + Random.insideUnitSphere * 0.15f, Color.Lerp(new Color(0.92f, 0.93f, 0.95f, 0.6f), col, 0.35f), Random.Range(0.16f, 0.3f), 1.8f, 0.6f);
                if (Random.value < 0.3f) fx.Arc(hands, fp + Vector3.up * 0.55f, Fx.AgentColor(b.A), 0.12f, 0.5f, 0.15f);
            }
            // 炉身随火候微微颤动
            b.Prop.transform.GetChild(0).localPosition = new Vector3(0, 0.5f, 0) + Random.insideUnitSphere * 0.006f * u;
            if (u > 0.85f && !b.EndFxDone)
            {
                b.EndFxDone = true;
                if (b.ActNote == "炸炉")
                {
                    fx.BurstAtPos(fp + Vector3.up * 0.6f, new Color(1f, 0.5f, 0.15f), 90, 6f, 0.14f, 3f);
                    fx.Flash(fp + Vector3.up * 0.6f, new Color(1f, 0.6f, 0.2f), 3.5f, 0.5f);
                    b.Prop.transform.GetChild(1).localPosition += Vector3.up * 0.6f;   // 炉盖崩飞
                }
                else if (b.ActNote != "废丹")
                {
                    for (int k = 0; k < 3; k++) fx.Arc(fp + Vector3.up * 0.9f, hands + Random.insideUnitSphere * 0.05f, col, 0.24f, 1.1f + k * 0.2f, 1.1f);
                    fx.Flash(fp + Vector3.up * 0.95f, col, 1.8f, 1.2f);
                    fx.BurstAtPos(fp + Vector3.up * 0.95f, col, 30, 1.5f, 0.06f, -0.5f);
                }
            }
        }

        // 炼器：剑胚悬在砧上，越炼越红；火星四溅，双手灵力不断注入
        void ForgeFx(NpcBody b, QiFx fx, float u, float now, bool tick, Color col, Vector3 hands)
        {
            if (b.Prop == null) return;
            var blade = b.Prop.transform.GetChild(2);
            blade.localRotation = Quaternion.Euler(0, now * 40f, 0);
            float heat = Mathf.Clamp01(u * 1.3f) * (0.75f + 0.25f * Mathf.Sin(now * 7));
            var r = blade.GetComponent<Renderer>();
            if (r != null) { var mpb = new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); mpb.SetColor("_EmissionColor", new Color(1.6f, 0.55f, 0.15f) * heat * 3f); r.SetPropertyBlock(mpb); }
            if (tick)
            {
                b.NextFx = now + 0.08f;
                fx.Arc(hands, blade.position, Fx.AgentColor(b.A), 0.12f, 0.4f, 0.05f);
                if (Random.value < 0.35f) fx.BurstAtPos(blade.position + blade.forward * Random.Range(-0.4f, 0.4f), new Color(1f, 0.65f, 0.25f), 8, 3f, 0.09f, 9f);
            }
            if (u > 0.88f && !b.EndFxDone)
            {
                b.EndFxDone = true;
                bool ok = b.ActNote != null && b.ActNote.StartsWith("炼成");
                fx.Flash(blade.position, ok ? new Color(1f, 0.9f, 0.6f) : new Color(1f, 0.4f, 0.2f), ok ? 2.2f : 1.4f, 0.6f);
                if (!ok) fx.BurstAtPos(blade.position, new Color(0.9f, 0.4f, 0.2f), 40, 4f, 0.08f, 6f);
            }
        }

        // ---------- 头顶标签 ----------
        void OnGUI()
        {
            var W = WorldRuntime.I;
            if (W == null || W.Avatars == null || (W.UI != null && W.UI.AnyWindow)) return;
            var cam = Camera.main; if (cam == null) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, richText = true };
            var cp = cam.transform.position;
            float now = Time.time;
            foreach (var b in W.Avatars.Active.Values)
            {
                if (b.A == null) continue;
                if (!b.Acting) continue;
                var head = b.LabelPos;
                float d = Vector3.Distance(cp, head);
                if (d > labelRange) continue;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0) continue;
                float x = sp.x, y = Screen.height - sp.y;
                float alpha = Mathf.Clamp01((labelRange - d) / 6f);
                {
                    float u = Mathf.InverseLerp(b.ActStart, b.ActUntil, now);
                    string what = ActName(b.ShowAct);
                    string detail = b.ShowAct switch
                    {
                        Act.Alchemy => u < 0.85f ? "开炉炼丹…" : b.ActNote,
                        Act.Forge => u < 0.88f ? "祭炼法器…" : b.ActNote,
                        Act.Insight => b.ActNote != null && b.ActNote.StartsWith("顿悟") ? "悟出" + b.ActNote.Substring(2) : b.ActNote,
                        Act.Trade or Act.Fight or Act.Teach or Act.Apprentice => b.Partner != null && b.Partner.A != null ? $"{b.ActNote}（{b.Partner.A.Name}）" : b.ActNote,
                        _ => b.ActNote,
                    };
                    Outlined(new Rect(x - 170, y - 32, 340, 22), $"<color=#ffe2a0>{what}</color>　{detail}", _style, alpha);
                }
            }
        }

        static void Outlined(Rect r, string text, GUIStyle st, float alpha)
        {
            var old = GUI.color;
            string plain = System.Text.RegularExpressions.Regex.Replace(text, "<.*?>", "");
            GUI.color = new Color(0.08f, 0.09f, 0.1f, 0.85f * alpha);
            foreach (var o in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
                GUI.Label(new Rect(r.x + o.x, r.y + o.y, r.width, r.height), plain, st);
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.Label(r, text, st);
            GUI.color = old;
        }
    }
}
