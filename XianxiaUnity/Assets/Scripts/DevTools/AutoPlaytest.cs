// 自动试玩诊断：按脚本操控角色，记录帧率、速度、着地、朝向/方向是否跟手，并截取游戏画面
// 由编辑器菜单 Xianxia/自动试玩诊断 启动；结果写到 Logs/playtest.txt 与 Logs/playtest_*.png
// 鼠标转视角按"每秒多少度"模拟（与真实鼠标一样：每帧的位移 = 角速度 × 帧时间）
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xianxia.Player;

namespace Xianxia.DevTools
{
    public class AutoPlaytest : MonoBehaviour
    {
#if UNITY_EDITOR
        public const string Flag = "Xianxia.AutoPlaytest";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!UnityEditor.SessionState.GetBool(Flag, false)) return;
            UnityEditor.SessionState.SetBool(Flag, false);
            new GameObject("自动试玩诊断").AddComponent<AutoPlaytest>();
        }
#endif

        const float Settle = 0.3f;   // 每个阶段开头这段时间算"反应时间"，不计入朝向/方向偏差

        GameObject _player;
        Component _inputs, _tpc;
        CharacterController _cc;
        QiCultivator _qi;
        Camera _cam;
        readonly StringBuilder _log = new StringBuilder();
        int _shot;

        class Phase
        {
            public string name; public float t0; public Vector3 p0; public int frames; public float dtSum, dtMax;
            public int grounded, selfDriven, upright; public float speedSum, speedMax, speedEnd, camDistSum;
            public float faceErrSum, faceErrMax, moveErrSum, yawRateMax, lastYaw; public int faceN, moveN;
        }

        IEnumerator Start()
        {
            _player = GameObject.FindGameObjectWithTag("Player");
            if (_player == null) { Write("找不到角色（Tag = Player）"); yield break; }
            _cc = _player.GetComponent<CharacterController>();
            _qi = _player.GetComponent<QiCultivator>();
            foreach (var c in _player.GetComponents<Component>())
            {
                if (c == null) continue;
                if (c.GetType().Name == "StarterAssetsInputs") _inputs = c;
                if (c.GetType().Name == "ThirdPersonController") _tpc = c;
            }
            _cam = Camera.main;
            _log.AppendLine($"系统：{SystemInfo.operatingSystem}｜{SystemInfo.processorType}｜显卡 {SystemInfo.graphicsDeviceName}（{SystemInfo.graphicsDeviceType}）｜屏幕 {Screen.width}×{Screen.height}");
            _log.AppendLine($"质量等级：{QualitySettings.names[QualitySettings.GetQualityLevel()]}｜垂直同步 {QualitySettings.vSyncCount}｜目标帧率 {Application.targetFrameRate}｜物理步长 {Time.fixedDeltaTime}");
            if (_tpc != null) _log.AppendLine($"控制器参数：走 {Get<float>(_tpc, "MoveSpeed")} 跑 {Get<float>(_tpc, "SprintSpeed")} 跳高 {Get<float>(_tpc, "JumpHeight")} 重力 {Get<float>(_tpc, "Gravity")}");
            if (_cc != null) _log.AppendLine($"角色控制器：坡度上限 {_cc.slopeLimit}° 台阶 {_cc.stepOffset} 高 {_cc.height} 半径 {_cc.radius}");
            _log.AppendLine($"角色位置：{_player.transform.position}　出生点地形坡度：{SlopeAt(_player.transform.position):F1}°　周围 100 米最大坡度 {MaxSlopeAround(_player.transform.position, 100):F0}°　300 米 {MaxSlopeAround(_player.transform.position, 300):F0}°");
            _log.AppendLine();

            var W = new Vector2(0, 1); var A = new Vector2(-1, 0); var none = Vector2.zero;
            var world = Xianxia.Game.WorldRuntime.I;
            if (world != null) world.peaceful = true;      // 试玩期间没人袭击玩家
            if (_qi != null) _qi.infiniteQi = true;        // 身法阶段不受灵力多少影响
            yield return new WaitForSeconds(1.0f);
            yield return Run("1 站立不动", 2f, () => Set(none, 0, 0, false, false));
            yield return Run("2 走路（W）", 3f, () => Set(W, 0, 0, false, false));
            yield return Run("3 奔跑（W+Shift）", 3f, () => Set(W, 0, 0, false, true));
            yield return Run("4 边走边转视角（每秒 90°）", 3f, () => Set(W, 90, 0, false, false));
            yield return Run("5 原地跳", 2f, () => Set(none, 0, 0, true, false));
            yield return Run("6 停下", 1f, () => Set(none, 0, 0, false, false));
            yield return Run("7 神行（Q+W）", 3f, () => { Set(W, 0, 0, false, false); Qi(sx: true); });
            yield return Run("8 神行中转视角（Q+W，每秒 90°）", 3f, () => { Set(W, 90, 0, false, false); Qi(sx: true); });
            yield return Run("9 神行改向左（Q+A）", 2f, () => { Set(A, 0, 0, false, false); Qi(sx: true); });
            yield return Run("10 松开神行", 2f, () => { Set(none, 0, 0, false, false); Qi(); });
            yield return Run("11 御风起飞（E，按住空格）", 2f, () => { Set(none, 0, 0, false, false); Qi(up: true); }, () => _qi.simToggleYufeng = true);
            yield return Run("12 御风前飞（W，视线略抬）", 3f, () => { Set(W, 0, -5, false, false); Qi(); });
            yield return Run("13 御风中转视角（W，每秒 90°）", 3f, () => { Set(W, -90, 0, false, false); Qi(); });
            yield return Run("14 御风加神行（W+Q）", 2f, () => { Set(W, 0, 0, false, false); Qi(sx: true); });
            yield return Run("15 悬停（不按方向）", 3f, () => { Set(none, 0, 0, false, false); Qi(); });
            yield return Run("16 关御风、下落、落地", 6f, () => { Set(none, 0, 0, false, false); Qi(); }, () => _qi.simToggleYufeng = true);
            yield return Run("17 落地后走路（W）", 2f, () => Set(W, 0, 0, false, false));
            yield return Run("18 停下", 1f, () => Set(none, 0, 0, false, false));
            if (_qi != null) _qi.infiniteQi = false;
            yield return WorldCheck();
            Write("完成");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#endif
        }

        void Qi(bool sx = false, bool up = false)
        {
            if (_qi == null) return;
            _qi.simShenxing = sx; _qi.simAscend = up; _qi.simDescend = false;
        }

        IEnumerator Run(string name, float dur, System.Action input, System.Action atStart = null)
        {
            if (atStart != null && _qi != null) atStart();
            var ph = new Phase { name = name, t0 = Time.time, p0 = _player.transform.position, lastYaw = _player.transform.eulerAngles.y };
            int switches0 = _qi ? _qi.ModeSwitches : 0;
            bool shotTaken = false;
            while (Time.time - ph.t0 < dur)
            {
                input();
                float dt = Time.unscaledDeltaTime, t = Time.time - ph.t0;
                ph.frames++; ph.dtSum += dt; ph.dtMax = Mathf.Max(ph.dtMax, dt);
                if (Physics.Raycast(_player.transform.position + Vector3.up * 0.3f, Vector3.down, 0.5f)) ph.grounded++;
                if (_qi && _qi.SelfDriven) ph.selfDriven++;
                if (Vector3.Dot(_player.transform.up, Vector3.up) > 0.9f) ph.upright++;
                var v = _qi ? _qi.Velocity : (_cc ? _cc.velocity : Vector3.zero);
                float sp = new Vector2(v.x, v.z).magnitude;
                ph.speedSum += sp; ph.speedMax = Mathf.Max(ph.speedMax, sp); ph.speedEnd = sp;
                if (_cam) ph.camDistSum += Vector3.Distance(_cam.transform.position, _player.transform.position);
                if (_qi && t > Settle)
                {
                    var fwd = Vector3.ProjectOnPlane(_player.transform.forward, Vector3.up);
                    if (_qi.DesiredFacing != Vector3.zero && fwd.sqrMagnitude > 1e-4f)
                    {
                        float e = Vector3.Angle(fwd, _qi.DesiredFacing);
                        ph.faceErrSum += e; ph.faceErrMax = Mathf.Max(ph.faceErrMax, e); ph.faceN++;
                    }
                    var wantH = Vector3.ProjectOnPlane(_qi.DesiredMove, Vector3.up);
                    if (wantH.sqrMagnitude > 0.09f && sp > 1f) { ph.moveErrSum += Vector3.Angle(new Vector3(v.x, 0, v.z), wantH); ph.moveN++; }
                }
                float yaw = _player.transform.eulerAngles.y;
                if (Time.deltaTime > 0) ph.yawRateMax = Mathf.Max(ph.yawRateMax, Mathf.Abs(Mathf.DeltaAngle(ph.lastYaw, yaw)) / Time.deltaTime);
                ph.lastYaw = yaw;
                if (!shotTaken && t > dur * 0.6f)
                {
                    shotTaken = true;
                    ScreenCapture.CaptureScreenshot(Path.Combine(Application.dataPath, "..", "Logs", $"playtest_{++_shot:00}.png"));
                }
                yield return null;
            }
            var p1 = _player.transform.position;
            float avgDt = ph.dtSum / Mathf.Max(1, ph.frames);
            int f = Mathf.Max(1, ph.frames);
            _log.AppendLine($"【{name}】{dur} 秒　截图 {_shot:00}　平均帧率 {1f / avgDt:F0}　最卡一帧 {ph.dtMax * 1000:F0} 毫秒　结束时模式 {(_qi ? _qi.Current.ToString() : "-")}");
            _log.AppendLine($"    水平位移 {Vector3.ProjectOnPlane(p1 - ph.p0, Vector3.up).magnitude:F1} 米　高度变化 {p1.y - ph.p0.y:F1} 米　水平速度 平均 {ph.speedSum / f:F1} 最高 {ph.speedMax:F1} 结束 {ph.speedEnd:F1} 米/秒");
            _log.AppendLine($"    着地 {100f * ph.grounded / f:F0}%　灵力自驱 {100f * ph.selfDriven / f:F0}%　身体竖直 {100f * ph.upright / f:F0}%　模式切换 {(_qi ? _qi.ModeSwitches - switches0 : 0)} 次　相机距角色 {ph.camDistSum / f:F1} 米　当地坡度 {SlopeAt(p1):F1}°");
            _log.AppendLine($"    朝向偏差 平均 {Avg(ph.faceErrSum, ph.faceN)} 最大 {(ph.faceN > 0 ? ph.faceErrMax.ToString("F0") + "°" : "—")}　运动方向偏差 平均 {Avg(ph.moveErrSum, ph.moveN)}　最快转身 {ph.yawRateMax:F0}°/秒{(_qi ? $"　灵力 {_qi.Pool[_qi.CurElem]:F0}" : "")}");
            Flush();
        }

        // ---------- 世界模拟：打坐、修士化身、灵药、斗法 ----------
        void Shot() => ScreenCapture.CaptureScreenshot(Path.Combine(Application.dataPath, "..", "Logs", $"playtest_{++_shot:00}.png"));
        void FaceTowards(Vector3 p)
        {
            if (_tpc == null) return;
            var d = p - _player.transform.position;
            SetF(_tpc, "_cinemachineTargetYaw", Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            SetF(_tpc, "_cinemachineTargetPitch", 8f);
        }
        void Teleport(Vector3 p)
        {
            if (_cc != null) _cc.enabled = false;
            var rt = Xianxia.Game.WorldRuntime.I;   // 新地形：取模拟层的地势，先把落点周围的近景区块建好
            if (rt != null && rt.Field != null) { p.y = rt.GroundY(p.x, p.z); rt.Streamer.BuildNearNow(p); }
            else { var t = Terrain.activeTerrain; if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y; }
            _player.transform.position = p + Vector3.up * 0.3f;
            if (_cc != null) _cc.enabled = true;
        }

        IEnumerator WorldCheck()
        {
            var W = Xianxia.Game.WorldRuntime.I;
            if (W == null || W.Sim == null) { _log.AppendLine("【世界模拟】场景里没有世界模拟（WorldRuntime）"); Flush(); yield break; }
            var P = W.Player;
            Set(Vector2.zero, 0, 0, false, false);
            _log.AppendLine($"【世界模拟】{W.Sim.Summary()}");
            _log.AppendLine($"    玩家 {P.Name} {P.TalentLabel} {P.RealmName} 开窍 {P.Opened}/36 灵气 {P.Qi:F1} 寿元 {P.Life:F0}　灵力池 {_qi.PoolSum:F0}/{_qi.CapSum:F0}　身边化身 {W.Avatars.Active.Count} 个　月份 {W.Sim.Tick}");
            // 打坐 8 秒
            int op0 = P.Opened; float qi0 = P.Qi; long t0 = W.Sim.Tick; float pool0 = _qi.PoolSum;
            { var pl = new float[5]; for (int e = 0; e < 5; e++) pl[e] = _qi.Pool[e] * 0.3f; _qi.SetPools(pl); }   // 少掉的部分下次同步时散回脚下
            pool0 = _qi.PoolSum;
            W.SetMeditating(true);
            yield return new WaitForSeconds(4f); Shot();
            yield return new WaitForSeconds(4f);
            W.SetMeditating(false);
            _log.AppendLine($"【打坐 8 秒】过了 {W.Sim.Tick - t0} 个月　开窍 {op0}→{P.Opened}　灵气 {qi0:F1}→{P.Qi:F1}　上月吸纳 {P.LastGain:F2}　灵力池 {pool0:F0}→{_qi.PoolSum:F0}　截图 {_shot:00}");
            Flush();
            // 看最近的修士
            Xianxia.Game.NpcBody near = null; float bd = 1e9f;
            foreach (var b in W.Avatars.Active.Values) { if (b.A == null) continue; float d = Vector3.Distance(b.transform.position, _player.transform.position); if (d < bd) { bd = d; near = b; } }
            if (near != null)
            {
                Teleport(near.transform.position - near.transform.forward * 6 + Vector3.right * 2);
                yield return new WaitForSeconds(0.5f);
                FaceTowards(near.transform.position);
                yield return new WaitForSeconds(1.5f); Shot();
                _log.AppendLine($"【修士化身】最近的 {near.A.Name}（{near.A.RealmName}）原在 {bd:F0} 米外；化身 {W.Avatars.Active.Count} 个　截图 {_shot:00}");
            }
            else _log.AppendLine("【修士化身】250 米内没有修士");
            Flush();
            // 采灵药
            var herb = W.Sim.Herbs.OrderBy(h => (W.Markers.HerbPos(h) - _player.transform.position).sqrMagnitude).FirstOrDefault();
            if (herb != null)
            {
                var hp = W.Markers.HerbPos(herb);
                Teleport(hp + new Vector3(1.5f, 0, -1.5f));
                yield return new WaitForSeconds(1.2f);
                FaceTowards(hp);
                yield return new WaitForSeconds(0.8f); Shot();
                int bag0 = P.Bag.Count;
                bool ok = W.Sim.PickHerb(P, herb);
                W.Markers.Remove(herb);
                _log.AppendLine($"【采药】{(int)herb.Age} 年{Xianxia.Rules.WuXing.Names[(int)herb.E]}属性灵药 药力 {herb.P:F0}：{(ok ? "采到" : "没采到")}，储物袋 {bag0}→{P.Bag.Count}　截图 {_shot:00}");
                if (ok) { W.SyncManaToSim(); float g = W.Sim.Consume(P, herb); W.SyncManaFromSim(); P.Bag.Remove(herb); _log.AppendLine($"    服下：吸纳 {g:F1} 灵气，耐药 {P.Tolerance:F1}"); }
            }
            Flush();
            // 斗法：玩家向最近的修士出手，看对手 8 秒内的反应
            near = null; bd = 1e9f;
            foreach (var b in W.Avatars.Active.Values) { if (b.A == null) continue; float d = Vector3.Distance(b.transform.position, _player.transform.position); if (d < bd) { bd = d; near = b; } }
            if (near != null)
            {
                var foe = near.A;
                Teleport(near.transform.position - near.transform.forward * 12);
                yield return new WaitForSeconds(0.3f);
                W.Combat.PlayerAttacks(foe);
                float mana0 = foe.Qi;
                for (float t = 0; t < 8; t += Time.deltaTime)
                {
                    if (near.A != null) FaceTowards(near.transform.position);
                    if (Mathf.Abs(t - 4) < Time.deltaTime) Shot();
                    yield return null;
                }
                var f = W.Combat.Foes.FirstOrDefault();
                _log.AppendLine($"【斗法】向 {foe.Name}（{foe.RealmName}）出手：8 秒后 斗法中 {W.Combat.Active}　你的肉身 {W.Combat.PlayerHp:F0}/{W.Combat.PlayerHpMax:F0}　对手 {(f != null ? $"肉身 {f.Hp:F0}/{f.HpMax:F0} 护体 {f.Shield:F0} {(f.Fleeing ? "遁走中" : "")}" : "已结束")}　对手灵力 {mana0 * 40:F0}→{foe.Qi * 40:F0}　{W.Combat.LastHit}　截图 {_shot:00}");
                W.Combat.ResetPlayer();
            }
            _log.AppendLine($"【世界模拟】{W.Sim.Summary()}");
            Flush();
        }

        // ---------- 性能分解：原地站着，依次单独关掉一项，看帧率变化 ----------
        IEnumerator PerfBreakdown()
        {
            Set(Vector2.zero, 0, 0, false, false); Qi();
            var terrain = Terrain.activeTerrain;
            var props = GameObject.Find("Props");
            var sun = RenderSettings.sun;
            var camData = _cam ? _cam.GetComponent<UniversalAdditionalCameraData>() : null;
            var ssao = FindSsao();
            float detailD = terrain ? terrain.detailObjectDistance : 0, treeD = terrain ? terrain.treeDistance : 0;
            var shadows = sun ? sun.shadows : LightShadows.None;
            _log.AppendLine();
            _log.AppendLine($"【性能分解】原地站立、视角不动，每项单独关掉 2 秒（不截图；帧率取中位数，不受偶发卡顿影响）　位置 {_player.transform.position}");
            // 帧率随朝向变化很大（对着树林时最低），先原地转一圈，四个方向各测一次
            for (int k = 1; k <= 4; k++)
            {
                float t0 = Time.time;
                while (Time.time - t0 < 1f) { Set(Vector2.zero, 90, 0, false, false); yield return null; }
                Set(Vector2.zero, 0, 0, false, false);
                yield return Measure($"全开，朝向 +{k * 90}°");
            }
            yield return Measure("全开（基准）");
            if (terrain) { terrain.detailObjectDistance = 0; yield return Measure("关草丛"); terrain.detailObjectDistance = detailD; }
            if (terrain) { terrain.treeDistance = 0; yield return Measure("关树"); terrain.treeDistance = treeD; }
            if (props) { props.SetActive(false); yield return Measure("关岩石灌木摆件"); props.SetActive(true); }
            if (sun) { sun.shadows = LightShadows.None; yield return Measure("关太阳阴影"); sun.shadows = shadows; }
            if (ssao) { ssao.SetActive(false); yield return Measure("关环境光遮蔽"); ssao.SetActive(true); }
            if (camData) { camData.renderPostProcessing = false; yield return Measure("关后期"); camData.renderPostProcessing = true; }
            // 全关：剩下地形 + 角色，作为底线
            if (terrain) { terrain.detailObjectDistance = 0; terrain.treeDistance = 0; }
            if (props) props.SetActive(false);
            if (sun) sun.shadows = LightShadows.None;
            if (ssao) ssao.SetActive(false);
            if (camData) camData.renderPostProcessing = false;
            yield return Measure("以上全关");
            if (terrain) { terrain.detailObjectDistance = detailD; terrain.treeDistance = treeD; }
            if (props) props.SetActive(true);
            if (sun) sun.shadows = shadows;
            if (ssao) ssao.SetActive(true);
            if (camData) camData.renderPostProcessing = true;
        }

        IEnumerator Measure(string label)
        {
            yield return new WaitForSecondsRealtime(1.5f);   // 切换后先稳一稳（第一次关某项时 Unity 会现编着色器，卡一下）
            int n = 0, tn = 0; float sum = 0, max = 0; double cpu = 0, gpu = 0;
            var dts = new System.Collections.Generic.List<float>();
            var ft = new FrameTiming[1];
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 2f)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime; n++; sum += dt; max = Mathf.Max(max, dt); dts.Add(dt);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) { cpu += ft[0].cpuFrameTime; gpu += ft[0].gpuFrameTime; tn++; }
            }
            string timing = tn > 0 ? $"　CPU {cpu / tn:F1} 毫秒　GPU {gpu / tn:F1} 毫秒" : "";
            string stats = "";
