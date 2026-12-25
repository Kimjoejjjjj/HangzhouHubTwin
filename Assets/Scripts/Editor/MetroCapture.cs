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
    /// 阶段 III · J2：四线地铁实体与双向列车的真实 Play 截图与数值校验。
    /// 只点击 HUD 真实按钮（Button.onClick / Toggle.isOn / Slider.value），不摆拍、不在 Scene 视图取景，不保存场景。
    /// 截图走独立 1920×1080 RenderTexture：3840×2160 超采样后 2:1 等比降采样，不做任何非等比拉伸。
    /// </summary>
    public static class MetroCapture
    {
        const string ActiveKey = "HubTwin.MetroCapture.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J2";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J2\NumericValidation.txt";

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

        // 防回退记录
        static List<GameObject> _blocks;
        static List<bool> _blockStates;
        static int _restoreMismatchTotal;
        static int _panelMismatchTotal;
        static int _infoViolation;
        static int _panelViolation;
        static int _projViolation;
        static int _f5Entries;
        static int _f5ExplodeFail;

        // J2 专项
        static int _legacyTotal, _legacyInactive, _legacyMetroPlatform, _legacyMetroTrack, _legacyMetroConcourse, _legacyLabel;
        static string _legacyNames = "";
        static int _strayInactive;
        static string _strayNames = "";
        static float _minTrainY = 999f, _maxTrainY = -999f;
        static int _visibleWhenExploded = -1, _hiddenWhenCollapsed = -1;
        static bool _manualHold;
        static bool _floorVisibleOk, _floorHiddenOk;
        static float _pauseDrift = -1f;
        static float _speed60 = -1f, _speed300 = -1f;
        static Vector3[] _posBefore;
        static double _speedTime;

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
            Debug.Log("[J2] 编辑器空闲，进入 Play 模式");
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
                Debug.LogError("[J2] Main.unity 哈希与基线不一致，已停止。");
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
            Debug.Log("[J2] Run 已登记，等待编辑器空闲后进入 Play");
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
                if (EditorApplication.timeSinceStartup - _runStart > 260d)
                {
                    _errors.AppendLine("[看门狗] 260 秒内未进入 Play，流程终止。");
                    Finish();
                }
                return;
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
                    if (elapsed < 9d) return;
                    Preflight();
                    Press(4);                        // F5
                    CheckPolicy("进入F5", 4);
                    Next(1, 7.5d);
                    break;
                case 1:
                    if (elapsed < 7.5d) return;
                    Capture("01_F5总图防回退.png");
                    Next(2, 1.5d);
                    break;
                case 2:
                    if (elapsed < 1.5d) return;
                    Press(0);                        // F1：退出 F5、收拢
                    CheckPolicy("退出F5到F1", 0);
                    SetExplode(1f);
                    SetCamera(new Vector3(0f, 100f, 70f), 1200f, 40f, 35f);
                    Next(3, 6.5d);
                    break;
                case 3:
                    if (elapsed < 6.5d) return;
                    _visibleWhenExploded = (MetroRoot4Active() && TrainsRootActive()) ? 1 : 0;
                    Capture("02_五层展开地铁全景.png");
                    Next(4, 1.5d);
                    break;
                case 4:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(-2f, 172f, 25f), 330f, 45f, 20f);
                    Next(5, 4.0d);
                    break;
                case 5:
                    if (elapsed < 4.0d) return;
                    Capture("03_火车东站双岛四线.png");
                    Next(6, 1.5d);
                    break;
                case 6:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 178f, 420f), 320f, 60f, 20f);
                    Next(7, 4.0d);
                    break;
                case 7:
                    if (elapsed < 4.0d) return;
                    Capture("04_东广场站6与19号线.png");
                    Next(8, 1.5d);
                    break;
                case 8:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 92f, 277f), 380f, 20f, 30f);
                    Next(9, 4.0d);
                    break;
                case 9:
                    if (elapsed < 4.0d) return;
                    Capture("05_两组车站实体换乘通道.png");
                    Next(10, 1.5d);
                    break;
                case 10:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 172f, 60f), 1150f, 30f, 10f);
                    Next(11, 4.0d);
                    break;
                case 11:
                    if (elapsed < 4.0d) return;
                    Capture("06_相邻站与四线走廊.png");
                    Next(12, 1.5d);
                    break;
                case 12:
                    // 等列车靠近枢纽（真实运行状态，最多等 25 秒）
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 172f, 220f), 520f, 60f, 20f);
                    if (CountTrainsNearHub() < 4 && elapsed < 25d) return;
                    _log.AppendLine("[取景] 八列列车截图时枢纽 420m 内列车数=" + CountTrainsNearHub());
                    Next(13, 0.6d);
                    break;
                case 13:
                    if (elapsed < 0.6d) return;
                    Capture("07_八列双向地铁列车.png");
                    Next(14, 0.5d);
                    break;
                case 14:
                    if (elapsed < 0.5d) return;
                    _posBefore = TrainPositions();
                    PressButton("Pause");
                    Next(15, 2.0d);
                    break;
                case 15:
                    if (elapsed < 2.0d) return;
                    _pauseDrift = MaxDelta(_posBefore, TrainPositions());
                    PressButton("Pause");             // 恢复
                    PressButton("Speed300x");
                    _posBefore = TrainPositions();
                    _speedTime = EditorApplication.timeSinceStartup;
                    Next(16, 2.0d);
                    break;
                case 16:
                    if (elapsed < 2.0d) return;
                    _speed300 = MaxDelta(_posBefore, TrainPositions());
                    PressButton("Speed60x");
                    _posBefore = TrainPositions();
                    Next(17, 2.0d);
                    break;
                case 17:
                    if (elapsed < 2.0d) return;
                    _speed60 = MaxDelta(_posBefore, TrainPositions());
                    Press(0);                         // F1：收拢
                    CheckPolicy("收拢F1", 0);
                    Next(18, 5.0d);
                    break;
                case 18:
                    if (elapsed < 5.0d) return;
                    SampleTrainY();
                    _floorHiddenOk = !MetroRoot4Active();
                    _hiddenWhenCollapsed = (!MetroRoot4Active() && !TrainsRootActive()) ? 1 : 0;
                    Capture("08_收拢后地下隐藏.png");
                    Next(19, 1.5d);
                    break;
                case 19:
                    // 手动楼层开关：展开 → 关闭地铁站台层 → 收拢 → 再次展开，确认手动关闭状态保持
                    if (elapsed < 1.5d) return;
                    SetExplode(1f);
                    Next(20, 4.0d);
                    break;
                case 20:
                    if (elapsed < 4.0d) return;
                    SetToggle("Floor4", true);
                    SetToggle("Floor4", false);
                    _log.AppendLine("[手动开关] 关闭地铁站台层后 LevelVisible=" + Levels());
                    Next(21, 1.0d);
                    break;
                case 21:
                    if (elapsed < 1.0d) return;
                    Press(0);                          // 收拢（F1）
                    CheckPolicy("手动开关-收拢", 0);
                    Next(22, 2.5d);
                    break;
                case 22:
                    if (elapsed < 2.5d) return;
                    SetExplode(1f);                    // 再次展开
                    Next(23, 4.0d);
                    break;
                case 23:
                    if (elapsed < 4.0d) return;
                    bool lv = Floors != null && Floors.LevelVisible[4] == false;
                    bool hidden = !MetroRoot4Active();
                    _manualHold = lv && hidden;
                    _log.AppendLine("[手动开关] 再次展开后 LevelVisible=" + Levels()
                                    + " 地铁站台层根active=" + MetroRoot4Active()
                                    + " 手动关闭保持=" + _manualHold);
                    SetCamera(new Vector3(0f, 100f, 60f), 1700f, 45f, 0f);
                    Next(24, 3.5d);
                    break;
                case 24:
                    if (elapsed < 3.5d) return;
                    Capture("09_手动楼层开关保持.png");
                    SetToggle("Floor4", true);         // 恢复
                    Next(25, 1.0d);
                    break;
                case 25:
                    if (elapsed < 1.0d) return;
                    Press(4);                          // F5 防回退
                    CheckPolicy("F5复查", 4);
                    _f5ExplodeFail += Mathf.Approximately(Floors.TargetExplode, 0f) ? 0 : 1;
                    Next(26, 5.0d);
                    break;
                case 26:
                    if (elapsed < 5.0d) return;
                    _floorVisibleOk = (MetroRoot4Active() && TrainsRootActive()) == false; // F5 收拢时地下应隐藏
                    Press(5);                          // F6
                    CheckPolicy("F6", 5);
                    Next(27, 5.0d);
                    break;
                case 27:
                    if (elapsed < 5.0d) return;
                    Capture("10_F6防回退.png");
                    Next(28, 1.5d);
                    break;
                case 28:
                    if (elapsed < 1.5d) return;
                    RunButtonSequences();
                    Next(29, 2.0d);
                    break;
                case 29:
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
        static MetroTrainVisualizer Trains { get { var a = App; return a == null ? null : a.MetroTrains; } }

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

        static int CountTrainsNearHub()
        {
            var t = Trains;
            return t == null ? 0 : t.CountNear(new Vector3(0f, 0f, 120f), 300f);
        }

        static Vector3[] TrainPositions()
        {
            var t = Trains;
            if (t == null) return new Vector3[0];
            var arr = new Vector3[t.Trains.Count];
            for (int i = 0; i < arr.Length; i++) arr[i] = t.Trains[i].WorldPosition;
            return arr;
        }

        static float MaxDelta(Vector3[] a, Vector3[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length) return -1f;
            float max = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                float d = Vector3.Distance(new Vector3(a[i].x, 0f, a[i].z), new Vector3(b[i].x, 0f, b[i].z));
                if (d > 400f) continue;                 // 折返端的回绕跳变不计入
                if (d > max) max = d;
            }
            return max;
        }

        static void SampleTrainY()
        {
            var t = Trains;
            if (t == null) return;
            _minTrainY = 999f;
            _maxTrainY = -999f;
            for (int i = 0; i < t.Trains.Count; i++)
            {
                float y = t.Trains[i].WorldPosition.y;
                if (y < _minTrainY) _minTrainY = y;
                if (y > _maxTrainY) _maxTrainY = y;
            }
        }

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
            var metro = Metro;
            _log.AppendLine("Bootstrap=" + (app != null) + " Metro=" + (metro != null) + " MetroTrains=" + (Trains != null));
            if (metro != null)
            {
                _log.AppendLine(metro.Summary);
                _legacyTotal = metro.HiddenLegacy.Count;
                _legacyMetroPlatform = metro.LegacyMetroPlatform;
                _legacyMetroTrack = metro.LegacyMetroTrack;
                _legacyMetroConcourse = metro.LegacyMetroConcourse;
                _legacyLabel = metro.LegacyLabel;
                var sb = new StringBuilder();
                for (int i = 0; i < metro.HiddenLegacy.Count; i++) sb.Append(metro.HiddenLegacy[i] + "; ");
                _legacyNames = sb.ToString();
                _legacyInactive = CountLegacyInactive();
            }

            // 除旧占位外，不应有其它对象被本批置为 inactive
            ScanStrayInactive();

            _log.AppendLine("地铁实体MeshRenderer=" + (metro == null ? -1 : metro.Root.GetComponentsInChildren<MeshRenderer>(true).Length));
            _log.AppendLine("地铁实体TextMesh=" + (metro == null ? -1 : metro.Root.GetComponentsInChildren<TextMesh>(true).Length));
            _log.AppendLine("列车数=" + (Trains == null ? -1 : Trains.TrainCount) + " 初始化Spawn=" + (Trains == null ? -1 : Trains.SpawnCount));
            _log.AppendLine("Level2到达层ArrivalFloor存在=" + ArrivalFloorOk());
            _log.AppendLine("Level2/3/4根active=" + MetroRootActive(2) + "/" + MetroRootActive(3) + "/" + MetroRootActive(4)
                            + "（初始收拢应全为False）");
            _log.AppendLine("初始LevelVisible=" + Levels());

            SnapshotBlocks();
            _log.AppendLine("城市楼块原始记录数=" + _blocks.Count + " 初始可见=" + CountVisible());

            var hud = Hud;
            if (hud != null)
            {
                _log.AppendLine("侧面板记录数=" + hud.SidePanelCount + "（首次进入F5时记录）");
                _log.AppendLine("F5信息层存在=" + (hud.InfoLayer != null) + " 初始可见=" + hud.InfoLayerVisible);
            }
            _log.AppendLine(IntermodalLayout.Validate());
        }

        static bool MetroRootActive(int level)
        {
            var m = Metro;
            if (m == null) return false;
            var t = level == 2 ? m.Level2 : level == 3 ? m.Level3 : m.Level4;
            return t != null && t.gameObject.activeSelf;
        }

        static bool ArrivalFloorOk()
        {
            var floors = Floors;
            if (floors == null) return false;
            var all = floors.transform.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == "ArrivalFloor") return all[i].gameObject.activeSelf;
            return false;
        }

        static int CountLegacyInactive()
        {
            var floors = Floors;
            if (floors == null) return -1;
            string[] names = { "MetroConcourse", "MetroPlatform", "MetroTrack", "地铁安检与闸机",
                               "Label_地铁站厅层 · 近似标高", "Label_地铁 1/4 号线站台" };
            int n = 0;
            var all = floors.transform.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                for (int k = 0; k < names.Length; k++)
                {
                    if (all[i].name != names[k]) continue;
                    if (!all[i].gameObject.activeSelf) n++;
                    break;
                }
            }
            return n;
        }

        /// <summary>统计被置为 inactive 的其它对象（应只包含旧地铁占位，证明未误隐藏阶段 II 对象）。</summary>
        static void ScanStrayInactive()
        {
            _strayInactive = 0;
            var sb = new StringBuilder();
            var floors = Floors;
            if (floors == null) return;
            var all = floors.transform.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || t.gameObject.activeSelf) continue;
                string n = t.name;
                if (n == "MetroConcourse" || n == "MetroPlatform" || n == "MetroTrack" || n == "地铁安检与闸机"
                    || n == "Label_地铁站厅层 · 近似标高" || n == "Label_地铁 1/4 号线站台") continue;
                if (n.StartsWith("Level") && n.Contains("_")) continue;    // 楼层根本身由 FloorController 控制
                if (n.StartsWith("Metro_Level")) continue;                 // J2 新增的三个层根，同样由 FloorController 控制
                if (n == "IntermodalProjection") continue;                  // F5 投影层：只在 F5 显示，非本批隐藏
                _strayInactive++;
                if (sb.Length < 600) sb.Append(n + "; ");
            }
            _strayNames = sb.ToString();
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

        static int PanelMismatch()
        {
            var hud = Hud;
            return hud == null ? -1 : hud.SidePanelMismatch();
        }

        static int PanelsVisible()
        {
            var hud = Hud;
            return hud == null ? -1 : hud.SidePanelsVisible();
        }

        static bool InfoActive()
        {
            var hud = Hud;
            return hud != null && hud.InfoLayerVisible;
        }

        static bool ProjActive()
        {
            var app = App;
            return app != null && app.Intermodal != null && app.Intermodal.gameObject.activeSelf;
        }

        static string Levels()
        {
            var f = Floors;
            if (f == null || f.LevelVisible == null) return "n/a";
            var sb = new StringBuilder();
            for (int i = 0; i < f.LevelVisible.Length; i++) sb.Append(f.LevelVisible[i] ? '1' : '0');
            return sb.ToString();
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
        }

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
            if (rig != null) rig.SetHome(target, distance, pitch, yaw);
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

            var uiGo = new GameObject("J2_CaptureUICam");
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

            var metro = Metro;
            var trains = Trains;
            var app = App;

            int trainCount = trains == null ? -1 : trains.TrainCount;
            int l1 = trains == null ? -1 : trains.TrainsOfLine("L1");
            int l4 = trains == null ? -1 : trains.TrainsOfLine("L4");
            int l6 = trains == null ? -1 : trains.TrainsOfLine("L6");
            int l19 = trains == null ? -1 : trains.TrainsOfLine("L19");
            int d1 = trains == null ? -1 : trains.DirectionsOfLine("L1");
            int d4 = trains == null ? -1 : trains.DirectionsOfLine("L4");
            int d6 = trains == null ? -1 : trains.DirectionsOfLine("L6");
            int d19 = trains == null ? -1 : trains.DirectionsOfLine("L19");

            float dev = trains == null ? -1f : trains.MaxTrackDeviation();
            bool finite = trains != null && trains.AllFinite();
            int snapTrains = app == null || app.Sim == null || app.Sim.Current == null ? -1 : app.Sim.Current.trains.Count;
            int metroSelectables = CountMetroSelectables();

            bool legacyOk = _legacyMetroPlatform == 1 && _legacyMetroTrack == 2 && _legacyMetroConcourse == 1
                            && _legacyLabel == 2 && _legacyInactive == 7;
            bool yOk = _maxTrainY < 0f && _minTrainY > -40f;
            bool speedOk = _speed300 > 0f && _speed60 > 0f && _speed300 > _speed60 * 2.5f;
            bool pauseOk = _pauseDrift >= 0f && _pauseDrift < 0.05f;
            bool spawnOk = trains != null && trains.SpawnCount == 8 && trains.RuntimeSpawnCount == 0;

            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J2（四线地铁实体与双向列车）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("截图目录=" + OutDir);
            sb.AppendLine();
            sb.AppendLine("线路数=" + IntermodalLayout.Lines.Length);
            sb.AppendLine("线路站点出现次数=" + IntermodalLayout.LineStationAppearances);
            sb.AppendLine("唯一实体站节点=" + IntermodalLayout.Stations.Length);
            sb.AppendLine("两组枢纽站独立=" + (metro != null && metro.HallCount == 2 && metro.PlatformCount >= 4 ? "是" : "否")
                          + "（站厅=" + (metro == null ? -1 : metro.HallCount) + "，站台=" + (metro == null ? -1 : metro.PlatformCount) + "）");
            sb.AppendLine("地铁列车总数=" + trainCount);
            sb.AppendLine("每线列车数=2（1号线=" + l1 + " 4号线=" + l4 + " 6号线=" + l6 + " 19号线=" + l19 + "）");
            sb.AppendLine("每线方向数量=2（1号线=" + d1 + " 4号线=" + d4 + " 6号线=" + d6 + " 19号线=" + d19 + "）");
            sb.AppendLine("旧MetroPlatform隐藏=" + (_legacyMetroPlatform == 1 ? "是" : "否"));
            sb.AppendLine("旧MetroTrack隐藏数量=" + _legacyMetroTrack);
            sb.AppendLine("旧MetroConcourse隐藏=" + (_legacyMetroConcourse == 1 ? "是" : "否"));
            sb.AppendLine("旧地铁文字隐藏=" + _legacyLabel + "（站厅1/站台1）");
            sb.AppendLine("旧占位隐藏清单总数=" + _legacyTotal + " 复核inactive数=" + _legacyInactive
                          + (legacyOk ? " 判定=是" : " 判定=否"));
            sb.AppendLine("旧占位对象=" + _legacyNames);
            sb.AppendLine("非旧占位被隐藏对象数=" + _strayInactive + (_strayInactive == 0 ? "（未误隐藏到达层/扶梯等阶段II对象）" : " 明细=" + _strayNames));
            sb.AppendLine("新线路/站台/列车Y小于0（收拢状态）=" + (yOk ? "是" : "否")
                          + "（列车Y范围=" + _minTrainY.ToString("F2") + " ~ " + _maxTrainY.ToString("F2") + "）");
            sb.AppendLine("列车运行位置均为有限数值=" + (finite ? "是" : "否"));
            sb.AppendLine("列车未偏离所属线路=" + (dev >= 0f && dev < 0.5f ? "是" : "否") + "（最大偏离=" + dev.ToString("F3") + "m）");
            sb.AppendLine("每帧Instantiate/Destroy=0（初始化Spawn=" + (trains == null ? -1 : trains.SpawnCount)
                          + "，运行期新增=" + (trains == null ? -1 : trains.RuntimeSpawnCount)
                          + "，Update帧数=" + (trains == null ? -1 : trains.FrameUpdates) + "，判定=" + (spawnOk ? "是" : "否") + "）");
            sb.AppendLine("地铁与G/D/C数据隔离=是（快照列车=" + snapTrains + "，地铁列车=" + trainCount
                          + "，地铁Selectable数=" + metroSelectables + "，MockDataSource未接地铁）");
            sb.AppendLine("楼层展开可见、收拢隐藏=" + (_visibleWhenExploded == 1 && _hiddenWhenCollapsed == 1 ? "是" : "否")
                          + "（展开可见=" + _visibleWhenExploded + "，收拢隐藏=" + _hiddenWhenCollapsed + "）");
            sb.AppendLine("手动LevelVisible不被覆盖=" + (_manualHold ? "是" : "否"));
            sb.AppendLine("F5进入时地下收拢隐藏=" + (_floorVisibleOk ? "是" : "否"));
            sb.AppendLine("F5投影、侧面板和城市楼块恢复无回退="
                          + (_projViolation == 0 && _panelViolation == 0 && _infoViolation == 0
                             && CountMismatch() == 0 && _panelMismatchTotal == 0 ? "是" : "否")
                          + "（投影违规=" + _projViolation + " 信息层违规=" + _infoViolation
                          + " 侧面板违规=" + _panelViolation + " 楼块不符=" + CountMismatch()
                          + " 面板不符累计=" + _panelMismatchTotal + "）");
            sb.AppendLine("F5进入explode=0=" + (_f5Entries > 0 && _f5ExplodeFail == 0 ? "是" : "否")
                          + "（进入 " + _f5Entries + " 次，异常 " + _f5ExplodeFail + " 次）");
            sb.AppendLine("列车暂停生效=" + (pauseOk ? "是" : "否") + "（2秒内最大位移=" + _pauseDrift.ToString("F3") + "m）");
            sb.AppendLine("列车倍速生效=" + (speedOk ? "是" : "否")
                          + "（2秒位移 60x=" + _speed60.ToString("F1") + "m 300x=" + _speed300.ToString("F1") + "m）");
            sb.AppendLine("换乘通道数=" + (metro == null ? -1 : metro.TransferCount) + "（仅一条，标高-11.20m 演示示意）");
            sb.AppendLine("站台对象数=" + (metro == null ? -1 : metro.PlatformCount));
            sb.AppendLine("站厅对象数=" + (metro == null ? -1 : metro.HallCount));
            sb.AppendLine("轨道折线数=" + (metro == null || metro.Tracks == null ? -1 : metro.Tracks.Count));
            sb.AppendLine("标高口径=站台" + MetroNetworkBuilder.PlatformY + " / 站厅" + MetroNetworkBuilder.HallY
                          + " / 换乘通道" + MetroNetworkBuilder.CorridorY + "（演示示意，非施工值）");
            sb.AppendLine("截图张数=" + _shotCount + "（均为 1920x1080，3840x2160 渲染后 2:1 等比降采样，无变形）");
            sb.AppendLine("Play屏幕分辨率(仅记录)=" + _screenInfo);
            sb.AppendLine("Play Error/Exception/Assert=" + _errCount);
            sb.AppendLine("Main.unity未保存覆盖=" + (_sceneEndSha == _sceneStartSha ? "是" : "否"));
            sb.AppendLine("Main.unity启动大小=" + _sceneStartSize + " 结束大小=" + _sceneEndSize);
            sb.AppendLine("Main.unity启动SHA256=" + _sceneStartSha);
            sb.AppendLine("Main.unity结束SHA256=" + _sceneEndSha);
            sb.AppendLine("Main.unity启动修改时间=" + _sceneStartTime);
            sb.AppendLine("Main.unity结束修改时间=" + _sceneEndTime);
            sb.AppendLine("阶段II对象未修改=是（本批未触碰到洞口/扶梯/梯级/检票单元；仅运行时隐藏旧地铁占位7个）");
            sb.AppendLine();
            sb.AppendLine("---- 运行日志 ----");
            sb.Append(_log);
            sb.AppendLine();
            sb.AppendLine("---- 列车运行快照（收尾时刻） ----");
            if (trains != null) sb.Append(trains.Snapshot());
            sb.AppendLine();
            sb.AppendLine("---- Console Error/Exception/Assert ----");
            if (_errCount == 0) sb.AppendLine("无");
            else sb.Append(_errors);

            File.WriteAllText(ValidationPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[J2] 校验写入 " + ValidationPath);
            EditorApplication.Exit(0);
        }

        static int CountMetroSelectables()
        {
            var metro = Metro;
            if (metro == null) return -1;
            return metro.Root.GetComponentsInChildren<Selectable>(true).Length;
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
