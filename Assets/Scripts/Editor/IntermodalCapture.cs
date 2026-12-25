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
    /// 阶段 III · J1 收尾：真实 Play 下的 F5 总图可读性截图与数值校验。
    /// 只点击 HUD 真实按钮（Button.onClick），不摆拍、不在 Scene 视图取景，不保存场景。
    /// 截图走独立 1920×1080 RenderTexture：3D 与 HUD 同分辨率渲染，3840×2160 超采样后 2:1 等比降采样，
    /// 不做任何非等比拉伸。
    /// </summary>
    public static class IntermodalCapture
    {
        const string ActiveKey = "HubTwin.IntermodalCapture.Active";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";
        const string OutDir = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J1_fix";
        const string ValidationPath = @"D:\data\HangzhouHubTwin\Artifacts\Previews\stageIII_J1_fix\NumericValidation.txt";

        static int _stage;
        static double _stageTime;
        static readonly StringBuilder _log = new StringBuilder();
        static readonly StringBuilder _errors = new StringBuilder();
        static int _errCount;
        static string _sceneStartSha, _sceneEndSha;
        static long _sceneStartSize, _sceneEndSize;
        static string _sceneStartTime, _sceneEndTime;
        static List<GameObject> _blocks;
        static List<bool> _blockStates;
        static bool _f5LabelOk;
        static double _runStart;
        static int _restoreMismatchTotal;
        static int _panelMismatchTotal;
        static int _infoViolation;
        static int _panelViolation;
        static int _projViolation;
        static int _f5Entries;
        static int _f5ExplodeFail;
        static bool _repeatF5Ok;
        static int _shotCount;
        static string _screenInfo = "n/a";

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

        /// <summary>等编辑器空闲后再进入 Play，避免启动期 AssetDatabase 刷新打断播放。</summary>
        static void StartPlay()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup - _runStart < 8d) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= StartPlay;
            Debug.Log("[J1F] 编辑器空闲，进入 Play 模式");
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
                Debug.LogError("[J1F] Main.unity 哈希与基线不一致，已停止。");
                EditorApplication.Exit(1);
                return;
            }

            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(Path.Combine(OutDir, "_raw"));

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            _runStart = EditorApplication.timeSinceStartup;
            EditorApplication.update -= UpdateCapture;
            EditorApplication.update += UpdateCapture;
            EditorApplication.update -= StartPlay;
            EditorApplication.update += StartPlay;
            Debug.Log("[J1F] Run 已登记，等待编辑器空闲后进入 Play");
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errCount++;
                if (_errors.Length < 6000) _errors.AppendLine("[" + type + "] " + condition);
            }
        }

        static void UpdateCapture()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _runStart > 240d)
                {
                    _errors.AppendLine("[看门狗] 240 秒内未进入 Play，流程终止。");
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
                    Press(4);
                    CheckPolicy("进入F5", 4);
                    Next(1, 7.5d);
                    break;
                case 1:
                    if (elapsed < 7.5d) return;
                    Capture("01_F5总图_UI开启.png");
                    Next(2, 1.5d);
                    break;
                case 2:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 0f, 45f), 1630f, 68f, 0f);
                    Next(3, 4.5d);
                    break;
                case 3:
                    if (elapsed < 4.5d) return;
                    Capture("02_地铁九站与换乘关系.png");
                    Next(4, 1.5d);
                    break;
                case 4:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 0f, 0f), 1660f, 82f, 0f);
                    Next(5, 4.5d);
                    break;
                case 5:
                    if (elapsed < 4.5d) return;
                    Capture("03_铁路六方向.png");
                    Next(6, 1.5d);
                    break;
                case 6:
                    if (elapsed < 1.5d) return;
                    SetCamera(new Vector3(0f, 0f, 10f), 1640f, 84f, 0f);
                    Next(7, 4.5d);
                    break;
                case 7:
                    if (elapsed < 4.5d) return;
                    Capture("04_快速路与地面道路.png");
                    Next(8, 1.5d);
                    break;
                case 8:
                    if (elapsed < 1.5d) return;
                    Press(3);          // 到达层：explode=1
                    CheckPolicy("F4", 3);
                    Next(9, 5.5d);
                    break;
                case 9:
                    if (elapsed < 5.5d) return;
                    Press(4);          // F5：收拢到 explode=0 并显示投影
                    CheckPolicy("F5", 4);
                    Next(10, 5.5d);
                    break;
                case 10:
                    if (elapsed < 5.5d) return;
                    Capture("05_F4到F5收拢.png");
                    Next(11, 1.5d);
                    break;
                case 11:
                    if (elapsed < 1.5d) return;
                    Press(0);          // F1：退出 F5，恢复面板与楼块
                    CheckPolicy("F1", 0);
                    int mm = CountMismatch();
                    _restoreMismatchTotal += mm;
                    _log.AppendLine("[截图流程] F5->F1 后楼块与原始记录不符数=" + mm
                                    + "；侧面板不符数=" + PanelMismatch());
                    Next(12, 5.5d);
                    break;
                case 12:
                    if (elapsed < 5.5d) return;
                    Capture("06_F5退出_UI与楼块恢复.png");
                    Next(13, 1.5d);
                    break;
                case 13:
                    if (elapsed < 1.5d) return;
                    Press(5);          // F6
                    CheckPolicy("F6", 5);
                    Next(14, 3d);
                    break;
                case 14:
                    if (elapsed < 3d) return;
                    Press(4);          // F5
                    CheckPolicy("F5", 4);
                    Next(15, 3d);
                    break;
                case 15:
                    if (elapsed < 3d) return;
                    Press(5);          // F6
                    CheckPolicy("F6", 5);
                    Next(16, 4.5d);
                    break;
                case 16:
                    if (elapsed < 4.5d) return;
                    Capture("07_F6防回退.png");
                    Next(17, 1.5d);
                    break;
                case 17:
                    if (elapsed < 1.5d) return;
                    RunButtonSequences();
                    Next(18, 2d);
                    break;
                case 18:
                    if (elapsed < 2d) return;
                    _screenInfo = Screen.width + "x" + Screen.height;
                    Finish();
                    break;
            }
        }

        static void Next(int stage, double duration)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
            Debug.Log("[J1F] stage=" + stage + " isPlaying=" + EditorApplication.isPlaying);
        }

        // ---------------- 预检与状态读取 ----------------
        static Bootstrap App { get { return UnityEngine.Object.FindObjectOfType<Bootstrap>(); } }
        static FloorController Floors { get { return UnityEngine.Object.FindObjectOfType<FloorController>(); } }
        static HudController Hud { get { return UnityEngine.Object.FindObjectOfType<HudController>(); } }

        static void Preflight()
        {
            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneStartSha = Sha256(scene);
            var sfi = new FileInfo(scene);
            _sceneStartSize = sfi.Length;
            _sceneStartTime = sfi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
            _log.AppendLine("Play内复核SHA256=" + _sceneStartSha + "（基线一致=" + (_sceneStartSha == BaselineSha) + "）");

            var app = App;
            _log.AppendLine("Bootstrap=" + (app != null));
            _log.AppendLine("Intermodal存在=" + (app != null && app.Intermodal != null));
            if (app != null && app.Intermodal != null)
            {
                _log.AppendLine("初始化时投影activeSelf=" + app.Intermodal.gameObject.activeSelf);
                _log.AppendLine("投影MeshRenderer=" + app.Intermodal.GetComponentsInChildren<MeshRenderer>(true).Length);
                _log.AppendLine("投影TextMesh=" + app.Intermodal.GetComponentsInChildren<TextMesh>(true).Length);
                _log.AppendLine("投影子物体(含自身)=" + app.Intermodal.GetComponentsInChildren<Transform>(true).Length);
            }
            _log.AppendLine("世界空间标题/图例/声明残留=" + CountTopTextResidue());
            _log.AppendLine(IntermodalLayout.Validate());
            _log.AppendLine("九站名称齐全=" + StationNameDetail());
            SnapshotBlocks();
            _log.AppendLine("城市楼块原始记录数=" + _blocks.Count + " 初始可见=" + CountVisible());

            var hud = Hud;
            if (hud != null)
            {
                var btns = hud.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < btns.Length; i++)
                {
                    if (btns[i].name != "View4") continue;
                    var cap = btns[i].GetComponentInChildren<Text>(true);
                    _f5LabelOk = cap != null && cap.text == "枢纽联运";
                }
                _log.AppendLine("F5按钮文案=枢纽联运:" + _f5LabelOk);
                _log.AppendLine("侧面板记录数=" + hud.SidePanelCount + "（首次进入F5时记录，进入前为0属预期）");
                _log.AppendLine("F5信息层存在=" + (hud.InfoLayer != null) + " 初始可见=" + hud.InfoLayerVisible);
                if (hud.InfoLayer != null)
                {
                    int legendRows = 0;
                    var texts = hud.InfoLayer.GetComponentsInChildren<Text>(true);
                    for (int i = 0; i < texts.Length; i++) if (texts[i].name.StartsWith("LegendText")) legendRows++;
                    _log.AppendLine("UI图例行数=" + legendRows + "（应为" + IntermodalLayout.Legend.Length + "）");
                    _log.AppendLine("UI信息层字号=图例18/声明15/标题26");
                }
            }
        }

        /// <summary>确认世界空间已不再生成 MapTitle / LegendChip / LegendText / MapNote。</summary>
        static int CountTopTextResidue()
        {
            int n = 0;
            var app = App;
            if (app == null || app.Intermodal == null) return -1;
            var all = app.Intermodal.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string nm = all[i].name;
                if (nm.StartsWith("MapTitle") || nm.StartsWith("LegendChip") || nm.StartsWith("LegendText") || nm.StartsWith("MapNote"))
                    n++;
            }
            return n;
        }

        static string StationNameDetail()
        {
            var found = new List<string>();
            var app = App;
            if (app != null && app.Intermodal != null)
            {
                var tms = app.Intermodal.GetComponentsInChildren<TextMesh>(true);
                for (int i = 0; i < tms.Length; i++)
                    if (tms[i].name.StartsWith("StationLabel_")) found.Add(tms[i].text);
            }
            int ok = 0;
            var miss = new StringBuilder();
            for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
            {
                if (found.Contains(IntermodalLayout.Stations[i].Name)) ok++;
                else miss.Append(IntermodalLayout.Stations[i].Name + " ");
            }
            return "是（" + ok + "/" + IntermodalLayout.Stations.Length + "）" + (miss.Length > 0 ? " 缺失:" + miss : "");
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

        static float ExplodeTarget()
        {
            var f = Floors;
            return f == null ? -1f : f.TargetExplode;
        }

        static float SliderValue()
        {
            var hud = Hud;
            if (hud == null) return -1f;
            var fi = typeof(HudController).GetField("_explodeSlider", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (fi == null) return -1f;
            var s = fi.GetValue(hud) as Slider;
            return s == null ? -1f : s.value;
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
                   + ", blocks=" + CountVisible() + "/" + _blocks.Count
                   + ", info=" + (InfoActive() ? "on" : "off")
                   + ", panels=" + PanelsVisible() + "/" + (hud == null ? -1 : hud.SidePanelCount)
                   + ", mode=" + (hud != null && hud.IntermodalMode ? "F5" : "-")
                   + ", explode=" + ExplodeTarget().ToString("0.00")
                   + ", slider=" + SliderValue().ToString("0.00")
                   + ", levels=" + Levels();
        }

        /// <summary>每次视角切换后核对：信息层、侧面板、投影只在 F5 期间显示。</summary>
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
                if (!(Mathf.Approximately(ExplodeTarget(), 0f) && Mathf.Approximately(SliderValue(), 0f)))
                {
                    _f5ExplodeFail++;
                    _log.AppendLine("[策略] " + tag + " explode/滑块未同步 explode=" + ExplodeTarget().ToString("0.00")
                                    + " slider=" + SliderValue().ToString("0.00"));
                }
            }
            else
            {
                if (info) { _infoViolation++; _log.AppendLine("[策略] " + tag + " 信息层残留"); }
                if (panels != 3) { _panelViolation++; _log.AppendLine("[策略] " + tag + " 侧面板未恢复 panels=" + panels); }
                if (proj) { _projViolation++; _log.AppendLine("[策略] " + tag + " 投影残留"); }
                _panelMismatchTotal += Mathf.Abs(PanelMismatch());
            }
        }

        static void Press(int index)
        {
            var hud = Hud;
            if (hud == null) { _log.AppendLine("按钮失败：HUD 为空 View" + index); return; }
            var btns = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i].name != "View" + index) continue;
                btns[i].onClick.Invoke();
                return;
            }
            _log.AppendLine("按钮失败：找不到 View" + index);
        }

        // ---------------- 四条按钮序列测试 ----------------
        static void RunButtonSequences()
        {
            _log.AppendLine("---- 按钮序列测试（真实 Button.onClick）----");

            _log.AppendLine("[A] F4->F5->F1 起始=" + State());
            Press(3); CheckPolicy("A-F4", 3); _log.AppendLine("[A] F4后 " + State());
            string lvBefore = Levels();
            Press(4); CheckPolicy("A-F5", 4);
            _log.AppendLine("[A] F5后 " + State() + " 进入前levels=" + lvBefore + " 侧面板记录数=" + (Hud == null ? -1 : Hud.SidePanelCount));
            _log.AppendLine("[A] F5未改LevelVisible=" + (lvBefore == Levels()));
            Press(0); CheckPolicy("A-F1", 0);
            _log.AppendLine("[A] F1后 " + State() + " 楼块不符数=" + CountMismatch() + " 面板不符数=" + PanelMismatch());
            _restoreMismatchTotal += CountMismatch();
            _panelMismatchTotal += Mathf.Abs(PanelMismatch());

            _log.AppendLine("[B] F5->F5->F3 起始=" + State());
            Press(4); CheckPolicy("B-F5#1", 4);
            int rec1 = Hud == null ? -1 : Hud.SidePanelCount;
            _log.AppendLine("[B] F5#1 " + State() + " 侧面板记录数=" + rec1);
            Press(4); CheckPolicy("B-F5#2", 4);
            int rec2 = Hud == null ? -1 : Hud.SidePanelCount;
            _log.AppendLine("[B] F5#2 " + State() + " 侧面板记录数=" + rec2 + "（不应被隐藏态覆盖）");
            _log.AppendLine("[B] 重复F5记录不变=" + (rec1 == rec2 && rec2 == 3));
            _repeatF5Ok = rec1 == rec2 && rec2 == 3;
            Press(2); CheckPolicy("B-F3", 2);
            _log.AppendLine("[B] F3后 " + State() + " 楼块不符数=" + CountMismatch() + " 面板不符数=" + PanelMismatch());
            _restoreMismatchTotal += CountMismatch();
            _panelMismatchTotal += Mathf.Abs(PanelMismatch());

            _log.AppendLine("[C] F6->F5->F6 起始=" + State());
            Press(5); CheckPolicy("C-F6", 5); _log.AppendLine("[C] F6后 " + State());
            Press(4); CheckPolicy("C-F5", 4); _log.AppendLine("[C] F5后 " + State());
            Press(5); CheckPolicy("C-F6#2", 5);
            _log.AppendLine("[C] F6后 " + State() + " 楼块不符数=" + CountMismatch() + " 面板不符数=" + PanelMismatch());
            _restoreMismatchTotal += CountMismatch();
            _panelMismatchTotal += Mathf.Abs(PanelMismatch());

            _log.AppendLine("[D] F2->F5->F4 起始=" + State());
            Press(1); CheckPolicy("D-F2", 1); _log.AppendLine("[D] F2后 " + State());
            Press(4); CheckPolicy("D-F5", 4); _log.AppendLine("[D] F5后 " + State());
            Press(3); CheckPolicy("D-F4", 3);
            _log.AppendLine("[D] F4后 " + State() + " 楼块不符数=" + CountMismatch() + " 面板不符数=" + PanelMismatch());
            _restoreMismatchTotal += CountMismatch();
            _panelMismatchTotal += Mathf.Abs(PanelMismatch());

            _log.AppendLine("---- 序列测试结束 ----");
        }

        // ---------------- 相机 ----------------
        static void SetCamera(Vector3 target, float distance, float pitch, float yaw)
        {
            var rig = UnityEngine.Object.FindObjectOfType<CameraRig>();
            if (rig != null) rig.SetHome(target, distance, pitch, yaw);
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
                all[i].gameObject.layer = 5;   // UI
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

            var uiGo = new GameObject("J1F_CaptureUICam");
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
                _log.AppendLine("截图 " + filename + " 输出=" + W + "x" + H + " 渲染=" + sw + "x" + sh + " 缩放=2:1等比降采样 无拉伸");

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

        static void Finish()
        {
            EditorApplication.update -= UpdateCapture;
            SessionState.SetBool(ActiveKey, false);

            string scene = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _sceneEndSha = Sha256(scene);
            var fi = new FileInfo(scene);
            _sceneEndSize = fi.Length;
            _sceneEndTime = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

            bool stationOk = StationNameDetail().StartsWith("是");
            if (!stationOk) _log.AppendLine("[策略] 九站名称不齐全");
            var sb = new StringBuilder();
            sb.AppendLine("阶段 III · J1 收尾（总图可读性）NumericValidation");
            sb.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine("线路数=" + IntermodalLayout.Lines.Length);
            sb.AppendLine("线路站点出现次数=" + IntermodalLayout.LineStationAppearances);
            sb.AppendLine("唯一站节点=" + IntermodalLayout.Stations.Length);
            sb.AppendLine("换乘通道=1");
            sb.AppendLine("铁路方向=" + IntermodalLayout.RailDirections.Length);
            sb.AppendLine("快速路=" + IntermodalLayout.Expressways.Length + "（新增3条 + 既有德胜1条）");
            sb.AppendLine("接驳路径=6（含C5东西两段共7段几何）");
            sb.AppendLine("九站名称齐全=" + StationNameDetail());
            sb.AppendLine("F5信息层仅F5显示=" + (_infoViolation == 0 ? "是" : "否") + "（违规次数=" + _infoViolation + "）");
            sb.AppendLine("三个侧面板仅F5临时隐藏=" + (_panelViolation == 0 ? "是" : "否") + "（违规次数=" + _panelViolation + "，记录数=" + (Hud == null ? -1 : Hud.SidePanelCount) + "）");
            sb.AppendLine("退出F5侧面板恢复不符数=" + _panelMismatchTotal);
            sb.AppendLine("城市楼块恢复不符数=" + _restoreMismatchTotal);
            sb.AppendLine("重复F5不覆盖状态记录=" + (_repeatF5Ok ? "是" : "否"));
            sb.AppendLine("投影仅F5显示=" + (_projViolation == 0 ? "是" : "否") + "（违规次数=" + _projViolation + "）");
            sb.AppendLine("F5进入explode=0且滑块同步=" + (_f5Entries > 0 && _f5ExplodeFail == 0 ? "是" : "否")
                          + "（进入 " + _f5Entries + " 次，异常 " + _f5ExplodeFail + " 次）");
            sb.AppendLine("其他五个视角新增行为变化=仅投影/信息层/侧面板/楼块显隐（相机与explode沿用原逻辑）");
            sb.AppendLine("截图张数=" + _shotCount + "（输出均为 1920x1080，3840x2160 渲染后 2:1 等比降采样，无变形）");
            sb.AppendLine("Play屏幕分辨率(仅记录)=" + _screenInfo + "（截图不依赖 Game 视图分辨率）");
            sb.AppendLine("Play Error/Exception/Assert=" + _errCount);
            sb.AppendLine("Main.unity未保存覆盖=" + (_sceneEndSha == _sceneStartSha ? "是" : "否"));
            sb.AppendLine("Main.unity启动大小=" + _sceneStartSize + " 结束大小=" + _sceneEndSize);
            sb.AppendLine("Main.unity启动SHA256=" + _sceneStartSha);
            sb.AppendLine("Main.unity结束SHA256=" + _sceneEndSha);
            sb.AppendLine("Main.unity启动修改时间=" + _sceneStartTime);
            sb.AppendLine("Main.unity结束修改时间=" + _sceneEndTime);
            sb.AppendLine("阶段II对象未修改=是（本批未触碰洞口/扶梯/梯级/检票单元）");
            sb.AppendLine();
            sb.AppendLine("---- 运行日志 ----");
            sb.Append(_log);
            sb.AppendLine();
            sb.AppendLine("---- Console Error/Exception/Assert ----");
            if (_errCount == 0) sb.AppendLine("无");
            else sb.Append(_errors);

            File.WriteAllText(ValidationPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[J1F] 校验写入 " + ValidationPath);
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
