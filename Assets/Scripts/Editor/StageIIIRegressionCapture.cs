using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.UI;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 III · J6：全量回归、证据补齐与人工验收准备（只读校验，不改任何正式运行时代码）。
    /// 所有结论来自真实 Main.unity + 真实 Play；截图 1920×1080（3840×2160 2:1 降采样）。
    /// </summary>
    public static class StageIIIRegressionCapture
    {
        const string ActiveKey = "HubTwin.J6Regression.Active";
        const string PostKey = "HubTwin.J6Regression.PostRestore";
        const string RailKey = "HubTwin.J6RailAudit.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J6";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J6\NumericValidation.txt";

        static int _stage;
        static double _stageTime;
        static double _runStart;
        static readonly StringBuilder _log = new StringBuilder();
        static readonly StringBuilder _errors = new StringBuilder();
        static int _errCount;
        static int _shotCount;
        static string _screenInfo = "n/a";

        static string _sceneStartSha, _sceneEndSha;
        static long _sceneStartSize, _sceneEndSize;
        static string _sceneStartTime, _sceneEndTime;

        static Bootstrap _app;
        static TransferFlowVisualizer _flow;

        // 阶段 II
        static float _floorTopY = -1f, _floorSizeX = -1f, _floorSizeZ = -1f;
        static int _openingCount = -1, _openingOverlap = -1, _openingResidualTris = -1;
        static float _openingMinW = -1f, _openingMaxW = -1f, _openingMinL = -1f, _openingMaxL = -1f;
        static int _escGroups = -1, _escFlights = -1;
        static float _escTopMin = 999f, _escTopMax = -999f, _escMidMin = 999f, _escMidMax = -999f, _escBotMin = 999f, _escBotMax = -999f;
        static int _gates = -1, _platforms = -1, _stationTracks = -1;
        static string _yards = "";

        // J1/J2
        static int _lineCount = -1, _stationCount = -1, _appearances = -1;
        static string _lineSequences = "", _stationSeqCheck = "";
        static int _metroPlatforms = -1, _metroHalls = -1, _metroTransfer = -1, _metroTracks = -1, _metroTrains = -1;
        static float _twoStationGap = -1f;
        static int _transfer3D = -1, _transferF5 = -1, _samePlat = -1, _sameStat = -1;
        static string _transferText3D = "", _transferTextF5 = "";

        // J3
        static int _railSegments = -1, _railTracks = -1, _railSeamErr = -1;
        static float _railSegLen = -1f, _railMinX = 0f, _railMaxX = 0f, _railMargin = -1f;
        static int _railActiveVehicles = -1, _railG = -1, _railD = -1, _railC = -1;
        static float _railTheoryMargin = -1f, _railMaxEndX = -1f;
        static int _mockTotal = -1, _mockG = -1, _mockD = -1, _mockC = -1;
        static int _dirLabels = -1;
        static string _dirDetail = "";

        // J4
        static int _expressways = -1, _corners = -1, _transitions = -1;
        static float _c1Len = -1f, _c2Len = -1f, _c1Slope = -1f, _c2Slope = -1f;
        static int _piers = -1, _piersSkipped = -1, _blockParts = -1;
        static float _transitionY = -1f, _deshengTop = -1f, _deshengGap = -1f;
        static float _deckTop = -1f, _deckMin = -1f;
        static int _c1Samples = -1, _c2Samples = -1, _rampInside = -1, _rampPen = -1;
        static float _rampMinY = 999f;
        static int _vehSamples = 0, _vehPen = 0;
        static float _vehMinBottom = 999f;
        static int _trafficLanes = -1, _trafficVehicles = -1;
        static float _trafficGroundErr = -1f;

        // J5
        static int _routeCount = -1, _nodeTotal = -1, _segmentTotal = -1, _hSeg = -1, _vLink = -1, _arrows = -1, _dots = -1;
        static float _lenA = -1f, _lenB = -1f, _lenC = -1f;
        static int _projA = -1, _projB = -1, _projC = -1, _broken = -1;
        static bool _sameDef;
        static int _nodeChecked = -1; static float _nodeOffsetErr = -1f;
        static float _abGap = -1f;
        static bool _collapseHidden = false;
        static bool _flowOffOk = false, _flowOnOk = false;
        static float _pauseDotDrift = -1f, _pauseMinDrift = -1f;
        static float _rate60 = -1f, _rate300 = -1f;
        static bool _pauseMeasured = false;

        // UI
        static string _f6Levels = "";
        static int _seqSteps = 0, _seqViolation = 0;
        static readonly int[] _seq = { 3, 4, 0, 4, 4, 2, 5, 4, 5, 1, 4, 3 };
        static string _uiSeqLog = "";
        static bool _f5Proj = false, _f5Info = false, _f5Legend = false, _f5ThreeDOff = false;

        [InitializeOnLoadMethod]
        static void ResumeAfterDomainReload()
        {
            if (SessionState.GetBool(RailKey, false))
            {
                _railAuditMode = true;
                Directory.CreateDirectory(OutDir);
                _sceneStartSha = SessionState.GetString("HubTwin.J6.Rail.Sha", "");
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
                _runStart = EditorApplication.timeSinceStartup;
                _stage = 0;
                _stageTime = EditorApplication.timeSinceStartup;
                EditorApplication.update -= UpdateCapture;
                EditorApplication.update += UpdateCapture;
                EditorApplication.update -= StartPlay;
                EditorApplication.update += StartPlay;
                return;
            }
            if (!SessionState.GetBool(ActiveKey, false)) return;
            _postMode = SessionState.GetBool(PostKey, false);
            Directory.CreateDirectory(OutDir);
            _sceneStartSha = SessionState.GetString("HubTwin.J6.StartSha", "");
            long.TryParse(SessionState.GetString("HubTwin.J6.StartSize", "0"), out _sceneStartSize);
            _sceneStartTime = SessionState.GetString("HubTwin.J6.StartTime", "");
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _runStart = EditorApplication.timeSinceStartup;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
        }

        static void StartPlay()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup - _runStart < 8d) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= StartPlay;
            Debug.Log("[J6] 编辑器空闲，进入 Play 模式");
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            SessionState.SetBool(PostKey, false);
            _sceneStartSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneStartSize = fi.Length;
            _sceneStartTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            SessionState.SetString("HubTwin.J6.StartSha", _sceneStartSha);
            SessionState.SetString("HubTwin.J6.StartSize", _sceneStartSize.ToString());
            SessionState.SetString("HubTwin.J6.StartTime", _sceneStartTime);

            Directory.CreateDirectory(OutDir);
            if (_sceneStartSha != BaselineSha)
            {
                File.WriteAllText(ValidationPath,
                    "启动基线校验=FAIL\n期望=" + BaselineSha + "\n实际=" + _sceneStartSha + "\n未进入 Play。\n",
                    new UTF8Encoding(false));
                Debug.LogError("[J6] Main.unity 哈希与基线不一致，已停止。");
                EditorApplication.Exit(1);
                return;
            }

            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            _runStart = EditorApplication.timeSinceStartup;

            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
            Debug.Log("[J6] Run 已登记，等待编辑器空闲后进入 Play");
        }

        static bool _postMode;
        static string _postPath = @"D:\data\HangzhouHubTwin\Artifacts\Performance\stageIII_J6_20261209\PostRestoreCheck.txt";
        static bool _railAuditMode;
        static string _railAuditPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J6\RailMarginAudit.txt";

        /// <summary>性能测量并恢复基线后的只读复核：不截图、不保存场景。</summary>
        public static void RunPostRestoreCheck()
        {
            _postMode = true;
            SessionState.SetBool(PostKey, true);
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            SessionState.SetString("HubTwin.J6.StartSha", _sceneStartSha);
            SessionState.SetString("HubTwin.J6.StartSize", new FileInfo(scene).Length.ToString());
            SessionState.SetString("HubTwin.J6.StartTime", new FileInfo(scene).LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            if (_sceneStartSha != BaselineSha)
            {
                File.WriteAllText(_postPath, "恢复后哈希=" + _sceneStartSha + " 与基线不一致，停止。\n", new UTF8Encoding(false));
                EditorApplication.Exit(1);
                return;
            }
            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);
            _runStart = EditorApplication.timeSinceStartup;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
        }

        /// <summary>J6 收尾：只读复核铁路端点余量三种口径，不截图、不改场景。</summary>
        public static void RunRailMarginAudit()
        {
            _railAuditMode = true;
            SessionState.SetBool(RailKey, true);
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            SessionState.SetString("HubTwin.J6.Rail.Sha", _sceneStartSha);
            Directory.CreateDirectory(OutDir);
            if (_sceneStartSha != BaselineSha)
            {
                File.WriteAllText(_railAuditPath,
                    "启动基线校验=FAIL\n期望=" + BaselineSha + "\n实际=" + _sceneStartSha + "\n未进入 Play。\n",
                    new UTF8Encoding(false));
                SessionState.SetBool(RailKey, false);
                EditorApplication.Exit(1);
                return;
            }
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);
            _runStart = EditorApplication.timeSinceStartup;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
        }

        static void RailAuditStep(double elapsed)
        {
            if (_stage != 0) return;
            if (elapsed < 12d) return;
            if (_app == null) _app = UnityEngine.Object.FindObjectOfType<Bootstrap>();
            if (_app == null || _app.Trains == null || _app.Rail == null)
            {
                if (elapsed < 55d) return;
                File.WriteAllText(_railAuditPath, "复核失败：Bootstrap/Trains/Rail 未就绪。\n", new UTF8Encoding(false));
                EditorApplication.update -= UpdateCapture;
                SessionState.SetBool(RailKey, false);
                EditorApplication.Exit(1);
                return;
            }

            var rail = _app.Rail;
            var trains = _app.Trains;
            int total = trains.ViewCount;
            int g = trains.TypeCount("G");
            int d = trains.TypeCount("D");
            int c = trains.TypeCount("C");
            float currentEndX = trains.MaxAbsEndX();
            float currentMargin = RailCorridorBuilder.StubEndX - currentEndX;
            float runCenterX = TrainVisualizer.RunCenterX;
            float halfLength = TrainVisualizer.HalfLength;
            float maxEndX = TrainVisualizer.MaxEndX;
            float stubEndX = RailCorridorBuilder.StubEndX;
            float theoryMargin = stubEndX - maxEndX;

            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            string after = Sha256(scene);
            var sb = new StringBuilder();
            sb.AppendLine("J6 收尾 · 铁路端点余量口径局部复核");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine("口径0 旧 J6 快照（2026-12-09 15:20 全回归）：");
            sb.AppendLine("  当前激活车辆最小余量=424.6m（仅表示该采样时刻已生成车辆，不用于全运行范围判定）");
            sb.AppendLine();
            sb.AppendLine("口径1 当前激活车辆最小余量（本次复核快照）：");
            sb.AppendLine("  公式=StubEndX - TrainVisualizer.MaxAbsEndX()");
            sb.AppendLine("  当前激活车辆=" + total + "  辆");
            sb.AppendLine("  G/D/C 数量=" + g + "/" + d + "/" + c);
            sb.AppendLine("  MaxAbsEndX=" + currentEndX.ToString("F2") + "m");
            sb.AppendLine("  StubEndX=" + stubEndX.ToString("F1") + "m");
            sb.AppendLine("  当前激活车辆最小余量=" + currentMargin.ToString("F2") + "m");
            sb.AppendLine("  说明=仅表示采样时刻已生成车辆；不是全运行范围最小余量。");
            sb.AppendLine();
            sb.AppendLine("口径2 理论运行极限最小余量：");
            sb.AppendLine("  RunCenterX=HubLayout.TrackLength×0.62=" + runCenterX.ToString("F1") + "m");
            sb.AppendLine("  HalfLength=" + halfLength.ToString("F1") + "m");
            sb.AppendLine("  MaxEndX=RunCenterX+HalfLength=" + maxEndX.ToString("F1") + "m");
            sb.AppendLine("  StubEndX=" + stubEndX.ToString("F1") + "m");
            sb.AppendLine("  理论极限最小余量=StubEndX-MaxEndX=" + theoryMargin.ToString("F1") + "m");
            sb.AppendLine("  理论判定=" + (theoryMargin > 0f ? "通过（>0，整列不会驶出延伸轨道）" : "不通过"));
            sb.AppendLine();
            sb.AppendLine("口径3 J3 历史全计划包络对照：");
            sb.AppendLine("  最大列车端部约=620.9m");
            sb.AppendLine("  J3 最小轨道余量约=199.1m（J3 当时全计划包络实测）");
            sb.AppendLine("  199.1m / 198.0m / 424.6m 三者定义不同，不构成回退。");
            sb.AppendLine();
            sb.AppendLine("延伸轨道复核：");
            sb.AppendLine("  延伸段=" + rail.SegmentCount + "（期望60）");
            sb.AppendLine("  股道=" + rail.TrackCount + "（期望30）");
            sb.AppendLine("  每段长=" + rail.SegmentLength.ToString("F1") + "m（期望370）");
            sb.AppendLine("  X范围=" + rail.MinX.ToString("F0") + "~" + rail.MaxX.ToString("F0") + "（期望±450~±820）");
            sb.AppendLine("  站内接缝异常=" + rail.SeamErrorCount + "（期望0）");
            sb.AppendLine();
            sb.AppendLine("运行与基线：");
            sb.AppendLine("  Play Error/Exception/Assert=" + _errCount);
            sb.AppendLine("  Main.unity复核前SHA256=" + _sceneStartSha);
            sb.AppendLine("  Main.unity复核后SHA256=" + after);
            sb.AppendLine("  复核前后一致=" + (after == _sceneStartSha));
            sb.AppendLine("  Play未保存覆盖=" + (after == BaselineSha));
            if (_errCount > 0) sb.AppendLine("错误明细：\n" + _errors);

            File.WriteAllText(_railAuditPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[J6收尾] 铁路余量口径复核写入 " + _railAuditPath);
            EditorApplication.update -= UpdateCapture;
            SessionState.SetBool(RailKey, false);
            EditorApplication.Exit(0);
        }

        static string _postF6Lv = "";

        static void PostStep(double elapsed)
        {
            switch (_stage)
            {
                case 0:
                    if (elapsed < 10d) return;
                    Preflight();
                    ClickView(3);
                    Next(1);
                    break;
                case 1:
                    if (elapsed < 2.5d) return;
                    ClickView(4);
                    Next(2);
                    break;
                case 2:
                    if (elapsed < 1.8d) return;
                    CheckF5();
                    MeasureDirections();
                    ClickView(5);
                    Next(3);
                    break;
                case 3:
                    if (elapsed < 1.8d) return;
                    _postF6Lv = Levels();
                    _log.AppendLine("[恢复后F6] levels=" + _postF6Lv + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
                    ClickView(0);
                    SetExplode(0f);
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 1.5d) return;
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    SessionState.SetBool(PostKey, false);
                    string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
                    string after = Sha256(scene);
                    var sb = new StringBuilder();
                    sb.AppendLine("J6 性能测量后基线恢复只读复核");
                    sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    sb.AppendLine("Main.unity 复核前SHA256=" + _sceneStartSha);
                    sb.AppendLine("Main.unity 复核后SHA256=" + after);
                    sb.AppendLine("Play未保存覆盖=" + (after == BaselineSha));
                    sb.AppendLine("F5 投影=" + _f5Proj + " 图例=" + _f5Legend + " 三维隐藏=" + _f5ThreeDOff
                                  + " 信息层=" + _f5Info + " 侧面板可见=" + _app.Hud.SidePanelsVisible());
                    sb.AppendLine("F6 levels=" + _postF6Lv);
                    sb.AppendLine("地铁列车=" + _metroTrains + " 铁路延伸段=" + _railSegments
                                  + " 道路车辆=" + _trafficVehicles + " 流线Route=" + _routeCount
                                  + " 节点=" + _nodeTotal
                                  + " 段=" + _segmentTotal);
                    sb.AppendLine("六方向=" + _dirLabels + "/6");
                    sb.AppendLine(_log.ToString());
                    File.WriteAllText(_postPath, sb.ToString(), new UTF8Encoding(false));
                    Debug.Log("[J6] 恢复后复核写入 " + _postPath);
                    EditorApplication.Exit(0);
                    break;
            }
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errCount++;
                if (_errors.Length < 8000) _errors.AppendLine("[" + type + "] " + condition);
            }
        }

        static void UpdateCapture()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _runStart > 300d)
                {
                    _errors.AppendLine("[看门狗] 300 秒内未进入 Play，流程终止。");
                    Finish();
                }
                return;
            }
            if (_railAuditMode)
            {
                double railElapsed = EditorApplication.timeSinceStartup - _stageTime;
                try { RailAuditStep(railElapsed); }
                catch (Exception e)
                {
                    File.WriteAllText(_railAuditPath, "复核异常：" + e + "\n", new UTF8Encoding(false));
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(RailKey, false);
                    EditorApplication.Exit(1);
                }
                return;
            }
            PollVehicleDeck();
            double elapsed = EditorApplication.timeSinceStartup - _stageTime;
            try
            {
                if (_postMode) PostStep(elapsed);
                else Step(elapsed);
            }
            catch (Exception e)
            {
                _errors.AppendLine("[流程异常] " + e);
                _errCount++;
                Finish();
            }
        }

        static void PollVehicleDeck()
        {
            var at = _app == null ? null : _app.AccessTraffic;
            if (at == null || !at.Enabled) return;
            for (int lane = 6; lane <= 7; lane++)
            {
                int n = at.LaneVehicleCount(lane);
                for (int i = 0; i < n; i++)
                {
                    var c = at.VehicleWorld(lane, i);
                    bool inX = (c.x >= RoadAccessBuilder.DeckInnerX && c.x <= RoadAccessBuilder.DeckOuterX)
                               || (c.x <= -RoadAccessBuilder.DeckInnerX && c.x >= -RoadAccessBuilder.DeckOuterX);
                    if (!inX) continue;
                    if (c.z < -455f || c.z > 545f) continue;
                    float bottom = c.y - 0.70f;
                    _vehSamples++;
                    if (bottom < _vehMinBottom) _vehMinBottom = bottom;
                    if (bottom < RoadAccessBuilder.DeckTopY - 0.02f) _vehPen++;
                }
            }
        }

        static void Step(double elapsed)
        {
            switch (_stage)
            {
                case 0:
                    if (elapsed < 10d) return;
                    Preflight();
                    Next(1);
                    break;
                case 1:
                    ClickView(0);
                    Next(2);
                    break;
                case 2:
                    if (elapsed < 1.2d) return;
                    Capture("01_F1全景总览.png", true);
                    MeasureLabels("3D");
                    Next(3);
                    break;
                case 3:
                    ClickView(1);
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 1.4d) return;
                    Capture("02_F2站台层.png", true);
                    Next(5);
                    break;
                case 5:
                    ClickView(2);
                    Next(6);
                    break;
                case 6:
                    if (elapsed < 1.2d) return;
                    Capture("03_F3候车层.png", true);
                    Next(7);
                    break;
                case 7:
                    ClickView(3);
                    Next(8);
                    break;
                case 8:
                    if (elapsed < 1.2d) return;
                    Capture("04_F4到达层.png", true);
                    Next(9);
                    break;
                case 9:
                    ClickView(4);
                    Next(10);
                    break;
                case 10:
                    if (elapsed < 1.8d) return;
                    CheckF5();
                    MeasureDirections();
                    Capture("05_F5联运总图.png", true);
                    Next(11);
                    break;
                case 11:
                    ClickView(5);
                    Next(12);
                    break;
                case 12:
                    if (elapsed < 1.4d) return;
                    _f6Levels = Levels();
                    _log.AppendLine("[F6] 视角=" + _app.Hud.ViewIndex + " levels=" + _f6Levels
                                    + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
                    Capture("06_F6安检区.png", true);
                    Next(13);
                    break;
                case 13:
                    ClickView(0);
                    SetExplode(1f);
                    Next(14);
                    break;
                case 14:
                    if (elapsed < 2.4d) return;
                    Frame(new Vector3(0f, 60f, 60f), 1500f, 82f, 0f);
                    Next(15);
                    break;
                case 15:
                    if (elapsed < 1.4d) return;
                    Capture("07_四线九站与地铁列车.png", false);
                    MeasureLabels("3D");
                    Frame(new Vector3(0f, 10f, 30f), 480f, 20f, 315f);
                    Next(16);
                    break;
                case 16:
                    if (elapsed < 1.4d) return;
                    Capture("08_铁路走廊与GDC.png", false);
                    Frame(new Vector3(-450f, 45f, -250f), 500f, 40f, 45f);
                    Next(17);
                    break;
                case 17:
                    if (elapsed < 1.4d) return;
                    Capture("09_快速路与接驳车流.png", false);
                    Frame(new Vector3(0f, 100f, 80f), 1000f, 18f, 30f);
                    Next(18);
                    break;
                case 18:
                    if (elapsed < 1.4d) return;
                    Capture("10_分层展开三类流线.png", false);
                    SetExplode(0.45f);
                    Frame(new Vector3(60f, 25f, 375f), 500f, 30f, 265f);
                    Next(19);
                    break;
                case 19:
                    if (elapsed < 2.2d) return;
                    Capture("11_C道路至安检_完整不裁切.png", false);
                    SetExplode(0f);
                    ClickView(0);
                    Next(20);
                    break;
                case 20:
                    if (elapsed < 2.6d) return;
                    Capture("12_UI_1920x1080.png", true);
                    ClickView(_seq[0]);
                    Next(21);
                    break;
                default:
                    if (_stage >= 21 && _stage <= 32)
                    {
                        if (elapsed < 1.0d) return;
                        int idx = _stage - 21;
                        VerifySeqStep(_app.Hud.ViewIndex, idx);
                        if (idx < _seq.Length - 1) { ClickView(_seq[idx + 1]); Next(_stage + 1); }
                        else Next(33);
                        return;
                    }
                    if (_stage == 33)
                    {
                        ClickView(0);
                        Next(34);
                        break;
                    }
                    if (_stage == 34)
                    {
                        if (elapsed < 1.2d) return;
                        ClickView(5);
                        Next(35);
                        break;
                    }
                    if (_stage == 35)
                    {
                        if (elapsed < 1.4d) return;
                        string lv = Levels();
                        _log.AppendLine("[F6-复验] levels=" + lv + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
                        if (lv != "11111") { _errors.AppendLine("[F6-复验] levels 非 11111：" + lv); _errCount++; }
                        Next(36);
                        break;
                    }
                    if (_stage == 36)
                    {
                        ClickView(4);
                        Next(37);
                        break;
                    }
                    if (_stage == 37)
                    {
                        if (elapsed < 1.4d) return;
                        MeasureLabels("F5");
                        _abGap = TagGap("FlowLabel_A_Start", "FlowLabel_B_End");
                        MeasureRoutes();
                        Next(38);
                        break;
                    }
                    if (_stage == 38)
                    {
                        // 在 F5（投影可见）下验证人流关闭联动
                        ClickLayer(0, false);
                        Next(39);
                        break;
                    }
                    if (_stage == 39)
                    {
                        if (elapsed < 1.0d) return;
                        bool crowdOff = _app.Crowd != null && !_app.Crowd.Enabled;
                        bool flowOff = !_app.TransferFlows.ProjectionVisible && !_app.TransferFlows.ThreeDVisible;
                        _flowOffOk = crowdOff && flowOff;
                        _log.AppendLine("[人流关闭] 既有人流关闭=" + crowdOff
                                        + " 投影=" + _app.TransferFlows.ProjectionVisible
                                        + " 三维=" + _app.TransferFlows.ThreeDVisible
                                        + " 图例=" + _app.TransferFlows.LegendVisible + " 判定=" + _flowOffOk);
                        ClickLayer(0, true);
                        Next(40);
                        break;
                    }
                    if (_stage == 40)
                    {
                        if (elapsed < 1.0d) return;
                        bool crowdOn = _app.Crowd != null && _app.Crowd.Enabled;
                        bool flowOn = _app.TransferFlows.ProjectionVisible;
                        _flowOnOk = crowdOn && flowOn;
                        _log.AppendLine("[人流恢复] 既有人流恢复=" + crowdOn + " 投影=" + _app.TransferFlows.ProjectionVisible
                                        + " 三维=" + _app.TransferFlows.ThreeDVisible + " 判定=" + _flowOnOk);
                        ClickView(0);
                        SetExplode(0f);
                        Next(41);
                        break;
                    }
                    if (_stage == 41)
                    {
                        if (elapsed < 1.6d) return;
                        _collapseHidden = _app.TransferFlows != null && !_app.TransferFlows.ThreeDVisible
                                          && !_app.TransferFlows.ProjectionVisible;
                        _log.AppendLine("[收拢] explode=" + _app.Floors.CurrentExplode.ToString("F3")
                                        + " 三维=" + _app.TransferFlows.ThreeDVisible
                                        + " 投影=" + _app.TransferFlows.ProjectionVisible + " 地下隐藏=" + _collapseHidden);
                        ClickPause(true);
                        _pauseDotA = _app.TransferFlows.DotArc(0, 0);
                        _pauseMinA = (float)_app.Sim.Clock.TimeMinutes;
                        Next(42);
                        break;
                    }
                    if (_stage == 42)
                    {
                        if (elapsed < 1.0d) return;
                        float dotB = _app.TransferFlows.DotArc(0, 0);
                        double minB = _app.Sim.Clock.TimeMinutes;
                        _pauseDotDrift = Mathf.Abs(dotB - _pauseDotA);
                        _pauseMinDrift = (float)Math.Abs(minB - _pauseMinA);
                        _log.AppendLine("[暂停] 移动点位移=" + _pauseDotDrift.ToString("F4") + "m 时钟增量="
                                        + _pauseMinDrift.ToString("F4") + " 分");
                        ClickPause(false);
                        ClickSpeed(3);   // 300x
                        _rateT0 = EditorApplication.timeSinceStartup;
                        _rateM0 = _app.Sim.Clock.TimeMinutes;
                        Next(43);
                        break;
                    }
                    if (_stage == 43)
                    {
                        if (elapsed < 1.3d) return;
                        double dt = EditorApplication.timeSinceStartup - _rateT0;
                        _rate300 = (float)((_app.Sim.Clock.TimeMinutes - _rateM0) / Math.Max(dt, 0.0001));
                        ClickSpeed(2);   // 60x
                        _rateT0 = EditorApplication.timeSinceStartup;
                        _rateM0 = _app.Sim.Clock.TimeMinutes;
                        Next(44);
                        break;
                    }
                    if (_stage == 44)
                    {
                        if (elapsed < 1.3d) return;
                        double dt = EditorApplication.timeSinceStartup - _rateT0;
                        _rate60 = (float)((_app.Sim.Clock.TimeMinutes - _rateM0) / Math.Max(dt, 0.0001));
                        _log.AppendLine("[倍速] 60x=" + _rate60.ToString("F3") + " 分/秒 300x=" + _rate300.ToString("F3")
                                        + " 分/秒 比值=" + (_rate60 > 0.01f ? (_rate300 / _rate60).ToString("F2") : "n/a"));
                        Finish();
                        break;
                    }
                    break;
            }
        }

        static float _pauseDotA, _pauseMinA;
        static double _rateT0, _rateM0;

        static void Next(int stage)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
        }

        // ---------------- 预检与静态测量 ----------------
        static void Preflight()
        {
            _app = UnityEngine.Object.FindObjectOfType<Bootstrap>();
            if (_app == null) { _errors.AppendLine("[预检] 未找到 Bootstrap"); _errCount++; return; }
            _flow = _app.TransferFlows;
            _screenInfo = Screen.width + "x" + Screen.height;

            _log.AppendLine("---- J6 预检 ----");
            _log.AppendLine("屏幕=" + _screenInfo + " 仿真时钟=" + _app.Sim.Clock.TimeMinutes.ToString("F2") + " 分"
                            + " 起始倍速=" + _app.Sim.Clock.TimeScale.ToString("F1"));
            _log.AppendLine("Hud 视图=" + _app.Hud.ViewIndex + " 信息层=" + _app.Hud.InfoLayerVisible
                            + " 楼层开关=" + Levels());

            MeasureStageII();
            MeasureMetro();
            MeasureRail();
            MeasureRoad();
            MeasureRoutes();
        }

        static void MeasureStageII()
        {
            // 1. 主地板完成面与尺寸
            var floor = FindDeep(_app.Floors.transform, "A14_候车大厅地板_含扶梯开口");
            var fr = floor == null ? null : floor.GetComponent<Renderer>();
            if (fr != null)
            {
                _floorTopY = fr.bounds.max.y;
                _floorSizeX = fr.bounds.size.x;
                _floorSizeZ = fr.bounds.size.z;
            }
            _log.AppendLine("[阶段II] 主地板完成面Y=" + _floorTopY.ToString("F3") + "m 尺寸="
                            + _floorSizeX.ToString("F1") + "x" + _floorSizeZ.ToString("F1") + "m");

            // 2. 洞口：Bootstrap 场景中 ConcourseDetailBuilder 的静态表只在建模时填充，
            // 因此按真实扶梯组几何重建洞口矩形（顶平台 3.2m 宽、井道 14m），再核对地板网格。
            var rects = new List<Rect>();
            AllTransforms(_app.Floors.transform, delegate (Transform t)
            {
                if (!t.name.EndsWith("_两段折返扶梯")) return;
                Transform top = null;
                for (int i = 0; i < t.childCount; i++)
                    if (t.GetChild(i).name.EndsWith("_顶部完成面衔接平台")) { top = t.GetChild(i); break; }
                if (top == null) return;
                var tr = top.GetComponent<Renderer>();
                if (tr == null) return;
                Bounds b = tr.bounds;
                Vector3 cLocal = floor == null ? b.center : floor.InverseTransformPoint(b.center);
                Vector3 minLocal = floor == null ? b.min : floor.InverseTransformPoint(b.min);
                Vector3 maxLocal = floor == null ? b.max : floor.InverseTransformPoint(b.max);
                float cx = cLocal.x;
                float zMin, zMax;
                if (cLocal.z > 0f) { zMax = maxLocal.z; zMin = zMax - 14f; }
                else { zMin = minLocal.z; zMax = zMin + 14f; }
                rects.Add(new Rect(cx - 1.6f, zMin, 3.2f, zMax - zMin));
            });

            _openingCount = rects.Count;
            _openingOverlap = 0;
            float minW = 999f, maxW = -1f, minL = 999f, maxL = -1f;
            for (int i = 0; i < rects.Count; i++)
            {
                minW = Mathf.Min(minW, rects[i].width); maxW = Mathf.Max(maxW, rects[i].width);
                minL = Mathf.Min(minL, rects[i].height); maxL = Mathf.Max(maxL, rects[i].height);
                for (int j = i + 1; j < rects.Count; j++)
                    if (rects[i].Overlaps(rects[j])) _openingOverlap++;
            }
            _openingMinW = minW; _openingMaxW = maxW; _openingMinL = minL; _openingMaxL = maxL;

            // 洞内残留地板三角形
            _openingResidualTris = 0;
            var mf = floor == null ? null : floor.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mesh = mf.sharedMesh;
                var v = mesh.vertices; var tri = mesh.triangles;
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    Vector3 c = (v[tri[t]] + v[tri[t + 1]] + v[tri[t + 2]]) / 3f;
                    for (int k = 0; k < rects.Count; k++)
                    {
                        var r = rects[k];
                        if (c.x >= r.xMin && c.x <= r.xMax && c.z >= r.yMin && c.z <= r.yMax)
                        { _openingResidualTris++; break; }
                    }
                }
            }
            _log.AppendLine("[阶段II] 洞口=" + _openingCount + " 尺寸宽=" + _openingMinW.ToString("F2") + "~" + _openingMaxW.ToString("F2")
                            + " 长=" + _openingMinL.ToString("F2") + "~" + _openingMaxL.ToString("F2")
                            + " 重叠对=" + _openingOverlap + " 洞内残留三角形=" + _openingResidualTris);

            // 3/4. 折返扶梯组与标高
            _escGroups = 0; _escFlights = 0;
            Transform escTopT = null, escMidT = null, escBotT = null;
            AllTransforms(_app.Floors.transform, delegate (Transform t)
            {
                if (!t.name.EndsWith("_两段折返扶梯")) return;
                _escGroups++;
                escTopT = ChildEnds(t, "_顶部完成面衔接平台");
                escMidT = ChildEnds(t, "_中段平台");
                escBotT = ChildEnds(t, "_第二段_40级合并梯级");
                float ty = escTopT == null || escTopT.GetComponent<Renderer>() == null ? -1f : escTopT.GetComponent<Renderer>().bounds.max.y;
                float my = escMidT == null || escMidT.GetComponent<Renderer>() == null ? -1f : escMidT.GetComponent<Renderer>().bounds.max.y;
                float by = escBotT == null || escBotT.GetComponent<Renderer>() == null ? -1f : escBotT.GetComponent<Renderer>().bounds.min.y;
                if (ty > 0) { _escTopMin = Mathf.Min(_escTopMin, ty); _escTopMax = Mathf.Max(_escTopMax, ty); }
                if (my > 0) { _escMidMin = Mathf.Min(_escMidMin, my); _escMidMax = Mathf.Max(_escMidMax, my); }
                if (by > 0) { _escBotMin = Mathf.Min(_escBotMin, by); _escBotMax = Mathf.Max(_escBotMax, by); }
            });
            _escFlights = CountNamed("_40级合并梯级");
            _log.AppendLine("[阶段II] 折返扶梯组=" + _escGroups + " 合并梯级=" + _escFlights
                            + " 顶=" + _escTopMin.ToString("F3") + "~" + _escTopMax.ToString("F3")
                            + " 中=" + _escMidMin.ToString("F3") + "~" + _escMidMax.ToString("F3")
                            + " 底完成面=" + (_escBotMin + 0.16f).ToString("F3") + "（梯级网格最低" + _escBotMin.ToString("F3") + "+0.16）");

            _gates = CountGates();
            _platforms = CountPlatforms();
            _stationTracks = CountStationTracks();
            _yards = YardNames();
            _log.AppendLine("[阶段II] 检票单元=" + _gates + " 原站台=" + _platforms
                            + " 站内股道=" + _stationTracks + " 三车场=" + _yards);
        }

        static void MeasureMetro()
        {
            _lineCount = IntermodalLayout.Lines.Length;
            _stationCount = IntermodalLayout.Stations.Length;
            _appearances = IntermodalLayout.LineStationAppearances;

            var sb = new StringBuilder();
            var check = new StringBuilder();
            string[] expect = { "闸弄口—火车东站—彭埠", "新风—火车东站—彭埠",
                                "枸桔弄—火车东站（东广场）—元宝塘", "驿城路—火车东站（东广场）—御道" };
            for (int li = 0; li < IntermodalLayout.Lines.Length; li++)
            {
                var line = IntermodalLayout.Lines[li];
                var list = new List<IntermodalLayout.MetroStationDef>();
                for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
                    if (Array.IndexOf(IntermodalLayout.Stations[i].Lines, line.Key) >= 0)
                        list.Add(IntermodalLayout.Stations[i]);
                list.Sort(delegate (IntermodalLayout.MetroStationDef a, IntermodalLayout.MetroStationDef b)
                {
                    // 1/4 号线沿南北（z）布设；6/19 号线沿东西（x）布设。
                    return IsNorthSouth(line.Key)
                        ? a.Center.y.CompareTo(b.Center.y)
                        : a.Center.x.CompareTo(b.Center.x);
                });
                string seq = "";
                for (int i = 0; i < list.Count; i++) seq += (i == 0 ? "" : "—") + list[i].Name;
                sb.Append(line.Name + "：" + seq + "；");
                check.Append((seq == expect[li] ? "OK " : "NG ") + line.Name + "=" + seq + "；");
            }
            _lineSequences = sb.ToString().TrimEnd('；');
            _stationSeqCheck = check.ToString().TrimEnd('；');
            _log.AppendLine("[J1/J2] 线路=" + _lineCount + " 唯一节点=" + _stationCount + " 站点出现次数=" + _appearances);
            _log.AppendLine("[J1/J2] 站名次序=" + _lineSequences);
            _log.AppendLine("[J1/J2] 次序核对=" + _stationSeqCheck);

            var metro = _app.Metro;
            _metroPlatforms = metro == null ? -1 : metro.PlatformCount;
            _metroHalls = metro == null ? -1 : metro.HallCount;
            _metroTransfer = metro == null ? -1 : metro.TransferCount;
            _metroTracks = metro == null || metro.Tracks == null ? -1 : metro.Tracks.Count;
            _metroTrains = _app.MetroTrains == null ? -1 : _app.MetroTrains.TrainCount;

            IntermodalLayout.MetroStationDef he = null, es = null;
            for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
            {
                if (IntermodalLayout.Stations[i].Key == "HangzhouEast") he = IntermodalLayout.Stations[i];
                if (IntermodalLayout.Stations[i].Key == "EastSquare") es = IntermodalLayout.Stations[i];
            }
            _twoStationGap = he == null || es == null ? -1f : Vector2.Distance(he.Center, es.Center);
            _log.AppendLine("[J1/J2] 地铁实体：站台=" + _metroPlatforms + " 站厅=" + _metroHalls
                            + " 换乘通道=" + _metroTransfer + " 轨道折线=" + _metroTracks + " 列车=" + _metroTrains
                            + "；两组车站节点间距=" + _twoStationGap.ToString("F1") + "m（独立两站）");
        }

        static bool IsNorthSouth(string key)
        {
            return key == "L1" || key == "L4";
        }

        static void MeasureRail()
        {
            var rail = _app.Rail;
            _railSegments = rail == null ? -1 : rail.SegmentCount;
            _railTracks = rail == null ? -1 : rail.TrackCount;
            _railSegLen = rail == null ? -1f : rail.SegmentLength;
            _railMinX = rail == null ? 0f : rail.MinX;
            _railMaxX = rail == null ? 0f : rail.MaxX;
            _railSeamErr = rail == null ? -1 : rail.SeamErrorCount;
            _railActiveVehicles = _app.Trains == null ? -1 : _app.Trains.ViewCount;
            _railG = _app.Trains == null ? -1 : _app.Trains.TypeCount("G");
            _railD = _app.Trains == null ? -1 : _app.Trains.TypeCount("D");
            _railC = _app.Trains == null ? -1 : _app.Trains.TypeCount("C");
            _railMargin = _app.Trains == null ? -1f : (RailCorridorBuilder.StubEndX - _app.Trains.MaxAbsEndX());
            _railMaxEndX = TrainVisualizer.MaxEndX;
            _railTheoryMargin = RailCorridorBuilder.StubEndX - TrainVisualizer.MaxEndX;
            _log.AppendLine("[J3] 延伸段=" + _railSegments + " 股道=" + _railTracks + " 每段长=" + _railSegLen.ToString("F1")
                            + "m X=" + _railMinX.ToString("F0") + "~" + _railMaxX.ToString("F0")
                            + " 接缝异常=" + _railSeamErr);
            _log.AppendLine("[J3] 当前激活车辆=" + _railActiveVehicles + " G/D/C=" + _railG + "/" + _railD + "/" + _railC
                            + " MaxAbsEndX=" + (_app.Trains == null ? -1f : _app.Trains.MaxAbsEndX()).ToString("F2")
                            + "m 当前激活车辆最小余量=" + _railMargin.ToString("F2") + "m（快照，仅表示采样时刻已生成车辆）");
            _log.AppendLine("[J3] 理论运行极限：RunCenterX=" + TrainVisualizer.RunCenterX.ToString("F1")
                            + "m HalfLength=" + TrainVisualizer.HalfLength.ToString("F1")
                            + "m MaxEndX=" + _railMaxEndX.ToString("F1")
                            + "m StubEndX=" + RailCorridorBuilder.StubEndX.ToString("F1")
                            + "m 理论极限最小余量=" + _railTheoryMargin.ToString("F1") + "m 理论判定="
                            + (_railTheoryMargin > 0f ? "通过" : "不通过"));
            _log.AppendLine("[J3] J3历史全计划包络：最大列车端部约620.9m，最小轨道余量约199.1m（定义不同，不构成回退）");

            // MockDataSource 时刻表（反射，只读）
            string src = _app.Sim.Source == null ? "" : _app.Sim.Source.GetType().Name;
            var sf = _app.Sim.Source == null ? null : _app.Sim.Source.GetType().GetField("_schedule", BindingFlags.Instance | BindingFlags.NonPublic);
            var list = sf == null ? null : sf.GetValue(_app.Sim.Source) as IList;
            _mockTotal = list == null ? -1 : list.Count;
            _mockG = _mockD = _mockC = 0;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    if (e == null) continue;
                    var ef = e.GetType().GetField("State");
                    var st = ef == null ? null : ef.GetValue(e) as TrainState;
                    if (st == null) continue;
                    if (st.trainType == "G") _mockG++;
                    else if (st.trainType == "D") _mockD++;
                    else if (st.trainType == "C") _mockC++;
                }
            }
            _log.AppendLine("[J3] MockDataSource=" + src + " 列次=" + _mockTotal + " G/D/C=" + _mockG + "/" + _mockD + "/" + _mockC);

            _log.AppendLine("[J3] G/D/C车辆数(07:30实时)=" + (_app.Trains == null ? "n/a" :
                (_app.Trains.TypeCount("G") + "/" + _app.Trains.TypeCount("D") + "/" + _app.Trains.TypeCount("C")))
                + " 腰带色=" + TrainVisualizer.BeltColor("G") + "/" + TrainVisualizer.BeltColor("D") + "/" + TrainVisualizer.BeltColor("C")
                + " 文字=" + TrainVisualizer.TypeLabel("G") + "|" + TrainVisualizer.TypeLabel("D") + "|" + TrainVisualizer.TypeLabel("C"));
        }

        static void MeasureDirections()
        {
            string[] dirs = { "上海", "南京", "合肥", "宁波", "长沙", "黄山" };
            _dirLabels = 0;
            var detail = new StringBuilder();
            var tms = UnityEngine.Object.FindObjectsOfType<TextMesh>(true);
            for (int d = 0; d < dirs.Length; d++)
            {
                bool found = false;
                for (int i = 0; i < tms.Length; i++)
                {
                    if (tms[i] == null || !tms[i].gameObject.activeInHierarchy) continue;
                    if ((tms[i].text ?? "").Contains(dirs[d])) { found = true; break; }
                }
                if (found) _dirLabels++;
                detail.Append(dirs[d] + "=" + found + " ");
            }
            _dirDetail = detail.ToString().Trim();
            _log.AppendLine("[J3] 六方向标签=" + _dirLabels + "/6 " + _dirDetail);
        }

        static void MeasureRoad()
        {
            var acc = _app.Access;
            if (acc == null) { _log.AppendLine("[J4] Access 为空"); return; }
            _expressways = acc.ExpresswayCount;
            _corners = acc.CornerNodeCount;
            _transitions = acc.TransitionCount;
            _piers = acc.PierCount;
            _piersSkipped = acc.PierSkipped;
            _blockParts = acc.BlockPartCount;
            _transitionY = acc.TransitionStartY;
            if (acc.C1 != null) { _c1Len = acc.C1.Length; _c1Slope = acc.C1.MaxSlope; }
            if (acc.C2 != null) { _c2Len = acc.C2.Length; _c2Slope = acc.C2.MaxSlope; }

            var deck = FindDeep(acc.Root, "RoadAccess_桥面");
            var dr = deck == null ? null : deck.GetComponent<Renderer>();
            if (dr != null) { _deckTop = dr.bounds.max.y; _deckMin = dr.bounds.min.y; }

            var ds = FindDeep(_app.Floors.transform, "德胜快速路");
            var dsr = ds == null ? null : ds.GetComponent<Renderer>();
            _deshengTop = dsr == null ? -1f : dsr.bounds.max.y;
            _deshengGap = _deshengTop < 0f ? -1f : Mathf.Abs(_transitionY - _deshengTop);

            int i1, p1, i2, p2; float m1, m2;
            _c1Samples = ScanPath(acc.C1, true, out i1, out p1, out m1);
            _c2Samples = ScanPath(acc.C2, false, out i2, out p2, out m2);
            _rampInside = i1 + i2;
            _rampPen = p1 + p2;
            _rampMinY = Mathf.Min(m1, m2);

            var at = _app.AccessTraffic;
            _trafficLanes = at == null ? -1 : at.LaneCount;
            _trafficVehicles = at == null ? -1 : at.VehicleTotal;
            _trafficGroundErr = at == null ? -1f : at.MaxGroundError;

            _log.AppendLine("[J4] 快速路=" + _expressways + " 既有德胜=" + acc.ExistingExpresswayCount
                            + " 四角=" + _corners + " 过渡段=" + _transitions);
            _log.AppendLine("[J4] C1 长=" + _c1Len.ToString("F2") + "m 坡=" + (_c1Slope * 100f).ToString("F3")
                            + "% C2 长=" + _c2Len.ToString("F2") + "m 坡=" + (_c2Slope * 100f).ToString("F3") + "%");
            _log.AppendLine("[J4] 桥墩=" + _piers + " 跳过=" + _piersSkipped + " 楼块部件=" + _blockParts
                            + " 桥面顶=" + _deckTop.ToString("F3") + " 底=" + _deckMin.ToString("F3"));
            _log.AppendLine("[J4] 德胜过渡起点顶面=" + _transitionY.ToString("F3") + " 路面实测=" + _deshengTop.ToString("F3")
                            + " 接缝高差=" + _deshengGap.ToString("F4") + "m");
            _log.AppendLine("[J4] 坡道采样 C1=" + _c1Samples + " C2=" + _c2Samples + " 桥内=" + _rampInside
                            + " 坡道穿插=" + _rampPen + " 桥内最低Y=" + _rampMinY.ToString("F3"));
            _log.AppendLine("[J4] 车流 车道=" + _trafficLanes + " 车辆=" + _trafficVehicles
                            + " 贴地误差=" + _trafficGroundErr.ToString("F4"));
        }

        static int ScanPath(RoadAccessBuilder.PathInfo p, bool isC1, out int inside, out int pen, out float minY)
        {
            inside = 0; pen = 0; minY = 999f;
            if (p == null || p.Points == null || p.Points.Length < 2) return 0;
            const float step = 0.5f;
            int n = 0;
            for (int i = 1; i < p.Points.Length; i++)
            {
                Vector3 a = p.Points[i - 1], b = p.Points[i];
                float len = Vector3.Distance(a, b);
                int k = Mathf.Max(1, Mathf.CeilToInt(len / step));
                for (int j = 0; j <= k; j++)
                {
                    Vector3 q = Vector3.Lerp(a, b, (float)j / k);
                    n++;
                    bool inX = isC1
                        ? (q.x >= RoadAccessBuilder.DeckInnerX && q.x <= RoadAccessBuilder.DeckOuterX)
                        : (q.x <= -RoadAccessBuilder.DeckInnerX && q.x >= -RoadAccessBuilder.DeckOuterX);
                    bool inZ = q.z >= -455f && q.z <= 545f;
                    if (inX && inZ)
                    {
                        inside++;
                        minY = Mathf.Min(minY, q.y);
                        if (q.y < RoadAccessBuilder.DeckTopY - 0.02f) pen++;
                    }
                }
            }
            return n;
        }

        static void MeasureRoutes()
        {
            if (_flow == null) return;
            var r = _flow.Result;
            _routeCount = r.RouteCount;
            _nodeTotal = r.NodeTotal;
            _segmentTotal = r.SegmentTotal;
            _hSeg = r.HorizontalSegments;
            _vLink = r.VerticalLinks;
            _arrows = r.ArrowTotal;
            _dots = r.Dots;
            _lenA = r.LengthA; _lenB = r.LengthB; _lenC = r.LengthC;
            _projA = r.ProjectionPointsA; _projB = r.ProjectionPointsB; _projC = r.ProjectionPointsC;
            _broken = r.BrokenSegments;
            _sameDef = r.SameDefinition;

            float max = 0f; int n = 0;
            for (int ri = 0; ri < TransferFlowVisualizer.Routes.Length; ri++)
            {
                var route = TransferFlowVisualizer.Routes[ri];
                for (int i = 0; i < route.Nodes.Length; i++)
                {
                    var nd = route.Nodes[i];
                    float expect = nd.Base.y + HubLayout.FloorExplodeOffset(nd.Level) * _app.Floors.CurrentExplode;
                    Vector3 got = _flow.NodeWorld(ri, i);
                    max = Mathf.Max(max, Mathf.Abs(got.y - expect));
                    n++;
                }
            }
            _nodeOffsetErr = max; _nodeChecked = n;

            _log.AppendLine("[J5] Route=" + _routeCount + " 节点=" + _nodeTotal + " 段=" + _segmentTotal
                            + "(同层" + _hSeg + "+跨层" + _vLink + ") 箭头=" + _arrows + " 移动点=" + _dots
                            + " 断点=" + _broken);
            _log.AppendLine("[J5] 长度 A/B/C=" + _lenA.ToString("F2") + "/" + _lenB.ToString("F2") + "/" + _lenC.ToString("F2")
                            + "m 投影点=" + _projA + "/" + _projB + "/" + _projC + " 同源=" + _sameDef);
            _log.AppendLine("[J5] 节点楼层偏移 误差=" + _nodeOffsetErr.ToString("F4") + "m 检查=" + _nodeChecked
                            + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
        }

        static void CheckF5()
        {
            _f5Proj = _flow.ProjectionVisible;
            _f5Legend = _flow.LegendVisible;
            _f5ThreeDOff = !_flow.ThreeDVisible;
            _f5Info = _app.Hud.InfoLayerVisible;
            _log.AppendLine("[F5] 投影=" + _f5Proj + " 图例=" + _f5Legend + " 三维隐藏=" + _f5ThreeDOff
                            + " 信息层=" + _f5Info + " 侧面板可见=" + _app.Hud.SidePanelsVisible()
                            + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
        }

        static void MeasureLabels(string tag)
        {
            var all = UnityEngine.Object.FindObjectsOfType<TextMesh>(true);
            int transfer = 0, sp = 0, ss = 0;
            var sb = new StringBuilder();
            for (int i = 0; i < all.Length; i++)
            {
                var tm = all[i];
                if (tm == null || !tm.gameObject.activeInHierarchy) continue;
                string s = tm.text ?? "";
                if (s.Contains("出站换乘")) { transfer++; sb.Append("{" + s + "@" + Pos(tm.transform.position) + "} "); }
                if (s.Contains("同台换乘")) sp++;
                if (s.Contains("同站")) ss++;
            }
            if (tag == "F5") { _transferF5 = transfer; _transferTextF5 = sb.ToString().Trim(); }
            else { _transfer3D = transfer; _transferText3D = sb.ToString().Trim(); }
            _samePlat = sp; _sameStat = ss;
            _log.AppendLine("[" + tag + "] 出站换乘活动TextMesh=" + transfer + " " + sb.ToString().Trim()
                            + " 同台换乘=" + sp + " 同站=" + ss);
        }

        static float TagGap(string a, string b)
        {
            var root = _app == null ? null : _app.transform.Find("TransferFlow3D");
            if (root == null) return -1f;
            var ta = FindDeep(root, a); var tb = FindDeep(root, b);
            if (ta == null || tb == null) return -1f;
            return Vector3.Distance(ta.position, tb.position);
        }

        static string Pos(Vector3 p)
        {
            return "(" + p.x.ToString("F1") + "," + p.y.ToString("F1") + "," + p.z.ToString("F1") + ")";
        }

        // ---------------- HUD 驱动 ----------------
        static Transform Hud5 { get { return _app.Hud.transform.Find("HUD"); } }

        static void ClickView(int index)
        {
            var btn = FindDeep(Hud5, "View" + index);
            if (btn == null) { _log.AppendLine("按钮缺失 View" + index); return; }
            var b = btn.GetComponent<Button>();
            if (b != null) b.onClick.Invoke();
        }

        static void ClickLayer(int index, bool on)
        {
            var t = FindDeep(Hud5, "Layer" + index);
            if (t == null) { _log.AppendLine("开关缺失 Layer" + index); return; }
            var tg = t.GetComponent<Toggle>();
            if (tg != null) tg.isOn = on;
        }

        static void ClickPause(bool pause)
        {
            if (_app.Sim.Clock.Paused != pause) _app.Sim.TogglePause();
        }

        static void ClickSpeed(int index)
        {
            string[] names = { "1x", "10x", "60x", "300x" };
            var btn = FindDeep(Hud5, "Speed" + names[Mathf.Clamp(index, 0, 3)]);
            if (btn == null) return;
            var b = btn.GetComponent<Button>();
            if (b != null) b.onClick.Invoke();
        }

        static void SetExplode(float v)
        {
            var t = FindDeep(Hud5, "Explode");
            if (t == null) return;
            var s = t.GetComponent<Slider>();
            if (s != null) s.value = v;
        }

        static void VerifySeqStep(int v, int idx)
        {
            _seqSteps++;
            bool proj = _flow.ProjectionVisible;
            bool info = _app.Hud.InfoLayerVisible;
            int panels = _app.Hud.SidePanelsVisible();
            int mismatch = _app.Hud.SidePanelMismatch();
            string line = "[序列] 第" + _seqSteps + "步 → View" + v + "(" + ViewName(v) + ")"
                          + " 投影=" + proj + " 信息层=" + info + " 侧面板=" + panels
                          + " 不符=" + mismatch + " 三维=" + _flow.ThreeDVisible
                          + " explode=" + _app.Floors.CurrentExplode.ToString("F3") + " levels=" + Levels();
            _uiSeqLog += line + "\n";
            _log.AppendLine(line);
            if (v == 4)
            {
                if (!proj || !info || panels != 0) _seqViolation++;
            }
            else
            {
                if (proj || info || mismatch != 0) _seqViolation++;
            }
        }

        static string ViewName(int v)
        {
            string[] n = { "F1全景", "F2站台层", "F3候车层", "F4到达层", "F5枢纽联运", "F6安检区" };
            return v >= 0 && v < n.Length ? n[v] : "?";
        }

        static void Frame(Vector3 target, float dist, float pitch, float yaw)
        {
            _app.Rig.SetHome(target, dist, pitch, yaw, true);
        }

        static string Levels()
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null || f.LevelVisible == null) return "n/a";
            var sb = new StringBuilder();
            for (int i = 0; i < f.LevelVisible.Length; i++) sb.Append(f.LevelVisible[i] ? '1' : '0');
            return sb.ToString();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        static Transform ChildEnds(Transform root, string suffix)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
                if (root.GetChild(i).name.EndsWith(suffix)) return root.GetChild(i);
            return null;
        }

        static void AllTransforms(Transform root, Action<Transform> act)
        {
            if (root == null) return;
            act(root);
            for (int i = 0; i < root.childCount; i++) AllTransforms(root.GetChild(i), act);
        }

        static int CountNamed(string suffix)
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null) return -1;
            var all = f.transform.GetComponentsInChildren<Transform>(true);
            int n = 0;
            for (int i = 0; i < all.Length; i++) if (all[i].name.EndsWith(suffix)) n++;
            return n;
        }

        static int CountPlatforms()
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null) return -1;
            var root = f.GetRoot(0);
            int n = 0;
            for (int p = 1; p <= HubLayout.PlatformCount; p++)
                if (FindDeep(root, p + "站台") != null) n++;
            return n;
        }

        static int CountStationTracks()
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null) return -1;
            var root = f.GetRoot(0);
            int n = 0;
            for (int t = 1; t <= HubLayout.TrackCount; t++)
                if (FindDeep(root, "Ballast_" + t) != null) n++;
            return n;
        }

        static int CountGates()
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null) return -1;
            var all = f.transform.GetComponentsInChildren<Transform>(true);
            int n = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i].name.EndsWith("检票口_A03_A04_A05")) n++;
            return n;
        }

        static string YardNames()
        {
            return HubLayout.YardName(1) + "/" + HubLayout.YardName(8) + "/" + HubLayout.YardName(14);
        }

        // ---------------- 抓图 ----------------
        static readonly List<Transform> _layerT = new List<Transform>();
        static readonly List<int> _layerV = new List<int>();

        static void PushUiLayer(Transform root)
        {
            _layerT.Clear(); _layerV.Clear();
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                _layerT.Add(all[i]);
                _layerV.Add(all[i].gameObject.layer);
                all[i].gameObject.layer = 5;
            }
        }

        static void PopUiLayer()
        {
            for (int i = 0; i < _layerT.Count; i++)
                if (_layerT[i] != null) _layerT[i].gameObject.layer = _layerV[i];
        }

        static void Capture(string filename, bool withHud)
        {
            const int W = 1920, H = 1080, SS = 2;
            int sw = W * SS, sh = H * SS;
            var cam = Camera.main;
            if (cam == null) { _log.AppendLine("截图失败：缺少主相机 " + filename); return; }

            GameObject hudGo = null; Canvas canvas = null;
            if (withHud)
            {
                var hud = _app.Hud;
                hudGo = hud.transform.Find("HUD") == null ? null : hud.transform.Find("HUD").gameObject;
                canvas = hudGo == null ? null : hudGo.GetComponent<Canvas>();
                if (canvas == null) { _log.AppendLine("截图失败：HUD Canvas 缺失 " + filename); return; }
            }

            var rt = new RenderTexture(sw, sh, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            rt.Create();

            GameObject uiGo = null; Camera uiCam = null;
            if (withHud)
            {
                uiGo = new GameObject("J6_CaptureUICam");
                uiCam = uiGo.AddComponent<Camera>();
                uiCam.clearFlags = CameraClearFlags.Depth;
                uiCam.cullingMask = 1 << 5;
                uiCam.orthographic = true;
                uiCam.orthographicSize = sh * 0.5f;
                uiCam.nearClipPlane = 0.1f;
                uiCam.farClipPlane = 1000f;
                uiCam.depth = cam.depth + 1;
                uiCam.targetTexture = rt;
                uiCam.transform.position = Vector3.zero;
                uiCam.transform.rotation = Quaternion.identity;
                uiCam.allowHDR = false;
                uiCam.allowMSAA = false;
            }

            RenderMode prevMode = canvas != null ? canvas.renderMode : RenderMode.ScreenSpaceOverlay;
            Camera prevWorldCam = canvas != null ? canvas.worldCamera : null;
            float prevPlane = canvas != null ? canvas.planeDistance : 0f;
            RenderTexture prevTarget = cam.targetTexture;
            int prevMask = cam.cullingMask;

            try
            {
                if (withHud)
                {
                    PushUiLayer(hudGo.transform);
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = uiCam;
                    canvas.planeDistance = 10f;
                    cam.cullingMask = prevMask & ~(1 << 5);
                }
                cam.targetTexture = rt;
                if (withHud) Canvas.ForceUpdateCanvases();
                cam.Render();
                if (withHud) uiCam.Render();

                var prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(sw, sh, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, sw, sh), 0, 0);
                tex.Apply();

                var small = new Texture2D(W, H, TextureFormat.RGB24, false);
                var rtSmall = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                rtSmall.filterMode = FilterMode.Bilinear;
                Graphics.Blit(tex, rtSmall);
                RenderTexture.active = rtSmall;
                small.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                small.Apply();

                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rtSmall);

                File.WriteAllBytes(Path.Combine(OutDir, filename), small.EncodeToPNG());
                _shotCount++;
                _log.AppendLine("截图 " + filename + " 输出=" + W + "x" + H + " 渲染=" + sw + "x" + sh
                                + " 2:1等比降采样 HUD=" + (withHud ? "有" : "无（仅3D相机）"));

                UnityEngine.Object.Destroy(small);
                UnityEngine.Object.Destroy(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.cullingMask = prevMask;
                if (withHud)
                {
                    canvas.renderMode = prevMode;
                    canvas.worldCamera = prevWorldCam;
                    canvas.planeDistance = prevPlane;
                    PopUiLayer();
                }
                if (uiGo != null) UnityEngine.Object.Destroy(uiGo);
                rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
        }

        // ---------------- 收尾 ----------------
        static void Finish()
        {
            EditorApplication.update -= UpdateCapture;
            SessionState.SetBool(ActiveKey, false);

            if (_app == null || _flow == null)
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllText(ValidationPath,
                    "J6 失败：未找到 Bootstrap / TransferFlowVisualizer\n" + _errors,
                    new UTF8Encoding(false));
                EditorApplication.Exit(1);
                return;
            }

            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneEndSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneEndSize = fi.Length;
            _sceneEndTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

            bool stage2Ok = Mathf.Abs(_floorTopY - 18.30f) < 0.02f
                            && Mathf.Abs(_floorSizeX - 448f) < 1f && Mathf.Abs(_floorSizeZ - 232f) < 1f
                            && _openingCount == 16 && _openingOverlap == 0 && _openingResidualTris == 0
                            && Mathf.Abs(_openingMinW - 3.2f) < 0.05f && Mathf.Abs(_openingMaxW - 3.2f) < 0.05f
                            && Mathf.Abs(_openingMinL - 14f) < 0.1f && Mathf.Abs(_openingMaxL - 14f) < 0.1f
                            && _escGroups == 16 && _escFlights == 32
                            && Mathf.Abs(_escTopMin - 18.30f) < 0.03f && Mathf.Abs(_escTopMax - 18.30f) < 0.03f
                            && Mathf.Abs(_escMidMin - 9.775f) < 0.03f && Mathf.Abs(_escMidMax - 9.775f) < 0.03f
                            && (Mathf.Abs(_escBotMin - 1.25f) < 0.03f || Mathf.Abs(_escBotMin + 0.16f - 1.25f) < 0.03f)
                            && (Mathf.Abs(_escBotMax - 1.25f) < 0.03f || Mathf.Abs(_escBotMax + 0.16f - 1.25f) < 0.03f)
                            && _gates == 56 && _platforms == 15 && _stationTracks == 30
                            && _yards == "宁杭甬场/沪杭长场/普速场";
            bool metroOk = _lineCount == 4 && _stationCount == 9 && _appearances == 12
                           && _stationSeqCheck.IndexOf("NG") < 0
                           && _metroPlatforms == 11 && _metroHalls == 2 && _metroTransfer == 1
                           && _metroTracks == 8 && _metroTrains == 8 && _twoStationGap > 100f;
            bool railOk = _railSegments == 60 && _railTracks == 30 && Mathf.Abs(_railSegLen - 370f) < 0.01f
                          && Mathf.Abs(_railMinX + 820f) < 0.1f && Mathf.Abs(_railMaxX - 820f) < 0.1f
                          && _railSeamErr == 0 && _railTheoryMargin > 0f;
            bool mockOk = _mockTotal == 300 && _mockG == 210 && _mockD == 60 && _mockC == 30;
            bool dirOk = _dirLabels == 6;
            bool roadOk = _expressways == 3 && _corners == 4 && _transitions == 2
                          && Mathf.Abs(_c1Len - 623.26f) < 0.05f && Mathf.Abs(_c2Len - 623.26f) < 0.05f
                          && Mathf.Abs(_c1Slope - 0.04726f) < 0.0002f && Mathf.Abs(_c2Slope - 0.04726f) < 0.0002f
                          && _piers == 31 && _piersSkipped == 4 && _blockParts == 82;
            bool penOk = _rampPen == 0 && _vehPen == 0 && _c1Samples > 0 && _vehSamples > 0;
            bool seamOk = Mathf.Abs(_transitionY - 9.125f) < 0.01f && _deshengGap >= 0f && _deshengGap <= 0.0011f;
            bool trafficOk = _trafficLanes == 8 && _trafficVehicles == 70 && _trafficGroundErr <= 0.02f;
            bool routeOk = _routeCount == 3 && _nodeTotal == 25 && _segmentTotal == 22 && _hSeg == 13 && _vLink == 9
                           && _arrows == 50 && _dots == 24 && _broken == 0
                           && Mathf.Abs(_lenA - 537.84f) < 0.02f && Mathf.Abs(_lenB - 687.14f) < 0.02f
                           && Mathf.Abs(_lenC - 895.30f) < 0.02f
                           && _projA == 4 && _projB == 6 && _projC == 6 && _sameDef;
            bool offsetOk = _nodeOffsetErr >= 0f && _nodeOffsetErr <= 0.002f && _nodeChecked == 25;
            bool labelOk = _transfer3D == 1 && _transferF5 == 1 && _samePlat >= 1 && _sameStat >= 2 && _abGap >= 12f;
            bool toggleOk = _flowOffOk && _flowOnOk;
            bool pauseOk = _pauseDotDrift >= 0f && _pauseDotDrift <= 0.001f && _pauseMinDrift <= 0.001f;
            bool speedOk = _rate60 > 0.5f && _rate300 > 2f && Mathf.Abs(_rate300 / Mathf.Max(_rate60, 0.0001f) - 5f) < 0.4f;
            bool uiOk = _seqViolation == 0 && _f6Levels == "11111";
            bool gdcOk = !string.IsNullOrEmpty(TrainVisualizer.TypeLabel("G"))
                         && !string.IsNullOrEmpty(TrainVisualizer.TypeLabel("D"))
                         && !string.IsNullOrEmpty(TrainVisualizer.TypeLabel("C"))
                         && TrainVisualizer.BeltColor("G") != TrainVisualizer.BeltColor("D");
            bool collapseOk = _collapseHidden;
            if (string.IsNullOrEmpty(_sceneStartSha))
            {
                _sceneStartSha = SessionState.GetString("HubTwin.J6.StartSha", "");
                long.TryParse(SessionState.GetString("HubTwin.J6.StartSize", "0"), out _sceneStartSize);
                _sceneStartTime = SessionState.GetString("HubTwin.J6.StartTime", "");
            }
            bool hashOk = _sceneEndSha == _sceneStartSha && _sceneEndSha == BaselineSha;

            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J6（全量回归、性能复测前）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("截图目录=" + OutDir);
            sb.AppendLine("说明=本批只做回归测量与证据补齐，不修改任何正式运行时代码、模型、材质、路线、车辆、调度、UI 或性能参数。");
            sb.AppendLine();
            sb.AppendLine("---- 一、启动 / 结束场景指纹 ----");
            sb.AppendLine("Main.unity 启动：大小=" + _sceneStartSize + " B 修改=" + _sceneStartTime + " SHA256=" + _sceneStartSha);
            sb.AppendLine("Main.unity 结束：大小=" + _sceneEndSize + " B 修改=" + _sceneEndTime + " SHA256=" + _sceneEndSha);
            sb.AppendLine("Play未保存覆盖=" + (hashOk ? "是" : "否") + "（期望是）");
            sb.AppendLine();
            sb.AppendLine("---- 二、阶段 II ----");
            sb.AppendLine("主地板完成面Y=" + _floorTopY.ToString("F3") + "m（期望18.30）尺寸=" + _floorSizeX.ToString("F1")
                          + "x" + _floorSizeZ.ToString("F1") + "m（期望448x232）");
            sb.AppendLine("真实地板洞口=" + _openingCount + "（期望16） 尺寸宽=" + _openingMinW.ToString("F2") + "~" + _openingMaxW.ToString("F2")
                          + " 长=" + _openingMinL.ToString("F2") + "~" + _openingMaxL.ToString("F2")
                          + " 重叠对数=" + _openingOverlap + " 洞内残留地板三角形=" + _openingResidualTris);
            sb.AppendLine("折返扶梯组=" + _escGroups + "（期望16） 合并梯级Mesh=" + _escFlights + "（期望32）");
            sb.AppendLine("扶梯标高 顶=" + _escTopMin.ToString("F3") + "~" + _escTopMax.ToString("F3")
                          + " 中=" + _escMidMin.ToString("F3") + "~" + _escMidMax.ToString("F3")
                          + " 底完成面=" + (_escBotMin + 0.16f).ToString("F3") + "~" + (_escBotMax + 0.16f).ToString("F3")
                          + "（梯级网格最低" + _escBotMin.ToString("F3") + "+0.16；期望18.30/9.775/1.25）");
            sb.AppendLine("检票单元=" + _gates + " 原站台=" + _platforms + " 站内股道=" + _stationTracks + " 三车场=" + _yards);
            sb.AppendLine("阶段II判定=" + (stage2Ok ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 三、J1/J2 地铁 ----");
            sb.AppendLine("线路数=" + _lineCount + " 唯一节点=" + _stationCount + " 站点出现次数=" + _appearances);
            sb.AppendLine("站名次序=" + _lineSequences);
            sb.AppendLine("次序逐字核对=" + _stationSeqCheck);
            sb.AppendLine("地铁实体：站台=" + _metroPlatforms + " 站厅=" + _metroHalls + " 换乘通道=" + _metroTransfer
                          + " 轨道折线=" + _metroTracks + " 双向列车=" + _metroTrains);
            sb.AppendLine("1/4号线火车东站 与 6/19号线火车东站（东广场）节点间距=" + _twoStationGap.ToString("F1") + "m（两个独立车站）");
            sb.AppendLine("出站换乘活动TextMesh：三维展开态=" + _transfer3D + " { " + _transferText3D + " } ；F5=" + _transferF5
                          + " { " + _transferTextF5 + " }");
            sb.AppendLine("同台换乘=" + _samePlat + " 同站=" + _sameStat + "（口径未回退）");
            sb.AppendLine("地铁判定=" + (metroOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 四、J3 铁路 ----");
            sb.AppendLine("延伸轨道段=" + _railSegments + "（期望60=30股道x双侧） 股道=" + _railTracks + " 每段=" + _railSegLen.ToString("F1")
                          + "m（期望370） X=" + _railMinX.ToString("F0") + "~" + _railMaxX.ToString("F0") + "（期望±450~±820）");
            sb.AppendLine("站内接缝异常=" + _railSeamErr + "（期望0）");
            sb.AppendLine("当前激活车辆=" + _railActiveVehicles + " G/D/C=" + _railG + "/" + _railD + "/" + _railC
                          + " MaxAbsEndX=" + (_app.Trains == null ? -1f : _app.Trains.MaxAbsEndX()).ToString("F2")
                          + "m 当前激活车辆最小余量=" + _railMargin.ToString("F2")
                          + "m（快照，仅表示采样时刻已生成车辆，不用于全运行范围判定）");
            sb.AppendLine("理论运行极限：RunCenterX=" + TrainVisualizer.RunCenterX.ToString("F1")
                          + "m HalfLength=" + TrainVisualizer.HalfLength.ToString("F1")
                          + "m MaxEndX=" + _railMaxEndX.ToString("F1")
                          + "m StubEndX=" + RailCorridorBuilder.StubEndX.ToString("F1")
                          + "m 理论极限最小余量=" + _railTheoryMargin.ToString("F1")
                          + "m 理论判定=" + (_railTheoryMargin > 0f ? "通过（>0，整列不会驶出延伸轨道）" : "不通过"));
            sb.AppendLine("J3历史全计划包络：最大列车端部约620.9m，最小轨道余量约199.1m（与198.0m/当前激活快照定义不同，不构成回退）");
            sb.AppendLine("MockDataSource=" + (_app.Sim.Source == null ? "n/a" : _app.Sim.Source.GetType().Name)
                          + " 列次=" + _mockTotal + "（期望300） G/D/C=" + _mockG + "/" + _mockD + "/" + _mockC
                          + "（期望210/60/30）");
            sb.AppendLine("六方向标签=" + _dirLabels + "/6 " + _dirDetail);
            sb.AppendLine("G/D/C实时车辆(07:30)=" + _app.Trains.TypeCount("G") + "/" + _app.Trains.TypeCount("D") + "/" + _app.Trains.TypeCount("C")
                          + " 腰带色=" + TrainVisualizer.BeltColor("G") + "/" + TrainVisualizer.BeltColor("D") + "/" + TrainVisualizer.BeltColor("C"));
            sb.AppendLine("G/D/C文字识别=" + TrainVisualizer.TypeLabel("G") + " / " + TrainVisualizer.TypeLabel("D") + " / " + TrainVisualizer.TypeLabel("C"));
            sb.AppendLine("铁路判定=" + (railOk && mockOk && dirOk && gdcOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 五、J4 道路 ----");
            sb.AppendLine("三条快速路=" + _expressways + "（期望3） 既有德胜=" + (_app.Access == null ? -1 : _app.Access.ExistingExpresswayCount)
                          + "（期望1） 四角节点=" + _corners + "（期望4） 过渡段=" + _transitions + "（期望2）");
            sb.AppendLine("C1 长度=" + _c1Len.ToString("F2") + "m 最大纵坡=" + (_c1Slope * 100f).ToString("F3") + "%");
            sb.AppendLine("C2 长度=" + _c2Len.ToString("F2") + "m 最大纵坡=" + (_c2Slope * 100f).ToString("F3") + "%");
            sb.AppendLine("桥墩=" + _piers + "（期望31） 跳过=" + _piersSkipped + "（期望4） 活动城市楼块部件=" + _blockParts + "（期望82）");
            sb.AppendLine("德胜过渡起点顶面=" + _transitionY.ToString("F3") + "m（期望9.125） 既有路面顶面实测=" + _deshengTop.ToString("F3")
                          + "m 接缝高差=" + _deshengGap.ToString("F4") + "m（期望0）");
            sb.AppendLine("桥面顶Y=" + _deckTop.ToString("F3") + "m 桥面网格最低Y=" + _deckMin.ToString("F3") + "m");
            sb.AppendLine("防穿插采样：步长0.50m C1采样点=" + _c1Samples + " C2采样点=" + _c2Samples + " 桥内采样=" + _rampInside
                          + " 坡道实体穿插=" + _rampPen + "（期望0） 桥内最低Y=" + _rampMinY.ToString("F3") + "m");
            sb.AppendLine("车辆×桥体逐帧采样=" + _vehSamples + " 次 车辆穿插=" + _vehPen + "（期望0） 桥内最低车底Y="
                          + (_vehSamples == 0 ? "n/a" : _vehMinBottom.ToString("F3")) + "m");
            sb.AppendLine("车流：车道=" + _trafficLanes + "（期望8） 车辆=" + _trafficVehicles + "（期望70） 贴地误差="
                          + _trafficGroundErr.ToString("F4") + "m");
            sb.AppendLine("道路判定=" + (roadOk && penOk && seamOk && trafficOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 六、J5 流线 ----");
            sb.AppendLine("Route数量=" + _routeCount + " 节点=" + _nodeTotal + " 段=" + _segmentTotal
                          + "（同层" + _hSeg + "+跨层" + _vLink + "） 箭头=" + _arrows + " 移动点=" + _dots);
            sb.AppendLine("长度 A/B/C=" + _lenA.ToString("F2") + "/" + _lenB.ToString("F2") + "/" + _lenC.ToString("F2")
                          + "m（期望537.84/687.14/895.30） 投影点=" + _projA + "/" + _projB + "/" + _projC + "（期望4/6/6）");
            sb.AppendLine("三维与F5同源=" + _sameDef + " 断点=" + _broken);
            sb.AppendLine("展开态节点楼层偏移最大误差=" + _nodeOffsetErr.ToString("F4") + "m（≤0.002，检查" + _nodeChecked + "个）");
            sb.AppendLine("A起点与B终点标签间距=" + _abGap.ToString("F2") + "m");
            sb.AppendLine("人流关闭联动=" + _flowOffOk + " 恢复=" + _flowOnOk);
            sb.AppendLine("暂停位移=" + _pauseDotDrift.ToString("F4") + "m 时钟增量=" + _pauseMinDrift.ToString("F4")
                          + "分 60x=" + _rate60.ToString("F3") + " 300x=" + _rate300.ToString("F3")
                          + " 比值=" + (_rate60 > 0.01f ? (_rate300 / _rate60).ToString("F2") : "n/a"));
            sb.AppendLine("J5判定=" + (routeOk && offsetOk && labelOk && toggleOk && collapseOk && pauseOk && speedOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 七、F1-F6 与四组状态序列 ----");
            sb.AppendLine("F6防回退 levels=" + _f6Levels);
            sb.Append(_uiSeqLog);
            sb.AppendLine("四组序列步数=" + _seqSteps + " 违规=" + _seqViolation);
            sb.AppendLine("UI判定=" + (uiOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 八、截图与运行 ----");
            sb.AppendLine("截图张数=" + _shotCount + "（01_F1全景总览 02_F2站台层 03_F3候车层 04_F4到达层 05_F5联运总图 06_F6安检区 07_四线九站与地铁列车 08_铁路走廊与GDC 09_快速路与接驳车流 10_分层展开三类流线 11_C道路至安检_完整不裁切 12_UI_1920x1080；1920x1080，3840x2160 2:1 降采样）");
            sb.AppendLine("Play屏幕分辨率(仅记录)=" + _screenInfo);
            sb.AppendLine("Play Error/Exception/Assert=" + _errCount);
            if (_errCount > 0) sb.AppendLine("错误明细：\n" + _errors);
            sb.AppendLine();
            sb.AppendLine("---- 九、结论 ----");
            sb.AppendLine("阶段II=" + (stage2Ok ? "通过" : "不通过") + " 地铁=" + (metroOk ? "通过" : "不通过")
                          + " 铁路=" + (railOk && mockOk && dirOk && gdcOk ? "通过" : "不通过")
                          + " 道路=" + (roadOk && penOk && seamOk && trafficOk ? "通过" : "不通过")
                          + " 流线=" + (routeOk && offsetOk && labelOk && toggleOk && collapseOk && pauseOk && speedOk ? "通过" : "不通过")
                          + " UI=" + (uiOk ? "通过" : "不通过") + " 场景未保存=" + (hashOk ? "是" : "否"));
            sb.AppendLine("P2-7=等待用户人工验收");
            sb.AppendLine("J7=未开始");

            File.WriteAllText(ValidationPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[J6] 校验写入 " + ValidationPath);
            EditorApplication.Exit(0);
        }

        static string Sha256(string path)
        {
            if (!File.Exists(path)) return "MISSING";
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder();
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }
    }
}
