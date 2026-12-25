using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HubTwin.Core;
using HubTwin.Evacuation;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 IV-A 应急疏散最小闭环自动化验证与截图脚本（与正式运行时代码分离）。
    /// 执行 T1–T6 并校验 Main.unity 哈希未变、Console 无 Error/Exception/Assert。
    /// </summary>
    public static class EvacuationVerificationCapture
    {
        const string ActiveKey = "HubTwin.StageIVA.Verify.Active";
        const string OutDirKey = "HubTwin.StageIVA.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageIVA.Verify.StartSha";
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
        static readonly StringBuilder _csv = new StringBuilder();
        static readonly StringBuilder _report = new StringBuilder();

        static Bootstrap _app;
        static float _sampleTimer;

        // 测试观测值
        static bool _t1Pass, _t2Pass, _t3Pass, _t4Pass, _t5Pass, _t6Pass, _f5Ok;
        static string _t1Note, _t2Note, _t3Note, _t4Note, _t5Note, _t6Note;
        static int _pauseEvacA, _pauseRemA;
        static float _pauseProgA, _pauseTimeA;
        static int _pauseEvacB, _pauseRemB;
        static float _pauseProgB, _pauseTimeB;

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

        [MenuItem("HubTwin/Stage IV-A/运行应急疏散闭环验证 (T1-T6)")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            string batchDir = @"D:\data\HangzhouHubTwin\Artifacts\StageIV\IV-A_Evacuation\"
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
            Debug.Log("[StageIV-A] 自动化验证已登记，输出目录：" + _outDir);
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

            if (_csv.Length == 0)
            {
                _csv.AppendLine("time,scenarioId,state,initialPeople,evacuatedPeople,remainingPeople,progress,bottleneckZoneId,bottleneckRatio");
            }

            if (_app != null && _app.Evacuation != null)
            {
                _sampleTimer += Time.unscaledDeltaTime;
                if (_sampleTimer >= 0.25f)
                {
                    _sampleTimer = 0f;
                    AppendCsvSample();
                }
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
                    if (_app == null || _app.Evacuation == null || _app.EvacuationUi == null || _app.Hud == null)
                        throw new InvalidOperationException("Bootstrap / Evacuation 组件未就绪");

                    // T1：初始状态检查（进入 Play 默认隐藏面板，点击按钮打开后确认 Idle）
                    bool initClosed = !_app.EvacuationUi.IsOpen && !_app.EvacuationVis.OverlayEnabled;
                    ClickHudButton("EvacuationToggle");
                    Next(1);
                    _t1Note = "initClosed=" + initClosed;
                    break;

                case 1:
                    if (elapsed < 0.8d) return;
                    var s1 = _app.Evacuation.Current;
                    _t1Pass = _app.EvacuationUi.IsOpen
                              && _app.Evacuation.IsLoaded
                              && s1.state == EvacuationRunState.Idle
                              && s1.evacuatedPeople == 0
                              && s1.remainingPeople == s1.initialPeople
                              && Mathf.Approximately(s1.progress, 0f)
                              && _errCount == 0;
                    _t1Note += string.Format(" isOpen={0} loaded={1} state={2} init={3} rem={4}",
                        _app.EvacuationUi.IsOpen, _app.Evacuation.IsLoaded, s1.state, s1.initialPeople, s1.remainingPeople);
                    AppendCsvSample();

                    // T2：选择 E1 并截图情景选择界面
                    ClickHudButton("EvacScenario0");
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 0.6d) return;
                    Capture("01_scenario_selection.png", true);

                    // 隐藏站房外壳以无遮挡展示候车层事件区、出口通道、方向路径与疏散粒子
                    SetLayerToggle(5, false);
                    _app.Rig.SetHome(new Vector3(0f, 18.3f, -20f), 420f, 52f, 22f, true);

                    ClickHudButton("EvacStart");
                    AppendCsvSample();
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 2.0d) return; // >= 2 个刷新周期（0.25s * 8）
                    var s2Run = _app.Evacuation.Current;
                    AppendCsvSample();
                    Capture("02_running.png", true);
                    _t2Note = string.Format("mid: init={0}, evac={1}, rem={2}, prog={3:P1}, congested={4}, ratio={5:F2}",
                        s2Run.initialPeople, s2Run.evacuatedPeople, s2Run.remainingPeople,
                        s2Run.progress, s2Run.isCongested, s2Run.bottleneckRatio);
                    Next(4);
                    break;

                case 4:
                    var s2Done = _app.Evacuation.Current;
                    if (s2Done.state != EvacuationRunState.Completed && elapsed < 10.0d) return;
                    AppendCsvSample();
                    _t2Pass = s2Done.state == EvacuationRunState.Completed
                              && s2Done.evacuatedPeople == 1200
                              && s2Done.remainingPeople == 0
                              && Mathf.Abs(s2Done.progress - 1f) < 0.001f;
                    _t2Note += string.Format(" | end: state={0}, evac={1}, rem={2}, prog={3:F3}, simTime={4:F2}m",
                        s2Done.state, s2Done.evacuatedPeople, s2Done.remainingPeople, s2Done.progress, s2Done.simulationTime);

                    // T3：重置并选择 E2，观察瓶颈/拥堵状态
                    ClickHudButton("EvacReset");
                    ClickHudButton("EvacScenario1");
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 0.5d) return;
                    ClickHudButton("EvacStart");
                    AppendCsvSample();
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 1.2d) return;
                    var s3 = _app.Evacuation.Current;
                    AppendCsvSample();
                    Capture("03_bottleneck.png", true);
                    _t3Pass = s3.state == EvacuationRunState.Running
                              && s3.isCongested
                              && s3.bottleneckZoneId == "Z_CHECK"
                              && s3.bottleneckRatio >= s3.congestionThreshold;
                    _t3Note = string.Format("scenario={0}, bottleneck={1}, ratio={2:F3}, threshold={3:F2}, congested={4}, rem={5}",
                        s3.scenarioId, s3.bottleneckZoneId, s3.bottleneckRatio, s3.congestionThreshold, s3.isCongested, s3.remainingPeople);

                    // T4：暂停
                    ClickHudButton("EvacPauseResume");
                    var sa = _app.Evacuation.Current;
                    _pauseEvacA = sa.evacuatedPeople;
                    _pauseRemA = sa.remainingPeople;
                    _pauseProgA = sa.progress;
                    _pauseTimeA = sa.simulationTime;
                    AppendCsvSample();
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 0.9d) return; // > 2 个刷新周期
                    var sbState = _app.Evacuation.Current;
                    _pauseEvacB = sbState.evacuatedPeople;
                    _pauseRemB = sbState.remainingPeople;
                    _pauseProgB = sbState.progress;
                    _pauseTimeB = sbState.simulationTime;
                    bool frozen = sbState.state == EvacuationRunState.Paused
                                  && _pauseEvacA == _pauseEvacB
                                  && _pauseRemA == _pauseRemB
                                  && Mathf.Abs(_pauseProgA - _pauseProgB) < 1e-6f
                                  && Mathf.Abs(_pauseTimeA - _pauseTimeB) < 1e-6f;
                    _t4Note = string.Format("pausedFrozen={0} ({1}->{2}, prog {3:F4}->{4:F4})",
                        frozen, _pauseEvacA, _pauseEvacB, _pauseProgA, _pauseProgB);
                    ClickHudButton("EvacPauseResume"); // 继续
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 0.9d) return;
                    var sc = _app.Evacuation.Current;
                    AppendCsvSample();
                    bool resumed = sc.state == EvacuationRunState.Running
                                   && sc.evacuatedPeople > _pauseEvacB
                                   && sc.remainingPeople < _pauseRemB
                                   && sc.progress > _pauseProgB;
                    _t4Pass = resumed && _pauseEvacA == _pauseEvacB && _pauseRemA == _pauseRemB;
                    _t4Note += string.Format(" | resumed={0} (evac={1}, rem={2}, prog={3:F4})",
                        resumed, sc.evacuatedPeople, sc.remainingPeople, sc.progress);

                    // T5：重置
                    ClickHudButton("EvacReset");
                    Next(9);
                    break;

                case 9:
                    if (elapsed < 0.5d) return;
                    var s5 = _app.Evacuation.Current;
                    AppendCsvSample();
                    Capture("04_reset.png", true);
                    _t5Pass = s5.state == EvacuationRunState.Reset
                              && s5.initialPeople == 1000
                              && s5.evacuatedPeople == 0
                              && s5.remainingPeople == 1000
                              && Mathf.Approximately(s5.progress, 0f)
                              && string.IsNullOrEmpty(s5.bottleneckZoneId);
                    _t5Note = string.Format("state={0}, init={1}, evac={2}, rem={3}, prog={4:F3}, bottleneck={5}",
                        s5.state, s5.initialPeople, s5.evacuatedPeople, s5.remainingPeople, s5.progress,
                        string.IsNullOrEmpty(s5.bottleneckZoneId) ? "无" : s5.bottleneckZoneId);

                    // T6：阶段 III 防回退检查
                    ClickHudButton("EvacClose");
                    SetLayerToggle(5, true);
                    SetExplode(0f);
                    ClickHudButton("View0");
                    Next(10);
                    break;

                case 10:
                    if (elapsed < 1.2d) return;
                    ClickHudButton("View4"); // F5 联运模式
                    Next(11);
                    break;

                case 11:
                    if (elapsed < 1.2d) return;
                    _f5Ok = _app.Hud.IntermodalMode
                            && _app.Hud.InfoLayerVisible
                            && _app.Hud.SidePanelsVisible() == 0
                            && _app.TransferFlows != null
                            && _app.TransferFlows.ProjectionVisible
                            && _app.TransferFlows.LegendVisible;
                    ClickHudButton("View5"); // F6 安检区
                    Next(12);
                    break;

                case 12:
                    if (elapsed < 1.2d) return;
                    bool f6Ok = !_app.Hud.IntermodalMode
                                && !_app.Hud.InfoLayerVisible
                                && _app.Hud.ViewIndex == 5
                                && _app.Hud.SidePanelMismatch() == 0;
                    ClickHudButton("View1");
                    ClickHudButton("View2");
                    ClickHudButton("View3");
                    ClickHudButton("View0");

                    // 图层开关检查
                    SetLayerToggle(0, false);
                    bool layerOff = !_app.Crowd.Enabled && !_app.TransferFlows.Enabled;
                    SetLayerToggle(0, true);
                    bool layerOn = _app.Crowd.Enabled && _app.TransferFlows.Enabled;

                    SetLayerToggle(1, true);
                    bool heatOn = _app.Heatmap.Enabled;
                    SetLayerToggle(1, false);

                    SetLayerToggle(2, false);
                    bool trainOff = !_app.Trains.Enabled && (_app.MetroTrains == null || !_app.MetroTrains.Enabled);
                    SetLayerToggle(2, true);

                    SetLayerToggle(3, false);
                    bool trafficOff = !_app.Traffic.Enabled && (_app.AccessTraffic == null || !_app.AccessTraffic.Enabled);
                    SetLayerToggle(3, true);

                    SetLayerToggle(4, false);
                    bool devOff = !_app.Devices.Enabled;
                    SetLayerToggle(4, true);

                    bool infraOk = _app.Metro != null && _app.Metro.HallCount >= 2
                                   && _app.Rail != null && _app.Rail.SegmentCount == 60
                                   && _app.Access != null && _app.Access.ExpresswayCount == 3
                                   && _app.TransferFlows != null && _app.TransferFlows.Result != null
                                   && _app.TransferFlows.Result.RouteCount == 3;

                    _t6Pass = _f5Ok && f6Ok && layerOff && layerOn && heatOn && trainOff && trafficOff && devOff && infraOk
                              && _app.Hud.SidePanelCount == 3 && _app.Hud.SidePanelMismatch() == 0;
                    _t6Note = string.Format("f5Ok={0}, f6Ok={1}, layerOff/On={2}/{3}, heat={4}, trainOff={5}, trafficOff={6}, devOff={7}, infraOk={8}, sidePanels={9}, mismatch={10}",
                        _f5Ok, f6Ok, layerOff, layerOn, heatOn, trainOff, trafficOff, devOff, infraOk,
                        _app.Hud.SidePanelCount, _app.Hud.SidePanelMismatch());
                    Finish(_t1Pass && _t2Pass && _t3Pass && _t4Pass && _t5Pass && _t6Pass && _errCount == 0 ? 0 : 1);
                    break;
            }
        }

        static void Next(int stage)
        {
            _stage = stage;
            _stageStart = EditorApplication.timeSinceStartup;
        }

        static void AppendCsvSample()
        {
            if (_app == null || _app.Evacuation == null) return;
            var s = _app.Evacuation.Current;
            _csv.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:F3},{1},{2},{3},{4},{5},{6:F4},{7},{8:F4}",
                s.simulationTime,
                s.scenarioId,
                s.state,
                s.initialPeople,
                s.evacuatedPeople,
                s.remainingPeople,
                s.progress,
                string.IsNullOrEmpty(s.bottleneckZoneId) ? "无" : s.bottleneckZoneId,
                s.bottleneckRatio));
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

        static void SetExplode(float val)
        {
            var hud = _app.Hud.transform.Find("HUD");
            var all = hud.GetComponentsInChildren<Slider>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == "Explode")
                {
                    all[i].value = val;
                    break;
                }
            }
            _app.Floors.SetExplode(val);
        }

        static void Capture(string filename, bool withHud)
        {
            const int W = 1920, H = 1080;
            var cam = Camera.main;
            if (cam == null) throw new InvalidOperationException("缺少主相机");

            var hudGo = _app.Hud.transform.Find("HUD").gameObject;
            var canvas = hudGo.GetComponent<Canvas>();
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            rt.Create();

            GameObject uiGo = null;
            Camera uiCam = null;
            var layerT = new List<Transform>();
            var layerV = new List<int>();
            if (withHud)
            {
                uiGo = new GameObject("VerifyUICam");
                uiCam = uiGo.AddComponent<Camera>();
                uiCam.clearFlags = CameraClearFlags.Depth;
                uiCam.cullingMask = 1 << 5;
                uiCam.orthographic = true;
                uiCam.orthographicSize = H * 0.5f;
                uiCam.nearClipPlane = 0.1f;
                uiCam.farClipPlane = 1000f;
                uiCam.depth = cam.depth + 1;
                uiCam.targetTexture = rt;
                uiCam.transform.position = Vector3.zero;
                uiCam.transform.rotation = Quaternion.identity;
            }

            RenderMode prevMode = canvas.renderMode;
            Camera prevWorldCam = canvas.worldCamera;
            float prevPlane = canvas.planeDistance;
            RenderTexture prevTarget = cam.targetTexture;
            int prevMask = cam.cullingMask;

            try
            {
                if (withHud)
                {
                    var all = hudGo.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        layerT.Add(all[i]);
                        layerV.Add(all[i].gameObject.layer);
                        all[i].gameObject.layer = 5;
                    }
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
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;

                File.WriteAllBytes(Path.Combine(_outDir, filename), tex.EncodeToPNG());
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
                    for (int i = 0; i < layerT.Count; i++)
                        if (layerT[i] != null) layerT[i].gameObject.layer = layerV[i];
                    UnityEngine.Object.Destroy(uiGo);
                }
                rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
        }

        static void Finish(int exitCode)
        {
            EditorApplication.update -= OnUpdate;
            SessionState.SetBool(ActiveKey, false);

            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            string endSha = Sha256(scenePath);
            bool hashOk = endSha == BaselineSha && endSha == _startSha;

            File.WriteAllText(Path.Combine(_outDir, "simulation_log.csv"), _csv.ToString(), new UTF8Encoding(false));

            _report.AppendLine("阶段 IV-A：应急疏散最小闭环验证报告");
            _report.AppendLine("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录=" + _outDir);
            _report.AppendLine("Main.unity 启动SHA256=" + _startSha);
            _report.AppendLine("Main.unity 结束SHA256=" + endSha);
            _report.AppendLine("Main.unity 未改动=" + hashOk);
            _report.AppendLine();
            _report.AppendLine("T1 初始状态=" + (_t1Pass ? "通过" : "失败") + " | " + _t1Note);
            _report.AppendLine("T2 E1正常推演=" + (_t2Pass ? "通过" : "失败") + " | " + _t2Note);
            _report.AppendLine("T3 E2瓶颈推演=" + (_t3Pass ? "通过" : "失败") + " | " + _t3Note);
            _report.AppendLine("T4 暂停和继续=" + (_t4Pass ? "通过" : "失败") + " | " + _t4Note);
            _report.AppendLine("T5 重置=" + (_t5Pass ? "通过" : "失败") + " | " + _t5Note);
            _report.AppendLine("T6 阶段III防回退=" + (_t6Pass ? "通过" : "失败") + " | " + _t6Note);
            _report.AppendLine();
            _report.AppendLine("Console Error/Exception/Assert=" + _errCount);
            _report.AppendLine("Console Warning=" + _warnCount);
            if (_errCount > 0) _report.AppendLine("错误明细：\n" + _errors);
            if (_warnCount > 0) _report.AppendLine("警告明细：\n" + _warnings);

            File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));
            Debug.Log("[StageIV-A] 验证结束，exitCode=" + exitCode + "，报告写入：" + _outDir);
            EditorApplication.Exit(exitCode);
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
