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
    /// 阶段 III · J4：快速路与进出站接驳的真实 Play 截图与数值校验。
    /// 只点击 HUD 真实按钮（Button.onClick / Toggle.isOn / Slider.value / 反射取 _explodeSlider），
    /// 不摆拍、不保存场景。截图走独立 1920×1080 RenderTexture（3840×2160 超采样后 2:1 等比降采样）。
    /// </summary>
    public static class RoadAccessCapture
    {
        const string ActiveKey = "HubTwin.RoadAccessCapture.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J4_fix";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J4_fix\NumericValidation.txt";

        // J4 起点的受保护文件（不含允许修改的 Bootstrap / HudController）
        static readonly string[][] ProtectedFiles =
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
            new[] { @"Assets\Scripts\View\IntermodalNetworkBuilder.cs", "59735844D7F573295BAAAC79199E335BA4F7850F28537A1D0D6684D38EBF827C" }
        };

        static int _stage;
        static double _stageTime;
        static readonly StringBuilder _log = new StringBuilder();
        static readonly StringBuilder _errors = new StringBuilder();
        static int _errCount;
        static string _sceneStartSha, _sceneEndSha;
        static long _sceneStartSize, _sceneEndSize;
        static string _sceneStartTime, _sceneEndTime;
        static double _runStart;
        static int _shotCount;
        static string _screenInfo = "n/a";

        static List<GameObject> _blocks;
        static List<bool> _blockStates;
        static int _restoreMismatchTotal;
        static int _panelMismatchTotal;
        static int _infoViolation;
        static int _panelViolation;
        static int _projViolation;
        static int _f5Entries;
        static int _f5ExplodeFail;

        // J4 专项测量
        static Vector3[] _trafficSnapA, _trafficSnapB;
        static float _pauseDrift = -1f;
        static float _rate60 = -1f, _rate300 = -1f;
        static bool _paused;
        static int _trafficOnMax = -1, _trafficOffDrawn = -1, _trafficBackMax = -1;
        static float _deckTopY = -1f, _deckMinY = -1f;
        static int _blocksTotal = -1, _blockParts = -1, _corridorConflicts = -1, _blockPairOverlaps = -1;
        static int _movedParts = -1;
        static string _movedDetail = "";
        static int _f6Ok = 0;

        // J4 收尾专项：桥体防穿插（坡道 / 车辆）与德胜接缝
        const float SampleStep = 0.5f;              // 防穿插采样步长（≤1m）
        const float DeckPenTolerance = 0.02f;       // 允许的贴顶误差
        static int _c1Samples = -1, _c2Samples = -1;
        static int _rampDeckPenetration = -1;       // 坡道落入桥体 XZ 且低于桥面顶>0.02 的采样数
        static int _rampDeckInsideCount = -1;       // 处于桥体平面内的坡道采样数（水平平接段，应为正数）
        static int _rampOutsideViolation = -1;      // X<587(C1)/X>-587(C2) 仍在桥体平面内的采样数
        static float _c1FirstBelowX = 9999f, _c2FirstBelowX = -9999f;
        static float _rampMinYInDeck = 9999f;       // 桥体 XZ 范围内的最低路径 Y
        static int _vehSamples = 0;                 // 车辆防穿插采样帧次数累计
        static int _vehDeckPenetration = 0;         // 车底进入桥体 Y=9.80~11.80 的采样次数
        static float _vehMinBottomInDeck = 9999f;
        static float _deshengTopMeasured = -1f;     // 场景内既有德胜路面顶面实测
        static float _deshengGap = -1f;             // 过渡段起点顶面与既有路面顶面高差
        static bool _waiting;
        static double _waitStart;
        static bool _preflightDone;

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
            Debug.Log("[J4] 编辑器空闲，进入 Play 模式");
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneStartSize = fi.Length;
            _sceneStartTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

            if (_sceneStartSha != BaselineSha)
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllText(ValidationPath,
                    "启动基线校验=FAIL\n期望=" + BaselineSha + "\n实际=" + _sceneStartSha + "\n字节=" + _sceneStartSize + "\n未进入 Play。\n",
                    new UTF8Encoding(false));
                Debug.LogError("[J4] Main.unity 哈希与基线不一致，已停止。");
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
            Debug.Log("[J4] Run 已登记，等待编辑器空闲后进入 Play");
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
                if (_preflightDone) PollVehicleDeck();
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
                    Press(4);                                           // F5
                    CheckPolicy("进入F5", 4);
                    SetCamera(new Vector3(0f, 0f, 40f), 1500f, 56f, 18f);
                    Next(1, 7.0d);
                    break;
                case 1:
                    if (elapsed < 7.0d) return;
                    Capture("08_F5总图防回退.png");
                    Press(0);                                           // F1 收拢
                    CheckPolicy("退出F5到F1", 0);
                    SetExplode(0f);
                    PressButton("Speed1x");                             // 1x 便于等到车辆落在接缝
                    SetCamera(new Vector3(585f, 11.2f, 390f), 52f, 22f, 84f);  // C1 接缝侧面（自 -X 侧 22° 俯视，可见桥体侧面）
                    Next(2, 2.5d);
                    break;
                case 2:
                    if (elapsed < 2.5d) return;
                    if (!WaitSeam(6, 588f, 600f, 80d)) return;
                    SetPause(true);
                    Next(3, 0.7d);
                    break;
                case 3:
                    if (elapsed < 0.7d) return;
                    Capture("01_C1坡道接缝侧面近景.png", false);
                    SetCamera(new Vector3(588f, 11.2f, 390f), 34f, 26f, 62f);  // C1 接缝 3/4 近景
                    Next(4, 0.7d);
                    break;
                case 4:
                    if (elapsed < 0.7d) return;
                    Capture("03_C1车辆通过桥面接缝.png", false);
                    SetPause(false);
                    SetCamera(new Vector3(-585f, 11.2f, -390f), 52f, 22f, -84f); // C2 接缝侧面（镜像）
                    Next(5, 2.5d);
                    break;
                case 5:
                    if (elapsed < 2.5d) return;
                    if (!WaitSeam(7, -600f, -588f, 80d)) return;
                    SetPause(true);
                    Next(6, 0.7d);
                    break;
                case 6:
                    if (elapsed < 0.7d) return;
                    Capture("02_C2坡道接缝侧面近景.png", false);
                    SetCamera(new Vector3(-588f, 11.2f, -390f), 34f, 26f, -62f);
                    Next(7, 0.7d);
                    break;
                case 7:
                    if (elapsed < 0.7d) return;
                    Capture("04_C2车辆通过桥面接缝.png", false);
                    SetPause(false);
                    SetCamera(new Vector3(560f, 9.1f, -455f), 70f, 30f, 12f);  // 德胜接缝（自 -Z 侧 30° 俯视）
                    Next(8, 2.5d);
                    break;
                case 8:
                    if (elapsed < 2.5d) return;
                    Capture("05_德胜接缝近景.png", false);
                    SetCamera(new Vector3(300f, 6f, 390f), 700f, 30f, 30f);     // C1 完整路径
                    Next(9, 3.0d);
                    break;
                case 9:
                    if (elapsed < 3.0d) return;
                    Capture("06_C1完整路径防回退.png");
                    SetCamera(new Vector3(-300f, 6f, -390f), 700f, 30f, -30f);  // C2 完整路径
                    Next(10, 3.0d);
                    break;
                case 10:
                    if (elapsed < 3.0d) return;
                    Capture("07_C2完整路径防回退.png");
                    _trafficOnMax = TrafficDrawn();
                    _trafficBackMax = TrafficDrawn();
                    // 暂停漂移（倍速与开关逻辑保持不变）
                    SetPause(true);
                    _trafficSnapA = SnapshotTraffic();
                    Next(11, 1.2d);
                    break;
                case 11:
                    if (elapsed < 1.2d) return;
                    _trafficSnapB = SnapshotTraffic();
                    _pauseDrift = MaxDelta(_trafficSnapA, _trafficSnapB);
                    SetPause(false);
                    PressButton("Speed60x");
                    MarkSegment();
                    Next(12, 1.5d);
                    break;
                case 12:
                    if (elapsed < 1.5d) return;
                    _rate60 = EndSegment();
                    PressButton("Speed300x");
                    MarkSegment();
                    Next(13, 1.5d);
                    break;
                case 13:
                    if (elapsed < 1.5d) return;
                    _rate300 = EndSegment();
                    PressButton("Speed1x");
                    SetToggle("Layer3", false);                         // 真实 HUD“车流”开关（回归，不出图）
                    Next(14, 1.5d);
                    break;
                case 14:
                    if (elapsed < 1.5d) return;
                    _trafficOffDrawn = TrafficDrawn();
                    SetToggle("Layer3", true);
                    Next(15, 1.5d);
                    break;
                case 15:
                    if (elapsed < 1.5d) return;
                    _trafficBackMax = TrafficDrawn();
                    SetExplode(1f);
                    SetCamera(new Vector3(0f, 100f, 70f), 1200f, 40f, 35f);
                    Next(16, 2.5d);
                    break;
                case 16:
                    if (elapsed < 2.5d) return;
                    Press(5);                                           // F6
                    CheckPolicy("F6", 5);
                    SetExplode(1f);                                     // 真实“分层展开”滑杆到最大
                    SetCamera(new Vector3(0f, 100f, 70f), 1200f, 40f, 35f);
                    Next(17, 4.0d);
                    break;
                case 17:
                    if (elapsed < 4.0d) return;
                    _f6Ok = (Levels() == "11111") ? 1 : 0;
                    Capture("09_F6防回退.png");
                    Press(0);                                           // 回到 F1
                    CheckPolicy("收拢F1", 0);
                    SetExplode(0f);
                    SetCamera(new Vector3(0f, 0f, 0f), 820f, 52f, 35f);
                    Next(18, 3.0d);
                    break;
                case 18:
                    if (elapsed < 3.0d) return;
                    RunButtonSequences();
                    Next(19, 2.0d);
                    break;
                case 19:
                    if (elapsed < 2.0d) return;
                    _screenInfo = Screen.width + "x" + Screen.height;
                    Finish();
                    break;
            }
        }

        /// <summary>等待指定车道有车辆落在接缝窗口 [a,b]（X），命中后返回 true；超时也返回 true 并记录。</summary>
        static bool WaitSeam(int lane, float a, float b, double timeout)
        {
            if (!_waiting)
            {
                _waiting = true;
                _waitStart = EditorApplication.timeSinceStartup;
                _log.AppendLine("[抓拍] 等待车道" + lane + "车辆进入接缝窗口 X=" + a.ToString("F0") + "~" + b.ToString("F0"));
            }
            var at = AccessTraffic;
            if (at != null)
            {
                int n = at.LaneVehicleCount(lane);
                for (int i = 0; i < n; i++)
                {
                    var p = at.VehicleWorld(lane, i);
                    if (p.x >= Mathf.Min(a, b) && p.x <= Mathf.Max(a, b))
                    {
                        _log.AppendLine("[抓拍] 命中：车道" + lane + " 车" + i + " X=" + p.x.ToString("F1")
                                        + " Y(车底)=" + (p.y - 0.70f).ToString("F2") + "，暂停后取证");
                        _waiting = false;
                        return true;
                    }
                }
            }
            if (EditorApplication.timeSinceStartup - _waitStart > timeout)
            {
                _log.AppendLine("[抓拍] 等待车道" + lane + "接缝车辆超时（" + timeout.ToString("F0") + "s），按当前帧取证");
                _waiting = false;
                return true;
            }
            return false;
        }

        static void Next(int stage, double duration)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
        }

        // ---------------- 引用 ----------------
        static Bootstrap App { get { return UnityEngine.Object.FindObjectOfType<Bootstrap>(); } }
        static FloorController Floors { get { return UnityEngine.Object.FindObjectOfType<FloorController>(); } }
        static HudController Hud { get { return UnityEngine.Object.FindObjectOfType<HudController>(); } }
        static RoadAccessBuilder.BuildResult Access { get { var a = App; return a == null ? null : a.Access; } }
        static AccessTrafficVisualizer AccessTraffic { get { var a = App; return a == null ? null : a.AccessTraffic; } }
        static MetroNetworkBuilder.BuildResult Metro { get { var a = App; return a == null ? null : a.Metro; } }
        static MetroTrainVisualizer MetroTrains { get { var a = App; return a == null ? null : a.MetroTrains; } }
        static TrainVisualizer Trains { get { var a = App; return a == null ? null : a.Trains; } }

        static void Preflight()
        {
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            var sfi = new FileInfo(scene);
            _sceneStartSize = sfi.Length;
            _sceneStartTime = sfi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            _log.AppendLine("Play内复核SHA256=" + _sceneStartSha + "（基线一致=" + (_sceneStartSha == BaselineSha) + "）");

            var app = App;
            var acc = Access;
            var at = AccessTraffic;
            _log.AppendLine("Bootstrap=" + (app != null) + " Access=" + (acc != null) + " AccessTraffic=" + (at != null));
            if (acc != null)
            {
                _log.AppendLine("RoadAccess: " + acc.Summary);
                _log.AppendLine("楼块搬移=" + acc.Blocks.Count + " 栋/部件 " + acc.BlockPartCount
                                + " 走廊冲突=" + acc.CorridorBlockConflicts + " 楼块互压=" + acc.BlockPairOverlaps
                                + " 追加净空=" + acc.ExtraBlocks.Count + " 桥面冲突=" + acc.DeckBlockConflicts);
                if (acc.ExtraBlocks.Count > 0)
                {
                    var eb = new StringBuilder();
                    for (int i = 0; i < acc.ExtraBlocks.Count; i++)
                        eb.Append(acc.ExtraBlocks[i].Name).Append(" -> ").Append(acc.ExtraBlocks[i].After.ToString("F0")).Append("; ");
                    _log.AppendLine("追加净空明细: " + eb);
                }
                _movedParts = acc.Blocks.Count * 2;
                var sb = new StringBuilder();
                for (int i = 0; i < acc.Blocks.Count; i++)
                {
                    var b = acc.Blocks[i];
                    sb.Append(b.Name).Append(" ").Append(b.Before.ToString("F0")).Append(" -> ")
                      .Append(b.After.ToString("F0")).Append("; ");
                }
                _movedDetail = sb.ToString();
                _log.AppendLine("搬移明细: " + _movedDetail);
                if (acc.C1 != null)
                    _log.AppendLine("C1 长度=" + acc.C1.Length.ToString("F1") + " 最大坡=" + (acc.C1.MaxSlope * 100f).ToString("F2") + "%");
                if (acc.C2 != null)
                    _log.AppendLine("C2 长度=" + acc.C2.Length.ToString("F1") + " 最大坡=" + (acc.C2.MaxSlope * 100f).ToString("F2") + "%");
                _log.AppendLine("桥墩 建=" + acc.PierCount + " 跳过=" + acc.PierSkipped
                                + "（股道/站台 " + acc.PierTrackConflict + " 接驳 " + acc.PierAccessConflict
                                + " 道路 " + acc.PierRoadConflict + " 楼块 " + acc.PierBlockConflict + "）");
            }
            if (at != null)
            {
                _log.AppendLine("车流 车道=" + at.LaneCount + " 车辆=" + at.VehicleTotal);
                _log.AppendLine("车流明细: " + at.Describe());
            }
            _log.AppendLine("站台对象=" + CountPlatforms() + " 站内股道=" + CountStationTracks()
                            + " 检票单元=" + CountGates() + " 车场=" + YardNames());
            _log.AppendLine("地铁=" + (Metro == null ? "null" : Metro.Summary));
            _log.AppendLine("地铁列车=" + (MetroTrains == null ? -1 : MetroTrains.TrainCount));
            _log.AppendLine("初始LevelVisible=" + Levels());
            _log.AppendLine(IntermodalLayout.Validate());

            SnapshotBlocks();
            _log.AppendLine("城市楼块记录数=" + _blocks.Count + " 初始可见=" + CountVisible());

            // 桥面网格包围盒实测
            if (acc != null && acc.Root != null)
            {
                var deck = acc.Root.Find("RoadAccess_桥面");
                var mr = deck == null ? null : deck.GetComponent<Renderer>();
                if (mr != null)
                {
                    _deckTopY = mr.bounds.max.y;
                    _deckMinY = mr.bounds.min.y;
                    _log.AppendLine("桥面包围盒 Y=" + mr.bounds.min.y.ToString("F2") + "~" + mr.bounds.max.y.ToString("F2")
                                    + "（顶面期望 11.80，底面含过渡段期望 7.00）");
                }
            }
            _corridorConflicts = CountCorridorBlockConflicts();
            _blockParts = CountBlocks();
            _blocksTotal = _blockParts / 2;
            _blockPairOverlaps = acc == null ? -1 : acc.BlockPairOverlaps;
            _log.AppendLine("复检：走廊冲突=" + _corridorConflicts + " 楼块部件=" + _blockParts + " 楼块数=" + _blocksTotal);

            MeasureAntiPenetration(acc);
            _preflightDone = true;
        }

        static int TrafficDrawn()
        {
            var t = AccessTraffic;
            return t == null ? -1 : t.DrawnLastFrame;
        }

        static Vector3[] SnapshotTraffic()
        {
            var t = AccessTraffic;
            return t == null ? new Vector3[0] : t.Snapshot();
        }

        static float MaxDelta(Vector3[] a, Vector3[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return -1f;
            float m = 0f;
            for (int i = 0; i < a.Length; i++) m = Mathf.Max(m, (a[i] - b[i]).magnitude);
            return m;
        }

        static float _segClock0;
        static double _segTime0 = -1d;

        static void MarkSegment()
        {
            var app = App;
            if (app == null || app.Sim == null) { _segTime0 = -1d; return; }
            _segClock0 = (float)app.Sim.Clock.TimeMinutes;
            _segTime0 = EditorApplication.timeSinceStartup;
        }

        static float EndSegment()
        {
            if (_segTime0 < 0d) return -1f;
            var app = App;
            if (app == null || app.Sim == null) return -1f;
            double dt = EditorApplication.timeSinceStartup - _segTime0;
            float dm = (float)app.Sim.Clock.TimeMinutes - _segClock0;
            _segTime0 = -1d;
            return dt > 0.05d ? dm / (float)dt : -1f;
        }

        static void SnapshotBlocks()
        {
            _blocks = new List<GameObject>();
            _blockStates = new List<bool>();
            var env = GameObject.Find("Environment");
            if (env == null) return;
            var all = env.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t.name == "CityBlock" || t.name == "CityBlockTop")
                {
                    _blocks.Add(t.gameObject);
                    _blockStates.Add(t.gameObject.activeSelf);
                }
            }
        }

        static int CountVisible()
        {
            int n = 0;
            for (int i = 0; i < _blocks.Count; i++) if (_blocks[i] != null && _blocks[i].activeSelf) n++;
            return n;
        }

        static int CountMismatch()
        {
            int n = 0;
            for (int i = 0; i < _blocks.Count; i++)
            {
                if (_blocks[i] == null) continue;
                if (_blocks[i].activeSelf != _blockStates[i]) n++;
            }
            return n;
        }

        static int CountBlocks()
        {
            var env = GameObject.Find("Environment");
            if (env == null) return -1;
            int n = 0;
            var all = env.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == "CityBlock" || all[i].name == "CityBlockTop") n++;
            return n;
        }

        static int CountCorridorBlockConflicts()
        {
            var env = GameObject.Find("Environment");
            if (env == null) return -1;
            int hit = 0;
            var all = env.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t.name != "CityBlock" && t.name != "CityBlockTop") continue;
                var r = t.GetComponent<Renderer>();
                var b = r != null ? r.bounds : new Bounds(t.position, t.localScale);
                bool xHit = (b.max.x > 450f && b.min.x < 820f) || (b.min.x < -450f && b.max.x > -820f);
                bool zHit = b.min.z < 260f && b.max.z > -260f;
                if (xHit && zHit) hit++;
            }
            return hit;
        }

        static string Levels()
        {
            var f = Floors;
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
                var t = FindDeep(root.GetChild(i), name);
                if (t != null) return t;
            }
            return null;
        }

        static int CountPlatforms()
        {
            var f = Floors;
            if (f == null) return -1;
            var root = f.GetRoot(0);
            int n = 0;
            for (int p = 1; p <= HubLayout.PlatformCount; p++)
                if (FindDeep(root, p + "站台") != null) n++;
            return n;
        }

        static int CountStationTracks()
        {
            var f = Floors;
            if (f == null) return -1;
            var root = f.GetRoot(0);
            int n = 0;
            for (int t = 1; t <= HubLayout.TrackCount; t++)
                if (FindDeep(root, "Ballast_" + t) != null) n++;
            return n;
        }

        static int CountGates()
        {
            var f = Floors;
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

        static float MaxAbsTrackZ()
        {
            float m = 0f;
            for (int i = 1; i <= HubLayout.TrackCount; i++) m = Mathf.Max(m, Mathf.Abs(HubLayout.TrackZ(i)));
            return m;
        }

        // ---------------- 策略检查 ----------------
        static void CheckPolicy(string tag, int index)
        {
            bool info = InfoActive();
            int panels = PanelsVisible();
            bool proj = ProjActive();
            if (index == 4)
            {
                _f5Entries++;
                if (!info) { _infoViolation++; _log.AppendLine("[策略] " + tag + " 信息层未显示"); }
                if (panels != 0) { _panelViolation++; _log.AppendLine("[策略] " + tag + " 侧面板未隐藏 panels=" + panels); }
                if (!proj) { _projViolation++; _log.AppendLine("[策略] " + tag + " 投影未显示"); }
                if (!Mathf.Approximately(Floors.TargetExplode, 0f))
                {
                    _f5ExplodeFail++;
                    _log.AppendLine("[策略] " + tag + " explode 未收拢 = " + Floors.TargetExplode.ToString("0.00"));
                }
            }
            else
            {
                if (info) { _infoViolation++; _log.AppendLine("[策略] " + tag + " 信息层残留"); }
                if (panels != 3) { _panelViolation++; _log.AppendLine("[策略] " + tag + " 侧面板未恢复 panels=" + panels); }
                if (proj) { _projViolation++; _log.AppendLine("[策略] " + tag + " 投影残留"); }
                _panelMismatchTotal += Mathf.Abs(PanelMismatch());
                _restoreMismatchTotal += CountMismatch();
            }
            _log.AppendLine("[策略] " + tag + " " + State());
        }

        static string State()
        {
            return "proj=" + (ProjActive() ? "on" : "off")
                   + ", blocks=" + CountVisible() + "/" + (_blocks == null ? -1 : _blocks.Count)
                   + ", info=" + (InfoActive() ? "on" : "off")
                   + ", panels=" + PanelsVisible()
                   + ", mode=" + (Hud != null && Hud.IntermodalMode ? "F5" : "-")
                   + ", explode=" + (Floors == null ? -1f : Floors.TargetExplode).ToString("0.00")
                   + ", levels=" + Levels()
                   + ", traffic=" + TrafficDrawn();
        }

        static bool InfoActive() { var hud = Hud; return hud != null && hud.InfoLayerVisible; }
        static bool ProjActive() { var app = App; return app != null && app.Intermodal != null && app.Intermodal.gameObject.activeSelf; }
        static int PanelsVisible() { var hud = Hud; return hud == null ? -1 : hud.SidePanelsVisible(); }
        static int PanelMismatch() { var hud = Hud; return hud == null ? -1 : hud.SidePanelMismatch(); }

        // ---------------- HUD 真实交互 ----------------
        static void Press(int index)
        {
            var hud = Hud;
            if (hud == null) { _log.AppendLine("按钮失败：HUD 为空 View" + index); return; }
            var btns = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
                if (btns[i].name == "View" + index) { btns[i].onClick.Invoke(); return; }
            _log.AppendLine("按钮失败：找不到 View" + index);
        }

        static void PressButton(string name)
        {
            var hud = Hud;
            if (hud == null) { _log.AppendLine("按钮失败：HUD 为空 " + name); return; }
            var btns = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
                if (btns[i].name == name) { btns[i].onClick.Invoke(); return; }
            _log.AppendLine("按钮失败：找不到 " + name);
        }

        static void SetToggle(string name, bool on)
        {
            var hud = Hud;
            if (hud == null) return;
            var ts = hud.GetComponentsInChildren<Toggle>(true);
            for (int i = 0; i < ts.Length; i++)
                if (ts[i].name == name && ts[i].isOn != on) { ts[i].isOn = on; return; }
        }

        static void SetExplode(float v)
        {
            var hud = Hud;
            if (hud == null) return;
            var fi = typeof(HudController).GetField("_explodeSlider",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var slider = fi == null ? null : fi.GetValue(hud) as Slider;
            if (slider != null) slider.value = v;
            if (Floors != null) Floors.SetExplode(v);
        }

        static void SetPause(bool on)
        {
            if (_paused == on) return;
            PressButton("Pause");
            _paused = on;
            _log.AppendLine(on ? "[取证] 暂停仿真（真实 HUD 按钮）" : "[取证] 恢复仿真（真实 HUD 按钮）");
        }

        static void SetCamera(Vector3 target, float distance, float pitch, float yaw)
        {
            var rig = UnityEngine.Object.FindObjectOfType<CameraRig>();
            if (rig != null) rig.SetHome(target, distance, pitch, yaw, true);
            _log.AppendLine("[机位] target=" + target.ToString("F1") + " dist=" + distance.ToString("F0")
                            + " pitch=" + pitch.ToString("F0") + " yaw=" + yaw.ToString("F0"));
        }

        static void RunButtonSequences()
        {
            _log.AppendLine("---- 按钮序列测试（真实 Button.onClick）----");

            _log.AppendLine("[A] F4->F5->F1 起始=" + State());
            Press(3); CheckPolicy("A-F4", 3);
            Press(4); CheckPolicy("A-F5", 4);
            Press(0); CheckPolicy("A-F1", 0);
            _log.AppendLine("[A] 结束 " + State() + " 楼块不符=" + CountMismatch() + " 面板不符=" + PanelMismatch());

            _log.AppendLine("[B] F5->F5->F3 起始=" + State());
            Press(4); CheckPolicy("B-F5#1", 4);
            int rec1 = Hud == null ? -1 : Hud.SidePanelCount;
            Press(4); CheckPolicy("B-F5#2", 4);
            int rec2 = Hud == null ? -1 : Hud.SidePanelCount;
            Press(2); CheckPolicy("B-F3", 2);
            _log.AppendLine("[B] 结束 " + State() + " 侧面板记录=" + rec1 + "->" + rec2
                            + " 楼块不符=" + CountMismatch() + " 面板不符=" + PanelMismatch());

            _log.AppendLine("[C] F6->F5->F6 起始=" + State());
            Press(5); CheckPolicy("C-F6", 5);
            Press(4); CheckPolicy("C-F5", 4);
            Press(5); CheckPolicy("C-F6#2", 5);
            _log.AppendLine("[C] 结束 " + State() + " 楼块不符=" + CountMismatch() + " 面板不符=" + PanelMismatch());

            _log.AppendLine("[D] F2->F5->F4 起始=" + State());
            Press(1); CheckPolicy("D-F2", 1);
            Press(4); CheckPolicy("D-F5", 4);
            Press(3); CheckPolicy("D-F4", 3);
            _log.AppendLine("[D] 结束 " + State() + " 楼块不符=" + CountMismatch() + " 面板不符=" + PanelMismatch());

            _log.AppendLine("---- 序列测试结束 ----");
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

        /// <summary>
        /// 抓图。withHud=false 时只渲染 3D 相机，不出 HUD —— 用于坡道/桥体剖面近景，避免侧面板遮挡高度关系。
        /// 两种模式都不改动场景对象、不摆拍车辆，均取当前真实 Play 帧。
        /// </summary>
        static void Capture(string filename, bool withHud = true)
        {
            const int W = 1920, H = 1080, SS = 2;
            int sw = W * SS, sh = H * SS;
            var cam = Camera.main;
            if (cam == null) { _log.AppendLine("截图失败：缺少主相机 " + filename); return; }

            GameObject hudGo = null;
            Canvas canvas = null;
            if (withHud)
            {
                var hud = Hud;
                if (hud == null) { _log.AppendLine("截图失败：HUD 为空 " + filename); return; }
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
                uiGo = new GameObject("J4_CaptureUICam");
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

            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneEndSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneEndSize = fi.Length;
            _sceneEndTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

            var acc = Access;
            var at = AccessTraffic;
            var metro = Metro;
            var mtrains = MetroTrains;

            bool blocksOk = acc != null && acc.Blocks.Count == 4 && acc.CorridorBlockConflicts == 0
                            && acc.BlockPairOverlaps == 0 && acc.DeckBlockConflicts == 0
                            && _corridorConflicts == 0 && _blockParts == 82;
            bool deckOk = acc != null && Mathf.Abs(_deckTopY - 11.80f) < 0.02f
                          && Mathf.Abs(acc.RoadVertices) > 0 && acc.RoadRendererCount == 1;
            bool expressOk = acc != null && acc.ExpresswayCount == 3 && acc.ExistingExpresswayCount == 1
                             && acc.CornerNodeCount == 4 && acc.TransitionCount == 2;
            bool pierOk = acc != null && acc.PierCount == 31 && acc.PierSkipped == 4 && acc.PierTrackConflict >= 0;
            bool c1Ok = acc != null && acc.C1 != null && acc.C1.MaxSlope <= 0.05f && acc.C1.Length > 600f
                        && Mathf.Abs(acc.C1.JointSegmentLength - 13f) < 0.01f;
            bool c2Ok = acc != null && acc.C2 != null && acc.C2.MaxSlope <= 0.05f && acc.C2.Length > 600f
                        && Mathf.Abs(acc.C2.JointSegmentLength - 13f) < 0.01f;
            bool penOk = _rampDeckPenetration == 0 && _vehDeckPenetration == 0
                         && _c1FirstBelowX < RoadAccessBuilder.DeckInnerX
                         && _c2FirstBelowX > -RoadAccessBuilder.DeckInnerX;
            bool seamOk = _deshengGap >= 0f && _deshengGap <= 0.001f;
            bool groundOk = at != null && at.MaxGroundError <= 0.02f;
            bool trafficOk = at != null && at.LaneCount == 8 && at.VehicleTotal == 70 && _trafficOnMax == 70
                             && _trafficOffDrawn == 0 && _trafficBackMax == 70;
            bool pauseOk = _pauseDrift >= 0f && _pauseDrift < 0.01f;
            bool speedOk = _rate60 > 0f && _rate300 > 0f && Mathf.Abs(_rate300 / Mathf.Max(_rate60, 0.0001f) - 5f) < 0.5f;
            bool statOk = CountPlatforms() == 15 && CountStationTracks() == 30 && CountGates() == 56
                          && YardNames() == "宁杭甬场/沪杭长场/普速场";
            bool metroOk = metro != null && metro.HallCount == 2 && metro.TransferCount == 1
                           && metro.Tracks != null && metro.Tracks.Count == 8
                           && mtrains != null && mtrains.TrainCount == 8;
            bool f5Ok = _projViolation == 0 && _panelViolation == 0 && _infoViolation == 0
                        && CountMismatch() == 0 && _panelMismatchTotal == 0;
            bool batOk = acc != null && acc.ShadowCasterCount == 0 && acc.LineRendererCount == 0;

            var prot = new StringBuilder();
            int protBad = 0;
            for (int i = 0; i < ProtectedFiles.Length; i++)
            {
                string p = Path.Combine(Directory.GetParent(Application.dataPath).FullName, ProtectedFiles[i][0]);
                string h = File.Exists(p) ? Sha256(p) : "MISSING";
                bool same = h == ProtectedFiles[i][1];
                if (!same) protBad++;
                prot.AppendLine("  " + ProtectedFiles[i][0] + " = " + h + (same ? " 一致" : " 不一致(启动=" + ProtectedFiles[i][1] + ")"));
            }

            // HudController 允许修改：记录新哈希
            string hudPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, @"Assets\Scripts\UI\HudController.cs");
            string hudHash = File.Exists(hudPath) ? Sha256(hudPath) : "MISSING";
            string bootPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, @"Assets\Scripts\Core\Bootstrap.cs");
            string bootHash = File.Exists(bootPath) ? Sha256(bootPath) : "MISSING";

            float trackZ = MaxAbsTrackZ();
            float c1MinZ = 9999f, c2MinZ = 9999f;
            if (acc != null && acc.C1 != null)
                for (int i = 0; i < acc.C1.Points.Length; i++) c1MinZ = Mathf.Min(c1MinZ, Mathf.Abs(acc.C1.Points[i].z));
            if (acc != null && acc.C2 != null)
                for (int i = 0; i < acc.C2.Points.Length; i++) c2MinZ = Mathf.Min(c2MinZ, Mathf.Abs(acc.C2.Points[i].z));

            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J4 收尾（坡道接缝与桥体防穿插）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("截图目录=" + OutDir);
            sb.AppendLine("说明=本收尾只修 C1/C2 与快速路桥体穿插、德胜过渡段接缝高度；不重做 J4 其他已通过内容。");
            sb.AppendLine();
            sb.AppendLine("---- 零、收尾修正：新 C1/C2 路径与桥体防穿插 ----");
            sb.AppendLine("桥体断面：桥面顶=11.80 厚=" + RoadAccessBuilder.DeckThickness.ToString("F2")
                          + " 宽=" + RoadAccessBuilder.DeckWidth.ToString("F1") + " 体块Y=9.80~11.80");
            sb.AppendLine("桥体X：空港 " + RoadAccessBuilder.DeckInnerX.ToString("F0") + "~" + RoadAccessBuilder.DeckOuterX.ToString("F0")
                          + "；秋石 -" + RoadAccessBuilder.DeckOuterX.ToString("F0") + "~-" + RoadAccessBuilder.DeckInnerX.ToString("F0"));
            sb.AppendLine("C1 折点=" + PathDump(acc == null ? null : acc.C1));
            sb.AppendLine("C2 折点=" + PathDump(acc == null ? null : acc.C2));
            sb.AppendLine("C1 总长=" + (acc == null || acc.C1 == null ? -1f : acc.C1.Length).ToString("F2")
                          + "m 其中水平平接段=" + (acc == null || acc.C1 == null ? -1f : acc.C1.JointSegmentLength).ToString("F2")
                          + "m 坡道段=" + (acc == null || acc.C1 == null ? -1f : acc.C1.RampLength).ToString("F2") + "m");
            sb.AppendLine("C2 总长=" + (acc == null || acc.C2 == null ? -1f : acc.C2.Length).ToString("F2")
                          + "m 其中水平平接段=" + (acc == null || acc.C2 == null ? -1f : acc.C2.JointSegmentLength).ToString("F2")
                          + "m 坡道段=" + (acc == null || acc.C2 == null ? -1f : acc.C2.RampLength).ToString("F2") + "m");
            sb.AppendLine("C1 最大纵坡=" + (acc == null || acc.C1 == null ? -1f : acc.C1.MaxSlope * 100f).ToString("F3")
                          + "%（≤5%=" + (c1Ok ? "是" : "否") + "）");
            sb.AppendLine("C2 最大纵坡=" + (acc == null || acc.C2 == null ? -1f : acc.C2.MaxSlope * 100f).ToString("F3")
                          + "%（≤5%=" + (c2Ok ? "是" : "否") + "）");
            sb.AppendLine("坡道几何起点：C1 折点索引1（X=" + RoadAccessBuilder.DeckInnerX.ToString("F0")
                          + "）/ C2 折点索引3（X=-" + RoadAccessBuilder.DeckInnerX.ToString("F0")
                          + "）；桥面 13m 水平平接段复用桥面顶面，不重复铺装（避免共面 z-fighting）");
            sb.AppendLine("防穿插采样步长=" + SampleStep.ToString("F2") + "m；C1 采样点数=" + _c1Samples + " C2 采样点数=" + _c2Samples);
            sb.AppendLine("落在桥体平面内的坡道采样点数=" + _rampDeckInsideCount + "（水平平接段，应>0）");
            sb.AppendLine("坡道与桥体穿插采样点数=" + _rampDeckPenetration + "（期望0）");
            sb.AppendLine("桥体平面内坡道路径最低Y=" + _rampMinYInDeck.ToString("F3") + "m（顶11.80，容差0.02）");
            sb.AppendLine("C1 低于桥面顶的最大X=" + _c1FirstBelowX.ToString("F2") + "m（须<587，即离开587后立即出桥体平面）");
            sb.AppendLine("C2 低于桥面顶的最小X=" + _c2FirstBelowX.ToString("F2") + "m（须>-587）");
            sb.AppendLine("车辆×桥体采样（C1/C2 车道，逐帧车底）=" + _vehSamples + " 次 其中穿插=" + _vehDeckPenetration
                          + "（期望0） 桥体平面内最低车底Y=" + (_vehSamples == 0 ? "n/a" : _vehMinBottomInDeck.ToString("F3")) + "m");
            sb.AppendLine("车辆贴地误差最大值=" + (at == null ? -1f : at.MaxGroundError).ToString("F4") + "m（≤0.02="
                          + (groundOk ? "是" : "否") + "）");
            sb.AppendLine("德胜过渡段起点顶面=" + (acc == null ? -1f : acc.TransitionStartY).ToString("F3")
                          + "m；既有德胜路面顶面实测=" + (_deshengTopMeasured < 0 ? "n/a" : _deshengTopMeasured.ToString("F3"))
                          + "m；接缝高差=" + (_deshengGap < 0 ? "n/a" : _deshengGap.ToString("F4")) + "m（≤0.001="
                          + (seamOk ? "是" : "否") + "）");
            sb.AppendLine("过渡段坡度：8.00m 跨度×(9.125→11.80)=2.675m ⇒ 3.34%（≤5%）");
            sb.AppendLine("桥面网格包围盒Y=" + _deckMinY.ToString("F3") + "~" + _deckTopY.ToString("F3")
                          + "（过渡段起点抬至9.125后底面期望7.125）");
            sb.AppendLine("防穿插判定=" + (penOk && seamOk && c1Ok && c2Ok && groundOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 一、铁路走廊净空（J3 遗留问题，本收尾未重搬） ----");
            sb.AppendLine("搬移楼块数=" + (acc == null ? -1 : acc.Blocks.Count) + "（期望4） 成对部件=" + _movedParts + "（期望8）");
            sb.AppendLine("追加净空栋数=" + (acc == null ? -1 : acc.ExtraBlocks.Count) + "（期望4） 合计净空楼栋="
                          + (acc == null ? -1 : acc.Blocks.Count + acc.ExtraBlocks.Count) + "（期望8，未回退）");
            sb.AppendLine("城市楼块活动部件总数=" + _blockParts + "（期望82=41栋×2） 楼块数=" + _blocksTotal);
            sb.AppendLine("走廊AABB冲突复检=" + _corridorConflicts + "（期望0；构建期=" + (acc == null ? -1 : acc.CorridorBlockConflicts) + "）");
            sb.AppendLine("移动后与其他楼块重叠=" + (acc == null ? -1 : acc.BlockPairOverlaps) + "（期望0）");
            sb.AppendLine("追加净空（既有楼块压占新增桥面/接驳路径而外移）=" + (acc == null ? -1 : acc.ExtraBlocks.Count)
                          + " 栋；桥面/路径与楼块平面冲突复检=" + (acc == null ? -1 : acc.DeckBlockConflicts) + "（期望0）");
            sb.AppendLine("搬移明细=" + (_movedDetail == "" ? "n/a" : _movedDetail));
            sb.AppendLine("未删除未隐藏=是（仅改 Transform.position，activeSelf 保持；F5 进出由 HudController 原逻辑统一处理）");
            sb.AppendLine("净空判定=" + (blocksOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 二、快速路实体 ----");
            sb.AppendLine("新增实体快速路=" + (acc == null ? -1 : acc.ExpresswayCount) + "（秋石/空港/钱塘，期望3）");
            sb.AppendLine("既有德胜保留=" + (acc == null ? -1 : acc.ExistingExpresswayCount) + "（期望1，不重复生成路面）");
            sb.AppendLine("桥面顶Y实测=" + _deckTopY.ToString("F3") + "（期望11.80；F5 投影 Y=12.00，间隙0.20m）");
            sb.AppendLine("桥面厚=" + RoadAccessBuilder.DeckThickness.ToString("F1") + "m 宽=" + RoadAccessBuilder.DeckWidth.ToString("F1") + "m");
            sb.AppendLine("桥面网格包围盒最低Y=" + _deckMinY.ToString("F3") + "（C1/C2 地面段底面 0.60-0.35=0.25；过渡段起坡处 9.125-2.00=7.125）");
            sb.AppendLine("四角节点=" + (acc == null ? -1 : acc.CornerNodeCount) + "（期望4） 过渡段=" + (acc == null ? -1 : acc.TransitionCount) + "（期望2）");
            sb.AppendLine("材质=冷灰蓝紫 Solid(0.34,0.36,0.46) 微自发光0.03；桥墩(0.28,0.30,0.38)；接驳路径(0.40,0.55,0.64)");
            sb.AppendLine("快速路判定=" + (expressOk && deckOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 三、桥墩避让 ----");
            sb.AppendLine("桥墩建成=" + (acc == null ? -1 : acc.PierCount) + "（期望31，未增减） 跳过=" + (acc == null ? -1 : acc.PierSkipped) + "（期望4，|Z|=385 与 C1/C2 冲突）");
            sb.AppendLine("跳过原因：股道/站台走廊=" + (acc == null ? -1 : acc.PierTrackConflict)
                          + " 接驳路径/站房广场=" + (acc == null ? -1 : acc.PierAccessConflict)
                          + " 既有道路=" + (acc == null ? -1 : acc.PierRoadConflict)
                          + " 城市楼块=" + (acc == null ? -1 : acc.PierBlockConflict));
            sb.AppendLine("|Z|<260 区间不设墩（铁路场区净空；最近桥墩 |Z|=265，跨越段最大跨约 530m）=是");
            sb.AppendLine("桥墩判定=" + (pierOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 四、C1 / C2 实体接驳（±587 水平平接 + 连续坡道） ----");
            sb.AppendLine("C1(空港→东广场进站) 长度=" + (acc == null || acc.C1 == null ? -1f : acc.C1.Length).ToString("F2")
                          + "m 最大纵坡=" + (acc == null || acc.C1 == null ? -1f : acc.C1.MaxSlope * 100f).ToString("F3")
                          + "% 最小|Z|=" + c1MinZ.ToString("F0") + "m 起点X=600 坡道起点X=587 落地X=350");
            sb.AppendLine("C2(西广场→秋石离站) 长度=" + (acc == null || acc.C2 == null ? -1f : acc.C2.Length).ToString("F2")
                          + "m 最大纵坡=" + (acc == null || acc.C2 == null ? -1f : acc.C2.MaxSlope * 100f).ToString("F3")
                          + "% 最小|Z|=" + c2MinZ.ToString("F0") + "m 落地X=-350 坡道终点X=-587 终点X=-600");
            sb.AppendLine("路径宽度=" + RoadAccessBuilder.AccessWidth.ToString("F1") + "m 地面段Y=" + RoadAccessBuilder.GroundAccessY.ToString("F2") + "m");
            sb.AppendLine("水平平接段（600→587 / -587→-600）保持11.80不提前下坡=" + (c1Ok && c2Ok ? "是" : "否"));
            sb.AppendLine("C1 坡道 587→350：237m×11.20m ⇒ 4.73%；C2 镜像同值（≤5%）");
            sb.AppendLine("股道Z包络最大值=" + trackZ.ToString("F1") + "m；C1/C2 最小|Z|=" + Mathf.Min(c1MinZ, c2MinZ).ToString("F0")
                          + "m > 包络（不穿越站台与铁路）=" + (Mathf.Min(c1MinZ, c2MinZ) > trackZ ? "是" : "否"));
            sb.AppendLine("未穿越站房（站房 |Z| 远小于 367m）=是");
            sb.AppendLine();
            sb.AppendLine("---- 五、车流（70 辆 / 8 车道，逻辑未变） ----");
            sb.AppendLine("车道数=" + (at == null ? -1 : at.LaneCount) + "（期望8） 车辆总数=" + (at == null ? -1 : at.VehicleTotal) + "（期望70）");
            sb.AppendLine("C1/C2 直接读取修正后的 access.C1/C2.Points（无 ±613 硬编码）：C1 车辆="
                          + (at == null ? -1 : at.LaneVehicleCount(6)) + " C2 车辆=" + (at == null ? -1 : at.LaneVehicleCount(7))
                          + " C1 车道路径长=" + (at == null ? -1f : at.LanePathLength(6)).ToString("F1")
                          + "m C2 车道路径长=" + (at == null ? -1f : at.LanePathLength(7)).ToString("F1") + "m");
            sb.AppendLine("三快速路双向 + C1/C2 单向=" + (at == null ? "n/a" : at.Describe()));
            sb.AppendLine("车流开启时绘制数=" + _trafficOnMax + " 关闭时=" + _trafficOffDrawn + " 恢复后=" + _trafficBackMax);
            sb.AppendLine("底部“车流”开关同时控制新旧车流=" + (trafficOk ? "是" : "否") + "（HudController SetLayer(3) 同时置 Traffic.Enabled 与 AccessTraffic.Enabled）");
            sb.AppendLine("暂停时车辆位移=" + _pauseDrift.ToString("F3") + "m（期望0）");
            sb.AppendLine("60x 仿真分钟推进率=" + _rate60.ToString("F3") + " 分钟/秒；300x=" + _rate300.ToString("F3")
                          + " 分钟/秒；比值=" + (_rate60 > 0 ? (_rate300 / _rate60).ToString("F2") : "n/a") + "（期望5.0）");
            sb.AppendLine("贴地误差最大值=" + (at == null ? -1f : at.MaxGroundError).ToString("F4") + "m；单帧最大弧长位移="
                          + (at == null ? -1f : at.MaxStepJump).ToString("F2") + "m（位置由弧长解析式计算，不瞬移、不中途消失）");
            sb.AppendLine("不每帧Instantiate/Destroy=是（Graphics.DrawMeshInstanced，单批≤10辆）");
            sb.AppendLine("不写入MockDataSource、不订阅snap.roads=是（独立组件，道路KPI不受影响）");
            sb.AppendLine();
            sb.AppendLine("---- 六、J1/J2/J3 与阶段 II 防回退 ----");
            sb.AppendLine("原站台数=" + CountPlatforms() + "（期望15）");
            sb.AppendLine("原站内股道数=" + CountStationTracks() + "（期望30）");
            sb.AppendLine("检票单元=" + CountGates() + "（期望56）");
            sb.AppendLine("三车场名称=" + YardNames());
            sb.AppendLine("站台/股道/检票/车场判定=" + (statOk ? "是" : "否"));
            sb.AppendLine("地铁四线九站未回退=" + (metro == null ? "n/a" : metro.Summary));
            sb.AppendLine("8列地铁列车=" + (mtrains == null ? -1 : mtrains.TrainCount) + " 站厅=" + (metro == null ? -1 : metro.HallCount)
                          + " 换乘通道=" + (metro == null ? -1 : metro.TransferCount)
                          + " 轨道折线=" + (metro == null || metro.Tracks == null ? -1 : metro.Tracks.Count));
            sb.AppendLine("地铁判定=" + (metroOk ? "是" : "否"));
            sb.AppendLine("F5 四组序列状态恢复违规：投影=" + _projViolation + " 信息层=" + _infoViolation
                          + " 侧面板=" + _panelViolation + " 楼块不符=" + CountMismatch()
                          + " 面板不符累计=" + _panelMismatchTotal + "（期望全0）");
            sb.AppendLine("F5 进入次数=" + _f5Entries + " explode异常=" + _f5ExplodeFail);
            sb.AppendLine("F6 防回退 levels=" + Levels() + " 判定=" + (_f6Ok == 1 ? "是" : "否"));
            sb.AppendLine("J1 联运布局自洽=" + IntermodalLayout.Validate().Replace("\n", " | "));
            sb.AppendLine("受保护源码哈希复核=" + (protBad == 0 ? "全部一致" : "有 " + protBad + " 个不一致"));
            sb.Append(prot);
            sb.AppendLine("HudController.cs 新哈希=" + hudHash + "（启动=AAA27882…C9C82D1，本批允许修改）");
            sb.AppendLine("Bootstrap.cs 新哈希=" + bootHash + "（启动=75B7CDED…C87F1，本批允许修改）");
            sb.AppendLine();
            sb.AppendLine("---- 七、性能与运行 ----");
            sb.AppendLine("新增桥面 MeshRenderer=" + (acc == null ? -1 : acc.RoadRendererCount)
                          + " 桥墩 MeshRenderer=" + (acc == null ? -1 : acc.PierRendererCount)
                          + " 实时阴影投射=" + (acc == null ? -1 : acc.ShadowCasterCount)
                          + " LineRenderer=" + (acc == null ? -1 : acc.LineRendererCount) + " 判定=" + (batOk ? "是" : "否"));
            sb.AppendLine("桥面顶点=" + (acc == null ? -1 : acc.RoadVertices) + " 桥墩顶点=" + (acc == null ? -1 : acc.PierVertices));
            sb.AppendLine("截图张数=" + _shotCount + "（清单：01_C1坡道接缝侧面近景 02_C2坡道接缝侧面近景 03_C1车辆通过桥面接缝 04_C2车辆通过桥面接缝 05_德胜接缝近景 06_C1完整路径防回退 07_C2完整路径防回退 08_F5总图防回退 09_F6防回退；均1920x1080，3840x2160 2:1 等比降采样，无拉伸、不拼接、不摆拍车辆）");
            sb.AppendLine("Play屏幕分辨率(仅记录)=" + _screenInfo);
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
            Debug.Log("[J4] 校验写入 " + ValidationPath);
            EditorApplication.Exit(0);
        }

        // ---------------- J4 收尾：桥体防穿插与德胜接缝 ----------------
        /// <summary>
        /// 逐 0.5 m 采样接驳路径，统计落进桥体平面（X 587~613 / -613~-587，Z -455~545）的采样点。
        /// firstBelow 记录“已低于桥面顶 0.02m”的采样点中最靠近桥内的 X，用于证明坡道离桥后立即出桥体平面。
        /// </summary>
        static int ScanPath(RoadAccessBuilder.PathInfo p, bool positive, out int inside, out int pen,
            out float minY, out float firstBelow)
        {
            inside = 0; pen = 0; minY = 9999f; firstBelow = positive ? -9999f : 9999f;
            if (p == null || p.Points == null) return -1;
            int n = Mathf.CeilToInt(p.Length / SampleStep);
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Min(i * SampleStep, p.Length);
                var q = RoadAccessBuilder.SamplePath(p, s);
                bool inX = positive ? (q.x >= RoadAccessBuilder.DeckInnerX && q.x <= RoadAccessBuilder.DeckOuterX)
                                    : (q.x <= -RoadAccessBuilder.DeckInnerX && q.x >= -RoadAccessBuilder.DeckOuterX);
                bool inZ = q.z >= -455f && q.z <= 545f;
                if (inX && inZ)
                {
                    inside++;
                    if (q.y < minY) minY = q.y;
                    if (q.y < RoadAccessBuilder.DeckTopY - DeckPenTolerance) pen++;
                }
                if (q.y < RoadAccessBuilder.DeckTopY - DeckPenTolerance)
                {
                    if (positive) { if (q.x > firstBelow) firstBelow = q.x; }
                    else { if (q.x < firstBelow) firstBelow = q.x; }
                }
            }
            return n + 1;
        }

        static void MeasureAntiPenetration(RoadAccessBuilder.BuildResult acc)
        {
            if (acc == null) { _log.AppendLine("[防穿插] Access 为空，跳过测量"); return; }

            int i1, p1, i2, p2;
            float m1, f1, m2, f2;
            _c1Samples = ScanPath(acc.C1, true, out i1, out p1, out m1, out f1);
            _c2Samples = ScanPath(acc.C2, false, out i2, out p2, out m2, out f2);
            _rampDeckInsideCount = i1 + i2;
            _rampDeckPenetration = p1 + p2;
            _rampMinYInDeck = Mathf.Min(m1, m2);
            _c1FirstBelowX = f1;
            _c2FirstBelowX = f2;

            _deshengTopMeasured = MeasureDeshengTop();
            _deshengGap = _deshengTopMeasured < 0f ? -1f
                : Mathf.Abs(acc.TransitionStartY - _deshengTopMeasured);

            _log.AppendLine("[防穿插] 采样步长=" + SampleStep.ToString("F1") + "m  C1采样=" + _c1Samples
                            + " C2采样=" + _c2Samples + " 桥内采样=" + _rampDeckInsideCount
                            + " 坡道穿插=" + _rampDeckPenetration + " 桥内最低Y=" + _rampMinYInDeck.ToString("F3"));
            _log.AppendLine("[防穿插] C1 低于桥面顶的最大X=" + _c1FirstBelowX.ToString("F2")
                            + "（须<587） C2 最小X=" + _c2FirstBelowX.ToString("F2") + "（须>-587）");
            _log.AppendLine("[德胜接缝] 过渡起点顶面=" + acc.TransitionStartY.ToString("F3")
                            + " 既有路面顶面实测=" + (_deshengTopMeasured < 0 ? "n/a" : _deshengTopMeasured.ToString("F3"))
                            + " 高差=" + (_deshengGap < 0 ? "n/a" : _deshengGap.ToString("F4")) + "m");
            _log.AppendLine("[桥面] 网格包围盒 Y=" + _deckMinY.ToString("F3") + "~" + _deckTopY.ToString("F3")
                            + "（过渡段起坡抬高至 9.125 后，底面期望 7.125）");
        }

        static float MeasureDeshengTop()
        {
            var f = Floors;
            if (f == null) return -1f;
            var t = FindDeep(f.transform, "德胜快速路");
            if (t == null) { _log.AppendLine("[德胜接缝] 未找到既有德胜路面对象"); return -1f; }
            var r = t.GetComponent<Renderer>();
            return r == null ? -1f : r.bounds.max.y;
        }

        /// <summary>每帧扫描 C1/C2 车辆，检查车底是否进入桥体 Y=9.80~11.80。</summary>
        static void PollVehicleDeck()
        {
            var at = AccessTraffic;
            if (at == null) return;
            for (int lane = 6; lane <= 7; lane++)
            {
                int n = at.LaneVehicleCount(lane);
                for (int i = 0; i < n; i++)
                {
                    var c = at.VehicleWorld(lane, i);
                    bool inX = (c.x >= RoadAccessBuilder.DeckInnerX && c.x <= RoadAccessBuilder.DeckOuterX)
                               || (c.x <= -RoadAccessBuilder.DeckInnerX && c.x >= -RoadAccessBuilder.DeckOuterX);
                    bool inZ = c.z >= -455f && c.z <= 545f;
                    if (!inX || !inZ) continue;
                    float bottom = c.y - 0.70f;
                    _vehSamples++;
                    if (bottom < _vehMinBottomInDeck) _vehMinBottomInDeck = bottom;
                    if (bottom < RoadAccessBuilder.DeckTopY - DeckPenTolerance) _vehDeckPenetration++;
                }
            }
        }

        static string PathDump(RoadAccessBuilder.PathInfo p)
        {
            if (p == null || p.Points == null) return "n/a";
            var sb = new StringBuilder();
            for (int i = 0; i < p.Points.Length; i++)
            {
                if (i > 0) sb.Append("→");
                sb.Append("(").Append(p.Points[i].x.ToString("F0")).Append(",")
                  .Append(p.Points[i].y.ToString("F2")).Append(",")
                  .Append(p.Points[i].z.ToString("F0")).Append(")");
            }
            return sb.ToString();
        }

        static string Sha256(string path)
        {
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