#if UNITY_EDITOR
            stats = $"　三角形 {UnityEditor.UnityStats.triangles / 1e6f:F1} 百万　绘制调用 {UnityEditor.UnityStats.drawCalls}　SetPass {UnityEditor.UnityStats.setPassCalls}　投影物 {UnityEditor.UnityStats.shadowCasters}";
#endif
            dts.Sort();
            float med = dts.Count > 0 ? dts[dts.Count / 2] : 1;
            _log.AppendLine($"    {label}：{1f / Mathf.Max(1e-4f, med):F0} 帧/秒（中位 {med * 1000:F1} 毫秒/帧，平均 {sum / Mathf.Max(1, n) * 1000:F1}，最卡 {max * 1000:F0}）{timing}{stats}");
            Flush();
        }

        static ScriptableRendererFeature FindSsao()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return null;
            var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            if (f?.GetValue(asset) is ScriptableRendererData[] list)
                foreach (var d in list)
                    if (d != null)
                        foreach (var feat in d.rendererFeatures)
                            if (feat != null && feat.GetType().Name.Contains("AmbientOcclusion")) return feat;
            return null;
        }

        static string Avg(float sum, int n) => n > 0 ? (sum / n).ToString("F0") + "°" : "—";

        // 鼠标：每秒转多少度（水平、俯仰），换算成每帧位移
        void Set(Vector2 move, float yawDegPerSec, float pitchDegPerSec, bool jump, bool sprint)
        {
            if (_inputs == null) return;
            SetF(_inputs, "move", move);
            SetF(_inputs, "look", new Vector2(yawDegPerSec, pitchDegPerSec) * Time.deltaTime);
            SetF(_inputs, "jump", jump);
            SetF(_inputs, "sprint", sprint);
        }

        static float SlopeAt(Vector3 p)
        {
            var rt = Xianxia.Game.WorldRuntime.I;
            if (rt != null && rt.Field != null)
            {
                var (cx, cy) = Xianxia.Rules.WorldField.WorldToCell(p.x, p.z);
                int x = Mathf.Clamp((int)cx, 0, Xianxia.Rules.WorldField.GW - 1), y = Mathf.Clamp((int)cy, 0, Xianxia.Rules.WorldField.GH - 1);
                return Mathf.Atan(rt.Field.Terrain.Slope[Xianxia.Rules.WorldField.Idx(x, y)]) * Mathf.Rad2Deg;   // 与 GetSteepness 一样用角度
            }
            var t = Terrain.activeTerrain;
            if (t == null) return 0;
            var lp = p - t.transform.position;
            return t.terrainData.GetSteepness(lp.x / t.terrainData.size.x, lp.z / t.terrainData.size.z);
        }
        static float MaxSlopeAround(Vector3 c, float r)
        {
            float m = 0;
            for (float x = -r; x <= r; x += 5)
                for (float z = -r; z <= r; z += 5)
                    if (x * x + z * z <= r * r) m = Mathf.Max(m, SlopeAt(c + new Vector3(x, 0, z)));
            return m;
        }

        static T Get<T>(object o, string n)
        {
            var f = o.GetType().GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            return f != null ? (T)f.GetValue(o) : default;
        }
        static void SetF(object o, string n, object v)
        {
            var f = o.GetType().GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            f?.SetValue(o, v);
        }

        void Write(string tail) { _log.AppendLine(tail); Flush(); }
        void Flush() => File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", "playtest.txt"), _log.ToString());
    }
}
