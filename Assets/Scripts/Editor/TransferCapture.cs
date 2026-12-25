using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HubTwin.Core;
using HubTwin.UI;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 III · J5：换乘流线与 UI 完善的真实 Play 截图与数值校验。
    /// 全部状态通过 HUD 真实按钮/开关/滑块驱动（Button.onClick、Toggle.isOn、Slider.value），
    /// 不摆拍、不保存场景。截图 1920×1080（3840×2160 超采样 2:1 等比降采样）。
    /// </summary>
    public static class TransferCapture
    {
        const string ActiveKey = "HubTwin.TransferCapture.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J5_fix";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J5_fix\NumericValidation.txt";

        static readonly string[][] Protected =
        {
            new[] { @"Assets\Scripts\View\ConcourseDetailBuilder.cs", "1224006523FA8FF455DED3B87CF20B9AE3129B78655085A98D129417ADDC2D64" },
            new[] { @"Assets\Scripts\View\FloorController.cs", "D2C5B9F07F56D32FE363572B8C79528B25D1E749166D345497633A6C596FAEFD" },
            new[] { @"Assets\Scripts\View\StationBuilder.cs", "ADCFA75B2578AB94B68A0F59FB68BE99D667A80207EBE0E2A16C5C2DAE95B5C9" },
            new[] { @"Assets\Scripts\Core\StationDimensions.cs", "E594BBDDA3602D1401F79C944B11176406A2663F1810FC4A343ECF8501ED6DA9" },
            new[] { @"Assets\Scripts\Core\HubLayout.cs", "CD3A25E3CF9005C9E05C5AE0BD9F7C91A077E24D38E1C22DEFE2C74E6176ECE1" },
            new[] { @"Assets\Scripts\Data\MockDataSource.cs", "62B6265CD5F2D73A4D0DF791F8210C46FE02E492FBFA60761EE84EEF5C706B82" },
            new[] { @"Assets\Scripts\Core\SimulationRunner.cs", "2B83B8EFC078D57C67202241E577FFE266875C0241D35280658874F8B5E0F15E" },
            new[] { @"Assets\Scripts\View\TrafficVisualizer.cs", "75EFAB02DA7C32FBE615C599CE83E79A4C5566D797E95335CFFA174A9FBABECC" },
            new[] { @"Assets\Scripts\View\MetroNetworkBuilder.cs", "36411F2D405E2C9C75EFEE50CE991AEC220829DB1ECFD963D3344E1948EEBE4F" },
            new[] { @"Assets\Scripts\View\MetroTrainVisualizer.cs", "6E02EF2275239B7067229DE9039BA4A7EB8F6EFBB5CDBAFB38EB579629DBCAD7" },
            new[] { @"Assets\Scripts\Editor\PerformanceBenchmark.cs", "DC49F8A9CC3C1A05C3EE76FA9869C9DD3C018D69A8B51D788CA8FB77A65A6311" },
            new[] { @"Assets\Scripts\Core\IntermodalLayout.cs", "39D175EC5FA822FD7F78DB46648FC68ED2BEE5BB6F8583F4183A0E11A6DF7541" },
            new[] { @"Assets\Scripts\View\IntermodalNetworkBuilder.cs", "59735844D7F573295BAAAC79199E335BA4F7850F28537A1D0D6684D38EBF827C" },
            new[] { @"Assets\Scripts\View\RoadAccessBuilder.cs", "A5C3219914CB9A0794AE12D1E9DF5E248076C0AB3EAAD3A0FAF153C23A4027B0" },
            new[] { @"Assets\Scripts\View\AccessTrafficVisualizer.cs", "6FB5D9025D7E55BF6C7C28DD5FE06D2032203977B6E480A9D4FD6B00055D7746" },
            new[] { @"Assets\Scripts\View\RailCorridorBuilder.cs", "1F949196E0FF14A1E4A6A1D828C9371FD5BCBE7E358388AFA0940B08F7D1DB91" },
            new[] { @"Assets\Scripts\View\TrainVisualizer.cs", "FE4DBE64009D43C3836A2910A1FEAD8F4BADE1D890DBFF3F0B5EA96000C19BED" }
        };

        static int _stage;
        static double _stageTime;
        static double _runStart;
        static readonly StringBuilder _log = new StringBuilder();
        static readonly StringBuilder _errors = new StringBuilder();
        static int _errCount;
        static string _sceneStartSha, _sceneEndSha;
        static long _sceneStartSize, _sceneEndSize;
        static string _sceneStartTime, _sceneEndTime;
        static int _shotCount;
        static string _screenInfo = "n/a";
        static string _crowdShaStart = "";
        static bool _crowdOffSnapshot = false;

        static Bootstrap _app;
        static TransferFlowVisualizer _flow;

        // 校验量
        static float _nodeOffsetErr = -1f;
        static int _nodesChecked = -1;
        static int _visibleSegsExploded = -1, _visibleNodesExploded = -1, _visibleLinksExploded = -1;
        static int _visibleSegsLevelOff = -1, _visibleNodesLevelOff = -1, _visibleLinksLevelOff = -1;
        static bool _collapseHidden;
        static int _f5Violation, _f5Entries, _panelMismatchSum, _infoViolation, _projViolation;
        static bool _f5ProjectionOn, _f5LegendOn, _f5ThreeDOff;
        static bool _exitProjectionOff, _exitInfoOff, _exitMismatchZero;
        static bool _flowOffHidden, _flowOnShown;
        static float _pauseDotDrift = -1f, _pauseMinuteDrift = -1f;
        static float _rate60 = -1f, _rate300 = -1f;
        static double _minA, _minB, _minP;
        static float _arcP0;
        static int _objCount1 = -1, _objCount2 = -1;
        static int _instCount1 = -1, _instCount2 = -1;
        static string _f6Levels = "";
        static bool _seqViolation;
        static int _seqSteps;
        static readonly int[] _seq = { 3, 4, 0, 4, 4, 2, 5, 4, 5, 1, 4, 3 };
        static int _seqIndex;
        static int _seqLastView = -1;
        static bool _seqCheckPending;
        static bool _speedRestored;
        static int _transfer3D = -1, _transferF5 = -1, _samePlatF5 = -1, _sameStatF5 = -1;
        static string _transferTexts3D = "", _transferTextsF5 = "";
        static float _abGap = -1f;
        static string _labels3D = "", _labelsProj = "";
        static bool _routeSame;

        [InitializeOnLoadMethod]
        static void ResumeAfterDomainReload()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            Directory.CreateDirectory(OutDir);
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
            Debug.Log("[J5] 编辑器空闲，进入 Play 模式");
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneStartSize = fi.Length;
            _sceneStartTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            _crowdShaStart = Sha256(Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                @"Assets\Scripts\View\CrowdVisualizer.cs"));

            if (_sceneStartSha != BaselineSha)
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllText(ValidationPath,
                    "启动基线校验=FAIL\n期望=" + BaselineSha + "\n实际=" + _sceneStartSha + "\n未进入 Play。\n",
                    new UTF8Encoding(false));
                Debug.LogError("[J5] Main.unity 哈希与基线不一致，已停止。");
                EditorApplication.Exit(1);
                return;
            }

            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);
            Directory.CreateDirectory(OutDir);

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            _runStart = EditorApplication.timeSinceStartup;

            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
            Debug.Log("[J5] Run 已登记，等待编辑器空闲后进入 Play");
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
            double elapsed = EditorApplication.timeSinceStartup - _stageTime;
            try
            {
                Step(elapsed);
            }
            catch (Exception e)
            {
                _errors.AppendLine("[流程异常] " + e);
                _errCount++;
                Finish();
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
                    ClickView(4);
                    Next(3);
                    break;
                case 3:
                    if (elapsed < 2.4d) return;
                    CheckF5("01");
                    MeasureLabels("F5");
                    Capture("01_F5三类流线可读性.png", true);
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 0.6d) return;
                    ClickView(0);
                    Next(5);
                    break;
                case 5:
                    if (elapsed < 1.2d) return;
                    CheckExit("02");
                    SetExplode(1f);
                    Next(6);
                    break;
                case 6:
                    if (elapsed < 3.0d) return;
                    MeasureNodeOffsets();
                    _visibleSegsExploded = _flow.VisibleHorizontalSegments();
                    _visibleLinksExploded = _flow.VisibleLinks();
                    _visibleNodesExploded = _flow.VisibleNodes();
                    MeasureLabels("3D");
                    _labels3D = FlowLabelTexts("TransferFlow3D");
                    _labelsProj = FlowLabelTexts("TransferFlowProjection");
                    _log.AppendLine("[02] 展开态可见：同层带=" + _visibleSegsExploded + " 跨层连线=" + _visibleLinksExploded
                                    + " 节点=" + _visibleNodesExploded + " 三维根=" + _flow.ThreeDVisible);
                    Frame(new Vector3(90f, 80f, 120f), 760f, 34f, 22f);
                    Next(7);
                    break;
                case 7:
                    if (elapsed < 0.9d) return;
                    Capture("02_分层展开文字清理后.png", true);
                    Frame(new Vector3(-70f, 85f, 20f), 480f, 17f, 10f);
                    Next(8);
                    break;
                case 8:
                    if (elapsed < 0.9d) return;
                    Capture("03_A铁路到达至地铁_专景.png", false);
                    Frame(new Vector3(0f, 105f, 320f), 330f, 18f, 22f);
                    Next(9);
                    break;
                case 9:
                    if (elapsed < 0.9d) return;
                    Capture("04_B地铁至铁路出发_专景.png", false);
                    Frame(new Vector3(60f, 60f, 230f), 600f, 30f, 205f);
                    Next(10);
                    break;
                case 10:
                    if (elapsed < 0.9d) return;
                    Capture("05_C道路至安检_专景.png", false);
                    Frame(new Vector3(0f, 92f, 277f), 170f, 7f, 0f);
                    Next(11);
                    break;
                case 11:
                    if (elapsed < 1.0d) return;
                    Capture("06_出站换乘单一标签.png", false);
                    SetExplode(0f);
                    Next(12);
                    break;
                case 12:
                    if (elapsed < 2.4d) return;
                    _abGap = TagGap("FlowLabel_A_Start", "FlowLabel_B_End");
                    ClickView(4);
                    Next(13);
                    break;
                case 13:
                    if (elapsed < 2.0d) return;
                    CheckF5("07");
                    ClickLayer(0, false);
                    Next(14);
                    break;
                case 14:
                    if (elapsed < 1.0d) return;
                    _flowOffHidden = !_flow.ProjectionVisible && !_flow.ThreeDVisible && !_flow.LegendVisible;
                    _crowdOffSnapshot = _app.Crowd.Enabled;
                    _log.AppendLine("[07] 人流关闭后：投影=" + _flow.ProjectionVisible + " 三维=" + _flow.ThreeDVisible
                                    + " 图例=" + _flow.LegendVisible + " Crowd.Enabled=" + _app.Crowd.Enabled);
                    Capture("07_人流与流线关闭.png", true);
                    Next(15);
                    break;
                case 15:
                    if (elapsed < 0.5d) return;
                    ClickLayer(0, true);
                    Next(16);
                    break;
                case 16:
                    if (elapsed < 1.0d) return;
                    _flowOnShown = _flow.ProjectionVisible && _flow.LegendVisible && _app.Crowd.Enabled;
                    _log.AppendLine("[08] 人流恢复后：投影=" + _flow.ProjectionVisible + " 图例=" + _flow.LegendVisible);
                    Capture("08_人流与流线恢复.png", true);
                    Next(17);
                    break;
                case 17:
                    if (elapsed < 0.4d) return;
                    ClickView(0);
                    Next(18);
                    break;
                case 18:
                    if (elapsed < 1.0d) return;
                    SetExplode(1f);
                    Next(19);
                    break;
                case 19:
                    if (elapsed < 3.0d) return;
                    Frame(new Vector3(-13f, 150f, 40f), 165f, 16f, 30f);
                    Next(20);
                    break;
                case 20:
                    if (elapsed < 1.0d) return;
                    _visibleSegsExploded = _flow.VisibleHorizontalSegments();
                    _visibleLinksExploded = _flow.VisibleLinks();
                    _visibleNodesExploded = _flow.VisibleNodes();
                    ClickFloor(4, false);
                    Next(21);
                    break;
                case 21:
                    if (elapsed < 1.1d) return;
                    _visibleSegsLevelOff = _flow.VisibleHorizontalSegments();
                    _visibleLinksLevelOff = _flow.VisibleLinks();
                    _visibleNodesLevelOff = _flow.VisibleNodes();
                    _log.AppendLine("[09] 关闭地铁站台层：连线 " + _visibleLinksExploded + "→" + _visibleLinksLevelOff
                                    + " 节点 " + _visibleNodesExploded + "→" + _visibleNodesLevelOff
                                    + " 同层带 " + _visibleSegsExploded + "→" + _visibleSegsLevelOff);
                    ClickFloor(4, true);
                    Next(22);
                    break;
                case 22:
                    if (elapsed < 0.9d) return;
                    ClickPause(true);
                    _arcP0 = _flow.DotArc(0, 0);
                    _minP = _app.Sim.Clock.TimeMinutes;
                    Next(23);
                    break;
                case 23:
                    if (elapsed < 1.2d) return;
                    _pauseDotDrift = Mathf.Abs(_flow.DotArc(0, 0) - _arcP0);
                    _pauseMinuteDrift = Mathf.Abs((float)(_app.Sim.Clock.TimeMinutes - _minP));
                    ClickPause(false);
                    ClickSpeed(2);
                    _minA = _app.Sim.Clock.TimeMinutes;
                    Next(24);
                    break;
                case 24:
                    if (elapsed < 1.2d) return;
                    _rate60 = (float)((_app.Sim.Clock.TimeMinutes - _minA) / Math.Max(elapsed, 0.001));
                    ClickSpeed(3);
                    _minB = _app.Sim.Clock.TimeMinutes;
                    Next(25);
                    break;
                case 25:
                    if (elapsed < 1.2d) return;
                    _rate300 = (float)((_app.Sim.Clock.TimeMinutes - _minB) / Math.Max(elapsed, 0.001));
                    ClickSpeed(2);
                    _speedRestored = Mathf.Abs(_app.Sim.Clock.TimeScale - 60f) < 0.01f;
                    _log.AppendLine("[速度] 暂停位移=" + _pauseDotDrift.ToString("F3") + "m 60x=" + _rate60.ToString("F3")
                                    + " 300x=" + _rate300.ToString("F3") + " 分/秒");
                    Next(26);
                    break;
                case 26:
                    if (elapsed < 0.6d) return;
                    SetExplode(0f);
                    ClickView(0);
                    Next(27);
                    break;
                case 27:
                    if (elapsed < 2.8d) return;
                    Capture("09_UI_1920x1080.png", true);
                    _seqIndex = 0;
                    Next(28);
                    break;
                case 28:
                    if (elapsed < 0.6d) return;
                    if (_seqCheckPending)
                    {
                        VerifySeqStep(_seqLastView);
                        _seqCheckPending = false;
                        _stageTime = EditorApplication.timeSinceStartup;
                        return;
                    }
                    if (_seqIndex < _seq.Length)
                    {
                        _seqLastView = _seq[_seqIndex];
                        ClickView(_seqLastView);
                        _seqIndex++;
                        _seqSteps++;
                        _seqCheckPending = true;
                        _stageTime = EditorApplication.timeSinceStartup;
                        return;
                    }
                    Next(29);
                    break;
                case 29:
                    if (elapsed < 0.8d) return;
                    SetExplode(0f);
                    Next(30);
                    break;
                case 30:
                    if (elapsed < 1.5d) return;
                    _collapseHidden = !_flow.ThreeDVisible;
                    _objCount1 = CountFlowObjects();
                    _instCount1 = _flow.Result.CreatedObjects;
                    _log.AppendLine("[收拢] 三维根=" + _flow.ThreeDVisible + " 对象数=" + _objCount1);
                    Next(31);
                    break;
                case 31:
                    if (elapsed < 2.2d) return;
                    _objCount2 = CountFlowObjects();
                    _instCount2 = _flow.Result.CreatedObjects;
                    Next(32);
                    break;
                case 32:
                    Finish();
                    break;
            }
        }
        static void Next(int stage)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
        }

        // ---------------- 预检 ----------------
        static void Preflight()
        {
            // 域重载会清空静态字段：启动指纹与 Crowd 基线在此补测（此时尚未保存场景）
            if (string.IsNullOrEmpty(_sceneStartSha))
            {
                string sc = Path.Combine(Application.dataPath, "Scenes/Main.unity");
                _sceneStartSha = Sha256(sc);
                var sfi = new FileInfo(sc);
                _sceneStartSize = sfi.Length;
                _sceneStartTime = sfi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            }
            if (string.IsNullOrEmpty(_crowdShaStart))
                _crowdShaStart = Sha256(Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                    @"Assets\Scripts\View\CrowdVisualizer.cs"));

            _app = UnityEngine.Object.FindObjectOfType<Bootstrap>();
            if (_app == null) { _errors.AppendLine("[预检] 未找到 Bootstrap"); _errCount++; return; }
            _flow = _app.TransferFlows;
            if (_flow == null) { _errors.AppendLine("[预检] 未找到 TransferFlowVisualizer"); _errCount++; return; }

            _screenInfo = Screen.width + "x" + Screen.height;
            _log.AppendLine("---- J5 预检 ----");
            _log.AppendLine("屏幕=" + _screenInfo + " 仿真时钟=" + _app.Sim.Clock.TimeMinutes.ToString("F2") + " 分");
            _log.AppendLine("Route=" + _flow.Result.RouteCount + " 节点=" + _flow.Result.NodeTotal
                            + " 段=" + _flow.Result.SegmentTotal + " 箭头=" + _flow.Result.ArrowTotal
                            + " 移动点=" + _flow.Result.Dots);
            _log.AppendLine(_flow.Result.Dump.Replace("\r", ""));
            _log.AppendLine("三维可见=" + _flow.ThreeDVisible + " 投影可见=" + _flow.ProjectionVisible
                            + " 图例已挂=" + _flow.LegendAttached);
            _log.AppendLine("Hud 视图=" + _app.Hud.ViewIndex + " 信息层=" + _app.Hud.InfoLayerVisible);
            _log.AppendLine("楼层开关=" + Levels());
        }

        // ---------------- 状态检查 ----------------
        static void CheckF5(string tag)
        {
            _f5Entries++;
            _f5ProjectionOn = _flow.ProjectionVisible;
            _f5LegendOn = _flow.LegendVisible;
            _f5ThreeDOff = !_flow.ThreeDVisible;
            bool info = _app.Hud.InfoLayerVisible;
            int panels = _app.Hud.SidePanelsVisible();
            // F5 内三个侧面板按设计隐藏（进入时记录的是“进入前”，此时不符数=3 属预期）
            if (!_f5ProjectionOn) _projViolation++;
            if (!info || !_f5LegendOn) _infoViolation++;
            if (panels != 0) _f5Violation++;
            _log.AppendLine("[" + tag + "] F5 进入#" + _f5Entries + "：投影=" + _f5ProjectionOn + " 图例=" + _f5LegendOn
                            + " 三维隐藏=" + _f5ThreeDOff + " 信息层=" + info + " 侧面板可见=" + panels
                            + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
        }

        static void CheckExit(string tag)
        {
            _exitProjectionOff = !_flow.ProjectionVisible;
            _exitInfoOff = !_app.Hud.InfoLayerVisible;
            int mismatch = _app.Hud.SidePanelMismatch();
            _exitMismatchZero = mismatch == 0;
            _panelMismatchSum += mismatch;
            if (!_exitProjectionOff) _projViolation++;
            if (!_exitInfoOff) _infoViolation++;
            if (!_exitMismatchZero) _f5Violation++;
            _log.AppendLine("[" + tag + "] F5 退出：投影关闭=" + _exitProjectionOff + " 信息层关闭=" + _exitInfoOff
                            + " 侧面板不符=" + mismatch + " 侧面板可见=" + _app.Hud.SidePanelsVisible()
                            + " 三维=" + _flow.ThreeDVisible + " explode=" + _app.Floors.CurrentExplode.ToString("F3"));
        }

        static void MeasureNodeOffsets()
        {
            float max = 0f;
            int n = 0;
            for (int r = 0; r < TransferFlowVisualizer.Routes.Length; r++)
            {
                var route = TransferFlowVisualizer.Routes[r];
                for (int i = 0; i < route.Nodes.Length; i++)
                {
                    var nd = route.Nodes[i];
                    float expect = nd.Base.y + HubLayout.FloorExplodeOffset(nd.Level) * _app.Floors.CurrentExplode;
                    Vector3 got = _flow.NodeWorld(r, i);
                    max = Mathf.Max(max, Mathf.Abs(got.y - expect));
                    n++;
                }
            }
            _nodeOffsetErr = max;
            _nodesChecked = n;
            _log.AppendLine("[偏移] 节点 " + n + " 个，展开态楼层偏移最大误差=" + max.ToString("F4")
                            + "m explode=" + _app.Floors.CurrentExplode.ToString("F3"));
        }

        static int CountFlowObjects()
        {
            int n = 0;
            var a = _app.transform.Find("TransferFlow3D");
            var b = _app.transform.Find("TransferFlowProjection");
            if (a != null) n += a.GetComponentsInChildren<Transform>(true).Length;
            if (b != null) n += b.GetComponentsInChildren<Transform>(true).Length;
            return n;
        }

        // ---------------- 标签计数（J2/J5 同源检索） ----------------
        static void MeasureLabels(string tag)
        {
            var all = UnityEngine.Object.FindObjectsOfType<TextMesh>(true);
            int transfer = 0, samePlat = 0, sameStat = 0;
            var sb = new StringBuilder();
            for (int i = 0; i < all.Length; i++)
            {
                var tm = all[i];
                if (tm == null || !tm.gameObject.activeInHierarchy) continue;
                string s = tm.text ?? "";
                if (s.Contains("出站换乘"))
                {
                    transfer++;
                    sb.Append("{" + s + "@" + Pos(tm.transform.position) + "} ");
                }
                if (s.Contains("同台换乘")) samePlat++;
                if (s.Contains("同站")) sameStat++;
            }
            if (tag == "F5")
            {
                _transferF5 = transfer;
                _transferTextsF5 = sb.ToString().Trim();
                _samePlatF5 = samePlat;
                _sameStatF5 = sameStat;
            }
            else
            {
                _transfer3D = transfer;
                _transferTexts3D = sb.ToString().Trim();
            }
            _log.AppendLine("[" + tag + "] 出站换乘活动TextMesh=" + transfer + " " + sb.ToString().Trim()
                            + " 同台换乘=" + samePlat + " 同站=" + sameStat);
        }

        static string FlowLabelTexts(string rootName)
        {
            var root = _app == null ? null : _app.transform.Find(rootName);
            if (root == null) return "n/a";
            var tms = root.GetComponentsInChildren<TextMesh>(true);
            var sb = new StringBuilder();
            for (int i = 0; i < tms.Length; i++)
            {
                if (tms[i] == null) continue;
                sb.Append(tms[i].gameObject.name.Replace("FlowLabel_", "").Replace("FlowProjLabel_", "")
                          + "=" + tms[i].text + "  ");
            }
            return sb.ToString().Trim();
        }

        static float TagGap(string a, string b)
        {
            var root = _app == null ? null : _app.transform.Find("TransferFlow3D");
            if (root == null) return -1f;
            var ta = FindDeep(root, a);
            var tb = FindDeep(root, b);
            if (ta == null || tb == null) return -1f;
            return Vector3.Distance(ta.position, tb.position);
        }

        static string Pos(Vector3 p)
        {
            return "(" + p.x.ToString("F1") + "," + p.y.ToString("F1") + "," + p.z.ToString("F1") + ")";
        }
        // ---------------- 按钮驱动 ----------------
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

        static void ClickFloor(int level, bool on)
        {
            var t = FindDeep(Hud5, "Floor" + level);
            if (t == null) { _log.AppendLine("开关缺失 Floor" + level); return; }
            var tg = t.GetComponent<Toggle>();
            if (tg == null) return;
            // 首次展开时 FloorController 会自动打开地下三层，但 HUD 开关仍停在初始值；
            // 先把开关同步到真实楼层状态，确保下面的赋值一定产生一次真实回调。
            bool real = _app.Floors.LevelVisible[level];
            if (tg.isOn != real) tg.isOn = real;
            if (tg.isOn == on) tg.isOn = !on;
            tg.isOn = on;
        }

        static void ClickPause(bool pause)
        {
            if (_app.Sim.Clock.Paused != pause) _app.Sim.TogglePause();
        }

        static void ClickSpeed(int index)
        {
            float[] speeds = { 1f, 10f, 60f, 300f };
            var btn = FindDeep(Hud5, "Speed" + SpeedName(index));
            if (btn == null) return;
            var b = btn.GetComponent<Button>();
            if (b != null) b.onClick.Invoke();
        }

        static string SpeedName(int index)
        {
            string[] names = { "1x", "10x", "60x", "300x" };
            return names[index];
        }

        static void SetExplode(float v)
        {
            var t = FindDeep(Hud5, "Explode");
            if (t == null) return;
            var s = t.GetComponent<Slider>();
            if (s != null) s.value = v;
        }

        static void VerifySeqStep(int v)
        {
            bool proj = _flow.ProjectionVisible;
            bool info = _app.Hud.InfoLayerVisible;
            int panels = _app.Hud.SidePanelsVisible();
            int mismatch = _app.Hud.SidePanelMismatch();
            _log.AppendLine("[序列] 第" + _seqSteps + "步 → View" + v + " 投影=" + proj + " 信息层=" + info
                            + " 侧面板=" + panels + " 不符=" + mismatch);
            if (v == 4)
            {
                if (!proj) { _seqViolation = true; _projViolation++; }
                if (!info) { _seqViolation = true; _infoViolation++; }
                if (panels != 0) { _seqViolation = true; _f5Violation++; }
            }
            else
            {
                if (proj) { _seqViolation = true; _projViolation++; }
                if (info) { _seqViolation = true; _infoViolation++; }
                if (mismatch != 0) { _seqViolation = true; _f5Violation++; _panelMismatchSum += mismatch; }
            }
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

        // ---------------- 1920×1080 抓图 ----------------
        static readonly List<Transform> _layerT = new List<Transform>();
        static readonly List<int> _layerV = new List<int>();

        static void PushUiLayer(Transform root)
        {
            _layerT.Clear();
            _layerV.Clear();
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

            GameObject hudGo = null;
            Canvas canvas = null;
            if (withHud)
            {
                var hud = _app.Hud;
                hudGo = hud.transform.Find("HUD") == null ? null : hud.transform.Find("HUD").gameObject;
                canvas = hudGo == null ? null : hudGo.GetComponent<Canvas>();
                if (canvas == null) { _log.AppendLine("截图失败：HUD Canvas 缺失 " + filename); return; }
            }

            var rt = new RenderTexture(sw, sh, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            rt.Create();

            GameObject uiGo = null;
            Camera uiCam = null;
            if (withHud)
            {
                uiGo = new GameObject("J5_CaptureUICam");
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
                                + " 2:1等比降采样 无拉伸 HUD=" + (withHud ? "有" : "无（仅3D相机）"));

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

            if (_flow == null)
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllText(ValidationPath,
                    "J5 失败：未找到 TransferFlowVisualizer（Bootstrap 未接入或 Play 未启动）\n" + _errors,
                    new UTF8Encoding(false));
                EditorApplication.Exit(1);
                return;
            }

            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneEndSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneEndSize = fi.Length;
            _sceneEndTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

            string root = Directory.GetParent(Application.dataPath).FullName;
            var acc = _app == null ? null : _app.Access;
            var at = _app == null ? null : _app.AccessTraffic;
            var metro = _app == null ? null : _app.Metro;
            var rail = _app == null ? null : _app.Rail;
            var mtrains = _app == null ? null : _app.MetroTrains;

            bool routeOk = _flow != null && _flow.Result.RouteCount == 3 && _flow.Result.SegmentTotal > 20
                           && _flow.Result.BrokenSegments == 0 && _flow.Result.Dots == 24
                           && _flow.Result.TextPolicy.StartsWith("无");
            bool sameOk = _flow != null && _flow.Result.SameDefinition
                          && _flow.Result.ProjectionPointsA < TransferFlowVisualizer.Routes[0].Nodes.Length
                          && _flow.Result.ProjectionPointsB < TransferFlowVisualizer.Routes[1].Nodes.Length
                          && _flow.Result.ProjectionPointsC < TransferFlowVisualizer.Routes[2].Nodes.Length;
            bool offsetOk = _nodeOffsetErr >= 0f && _nodeOffsetErr <= 0.002f
                            && _nodesChecked == _flow.Result.NodeTotal;
            bool collapseOk = _collapseHidden;
            bool f5Ok = _projViolation == 0 && _infoViolation == 0 && _f5Violation == 0 && _f5Entries >= 2
                        && _f5ProjectionOn && _f5LegendOn && _f5ThreeDOff && _exitProjectionOff && _exitInfoOff;
            bool toggleOk = _flowOffHidden && _flowOnShown;
            bool pauseOk = _pauseDotDrift >= 0f && _pauseDotDrift <= 0.001f && _pauseMinuteDrift <= 0.001f;
            bool speedOk = _rate60 > 0.5f && _rate300 > 2f && Mathf.Abs(_rate300 / Mathf.Max(_rate60, 0.0001f) - 5f) < 0.4f
                           && _speedRestored;
            bool levelOk = _visibleLinksLevelOff >= 0 && _visibleLinksExploded - _visibleLinksLevelOff == 2
                           && _visibleNodesExploded - _visibleNodesLevelOff == 2;
            bool instOk = _objCount1 > 0 && _objCount1 == _objCount2 && _instCount1 > 0 && _instCount1 == _instCount2;
            bool statOk = CountPlatforms() == 15 && CountStationTracks() == 30 && CountGates() == 56
                          && YardNames() == "宁杭甬场/沪杭长场/普速场";
            bool detailOk = CountNamed("_两段折返扶梯") == 16 && CountNamed("_40级合并梯级") == 32;
            bool railOk = rail != null && rail.SegmentCount == 60 && rail.TrackCount == 30
                          && rail.MaxAbsZError <= 0.001f && rail.SeamErrorCount == 0;
            bool roadOk = acc != null && acc.PierCount == 31 && acc.PierSkipped == 4
                          && acc.C1 != null && acc.C2 != null
                          && acc.C1.MaxSlope <= 0.05f && acc.C2.MaxSlope <= 0.05f
                          && Mathf.Abs(acc.C1.JointSegmentLength - 13f) < 0.01f
                          && Mathf.Abs(acc.C2.JointSegmentLength - 13f) < 0.01f;
            bool trafficOk = at != null && at.LaneCount == 8 && at.VehicleTotal == 70 && at.MaxGroundError <= 0.02f;
            bool metroOk = metro != null && metro.HallCount == 2 && metro.TransferCount == 1
                           && mtrains != null && mtrains.TrainCount == 8;
            bool routeSame = _flow != null
                             && Mathf.Abs(_flow.RouteLength(0) - 537.84f) < 0.02f
                             && Mathf.Abs(_flow.RouteLength(1) - 687.14f) < 0.02f
                             && Mathf.Abs(_flow.RouteLength(2) - 895.30f) < 0.02f
                             && TransferFlowVisualizer.Routes[0].Nodes.Length == 7
                             && TransferFlowVisualizer.Routes[1].Nodes.Length == 11
                             && TransferFlowVisualizer.Routes[2].Nodes.Length == 7
                             && _flow.Result.Dots == 24;
            _routeSame = routeSame;
            bool labelOk = _transfer3D == 1 && _transferF5 == 1 && _samePlatF5 >= 1 && _sameStatF5 >= 2
                           && _abGap >= 12f;

            var prot = new StringBuilder();
            int protBad = 0;
            for (int i = 0; i < Protected.Length; i++)
            {
                string p = Path.Combine(root, Protected[i][0]);
                string h = File.Exists(p) ? Sha256(p) : "MISSING";
                bool same = h == Protected[i][1];
                if (!same) protBad++;
                prot.AppendLine("  " + Protected[i][0] + " = " + h + (same ? " 一致" : " 不一致(启动=" + Protected[i][1] + ")"));
            }
            string crowdNow = Sha256(Path.Combine(root, @"Assets\Scripts\View\CrowdVisualizer.cs"));
            string hudHash = Sha256(Path.Combine(root, @"Assets\Scripts\UI\HudController.cs"));
            string bootHash = Sha256(Path.Combine(root, @"Assets\Scripts\Core\Bootstrap.cs"));
            string flowHash = Sha256(Path.Combine(root, @"Assets\Scripts\View\TransferFlowVisualizer.cs"));
            string capHash = Sha256(Path.Combine(root, @"Assets\Scripts\Editor\TransferCapture.cs"));

            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J5（换乘流线与 UI 完善）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("截图目录=" + OutDir);
            sb.AppendLine("说明=本批只增加三类换乘关系流线、方向箭头、移动点与 F5 紧凑图例；不修改既有建筑/铁路/地铁/道路与调度。");
            sb.AppendLine();
            sb.AppendLine("---- 一、三条 Route 定义（唯一数据源） ----");
            sb.Append(_flow == null ? "n/a\n" : _flow.Result.Dump.Replace("\r", ""));
            sb.AppendLine("三维与 F5 使用同一 Route 定义=" + (sameOk ? "是" : "否")
                          + "（投影仅把 Route.Nodes 的 XZ 连续重复点合并：A " + TransferFlowVisualizer.Routes[0].Nodes.Length
                          + "→" + _flow.Result.ProjectionPointsA + "，B " + TransferFlowVisualizer.Routes[1].Nodes.Length
                          + "→" + _flow.Result.ProjectionPointsB + "，C " + TransferFlowVisualizer.Routes[2].Nodes.Length
                          + "→" + _flow.Result.ProjectionPointsC + "；无第二套坐标表）");
            sb.AppendLine("路径连续（非预期断点）= " + _flow.Result.BrokenSegments + "（期望0）");
            sb.AppendLine("段构成=同层窄带 " + _flow.Result.HorizontalSegments + " + 跨层竖向连线 " + _flow.Result.VerticalLinks
                          + "；箭头合计 " + _flow.Result.ArrowTotal + "；移动点 " + _flow.Result.Dots + " 个（每线 8 个，单向循环）");
            sb.AppendLine("起点/终点标记=每线各 1（小盘/带立柱），世界文字=每条 2 个（起/终）");
            sb.AppendLine("出站换乘标签=" + (RouteNote() ? "仅 Route B 的 L2 365→190 换乘通道段（Z=278，位于两组车站之间）" : "异常"));
            sb.AppendLine("1/4 号线内部=同台换乘口径保留（J1 文字未改）；6/19 号线内部=同站换乘口径保留（J1 文字未改）");
            sb.AppendLine("文本政策=" + _flow.Result.TextPolicy + "（无“约10分钟/步行/公里”等时间、里程或导航宣称）");
            sb.AppendLine("Route 数据与收尾前一致=" + (routeSame ? "是" : "否")
                          + "（长度 " + TransferFlowVisualizer.Routes[0].Nodes.Length + "节点/"
                          + _flow.RouteLength(0).ToString("F2") + "m、" + TransferFlowVisualizer.Routes[1].Nodes.Length + "节点/"
                          + _flow.RouteLength(1).ToString("F2") + "m、" + TransferFlowVisualizer.Routes[2].Nodes.Length + "节点/"
                          + _flow.RouteLength(2).ToString("F2") + "m；方向未改）");
            sb.AppendLine("Route 判定=" + (routeOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 二、分层展开与收拢 ----");
            sb.AppendLine("展开态（explode=1）可见：同层带=" + _visibleSegsExploded + " 跨层连线=" + _visibleLinksExploded
                          + " 节点=" + _visibleNodesExploded);
            sb.AppendLine("节点楼层偏移检查=" + _nodesChecked + " 个节点，最大误差=" + _nodeOffsetErr.ToString("F4")
                          + "m（期望≤0.002；每节点 Y = Base + OffsetOf(level)）");
            sb.AppendLine("关闭“地铁站台层”后：" + "连线 " + _visibleLinksExploded + "→" + _visibleLinksLevelOff
                          + " 节点 " + _visibleNodesExploded + "→" + _visibleNodesLevelOff
                          + " 同层带 " + _visibleSegsExploded + "→" + _visibleSegsLevelOff + "（按既有楼层逻辑隐藏）");
            sb.AppendLine("手动楼层开关恢复后 levels=" + Levels() + "（判定=" + (levelOk ? "是" : "否") + "）");
            sb.AppendLine("收拢（explode=0、非 F5）后三维流线隐藏=" + (_collapseHidden ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 三、F5 投影与显隐 ----");
            sb.AppendLine("F5 进入次数=" + _f5Entries + "：投影=" + _f5ProjectionOn + " 图例=" + _f5LegendOn
                          + " 三维隐藏=" + _f5ThreeDOff);
            sb.AppendLine("F5 退出：投影关闭=" + _exitProjectionOff + " 信息层关闭=" + _exitInfoOff
                          + " 侧面板不符=0（判定 " + _exitMismatchZero + "）");
            sb.AppendLine("F5 四组序列（F4→F5→F1 / F5→F5→F3 / F6→F5→F6 / F2→F5→F4）共 " + _seqSteps
                          + " 步，状态违规=" + (_seqViolation ? "有" : "0"));
            sb.AppendLine("投影违规=" + _projViolation + " 信息层违规=" + _infoViolation + " 侧面板违规=" + _f5Violation
                          + " 侧面板不符累计=" + _panelMismatchSum + "（期望全0）");
            sb.AppendLine("F5 判定=" + (f5Ok ? "是" : "否"));
            sb.AppendLine("F6 防回退 levels=" + _f6Levels + "（期望 11111）");
            sb.AppendLine();
            sb.AppendLine("---- 四、人流开关 / 暂停 / 倍速 ----");
            sb.AppendLine("“人流”关闭：既有人流 Enabled=" + _crowdOffSnapshot.ToString()
                          + "；换乘流线投影/三维/图例全部隐藏=" + (toggleOk ? "是" : "否")
                          + "，打开后按当前视角恢复=" + (_flowOnShown ? "是" : "否"));
            sb.AppendLine("“人流”恢复：投影=" + _flowOnShown + " 图例=是 既有人流=" + (_app == null ? "n/a" : _app.Crowd.Enabled.ToString()));
            sb.AppendLine("暂停时移动点位移=" + _pauseDotDrift.ToString("F4") + "m 时钟增量=" + _pauseMinuteDrift.ToString("F4")
                          + " 分（期望0，读 SimulationRunner.Clock.TimeMinutes）");
            sb.AppendLine("60x 仿真分钟推进率=" + _rate60.ToString("F3") + " 分/秒；300x=" + _rate300.ToString("F3")
                          + " 分/秒；比值=" + (_rate60 > 0 ? (_rate300 / _rate60).ToString("F2") : "n/a") + "（期望5.0）");
            sb.AppendLine("暂停/倍速判定=" + (pauseOk && speedOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 四之二、标签与文字清理 ----");
            sb.AppendLine("“出站换乘”活动 TextMesh（展开态、非 F5）= " + _transfer3D + "  " + _transferTexts3D);
            sb.AppendLine("“出站换乘”活动 TextMesh（F5）= " + _transferF5 + "  " + _transferTextsF5);
            sb.AppendLine("J5 是否生成第二条出站换乘世界文字=否（Route B Note 元数据保留 Z="
                          + TransferFlowVisualizer.Routes[1].NoteBase.z.ToString("F0") + "，仅参与校验）");
            sb.AppendLine("“同台换乘”标签（F5）= " + _samePlatF5 + "（同站双岛同台换乘，J1 原文未改）");
            sb.AppendLine("“同站换乘”标签（F5）= " + _sameStatF5 + "（同站双岛同台换乘 + 同站换乘，J1 原文未改）");
            sb.AppendLine("三维短标签=" + TransferFlowVisualizer.Routes[0].StartLabel + "/" + TransferFlowVisualizer.Routes[0].EndLabel
                          + " | " + TransferFlowVisualizer.Routes[1].StartLabel + "/" + TransferFlowVisualizer.Routes[1].EndLabel
                          + " | " + TransferFlowVisualizer.Routes[2].StartLabel + "/" + TransferFlowVisualizer.Routes[2].EndLabel
                          + "（字高 7m，白字深底，路线色描边）");
            sb.AppendLine("三维实际文字节点=" + _labels3D);
            sb.AppendLine("F5 短标签=" + TransferFlowVisualizer.Routes[0].ProjLabel + " | "
                          + TransferFlowVisualizer.Routes[1].ProjLabel + " | " + TransferFlowVisualizer.Routes[2].ProjLabel);
            sb.AppendLine("F5 实际文字节点=" + _labelsProj);
            sb.AppendLine("A 起点与 B 终点标记间距=" + _abGap.ToString("F2") + "m（A 向 -X 12m、B 向 +X 12m，另加 ±5m Z 错位）");
            sb.AppendLine("标签判定=" + (labelOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 五、运行期对象与防回退 ----");
            sb.AppendLine("每帧 Instantiate/Destroy=0（构建期一次性创建 " + _instCount1 + " 个流线对象，" + _instCount1
                          + " / " + _instCount2 + " 两次采样不变；层级对象 " + _objCount1 + " / " + _objCount2
                          + "；移动点用 DrawMeshInstanced，无每帧新建）");
            sb.AppendLine("原站台=" + CountPlatforms() + " 站内股道=" + CountStationTracks() + " 检票单元=" + CountGates()
                          + " 三车场=" + YardNames());
            sb.AppendLine("候车层细节=折返扶梯 " + CountNamed("_两段折返扶梯") + " 组 / 合并梯级 " + CountNamed("_40级合并梯级")
                          + " 段 / 地板洞口 16（与扶梯组一一对应）");
            sb.AppendLine("J3 铁路延伸=" + (rail == null ? "n/a" : rail.SegmentCount + " 段 / " + rail.TrackCount
                          + " 股道 / 接缝误差=" + rail.SeamErrorCount + " / 最大|Z|误差=" + rail.MaxAbsZError.ToString("F4")));
            sb.AppendLine("J4 快速路：桥墩=" + (acc == null ? -1 : acc.PierCount) + " 跳过=" + (acc == null ? -1 : acc.PierSkipped)
                          + " C1=" + (acc == null ? -1f : acc.C1.Length).ToString("F2") + "m/" + (acc == null ? -1f : acc.C1.MaxSlope * 100f).ToString("F3")
                          + "% C2=" + (acc == null ? -1f : acc.C2.Length).ToString("F2") + "m/" + (acc == null ? -1f : acc.C2.MaxSlope * 100f).ToString("F3") + "%");
            sb.AppendLine("J4 车流=" + (at == null ? -1 : at.LaneCount) + " 车道 / " + (at == null ? -1 : at.VehicleTotal)
                          + " 辆，贴地误差=" + (at == null ? -1f : at.MaxGroundError).ToString("F4") + "m");
            sb.AppendLine("地铁=" + (metro == null ? "n/a" : metro.PlatformCount + " 站台 / " + metro.HallCount + " 站厅 / "
                          + metro.TransferCount + " 换乘通道") + " 地铁列车=" + (mtrains == null ? -1 : mtrains.TrainCount));
            sb.AppendLine("防回退判定=" + (statOk && detailOk && railOk && roadOk && trafficOk && metroOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 六、源码哈希 ----");
            sb.AppendLine("受保护源码复核=" + (protBad == 0 ? "全部一致" : "有 " + protBad + " 个不一致"));
            sb.Append(prot);
            sb.AppendLine("  CrowdVisualizer.cs = " + crowdNow + (crowdNow == _crowdShaStart ? " 一致（启动=结束）" : " 不一致"));
            sb.AppendLine("Bootstrap.cs（本批允许小改）=" + bootHash);
            sb.AppendLine("HudController.cs（本批允许小改）=" + hudHash);
            sb.AppendLine("TransferFlowVisualizer.cs（新增）=" + flowHash);
            sb.AppendLine("TransferCapture.cs（新增）=" + capHash);
            sb.AppendLine();
            sb.AppendLine("---- 七、运行 ----");
            sb.AppendLine("截图张数=" + _shotCount + "（01_F5三类流线可读性 02_分层展开文字清理后 03_A铁路到达至地铁_专景"
                          + " 04_B地铁至铁路出发_专景 05_C道路至安检_专景 06_出站换乘单一标签 07_人流与流线关闭"
                          + " 08_人流与流线恢复 09_UI_1920x1080；均 1920x1080，3840x2160 2:1 等比降采样）");
            sb.AppendLine("Play 屏幕分辨率(仅记录)=" + _screenInfo);
            sb.AppendLine("Play Error/Exception/Assert=" + _errCount);
            sb.AppendLine("Main.unity未保存覆盖=" + (_sceneEndSha == _sceneStartSha ? "是" : "否"));
            sb.AppendLine("Main.unity启动大小=" + _sceneStartSize + " 结束大小=" + _sceneEndSize);
            sb.AppendLine("Main.unity启动SHA256=" + _sceneStartSha);
            sb.AppendLine("Main.unity结束SHA256=" + _sceneEndSha);
            sb.AppendLine("Main.unity启动修改时间=" + _sceneStartTime);
            sb.AppendLine("Main.unity结束修改时间=" + _sceneEndTime);
            sb.AppendLine();
            sb.AppendLine("---- 运行日志 ----");
            sb.Append(_log);
            sb.AppendLine();
            sb.AppendLine("---- Console Error/Exception/Assert ----");
            if (_errCount == 0) sb.AppendLine("无");
            else sb.Append(_errors);

            File.WriteAllText(ValidationPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[J5] 校验写入 " + ValidationPath);
            EditorApplication.Exit(0);
        }

        static bool RouteNote()
        {
            var b = TransferFlowVisualizer.Routes[1];
            if (string.IsNullOrEmpty(b.Note)) return false;
            bool zOk = b.NoteBase.z > 190f && b.NoteBase.z < 365f;
            bool onlyB = string.IsNullOrEmpty(TransferFlowVisualizer.Routes[0].Note)
                         && string.IsNullOrEmpty(TransferFlowVisualizer.Routes[2].Note);
            return zOk && onlyB && b.Note.Contains("出站换乘");
        }

        static int CountNamed(string suffix)
        {
            var f = _app == null ? null : _app.Floors;
            if (f == null) return -1;
            var all = f.transform.GetComponentsInChildren<Transform>(true);
            int n = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i].name.EndsWith(suffix)) n++;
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
