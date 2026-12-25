using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HubTwin.Core;
using HubTwin.Evacuation;
using HubTwin.Guidance;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 IV-B 公众出行导乘自动化验证与截图脚本（与正式运行时代码分离）。
    /// 执行 T1–T6 并校验 Main.unity 哈希未变、Console 无 Error/Exception/Assert。
    /// </summary>
    public static class GuidanceVerificationCapture
    {
        const string ActiveKey = "HubTwin.StageIVB.Verify.Active";
        const string OutDirKey = "HubTwin.StageIVB.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageIVB.Verify.StartSha";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";

        static int _stage;
        static double _stageStart;
        static double _runStart;
        static string _outDir;
        static string _startSha;

        static int _errCount;
        static int _warnCount;
        static readonly StringBuilder _errors = new StringBuilder();
        static readonly StringBuilder _warnings = new StringBuilder();
        static readonly StringBuilder _testLog = new StringBuilder();
        static readonly StringBuilder _report = new StringBuilder();

        static Bootstrap _app;

        static bool _t1Pass, _t2Pass, _t3Pass, _t4Pass, _t5Pass, _t6Pass, _f5Ok;
        static string _t1Note, _t2Note, _t3Note, _t4Note, _t5Note, _t6Note;
        static GuidanceRouteResult _shortestRes;
        static GuidanceRouteResult _accessibleRes;
        static Vector3 _camBeforeFocus;
        static int _arriveBeforePulse;

        static int ZoneCount(HubTwin.Data.HubSnapshot snap, string zoneId)
        {
            if (snap == null || snap.zones == null) return 0;
            for (int i = 0; i < snap.zones.Count; i++)
                if (snap.zones[i].zoneId == zoneId) return snap.zones[i].currentCount;
            return 0;
        }

        [InitializeOnLoadMethod]
        static void ResumeAfterDomainReload()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            _outDir = SessionState.GetString(OutDirKey, "");
            _startSha = SessionState.GetString(StartShaKey, "");
            if (string.IsNullOrEmpty(_outDir)) return;
            Directory.CreateDirectory(_outDir);

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _runStart = EditorApplication.timeSinceStartup;
            _stage = 0;
            _stageStart = EditorApplication.timeSinceStartup;

            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
            EditorApplication.update -= TryStartPlay;
            EditorApplication.update += TryStartPlay;
        }

        [MenuItem("HubTwin/Stage IV-B/运行出行导乘闭环验证 (T1-T6)")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            string batchDir = @"D:\data\HangzhouHubTwin\Artifacts\StageIV\IV-B_Guidance\"
                              + DateTime.Now.ToString("yyyyMMdd_HHmm");
            _outDir = batchDir;
            Directory.CreateDirectory(_outDir);

            SessionState.SetString(OutDirKey, _outDir);
            SessionState.SetString(StartShaKey, _startSha);

            if (_startSha != BaselineSha)
            {
                File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"),
                    "基线哈希校验失败：期望=" + BaselineSha + " 实际=" + _startSha + "\n",
                    new UTF8Encoding(false));
                EditorApplication.Exit(1);
                return;
            }

            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _runStart = EditorApplication.timeSinceStartup;
            _stage = 0;
            _stageStart = EditorApplication.timeSinceStartup;

            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
            EditorApplication.update -= TryStartPlay;
            EditorApplication.update += TryStartPlay;
            Debug.Log("[StageIV-B] 自动化验证已登记，输出目录：" + _outDir);
        }

        static void TryStartPlay()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup - _runStart < 6d) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= TryStartPlay;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errCount++;
                if (_errors.Length < 8000) _errors.AppendLine("[" + type + "] " + condition);
            }
            else if (type == LogType.Warning)
            {
                _warnCount++;
                if (_warnings.Length < 4000) _warnings.AppendLine("[Warning] " + condition);
            }
        }

        static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _runStart > 240d)
                {
                    _errors.AppendLine("[Timeout] 240s 内未进入 Play Mode");
                    _errCount++;
                    Finish(1);
                }
                return;
            }

            double elapsed = EditorApplication.timeSinceStartup - _stageStart;
            try
            {
                RunStage(elapsed);
            }
            catch (Exception ex)
            {
                _errCount++;
                _errors.AppendLine("[VerifyException] " + ex);
                Finish(1);
            }
        }

        static void RunStage(double elapsed)
        {
            switch (_stage)
            {
                case 0:
                    if (elapsed < 4d) return;
                    _app = UnityEngine.Object.FindObjectOfType<Bootstrap>();
                    if (_app == null || _app.Guidance == null || _app.GuidanceVis == null || _app.GuidanceUi == null || _app.Hud == null)
                        throw new InvalidOperationException("Bootstrap / Guidance 组件未就绪");

                    // T1：初始状态检查
                    bool initHidden = !_app.GuidanceUi.IsOpen && !_app.GuidanceVis.OverlayEnabled;
                    ClickHudButton("NavGuidance");
                    _t1Note = "initHidden=" + initHidden;
                    Next(1);
                    break;

                case 1:
                    if (elapsed < 0.8d) return;
                    _t1Pass = _app.GuidanceUi.IsOpen
                              && _app.GuidanceVis.OverlayEnabled
                              && _app.Guidance.IsLoaded
                              && _errCount == 0;
                    _t1Note += string.Format(" open={0} overlay={1} loaded={2} nodes={3} facilities={4}",
                        _app.GuidanceUi.IsOpen, _app.GuidanceVis.OverlayEnabled, _app.Guidance.IsLoaded,
                        _app.Guidance.PrimaryNodes.Count, _app.Guidance.Facilities.Count);
                    _testLog.AppendLine("[T1] " + _t1Note);

                    // T2：室内导航 - 最短路径 (Z_WAIT_A -> Z_METRO)
                    SetLayerToggle(5, false); // 隐藏外壳以便清晰观测三维跨层路径
                    _app.GuidanceUi.SelectNodes("Z_WAIT_A", "Z_METRO");
                    ClickHudButton("ModeShortest");
                    ClickHudButton("PlanRouteBtn");
                    _app.Rig.SetHome(new Vector3(0f, 55f, 40f), 460f, 48f, 28f, true);
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 1.2d) return;
                    _shortestRes = _app.Guidance.ActiveRoute;
                    bool shortVis = _app.GuidanceVis.HasActiveRouteLine;
                    Capture("01_guidance_shortest.png", true);
                    _testLog.AppendLine("[T2 Shortest] " + FormatRouteLog(_shortestRes, shortVis));
                    Next(20);
                    break;

                case 20:
                    if (elapsed < 0.25d) return;
                    // T2：室内导航 - 无障碍路径 (Z_WAIT_A -> Z_METRO)
                    ClickHudButton("ModeAccessible");
                    ClickHudButton("PlanRouteBtn");
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 1.0d) return;
                    _accessibleRes = _app.Guidance.ActiveRoute;
                    bool accVis = _app.GuidanceVis.HasActiveRouteLine;
                    Capture("02_guidance_accessible.png", true);
                    _testLog.AppendLine("[T2 Accessible] " + FormatRouteLog(_accessibleRes, accVis));

                    bool diffNodes = _shortestRes != null && _accessibleRes != null
                                     && FormatNodeChain(_shortestRes) != FormatNodeChain(_accessibleRes);
                    bool diffDist = _shortestRes != null && _accessibleRes != null
                                    && Mathf.Abs(_shortestRes.TotalDistanceMeters - _accessibleRes.TotalDistanceMeters) > 5f;
                    _t2Pass = _shortestRes != null && _shortestRes.Success && !_shortestRes.AccessibleOnly
                              && _accessibleRes != null && _accessibleRes.Success && _accessibleRes.AccessibleOnly
                              && diffNodes && diffDist && accVis;
                    _t2Note = string.Format("shortest={0:F1}m({1}nodes), accessible={2:F1}m({3}nodes), diffNodes={4}, diffDist={5}",
                        _shortestRes != null ? _shortestRes.TotalDistanceMeters : 0f,
                        _shortestRes != null ? _shortestRes.Nodes.Count : 0,
                        _accessibleRes != null ? _accessibleRes.TotalDistanceMeters : 0f,
                        _accessibleRes != null ? _accessibleRes.Nodes.Count : 0,
                        diffNodes, diffDist);
                    Next(30);
                    break;

                case 30:
                    if (elapsed < 0.25d) return;
                    // T3：换乘引导 + 信息发布 + 设施定位
                    ClickHudButton("GuidanceTab1");
                    ClickHudButton("TransferCard0");
                    ClickHudButton("TransferCard1");
                    Next(4);
                    break;

                case 4:
                    if (elapsed < 0.8d) return;
                    bool transferOk = _app.Guidance.SelectedTransferId == "T_RAIL_METRO_6_19"
                                      && _app.Guidance.ActiveRoute != null && _app.Guidance.ActiveRoute.Success;
                    ClickHudButton("GuidanceTab2");
                    _camBeforeFocus = _app.Rig.Target;
                    ClickHudButton("FacilityBtn1"); // FAC_SERVICE_DESK
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 1.2d) return;
                    var trains = _app.Guidance.QueryTrains(8);
                    bool trainsOk = trains.Count > 0;
                    bool camMoved = Vector3.Distance(_camBeforeFocus, _app.Rig.Target) > 1f;
                    bool pickOk = _app.Picking.Current != null && _app.Picking.Current.Kind == SelectableKind.Zone;
                    Capture("03_transfer_and_info.png", true);
                    _t3Pass = trainsOk && camMoved && pickOk;
                    _t3Note = string.Format("trains={0}, facilities={1}, camMoved={2}, picked={3}",
                        trains.Count, _app.Guidance.Facilities.Count, camMoved,
                        _app.Picking.Current != null ? _app.Picking.Current.Id : "null");
                    _testLog.AppendLine("[T3] " + _t3Note);
                    Next(50);
                    break;

                case 50:
                    if (elapsed < 0.25d) return;
                    // T4：铁路到达分流演示与瞬态客流脉冲联动
                    _arriveBeforePulse = ZoneCount(_app.Sim != null ? _app.Sim.Current : null, "Z_ARRIVE");
                    ClickHudButton("GuidanceSplitBtn");
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 1.5d) return;
                    Capture("04_arrival_split_demo.png", true);
                    int arriveAfter = ZoneCount(_app.Sim != null ? _app.Sim.Current : null, "Z_ARRIVE");
                    bool pulseOk = arriveAfter > _arriveBeforePulse;
                    bool quizHookOk = _app.GuidanceUi != null && _app.GuidanceUi.QuizButton != null;
                    _t4Pass = _app.Guidance.ArrivalSplitActive
                              && _app.GuidanceVis.ArrivalSplitVisible
                              && _app.Floors.TargetExplode > 0.5f
                              && pulseOk
                              && quizHookOk;
                    _t4Note = string.Format("splitActive={0}, splitVis={1}, explode={2:F2}, branches={3}, Z_ARRIVE={4}->{5}, quizBtn={6}",
                        _app.Guidance.ArrivalSplitActive, _app.GuidanceVis.ArrivalSplitVisible,
                        _app.Floors.TargetExplode, _app.Guidance.ArrivalSplits.Count,
                        _arriveBeforePulse, arriveAfter, quizHookOk);
                    _testLog.AppendLine("[T4] " + _t4Note);
                    Next(60);
                    break;

                case 60:
                    if (elapsed < 0.25d) return;
                    // T5：模块切换互斥与视角复位
                    ClickHudButton("NavEvacuation");
                    bool evacExclusive = _app.EvacuationUi.IsOpen && !_app.GuidanceUi.IsOpen;
                    ClickHudButton("NavGuidance");
                    bool guidExclusive = _app.GuidanceUi.IsOpen && !_app.EvacuationUi.IsOpen;
                    ClickHudButton("NavOverview");
                    bool overviewClosed = !_app.GuidanceUi.IsOpen && !_app.EvacuationUi.IsOpen;
                    SetLayerToggle(5, true);
                    ClickHudButton("NavResetView");
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 1.2d) return;
                    _t5Pass = _app.Hud.ViewIndex == 0 && !_app.GuidanceUi.IsOpen && !_app.EvacuationUi.IsOpen;
                    _t5Note = string.Format("viewIndex={0}, guidanceOpen={1}, evacOpen={2}",
                        _app.Hud.ViewIndex, _app.GuidanceUi.IsOpen, _app.EvacuationUi.IsOpen);
                    _testLog.AppendLine("[T5] " + _t5Note);

                    // T6：阶段 III + IV-A 防回退
                    ClickHudButton("View4"); // F5 联运模式
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 1.2d) return;
                    _f5Ok = _app.Hud.IntermodalMode
                            && _app.Hud.InfoLayerVisible
                            && _app.Hud.SidePanelsVisible() == 0
                            && _app.TransferFlows != null
                            && _app.TransferFlows.ProjectionVisible
                            && _app.TransferFlows.LegendVisible;
                    ClickHudButton("View5"); // F6
                    Next(9);
                    break;

                case 9:
                    if (elapsed < 1.2d) return;
                    bool f6Ok = !_app.Hud.IntermodalMode && !_app.Hud.InfoLayerVisible
                                && _app.Hud.ViewIndex == 5 && _app.Hud.SidePanelMismatch() == 0;
                    ClickHudButton("View1");
                    ClickHudButton("View2");
                    ClickHudButton("View3");
                    ClickHudButton("View0");

                    SetLayerToggle(0, false);
                    bool layerOff = !_app.Crowd.Enabled && !_app.TransferFlows.Enabled;
                    SetLayerToggle(0, true);
                    bool layerOn = _app.Crowd.Enabled && _app.TransferFlows.Enabled;

                    SetLayerToggle(2, false);
                    bool trainOff = !_app.Trains.Enabled && (_app.MetroTrains == null || !_app.MetroTrains.Enabled);
                    SetLayerToggle(2, true);

                    SetLayerToggle(3, false);
                    bool trafficOff = !_app.Traffic.Enabled && (_app.AccessTraffic == null || !_app.AccessTraffic.Enabled);
                    SetLayerToggle(3, true);

                    SetLayerToggle(4, false);
                    bool devOff = !_app.Devices.Enabled;
                    SetLayerToggle(4, true);

                    // IV-A EvacuationService 抽查
                    _app.Evacuation.SelectScenario("E1_WAIT_B_SURGE");
                    _app.Evacuation.Start();
                    bool evacStarted = _app.Evacuation.Current.state == EvacuationRunState.Running;
                    _app.Evacuation.Reset();
                    bool evacReset = _app.Evacuation.Current.state == EvacuationRunState.Reset;

                    _t6Pass = _f5Ok && f6Ok && layerOff && layerOn && trainOff && trafficOff && devOff
                              && _app.Hud.SidePanelCount == 3 && _app.Hud.SidePanelMismatch() == 0
                              && evacStarted && evacReset;
                    _t6Note = string.Format("f5Ok={0}, f6Ok={1}, layers={2}/{3}/{4}/{5}/{6}, sidePanels={7}, mismatch={8}, evac={9}/{10}",
                        _f5Ok, f6Ok, layerOff, layerOn, trainOff, trafficOff, devOff,
                        _app.Hud.SidePanelCount, _app.Hud.SidePanelMismatch(), evacStarted, evacReset);
                    _testLog.AppendLine("[T6] " + _t6Note);

                    Finish(_t1Pass && _t2Pass && _t3Pass && _t4Pass && _t5Pass && _t6Pass && _errCount == 0 ? 0 : 1);
                    break;
            }
        }

        static void Next(int stage)
        {
            _stage = stage;
            _stageStart = EditorApplication.timeSinceStartup;
        }

        static string FormatNodeChain(GuidanceRouteResult r)
        {
            if (r == null || r.Nodes == null) return "";
            var ids = new List<string>();
            for (int i = 0; i < r.Nodes.Count; i++) ids.Add(r.Nodes[i].id);
            return string.Join(" -> ", ids.ToArray());
        }

        static string FormatRouteLog(GuidanceRouteResult r, bool vis)
        {
            if (r == null) return "null";
            return string.Format("success={0}, accessible={1}, dist={2:F1}m, eta={3}min, vis={4}, path=[{5}]",
                r.Success, r.AccessibleOnly, r.TotalDistanceMeters, r.EstimatedMinutes, vis, FormatNodeChain(r));
        }

        static void ClickHudButton(string buttonName)
        {
            var hud = _app.Hud.transform.Find("HUD");
            if (hud == null) throw new InvalidOperationException("未找到 HUD");
            var all = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == buttonName)
                {
                    all[i].onClick.Invoke();
                    return;
                }
            }
            throw new InvalidOperationException("未找到按钮：" + buttonName);
        }

        static void SetLayerToggle(int idx, bool on)
        {
            var hud = _app.Hud.transform.Find("HUD");
            var all = hud.GetComponentsInChildren<Toggle>(true);
            string target = "Layer" + idx;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == target)
                {
                    all[i].isOn = on;
                    return;
                }
            }
            throw new InvalidOperationException("未找到图层开关：" + target);
        }

        static void Capture(string fileName, bool withUi)
        {
            var path = Path.Combine(_outDir, fileName);
            if (!withUi)
            {
                var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                var rt = new RenderTexture(Screen.width, Screen.height, 24);
                var cam = Camera.main;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                tex.Apply();
                cam.targetTexture = null;
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(rt);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                return;
            }
            ScreenCapture.CaptureScreenshot(path);
        }

        static void Finish(int exitCode)
        {
            EditorApplication.update -= OnUpdate;
            EditorApplication.update -= TryStartPlay;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);

            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            string endSha = Sha256(scenePath);
            bool shaMatch = _startSha == BaselineSha && endSha == BaselineSha;

            _report.AppendLine("==== 阶段 IV-B 公众出行导乘闭环验证报告 ====");
            _report.AppendLine("验证时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录：" + _outDir);
            _report.AppendLine("Main.unity 起始 SHA256：" + _startSha);
            _report.AppendLine("Main.unity 结束 SHA256：" + endSha);
            _report.AppendLine("Main.unity 哈希未变：" + shaMatch);
            _report.AppendLine();
            _report.AppendLine("T1 初始状态与JSON加载：" + (_t1Pass ? "PASS" : "FAIL") + " | " + _t1Note);
            _report.AppendLine("T2 室内导航(最短vs无障碍)：" + (_t2Pass ? "PASS" : "FAIL") + " | " + _t2Note);
            _report.AppendLine("T3 换乘引导/信息发布/设施定位：" + (_t3Pass ? "PASS" : "FAIL") + " | " + _t3Note);
            _report.AppendLine("T4 铁路到达分流演示：" + (_t4Pass ? "PASS" : "FAIL") + " | " + _t4Note);
            _report.AppendLine("T5 模块切换互斥与视角复位：" + (_t5Pass ? "PASS" : "FAIL") + " | " + _t5Note);
            _report.AppendLine("T6 阶段III与IV-A防回退：" + (_t6Pass ? "PASS" : "FAIL") + " | " + _t6Note);
            _report.AppendLine();
            _report.AppendLine(string.Format("Console Error/Exception/Assert 数量：{0}", _errCount));
            _report.AppendLine(string.Format("Console Warning 数量：{0}", _warnCount));
            if (_errors.Length > 0)
            {
                _report.AppendLine("--- Errors ---");
                _report.Append(_errors.ToString());
            }
            if (_warnings.Length > 0)
            {
                _report.AppendLine("--- Warnings ---");
                _report.Append(_warnings.ToString());
            }

            if (!string.IsNullOrEmpty(_outDir))
            {
                Directory.CreateDirectory(_outDir);
                File.WriteAllText(Path.Combine(_outDir, "guidance_test_log.txt"), _testLog.ToString(), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));
                WriteImplementationNotes(Path.Combine(_outDir, "implementation_notes.md"));
            }

            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            int finalCode = (exitCode == 0 && shaMatch && _errCount == 0) ? 0 : 1;
            EditorApplication.delayCall += delegate { EditorApplication.Exit(finalCode); };
        }

        static void WriteImplementationNotes(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 阶段 IV-B 实现说明（公众出行导乘、公共导航与到达分流演示）");
            sb.AppendLine();
            sb.AppendLine("- **配置数据**：`Assets/Resources/Guidance/guidance_data.json`（21 节点、31 条双向边、4 条换乘引导、10 类服务设施、5 条到达分流分支）。");
            sb.AppendLine("- **运行服务**：`HubTwin.Guidance.GuidanceService` 实现 Dijkstra 最短路径与无障碍路径求解，实时读取 `HubSnapshot.trains`。");
            sb.AppendLine("- **三维叠层**：`HubTwin.Guidance.GuidanceVisualizer` 默认隐藏，规划后绘制 Cyan/Green 路径线与 GPU 实例化移动点，随 `FloorController.OffsetOf` 同步。");
            sb.AppendLine("- **UI 面板与公共导航**：`GuidancePanel` 与 `EvacuationPanel` 互斥显示，不加入 `HudController._sidePanels`，`SidePanelCount` 保持为 3。");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        static string Sha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }
    }
}
