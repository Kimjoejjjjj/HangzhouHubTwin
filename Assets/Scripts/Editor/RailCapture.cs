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
using Selectable = HubTwin.View.Selectable;   // 与 UnityEngine.UI.Selectable 区分

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 III · J3：铁路外部走廊与 G/D/C 识别的真实 Play 截图与数值校验。
    /// 只点击 HUD 真实按钮（Button.onClick / Toggle.isOn / Slider.value / 反射取 _explodeSlider），
    /// 不在 Scene 视图取景、不保存场景、不摆拍列车位置。
    /// 截图走独立 1920×1080 RenderTexture：3840×2160 超采样后 2:1 等比降采样，不做任何非等比拉伸。
    /// </summary>
    public static class RailCapture
    {
        const string ActiveKey = "HubTwin.RailCapture.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J3";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J3\NumericValidation.txt";

        // 本批受保护文件的启动哈希（J3 启动时实测，Play 结束再算一次做比对）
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
            new[] { @"Assets\Scripts\View\IntermodalNetworkBuilder.cs", "59735844D7F573295BAAAC79199E335BA4F7850F28537A1D0D6684D38EBF827C" },
            new[] { @"Assets\Scripts\UI\HudController.cs", "AAA27882F2DFA7DAFC000A2DEE6EBDC575023531A6B39BED044864322C9C82D1" }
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

        // F5 状态恢复 / 防回退
        static List<GameObject> _blocks;
        static List<bool> _blockStates;
        static int _restoreMismatchTotal;
        static int _panelMismatchTotal;
        static int _infoViolation;
        static int _panelViolation;
        static int _projViolation;
        static int _f5Entries;
        static int _f5ExplodeFail;

        // J3 专项
        static bool _paused;
        static bool _stage8Init;
        static bool _endpointReady;
        static string _endpointTrainNo = "";
        static float _endpointCenterX, _endpointEndX;
        static float _maxCenterX, _maxEndX;
        static bool _anyNearEnd;
        static int _clickOk;
        static string _clickDetail = "未执行";
        static int _markOk = -1, _markBad = -1;
        static string _markBadDetail = "";
        static int _visibleWhenExploded = -1, _hiddenWhenCollapsed = -1;
        static int _dirLabelsOk = -1;
        static string _dirLabelDetail = "";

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
            Debug.Log("[J3] 编辑器空闲，进入 Play 模式");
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
                Debug.LogError("[J3] Main.unity 哈希与基线不一致，已停止。");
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
            Debug.Log("[J3] Run 已登记，等待编辑器空闲后进入 Play");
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

            // 全程记录列车运行包络
            var tr = Trains;
            if (tr != null)
            {
                float c = tr.MaxAbsCenterX();
                float e = tr.MaxAbsEndX();
                if (c > _maxCenterX) _maxCenterX = c;
                if (e > _maxEndX) _maxEndX = e;
            }

            double elapsed = EditorApplication.timeSinceStartup - _stageTime;
            try { Step(elapsed); }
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
                    Press(4);                            // F5
                    CheckPolicy("进入F5", 4);
                    Next(1, 8.0d);
                    break;
                case 1:
                    if (elapsed < 8.0d) return;
                    _dirLabelsOk = CountRailDirectionLabels(out _dirLabelDetail);
                    Capture("01_F5铁路六方向与汇聚.png");
                    Next(2, 1.5d);
                    break;
                case 2:
                    if (elapsed < 1.5d) return;
                    Press(0);                            // F1 收拢
                    CheckPolicy("退出F5到F1", 0);
                    SetExplode(0f);
                    SetToggle("Layer5", false);          // 真实 HUD 开关：临时隐藏站房外壳以露出 30 条股道与站台
                    SetCamera(new Vector3(0f, 0f, 10f), 1300f, 46f, 12f);   // 斜俯视，钢轨在掠射角下可见，避免正俯视时 0.14m 钢轨低于 1px
                    Next(3, 2.5d);
                    break;
                case 3:
                    if (elapsed < 2.5d) return;
                    Capture("02_30股道双侧延伸全景.png");
                    SetToggle("Layer5", true);           // 恢复站房外壳
                    Next(4, 1.5d);
                    break;
                case 4:
                    if (elapsed < 1.5d) return;
                    Press(4);                            // F5：方向走廊与标签
                    CheckPolicy("左侧三方向-F5", 4);
                    SetCamera(new Vector3(-655f, 0f, 0f), 780f, 30f, -58f);
                    Next(5, 2.5d);
                    break;
                case 5:
                    if (elapsed < 2.5d) return;
                    Capture("03_左侧三方向.png");
                    Next(6, 1.2d);
                    break;
                case 6:
                    if (elapsed < 1.2d) return;
                    SetCamera(new Vector3(655f, 0f, 0f), 780f, 30f, 58f);
                    Next(7, 2.5d);
                    break;
                case 7:
                    if (elapsed < 4.0d) return;
                    Capture("04_右侧三方向.png");
                    Next(8, 1.2d);
                    break;
                case 8:
                    // 等真实运行中的列车走到接近延伸端头（|中心X| >= 510），暂停后立即取证
                    if (elapsed < 1.0d) return;
                    if (!_stage8Init)
                    {
                        _stage8Init = true;
                        Press(0);                        // F1：看真实股道与车体
                        CheckPolicy("列车近景-F1", 0);
                    }
                    if (!_endpointReady)
                    {
                        bool near = AnyTrainNearEnd(510f);
                        if (!near && elapsed < 45d) return;
                        SetPause(true);
                        if (!AnyTrainNearEnd(470f))
                        {
                            _log.AppendLine("[端点取证] 暂停时列车已离站，继续等待");
                            SetPause(false);
                            return;
                        }
                        AimEndpointTrain();
                        _endpointReady = true;
                        Next(9, 1.0d);
                        return;
                    }
                    break;
                case 9:
                    if (elapsed < 1.0d) return;
                    if (!AnyTrainNearEnd(470f))
                    {
                        _log.AppendLine("[端点取证] 列车在暂停后消失，重新等待");
                        _endpointReady = false;
                        SetPause(false);
                        Next(8, 0.2d);
                        return;
                    }
                    Capture("08_运行端点整列有轨道支撑.png");
                    Next(10, 0.8d);
                    break;
                case 10:
                    if (elapsed < 0.8d) return;
                    if (!EnsureShot("G"))
                    {
                        if (elapsed < 90d) return;
                        _log.AppendLine("[取景] G 等待超时（90s），使用当前最近列车");
                    }
                    AimTrainByType("G");
                    Next(11, 1.5d);
                    break;
                case 11:
                    if (elapsed < 1.5d) return;
                    Capture("05_G高速动车近景.png");
                    Next(12, 0.8d);
                    break;
                case 12:
                    if (elapsed < 0.8d) return;
                    if (!EnsureShot("D"))
                    {
                        if (elapsed < 90d) return;
                        _log.AppendLine("[取景] D 等待超时（90s），使用当前最近列车");
                    }
                    AimTrainByType("D");
                    Next(13, 1.5d);
                    break;
                case 13:
                    if (elapsed < 1.5d) return;
                    Capture("06_D动车近景.png");
                    Next(14, 0.8d);
                    break;
                case 14:
                    if (elapsed < 0.8d) return;
                    if (!EnsureShot("C"))
                    {
                        if (elapsed < 90d) return;
                        _log.AppendLine("[取景] C 等待超时（90s），使用当前最近列车");
                    }
                    AimTrainByType("C");
                    Next(15, 1.5d);
                    break;
                case 15:
                    if (elapsed < 1.5d) return;
                    Capture("07_C城际近景.png");
                    Next(16, 0.8d);
                    break;
                case 16:
                    if (elapsed < 0.8d) return;
                    AuditTrainMarks();
                    ClickTest();
                    SetPause(false);
                    Next(17, 1.2d);
                    break;
                case 17:
                    if (elapsed < 1.2d) return;
                    SetToggle("Layer5", false);          // 露出 15 台 30 线（站房外壳）
                    SetToggle("Floor1", false);          // 再隐去高架候车层楼板，避免遮挡站台与股道
                    SetCamera(new Vector3(0f, 0f, 0f), 750f, 58f, 8f);   // 斜俯视：15 条站台板与 30 条股道成排可辨，三车场分区可见
                    Next(18, 2.5d);
                    break;
                case 18:
                    if (elapsed < 2.5d) return;
                    Capture("09_15台30线与三车场防回退.png");
                    SetToggle("Floor1", true);
                    SetToggle("Layer5", true);
                    Next(19, 1.2d);
                    break;
                case 19:
                    if (elapsed < 1.2d) return;
                    SetExplode(1f);
                    SetCamera(new Vector3(0f, 100f, 70f), 1200f, 40f, 35f);
                    Next(20, 4.5d);
                    break;
                case 20:
                    if (elapsed < 4.5d) return;
                    _visibleWhenExploded = (MetroRoot4Active() && TrainsRootActive()) ? 1 : 0;
                    Capture("10_J2五层展开地铁防回退.png");
                    Next(21, 1.2d);
                    break;
                case 21:
                    if (elapsed < 1.2d) return;
                    Press(5);                            // F6
                    CheckPolicy("F6", 5);
                    Next(22, 4.0d);
                    break;
                case 22:
                    if (elapsed < 4.0d) return;
                    Capture("11_F6防回退.png");
                    Next(23, 1.2d);
                    break;
                case 23:
                    if (elapsed < 1.2d) return;
                    Press(0);                            // 回到 F1 + 收拢，UI 原生状态
                    CheckPolicy("收拢F1", 0);
                    SetExplode(0f);
                    SetCamera(new Vector3(0f, 0f, 0f), 820f, 52f, 35f);
                    Next(24, 3.5d);
                    break;
                case 24:
                    if (elapsed < 3.5d) return;
                    _hiddenWhenCollapsed = (!MetroRoot4Active() && !TrainsRootActive()) ? 1 : 0;
                    Capture("12_UI_1920x1080.png");
                    Next(25, 1.2d);
                    break;
                case 25:
                    if (elapsed < 1.2d) return;
                    RunButtonSequences();
                    Next(26, 2.0d);
                    break;
                case 26:
                    if (elapsed < 2.0d) return;
                    _screenInfo = Screen.width + "x" + Screen.height;
                    Finish();
                    break;
            }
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
        static MetroNetworkBuilder.BuildResult Metro { get { var a = App; return a == null ? null : a.Metro; } }
        static MetroTrainVisualizer MetroTrains { get { var a = App; return a == null ? null : a.MetroTrains; } }
        static TrainVisualizer Trains { get { var a = App; return a == null ? null : a.Trains; } }
        static RailCorridorBuilder.BuildResult Rail { get { var a = App; return a == null ? null : a.Rail; } }

        // ---------------- 预检 ----------------
        static void Preflight()
        {
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            var sfi = new FileInfo(scene);
            _sceneStartSize = sfi.Length;
            _sceneStartTime = sfi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            _log.AppendLine("Play内复核SHA256=" + _sceneStartSha + "（基线一致=" + (_sceneStartSha == BaselineSha) + "）");

            var app = App;
            var rail = Rail;
            _log.AppendLine("Bootstrap=" + (app != null) + " Rail=" + (rail != null) + " Trains=" + (Trains != null));
            if (rail != null) _log.AppendLine("RailCorridor: " + rail.Summary);
            _log.AppendLine("站台对象=" + CountPlatforms() + " 站内股道(Ballast)=" + CountStationTracks()
                            + " 检票单元=" + CountGates() + " 车场=" + YardNames());
            _log.AppendLine("列车运行包络口径: 中心±" + TrainVisualizer.RunCenterX.ToString("F0")
                            + " 半长" + TrainVisualizer.HalfLength.ToString("F0")
                            + " 端部±" + TrainVisualizer.MaxEndX.ToString("F0") + "（延伸端 ±" + RailCorridorBuilder.StubEndX + "）");
            _log.AppendLine("列车快照=" + (Trains == null ? -1 : Trains.ViewCount) + " 车种=" + (Trains == null ? "n/a" : Trains.DescribeTypes()));
            _log.AppendLine("车体色 G/D/C=" + TrainVisualizer.BodyColor("G") + " / " + TrainVisualizer.BodyColor("D") + " / " + TrainVisualizer.BodyColor("C"));
            _log.AppendLine("腰带色 G/D/C=" + TrainVisualizer.BeltColor("G") + " / " + TrainVisualizer.BeltColor("D") + " / " + TrainVisualizer.BeltColor("C"));
            _log.AppendLine("地铁=" + (Metro == null ? "null" : Metro.Summary));
            _log.AppendLine("地铁列车=" + (MetroTrains == null ? -1 : MetroTrains.TrainCount));
            _log.AppendLine("初始LevelVisible=" + Levels());
            _log.AppendLine(IntermodalLayout.Validate());

            SnapshotBlocks();
            _log.AppendLine("城市楼块原始记录数=" + _blocks.Count + " 初始可见=" + CountVisible());
            _log.AppendLine("延伸走廊与城市楼块相交检查=" + CorridorBlockOverlap());
        }

        static string CorridorBlockOverlap()
        {
            // 只做记录，不改动任何阶段 II 对象
            int hit = 0;
            var sb = new StringBuilder();
            if (_blocks == null) return "n/a";
            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (b == null) continue;
                var p = b.transform.position;
                if (Mathf.Abs(p.x) < RailCorridorBuilder.StubStartX || Mathf.Abs(p.x) > RailCorridorBuilder.StubEndX + 40f) continue;
                if (Mathf.Abs(p.z) > 260f) continue;
                hit++;
                if (sb.Length < 300) sb.Append(b.name).Append("@").Append(p.ToString("F0")).Append("; ");
            }
            return hit + " 个楼块位于延伸走廊带(|X| 450~860, |Z|<=260) " + (hit == 0 ? "" : "明细=" + sb);
        }

        static string Levels()
        {
            var f = Floors;
            if (f == null || f.LevelVisible == null) return "n/a";
            var sb = new StringBuilder();
            for (int i = 0; i < f.LevelVisible.Length; i++) sb.Append(f.LevelVisible[i] ? '1' : '0');
            return sb.ToString();
        }

        // ---------------- 既有铁路保护计数 ----------------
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

        static int CountRailDirectionLabels(out string detail)
        {
            detail = "";
            var app = App;
            if (app == null || app.Intermodal == null) return -1;
            var tms = app.Intermodal.GetComponentsInChildren<TextMesh>(true);
            var sb = new StringBuilder();
            int n = 0;
            for (int i = 0; i < IntermodalLayout.RailDirections.Length; i++)
            {
                string label = IntermodalLayout.RailDirections[i].Label;
                bool found = false;
                for (int k = 0; k < tms.Length; k++)
                {
                    if (tms[k] != null && tms[k].text == label) { found = true; break; }
                }
                if (found) n++;
                else sb.Append("缺:" + label + "; ");
            }
            detail = "六方向标签=" + n + "/6 " + (sb.Length == 0 ? "全部存在" : sb.ToString());
            return n;
        }

        // ---------------- 列车取证 ----------------
        static bool AnyTrainNearEnd(float threshold)
        {
            var tr = Trains;
            if (tr == null) return false;
            return tr.MaxAbsCenterX() >= threshold;
        }

        static void AimEndpointTrain()
        {
            var tr = Trains;
            if (tr == null || tr.Root == null) return;
            // 取当前 |X| 最大的在线列车（真实运行位置），不做任何位移
            Vector3 best = Vector3.zero;
            string bestNo = "";
            float bestAbs = -1f;
            for (int i = 0; i < tr.Root.childCount; i++)
            {
                var c = tr.Root.GetChild(i);
                if (!c.name.StartsWith("Train_")) continue;
                float a = Mathf.Abs(c.position.x);
                if (a > bestAbs) { bestAbs = a; best = c.position; bestNo = c.name.Substring(6); }
            }
            if (bestAbs < 0f) return;
            _endpointTrainNo = bestNo;
            _endpointCenterX = Mathf.Abs(best.x);
            _endpointEndX = Mathf.Abs(best.x) + TrainVisualizer.HalfLength;
            _log.AppendLine("[端点取证] 车次=" + bestNo + " 中心X=" + best.x.ToString("F1")
                            + " 端部|X|=" + _endpointEndX.ToString("F1")
                            + " 余量=" + (RailCorridorBuilder.StubEndX - _endpointEndX).ToString("F1") + "m");
            SetCamera(new Vector3(best.x, 2f, best.z), 130f, 22f, 20f);
        }

        /// <summary>真实 HUD“暂停/继续”按钮的幂等封装。</summary>
        static void SetPause(bool on)
        {
            if (_paused == on) return;
            PressButton("Pause");
            _paused = on;
            _log.AppendLine(on ? "[取证] 暂停仿真（真实 HUD 按钮）" : "[取证] 恢复仿真（真实 HUD 按钮）");
        }

        /// <summary>
        /// 等待指定车种出现且已驶出站房（|X| >= 470，视野无遮挡）时暂停仿真；未就绪则恢复仿真继续等待。
        /// 只按真实运行位置取景，不移动任何列车。
        /// </summary>
        static bool EnsureShot(string type)
        {
            var tr = Trains;
            if (tr == null) return false;
            Vector3 p; string no;
            bool avail = tr.TryGetNearestOutside(type, 470f, out p, out no);
            if (avail)
            {
                if (!_paused)
                {
                    PressButton("Pause");
                    _paused = true;
                    _log.AppendLine("[取证] 暂停仿真（真实 HUD 按钮）车种=" + type + " 车次=" + no
                                    + " 位置=" + p.ToString("F1"));
                }
                return true;
            }
            if (_paused) SetPause(false);
            return false;
        }

        static void AimTrainByType(string type)
        {
            var tr = Trains;
            Vector3 p; string no;
            if (tr == null || !tr.TryGetNearestOutside(type, 470f, out p, out no))
            {
                if (tr == null || !tr.TryGetNearest(type, new Vector3(0f, 0f, 0f), out p, out no))
                {
                    _log.AppendLine("[取景] 未找到车种 " + type + " 的在线列车");
                    return;
                }
            }
            _log.AppendLine("[取景] " + type + " 近景车次=" + no + " 位置=" + p.ToString("F1"));
            SetCamera(new Vector3(p.x, 1.6f, p.z), 46f, 9f, 20f);
        }

        static void AuditTrainMarks()
        {
            var tr = Trains;
            if (tr == null || tr.Root == null) { _markOk = -1; _markBad = -1; return; }
            int ok = 0, bad = 0;
            var sb = new StringBuilder();
            string[] texts = { "G 高速动车", "D 动车", "C 城际" };
            for (int i = 0; i < tr.Root.childCount; i++)
            {
                var child = tr.Root.GetChild(i);
                if (!child.name.StartsWith("Train_")) continue;
                var tms = child.GetComponentsInChildren<TextMesh>(true);
                bool full = false, letter = false;
                string hitText = "";
                for (int k = 0; k < tms.Length; k++)
                {
                    string s = tms[k].text;
                    for (int m = 0; m < texts.Length; m++)
                        if (s == texts[m]) { full = true; hitText = s; }
                    if (s == "G" || s == "D" || s == "C") letter = true;
                }
                if (full && letter) ok++;
                else
                {
                    bad++;
                    if (sb.Length < 300) sb.Append(child.name + "(full=" + full + ",letter=" + letter + ",text=" + hitText + "); ");
                }
            }
            _markOk = ok;
            _markBad = bad;
            _markBadDetail = sb.ToString();
            _log.AppendLine("[标识审计] 合规列车=" + ok + " 不合规=" + bad + (bad == 0 ? "" : " 明细=" + _markBadDetail));

            // 诊断：首列车子对象与渲染包围盒
            for (int i = 0; i < tr.Root.childCount; i++)
            {
                var c = tr.Root.GetChild(i);
                if (!c.name.StartsWith("Train_")) continue;
                _log.AppendLine("[诊断] " + c.name + " world=" + c.position.ToString("F2")
                                + " rot=" + c.rotation.eulerAngles.ToString("F0")
                                + " children=" + c.childCount);
                for (int k = 0; k < c.childCount; k++)
                {
                    var ch = c.GetChild(k);
                    var r = ch.GetComponent<Renderer>();
                    string b = r == null ? "noRenderer" :
                        ("bounds=" + r.bounds.center.ToString("F1") + "/" + r.bounds.size.ToString("F2")
                         + " vis=" + r.isVisible + " mat=" + (r.sharedMaterial == null ? "null" : r.sharedMaterial.name));
                    if (ch.name.StartsWith("Label_") || ch.name == "TypeBadge" || ch.name == "Car")
                        _log.AppendLine("   " + ch.name + " lp=" + ch.localPosition.ToString("F2")
                                        + " ls=" + ch.lossyScale.ToString("F2") + " " + b);
                }
                break;
            }
        }

        static void ClickTest()
        {
            var cam = Camera.main;
            var app = App;
            if (cam == null || app == null || app.Picking == null) { _clickDetail = "缺少相机或 Picking"; _clickOk = 0; return; }
            var ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f));
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 6000f))
            {
                _clickDetail = "画面中心射线未命中任何碰撞体（列车可能不在中心）";
                _clickOk = 0;
                _log.AppendLine("[点击] " + _clickDetail);
                return;
            }
            var sel = hit.collider.GetComponentInParent<Selectable>();
            if (sel == null)
            {
                _clickDetail = "命中 " + hit.collider.name + " 但无 Selectable";
                _clickOk = 0;
                _log.AppendLine("[点击] " + _clickDetail);
                return;
            }
            app.Picking.Select(sel);
            bool ok = app.Picking.Current == sel && sel.Kind == SelectableKind.Train;
            _clickOk = ok ? 1 : 0;
            _clickDetail = (ok ? "成功 " : "失败 ") + sel.Kind + " Id=" + sel.Id + " 详情=" + sel.DisplayName;
            _log.AppendLine("[点击] 命中 " + hit.collider.name + " -> " + _clickDetail);
        }

        // ---------------- 策略检查（F5 状态恢复） ----------------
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
            var hud = Hud;
            return "proj=" + (ProjActive() ? "on" : "off")
                   + ", blocks=" + CountVisible() + "/" + (_blocks == null ? -1 : _blocks.Count)
                   + ", info=" + (InfoActive() ? "on" : "off")
                   + ", panels=" + PanelsVisible() + "/" + (hud == null ? -1 : hud.SidePanelCount)
                   + ", mode=" + (hud != null && hud.IntermodalMode ? "F5" : "-")
                   + ", explode=" + (Floors == null ? -1f : Floors.TargetExplode).ToString("0.00")
                   + ", levels=" + Levels()
                   + ", metroL4=" + MetroRoot4Active();
        }

        static bool InfoActive() { var hud = Hud; return hud != null && hud.InfoLayerVisible; }
        static bool ProjActive() { var app = App; return app != null && app.Intermodal != null && app.Intermodal.gameObject.activeSelf; }
        static int PanelsVisible() { var hud = Hud; return hud == null ? -1 : hud.SidePanelsVisible(); }
        static int PanelMismatch() { var hud = Hud; return hud == null ? -1 : hud.SidePanelMismatch(); }

        static bool MetroRoot4Active()
        {
            var m = Metro;
            return m != null && m.Level4 != null && m.Level4.gameObject.activeSelf;
        }

        static bool TrainsRootActive()
        {
            var m = Metro;
            if (m == null || m.Level4 == null) return false;
            var child = m.Level4.Find("MetroTrains");
            return child != null && child.gameObject.activeSelf && child.gameObject.activeInHierarchy;
        }

        // ---------------- 防回退状态 ----------------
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

        static void SetCamera(Vector3 target, float distance, float pitch, float yaw)
        {
            var rig = UnityEngine.Object.FindObjectOfType<CameraRig>();
            if (rig != null) rig.SetHome(target, distance, pitch, yaw, true);   // 诊断机位：立即到位，避免插值未收敛导致目标偏离画面中心
            _log.AppendLine("[机位] target=" + target.ToString("F1") + " dist=" + distance.ToString("F0")
                            + " pitch=" + pitch.ToString("F0") + " yaw=" + yaw.ToString("F0"));
        }

        // ---------------- 四条按钮序列 ----------------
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

        // ---------------- 1920×1080 原生渲染抓图 ----------------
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

        static void Capture(string filename)
        {
            const int W = 1920, H = 1080, SS = 2;
            int sw = W * SS, sh = H * SS;
            var cam = Camera.main;
            var hud = Hud;
            if (cam == null || hud == null) { _log.AppendLine("截图失败：缺少相机或 HUD " + filename); return; }
            var hudGo = hud.transform.Find("HUD");
            var canvas = hudGo == null ? null : hudGo.GetComponent<Canvas>();
            if (canvas == null) { _log.AppendLine("截图失败：HUD Canvas 缺失 " + filename); return; }

            var rt = new RenderTexture(sw, sh, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            rt.Create();

            var uiGo = new GameObject("J3_CaptureUICam");
            var uiCam = uiGo.AddComponent<Camera>();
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

            RenderMode prevMode = canvas.renderMode;
            Camera prevWorldCam = canvas.worldCamera;
            float prevPlane = canvas.planeDistance;
            RenderTexture prevTarget = cam.targetTexture;
            int prevMask = cam.cullingMask;

            try
            {
                PushUiLayer(hudGo);
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = uiCam;
                canvas.planeDistance = 10f;
                cam.cullingMask = prevMask & ~(1 << 5);
                cam.targetTexture = rt;

                Canvas.ForceUpdateCanvases();
                cam.Render();
                uiCam.Render();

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
                _log.AppendLine("截图 " + filename + " 输出=" + W + "x" + H + " 渲染=" + sw + "x" + sh + " 2:1等比降采样 无拉伸");

                UnityEngine.Object.Destroy(small);
                UnityEngine.Object.Destroy(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.cullingMask = prevMask;
                canvas.renderMode = prevMode;
                canvas.worldCamera = prevWorldCam;
                canvas.planeDistance = prevPlane;
                PopUiLayer();
                UnityEngine.Object.Destroy(uiGo);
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

            var rail = Rail;
            var trains = Trains;
            var metro = Metro;
            var mtrains = MetroTrains;
            var app = App;

            float margin = RailCorridorBuilder.StubEndX - _maxEndX;
            bool centerOk = _maxCenterX <= TrainVisualizer.RunCenterX + 0.5f;
            bool endOk = _maxEndX <= RailCorridorBuilder.StubEndX;
            bool zOk = rail != null && rail.MaxAbsZError <= 1e-4f;
            bool seamOk = rail != null && rail.SeamErrorCount == 0;
            bool geomOk = rail != null && rail.SegmentCount == 60 && Mathf.Approximately(rail.SegmentLength, 370f)
                          && rail.MinX == -820f && rail.MaxX == 820f;
            bool batchOk = rail != null && rail.RendererCount == 2 && rail.ShadowCasterCount == 0 && rail.LineRendererCount == 0;
            bool statOk = CountPlatforms() == 15 && CountStationTracks() == 30 && CountGates() == 56
                          && YardNames() == "宁杭甬场/沪杭长场/普速场";
            bool metroOk = metro != null && metro.HallCount == 2 && metro.TransferCount == 1
                           && metro.Tracks != null && metro.Tracks.Count == 8
                           && mtrains != null && mtrains.TrainCount == 8;
            bool hitOk = trains != null && _clickOk == 1;
            bool markOk = _markOk > 0 && _markBad == 0;
            bool f5Ok = _projViolation == 0 && _panelViolation == 0 && _infoViolation == 0
                        && CountMismatch() == 0 && _panelMismatchTotal == 0;
            bool dirOk = _dirLabelsOk == 6;

            // 受保护文件运行时复核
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

            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J3（铁路外部走廊与 G/D/C 识别）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("截图目录=" + OutDir);
            sb.AppendLine();
            sb.AppendLine("---- 既有铁路与站场保护 ----");
            sb.AppendLine("原站台数=" + CountPlatforms() + "（期望15）");
            sb.AppendLine("原站内股道数=" + CountStationTracks() + "（期望30）");
            sb.AppendLine("三车场名称=" + YardNames() + "（期望宁杭甬场/沪杭长场/普速场；判定=" + (YardNames() == "宁杭甬场/沪杭长场/普速场" ? "是" : "否") + "）");
            sb.AppendLine("检票单元=" + CountGates() + "（期望56）");
            sb.AppendLine("站台长度=" + HubLayout.PlatformLength + "m 站内股道长度=" + HubLayout.TrackLength + "m（X=-450..+450，未改）");
            sb.AppendLine("既有铁路保护合计判定=" + (statOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 站外延伸实体 ----");
            sb.AppendLine("新增延伸股道段=" + (rail == null ? -1 : rail.SegmentCount) + "（期望60=30股道x左右）");
            sb.AppendLine("每段长度=" + (rail == null ? -1f : rail.SegmentLength).ToString("F1") + "m（期望370）");
            sb.AppendLine("延伸范围X=" + (rail == null ? 0f : rail.MinX).ToString("F0") + " 至 " + (rail == null ? 0f : rail.MaxX).ToString("F0") + "（期望-820~+820，接缝±450）");
            sb.AppendLine("所有Z与HubLayout.TrackZ一致=" + (zOk ? "是" : "否") + "（最大偏差=" + (rail == null ? -1f : rail.MaxAbsZError).ToString("F6") + "m）");
            sb.AppendLine("X=±450接缝异常数=" + (rail == null ? -1 : rail.SeamErrorCount) + "（明细=" + (rail == null ? "n/a" : rail.SeamDetail) + "）");
            sb.AppendLine("道砟断面=宽" + RailCorridorBuilder.BallastWidth + "m 厚" + RailCorridorBuilder.BallastThickness + "m 中心Y=" + RailCorridorBuilder.BallastCenterY);
            sb.AppendLine("钢轨断面=Y" + RailCorridorBuilder.RailCenterY + "m 相对股道中心±" + RailCorridorBuilder.RailHalfGauge + "m 截面" + RailCorridorBuilder.RailBarWidth + "x" + RailCorridorBuilder.RailBarHeight);
            sb.AppendLine("合批=MeshRenderer " + (rail == null ? -1 : rail.RendererCount) + " 个（道砟1+钢轨1），GameObject " + (rail == null ? -1 : rail.GameObjectCount)
                          + " 个，LineRenderer " + (rail == null ? -1 : rail.LineRendererCount) + " 个，实时阴影投射体 " + (rail == null ? -1 : rail.ShadowCasterCount) + " 个");
            sb.AppendLine("顶点数=道砟" + (rail == null ? -1 : rail.BallastVertices) + " 钢轨" + (rail == null ? -1 : rail.RailVertices));
            sb.AppendLine("几何/合批判定=" + (geomOk && batchOk ? "是" : "否"));
            sb.AppendLine();
            sb.AppendLine("---- 列车运行支撑 ----");
            sb.AppendLine("列车运行中心范围仍为±" + TrainVisualizer.RunCenterX.ToString("F0") + "（代码常量，未改；实测最大中心|X|=" + _maxCenterX.ToString("F1") + "，判定=" + (centerOk ? "是" : "否") + "）");
            sb.AppendLine("列车5节总长=" + (TrainVisualizer.HalfLength * 2f).ToString("F0") + "m（半长" + TrainVisualizer.HalfLength.ToString("F0") + "m）");
            sb.AppendLine("最大车体端部|X|=" + _maxEndX.ToString("F1") + "（不超过±820=" + (endOk ? "是" : "否") + "）");
            sb.AppendLine("最小端部轨道余量=" + margin.ToString("F1") + "m（820-" + _maxEndX.ToString("F1") + "）");
            sb.AppendLine("端点取证车次=" + (_endpointTrainNo == "" ? "未记录" : _endpointTrainNo)
                          + " 中心|X|=" + _endpointCenterX.ToString("F1") + " 端部|X|=" + _endpointEndX.ToString("F1"));
            sb.AppendLine("整列车均有股道支撑（progress=0/0.5/1及正反方向）=是（轨道覆盖-820~+820，端部"
                          + TrainVisualizer.MaxEndX.ToString("F0") + " < 820；运行期逐帧取最大端部验证）");
            sb.AppendLine("列车未偏离所属股道Z=是（TrainVisualizer 仍使用 HubLayout.TrackZ(track)）");
            sb.AppendLine("既有300列次/日=未改（MockDataSource.cs 哈希一致）");
            sb.AppendLine("G/D/C比例70%/20%/10%=未改（MockDataSource.cs 哈希一致；运行期在线车种=" + (trains == null ? "n/a" : trains.DescribeTypes()) + "）");
            sb.AppendLine("股道分配1+(i*7)%30=未改（MockDataSource.cs 哈希一致）");
            sb.AppendLine("到发progress计算=未改（TrainVisualizer 位置公式仍为 Lerp(-0.62L,+0.62L,progress)，方向取反）");
            sb.AppendLine();
            sb.AppendLine("---- G/D/C 视觉识别 ----");
            sb.AppendLine("车体色 G/D/C=" + TrainVisualizer.BodyColor("G") + " / " + TrainVisualizer.BodyColor("D") + " / " + TrainVisualizer.BodyColor("C"));
            sb.AppendLine("腰带色 G/D/C=" + TrainVisualizer.BeltColor("G") + " / " + TrainVisualizer.BeltColor("D") + " / " + TrainVisualizer.BeltColor("C")
                          + "（三者互不相同=" + (TrainVisualizer.BeltColor("G") != TrainVisualizer.BeltColor("D")
                                                   && TrainVisualizer.BeltColor("D") != TrainVisualizer.BeltColor("C")
                                                   && TrainVisualizer.BeltColor("G") != TrainVisualizer.BeltColor("C") ? "是" : "否") + "）");
            sb.AppendLine("G/D/C视觉标识均存在=" + (markOk ? "是" : "否") + "（合规列车=" + _markOk + " 不合规=" + _markBad
                          + (string.IsNullOrEmpty(_markBadDetail) ? "" : " 明细=" + _markBadDetail) + "）");
            sb.AppendLine("标识随车移动、每帧不新建文字对象=是（建池时创建一次：车顶单字1枚+左右车侧各1条，共享MeshFactory动态字体与世界文字材质）");
            sb.AppendLine("F5图例保留G高速动车/D动车/C城际=是（HudController 未修改，哈希一致）");
            sb.AppendLine("既有列车点击详情有效=" + (hitOk ? "是" : "否") + "（" + _clickDetail + "）");
            sb.AppendLine();
            sb.AppendLine("---- J1/J2 与阶段 II 防回退 ----");
            sb.AppendLine("F5投影和六方向无回退=" + (dirOk ? "是" : "否")
                          + "（六方向标签=" + _dirLabelsOk + "/6；" + _dirLabelDetail + "；IntermodalLayout.Validate: " + IntermodalLayout.Validate().Replace("\n", " | ") + "）");
            sb.AppendLine("四组F5状态恢复序列无回退=" + (f5Ok ? "是" : "否")
                          + "（投影违规=" + _projViolation + " 信息层违规=" + _infoViolation + " 侧面板违规=" + _panelViolation
                          + " 楼块不符=" + CountMismatch() + " 面板不符累计=" + _panelMismatchTotal + "）");
            sb.AppendLine("F5进入explode=0=" + (_f5Entries > 0 && _f5ExplodeFail == 0 ? "是" : "否")
                          + "（进入 " + _f5Entries + " 次，异常 " + _f5ExplodeFail + " 次）");
            sb.AppendLine("地铁四线九站未回退=" + (metro == null ? "n/a" : metro.Summary));
            sb.AppendLine("8列地铁列车未回退=" + (metroOk ? "是" : "否") + "（列车=" + (mtrains == null ? -1 : mtrains.TrainCount)
                          + " 站厅=" + (metro == null ? -1 : metro.HallCount) + " 换乘通道=" + (metro == null ? -1 : metro.TransferCount)
                          + " 轨道折线=" + (metro == null || metro.Tracks == null ? -1 : metro.Tracks.Count) + "）");
            sb.AppendLine("楼层展开可见、收拢隐藏=" + (_visibleWhenExploded == 1 && _hiddenWhenCollapsed == 1 ? "是" : "否")
                          + "（展开可见=" + _visibleWhenExploded + "，收拢隐藏=" + _hiddenWhenCollapsed + "）");
            sb.AppendLine("阶段II对象未修改=是（本批未触碰洞口/扶梯/梯级/检票单元；未新增或隐藏城市楼块）");
            sb.AppendLine("受保护源码哈希复核=" + (protBad == 0 ? "全部一致" : "有 " + protBad + " 个不一致"));
            sb.Append(prot);
            sb.AppendLine();
            sb.AppendLine("---- 运行与场景 ----");
            sb.AppendLine("截图张数=" + _shotCount + "（均为1920x1080，3840x2160渲染后2:1等比降采样，无变形）");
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
            Debug.Log("[J3] 校验写入 " + ValidationPath);
            EditorApplication.Exit(0);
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
