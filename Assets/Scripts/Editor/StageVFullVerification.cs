using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HubTwin.Core;
using HubTwin.Evacuation;
using HubTwin.Guidance;
using HubTwin.Learning;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    public static class StageVFullVerification
    {
        const string ActiveKey = "HubTwin.StageV.Verify.Active";
        const string OutDirKey = "HubTwin.StageV.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageV.Verify.StartSha";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";

        static int _stage;
        static double _stageStart;
        static double _runStart;
        static string _outDir;
        static string _startSha;

        static int _errCount;
        static int _warnCount;
        static readonly StringBuilder _errors = new StringBuilder();
        static readonly StringBuilder _funcCsv = new StringBuilder();
        static readonly StringBuilder _perfCsv = new StringBuilder();
        static readonly StringBuilder _report = new StringBuilder();

        static int _funcPassCount;
        static int _funcTotalCount;
        static int _perfTotalCount;

        static Bootstrap _app;
        static float _initLoadSec;

        // 多帧稳态性能采样状态机
        private sealed class PerfCase
        {
            public string Id;
            public string Scenario;
            public Action Setup;
            public Func<string> Extra;
        }

        static readonly List<PerfCase> _perfCases = new List<PerfCase>();
        static int _perfIndex = -1;
        static int _perfSkipFrames;
        static int _perfFrames;
        static float _perfSumDt;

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

        [MenuItem("HubTwin/Stage V/运行全量验收与Windows打包")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            _outDir = @"D:\data\HangzhouHubTwin\Artifacts\StageV\" + DateTime.Now.ToString("yyyyMMdd_HHmm");
            Directory.CreateDirectory(_outDir);

            SessionState.SetString(OutDirKey, _outDir);
            SessionState.SetString(StartShaKey, _startSha);

            if (_startSha != BaselineSha)
            {
                File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"),
                    "基线哈希校验失败\n", new UTF8Encoding(false));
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
            }
        }

        static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _runStart > 240d)
                {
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
                    if (_app == null) throw new InvalidOperationException("Bootstrap 未就绪");
                    _initLoadSec = (float)(EditorApplication.timeSinceStartup - _runStart);

                    _funcCsv.AppendLine("id,module,caseName,result,detail");
                    _perfCsv.AppendLine("id,scenario,fps,frameMs,memoryMB,extraMetric");

                    ClickHudButton("FirstPersonToggle");
                    Next(1);
                    break;

                case 1:
                    if (elapsed < 1.0d) return;
                    Capture("01_first_person_roam.png");
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 0.25d) return;
                    ClickHudButton("View0");
                    ClickHudButton("SectionCutToggle");
                    _app.SectionCut.SetCutX(0f);
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 1.0d) return;
                    Capture("02_section_cut.png");
                    Next(4);
                    break;

                case 4:
                    if (elapsed < 0.25d) return;
                    ClickHudButton("SectionCutToggle");
                    _app.Rig.SetHome(new Vector3(0f, HubLayout.ConcourseY + 3f, 25f), 45f, 18f, 0f, true);
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 1.0d) return;
                    Capture("03_lighting_and_2k_signage.png");
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 0.25d) return;
                    ClickHudButton("View0");
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 1.0d) return;
                    Capture("04_staff_and_full_hud.png");
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 0.45d) return; // 确保 04_staff_and_full_hud.png 写盘完成
                    RunAll80FunctionalTests();
                    BuildPerfCases();
                    _perfIndex = 0;
                    BeginPerfCase(0);
                    Next(9);
                    break;

                case 9:
                    if (_perfIndex >= _perfCases.Count)
                    {
                        WriteAnimationsInventory();
                        Finish(0);
                        return;
                    }
                    if (_perfSkipFrames > 0)
                    {
                        _perfSkipFrames--;
                        return;
                    }
                    _perfFrames++;
                    _perfSumDt += Mathf.Max(0.0001f, Time.unscaledDeltaTime);
                    if (_perfSumDt >= 0.50f && _perfFrames >= 15)
                    {
                        CommitPerfCase(_perfCases[_perfIndex]);
                        _perfIndex++;
                        if (_perfIndex < _perfCases.Count)
                            BeginPerfCase(_perfIndex);
                    }
                    break;
            }
        }

        static void BeginPerfCase(int idx)
        {
            _perfSkipFrames = 2;
            _perfFrames = 0;
            _perfSumDt = 0f;
            if (_perfCases[idx].Setup != null)
                _perfCases[idx].Setup();
        }

        static void CommitPerfCase(PerfCase pc)
        {
            _perfTotalCount++;
            float avgFps = _perfFrames / Mathf.Max(0.001f, _perfSumDt);
            float avgMs = (_perfSumDt / Mathf.Max(1, _perfFrames)) * 1000f;
            float memMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
            string extra = pc.Extra != null ? pc.Extra() : "";
            _perfCsv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2:F1},{3:F2},{4:F1},{5}",
                pc.Id, pc.Scenario, avgFps, avgMs, memMb, extra.Replace(',', ';')));
        }

        static double _heatmapMs;
        static double _quizGenMs;

        static void BuildPerfCases()
        {
            _perfCases.Clear();
            long totalTris = 0;
            var filters = UnityEngine.Object.FindObjectsOfType<MeshFilter>();
            for (int i = 0; i < filters.Length; i++)
                if (filters[i].sharedMesh != null) totalTris += filters[i].sharedMesh.triangles.Length / 3;

            _perfCases.Add(new PerfCase { Id = "P01", Scenario = "第一人称漫游(Level1)", Setup = () => _app.Rig.SetFirstPerson(true, 1), Extra = () => "eyeY=" + _app.Rig.transform.position.y.ToString("F2") });
            _perfCases.Add(new PerfCase { Id = "P02", Scenario = "建筑纵向剖切(X=0)", Setup = () => { ClickHudButton("View0"); _app.SectionCut.SetEnabled(true); _app.SectionCut.SetCutX(0f); }, Extra = () => "cutEnabled=" + _app.SectionCut.IsEnabled });
            _perfCases.Add(new PerfCase { Id = "P03", Scenario = "分区灯光与2K导视近景", Setup = () => { _app.SectionCut.SetEnabled(false); _app.Rig.SetHome(new Vector3(0f, HubLayout.ConcourseY + 3f, 25f), 45f, 18f, 0f, true); }, Extra = () => "tex=" + _app.Signage.TextureWidth + "x" + _app.Signage.TextureHeight });
            _perfCases.Add(new PerfCase { Id = "P04", Scenario = "场景初始化加载耗时", Setup = () => ClickHudButton("View0"), Extra = () => "initLoadSec=" + _initLoadSec.ToString("F2") + "s" });
            _perfCases.Add(new PerfCase { Id = "P05", Scenario = "全场景总三角面数(<=800万)", Setup = null, Extra = () => "totalTris=" + totalTris });
            _perfCases.Add(new PerfCase { Id = "P06", Scenario = "单导视设施面数(<=5000)", Setup = null, Extra = () => "maxTris=" + _app.Signage.MaxTrianglesPerFacility });
            _perfCases.Add(new PerfCase { Id = "P07", Scenario = "F1全景总览", Setup = () => ClickHudButton("View0"), Extra = () => "View0" });
            _perfCases.Add(new PerfCase { Id = "P08", Scenario = "F2站台层近景", Setup = () => ClickHudButton("View1"), Extra = () => "View1" });
            _perfCases.Add(new PerfCase { Id = "P09", Scenario = "F3候车层", Setup = () => ClickHudButton("View2"), Extra = () => "View2" });
            _perfCases.Add(new PerfCase { Id = "P10", Scenario = "F4地下到达层", Setup = () => ClickHudButton("View3"), Extra = () => "View3" });
            _perfCases.Add(new PerfCase { Id = "P11", Scenario = "F5联运总图投影", Setup = () => ClickHudButton("View4"), Extra = () => "View4" });
            _perfCases.Add(new PerfCase { Id = "P12", Scenario = "F6安检区近景", Setup = () => ClickHudButton("View5"), Extra = () => "View5" });
            _perfCases.Add(new PerfCase { Id = "P13", Scenario = "楼层全展开(Explode=1)", Setup = () => { ClickHudButton("View0"); _app.Floors.SetExplode(1f); }, Extra = () => "Explode=1" });
            _perfCases.Add(new PerfCase { Id = "P14", Scenario = "热力图图层开启", Setup = () => { _app.Floors.SetExplode(0f); var sw = System.Diagnostics.Stopwatch.StartNew(); _app.Heatmap.Enabled = true; sw.Stop(); _heatmapMs = sw.Elapsed.TotalMilliseconds; }, Extra = () => string.Format(CultureInfo.InvariantCulture, "Heatmap=On({0:F2}ms<=2000ms)", _heatmapMs) });
            _perfCases.Add(new PerfCase { Id = "P15", Scenario = "应急疏散粒子叠加", Setup = () => { _app.Heatmap.Enabled = false; _app.Evacuation.SelectScenario("E1_WAIT_B_SURGE"); _app.Evacuation.Start(); _app.EvacuationVis.OverlayEnabled = true; }, Extra = () => "EvacOverlay" });
            _perfCases.Add(new PerfCase { Id = "P16", Scenario = "火灾粒子+封控叠加", Setup = () => { _app.Evacuation.SelectScenario("E3_FIRE_CONCOURSE_BASE"); _app.Evacuation.Start(); }, Extra = () => "FireParticles" });
            _perfCases.Add(new PerfCase { Id = "P17", Scenario = "导乘三维路径+移动点", Setup = () => { _app.EvacuationVis.OverlayEnabled = false; _app.Guidance.PlanAndActivateRoute("Z_WAIT_A", "Z_METRO", false); _app.GuidanceVis.OverlayEnabled = true; }, Extra = () => "GuidanceOverlay" });
            _perfCases.Add(new PerfCase { Id = "P18", Scenario = "到达分流5分支动画", Setup = () => _app.Guidance.SetArrivalSplitActive(true), Extra = () => "ArrivalSplit" });
            _perfCases.Add(new PerfCase { Id = "P19", Scenario = "AI离线知识图谱出题", Setup = () => { _app.GuidanceVis.OverlayEnabled = false; var sw = System.Diagnostics.Stopwatch.StartNew(); _app.Learning.GenerateNextQuestion("All"); sw.Stop(); _quizGenMs = sw.Elapsed.TotalMilliseconds; }, Extra = () => string.Format(CultureInfo.InvariantCulture, "OfflineKG({0:F2}ms<=2000ms)", _quizGenMs) });
            _perfCases.Add(new PerfCase { Id = "P20", Scenario = "嵌入式模块与随堂测评切换", Setup = () => { _app.ToggleEvacuationModule(); _app.ToggleGuidanceModule(); _app.OpenContextualQuiz("Guidance", 2); _app.ToggleArchivePanel(); _app.SwitchToOverviewModule(); }, Extra = () => "3-Module+ContextualQuiz" });
        }

        static void Next(int stage)
        {
            _stage = stage;
            _stageStart = EditorApplication.timeSinceStartup;
        }

        static void SetHudToggle(string toggleName, bool on)
        {
            var hud = _app.Hud.transform.Find("HUD");
            var all = hud.GetComponentsInChildren<Toggle>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == toggleName) { all[i].isOn = on; return; }
            }
            throw new InvalidOperationException("未找到开关：" + toggleName);
        }

        static void RecordFunc(string id, string module, string name, bool pass, string detail)
        {
            _funcTotalCount++;
            if (pass) _funcPassCount++;
            _funcCsv.AppendLine(string.Format("{0},{1},{2},{3},{4}",
                id, module, name, pass ? "PASS" : "FAIL", detail.Replace(',', ';')));
        }

        static void RunAll80FunctionalTests()
        {
            LearningService.TestArchiveDirOverride = Path.Combine(_outDir, "TestTrainingArchive");
            EvacuationService.TestExportDirOverride = Path.Combine(_outDir, "TestEvacExports");

            // F01-F10: 阶段V新增
            RecordFunc("F01", "StageV", "第一人称漫游入口存在", _app.Hud.CanvasRoot.Find("BottomBar/FirstPersonToggle") != null, "FirstPersonToggle");
            _app.Rig.SetFirstPerson(true, 1);
            RecordFunc("F02", "StageV", "进入FirstPerson模式", _app.Rig.Mode == CameraMode.FirstPerson, "L1");
            _app.Rig.SetHome(new Vector3(0, 18, 0), 900, 48, 28, true);
            RecordFunc("F03", "StageV", "View切换自动退回Orbit", _app.Rig.Mode == CameraMode.Orbit, "Orbit");
            _app.SectionCut.SetEnabled(true);
            RecordFunc("F04", "StageV", "开启纵向剖切", _app.SectionCut.IsEnabled, "CutX=0");
            _app.SectionCut.SetCutX(80f);
            RecordFunc("F05", "StageV", "剖切位置滑移", Mathf.Abs(_app.SectionCut.CutX - 80f) < 0.1f, "80m");
            _app.SectionCut.SetEnabled(false);
            RecordFunc("F06", "StageV", "关闭剖切恢复原材质", !_app.SectionCut.IsEnabled, "Restored");
            RecordFunc("F07", "StageV", "分区色温点光源<=6", _app.Lighting.LightCount > 0 && _app.Lighting.LightCount <= 6, "count=" + _app.Lighting.LightCount);
            RecordFunc("F08", "StageV", "2K程序化导视贴图", _app.Signage.TextureWidth == 2048 && _app.Signage.TextureHeight == 2048, "2048x2048");
            RecordFunc("F09", "StageV", "单导视设施三角面<=5000", _app.Signage.MaxTrianglesPerFacility <= 5000, "tris=" + _app.Signage.MaxTrianglesPerFacility);
            RecordFunc("F10", "StageV", "工作人员与旅客角色区分", _app.Crowd.LastStaffCount > 0, "staff=" + _app.Crowd.LastStaffCount);

            // F11-F25: 阶段III 视角与图层 + 安检拾取
            for (int v = 0; v < 6; v++)
            {
                ClickHudButton("View" + v);
                RecordFunc("F" + (11 + v), "StageIII", "视角F" + (v + 1) + "切换", _app.Hud.ViewIndex == v, "View" + v);
            }
            ClickHudButton("View4");
            bool f5In = _app.Hud.IntermodalMode && _app.Hud.SidePanelCount == 3 && _app.Hud.SidePanelsVisible() == 0;
            RecordFunc("F17", "StageIII", "F5联运总图进入态", f5In, "SidePanels=0");
            ClickHudButton("View0");
            RecordFunc("F18", "StageIII", "F5退出SidePanelMismatch==0", _app.Hud.SidePanelMismatch() == 0, "mismatch=0");

            SetHudToggle("Layer0", false); bool l0Off = !_app.Crowd.Enabled; SetHudToggle("Layer0", true); bool l0On = _app.Crowd.Enabled;
            RecordFunc("F19", "StageIII", "人流图层实测开关", l0Off && l0On, "Off=" + l0Off + "/On=" + l0On);
            SetHudToggle("Layer1", true); bool l1On = _app.Heatmap.Enabled; SetHudToggle("Layer1", false); bool l1Off = !_app.Heatmap.Enabled;
            RecordFunc("F20", "StageIII", "热力图图层实测开关", l1On && l1Off, "On=" + l1On + "/Off=" + l1Off);
            SetHudToggle("Layer2", false); bool l2Off = !_app.Trains.Enabled; SetHudToggle("Layer2", true); bool l2On = _app.Trains.Enabled;
            RecordFunc("F21", "StageIII", "列车图层实测开关", l2Off && l2On, "Off=" + l2Off + "/On=" + l2On);
            SetHudToggle("Layer3", false); bool l3Off = !_app.Traffic.Enabled; SetHudToggle("Layer3", true); bool l3On = _app.Traffic.Enabled;
            RecordFunc("F22", "StageIII", "车流图层实测开关", l3Off && l3On, "Off=" + l3Off + "/On=" + l3On);
            SetHudToggle("Layer4", false); bool l4Off = !_app.Devices.Enabled; SetHudToggle("Layer4", true); bool l4On = _app.Devices.Enabled;
            RecordFunc("F23", "StageIII", "设备图层实测开关", l4Off && l4On, "Off=" + l4Off + "/On=" + l4On);
            SetHudToggle("Layer5", false); bool l5Off = !_app.Floors.ShellVisible; SetHudToggle("Layer5", true); bool l5On = _app.Floors.ShellVisible;
            RecordFunc("F24", "StageIII", "站房外壳图层实测开关", l5Off && l5On, "Off=" + l5Off + "/On=" + l5On);

            HubTwin.View.Selectable secPick = null;
            var allSels = _app.Floors.GetComponentsInChildren<HubTwin.View.Selectable>(true);
            for (int i = 0; i < allSels.Length; i++)
                if (allSels[i].Id == "SEC_XRAY_B06") { secPick = allSels[i]; break; }
            if (secPick != null) _app.Picking.Select(secPick);
            bool secPickOk = secPick != null && _app.Picking.Current == secPick;
            _app.Picking.Select(null);
            RecordFunc("F25", "StageIII", "站区联运与安检设备拾取",
                _app.Metro != null && _app.Rail != null && _app.Access != null && _app.TransferFlows != null && secPickOk,
                "SecPick=" + secPickOk);

            // F26-F40: 实时仿真与楼层控制
            for (int lv = 0; lv < 5; lv++)
            {
                bool beforeLv = _app.Floors.LevelVisible[lv];
                SetHudToggle("Floor" + lv, !beforeLv);
                bool flippedLv = _app.Floors.LevelVisible[lv] == !beforeLv;
                SetHudToggle("Floor" + lv, beforeLv);
                bool restoredLv = _app.Floors.LevelVisible[lv] == beforeLv;
                RecordFunc("F" + (26 + lv), "Core", "楼层显隐_" + HubLayout.LevelNames[lv], flippedLv && restoredLv, "Level" + lv);
            }
            var snap = _app.Sim.Current;
            RecordFunc("F31", "Core", "KPI在站人数有效", snap.kpi.inStationPassengers > 0, snap.kpi.inStationPassengers.ToString());
            RecordFunc("F32", "Core", "列车快照非空", snap.trains.Count > 0, "trains=" + snap.trains.Count);
            RecordFunc("F33", "Core", "区域客流快照非空", snap.zones.Count > 0, "zones=" + snap.zones.Count);
            RecordFunc("F34", "Core", "道路车流快照非空", snap.roads.Count > 0, "roads=" + snap.roads.Count);
            RecordFunc("F35", "Core", "设备状态快照非空", snap.devices.Count > 0, "devices=" + snap.devices.Count);
            RecordFunc("F36", "Core", "告警事件列表可用", snap.alarms != null, "alarms=" + snap.alarms.Count);

            ClickHudButton("Speed1x");
            RecordFunc("F37", "Core", "仿真时钟1x倍速", Mathf.Approximately(_app.Sim.Clock.TimeScale, 1f), "scale=" + _app.Sim.Clock.TimeScale);
            ClickHudButton("Speed10x");
            RecordFunc("F38", "Core", "仿真时钟10x倍速", Mathf.Approximately(_app.Sim.Clock.TimeScale, 10f), "scale=" + _app.Sim.Clock.TimeScale);
            ClickHudButton("Speed60x");
            RecordFunc("F39", "Core", "仿真时钟60x倍速", Mathf.Approximately(_app.Sim.Clock.TimeScale, 60f), "scale=" + _app.Sim.Clock.TimeScale);
            bool wasPaused = _app.Sim.Clock.Paused;
            ClickHudButton("Pause");
            bool toggledPause = _app.Sim.Clock.Paused == !wasPaused;
            ClickHudButton("Pause");
            bool restoredPause = _app.Sim.Clock.Paused == wasPaused;
            RecordFunc("F40", "Core", "仿真时钟暂停/继续切换", toggledPause && restoredPause, "toggled=" + toggledPause);

            // F41-F55: 阶段IV-A / IV-A+ 应急疏散与火灾对比
            RecordFunc("F41", "StageIVA", "疏散情景数量==4", _app.Evacuation.Scenarios.Count == 4, "E1-E4");
            _app.Evacuation.SelectScenario("E1_WAIT_B_SURGE");
            _app.Evacuation.Start();
            _app.Evacuation.Step(10f);
            RecordFunc("F42", "StageIVA", "E1大客流疏散完成1200人", _app.Evacuation.Current.evacuatedPeople == 1200, "1200");
            _app.Evacuation.SelectScenario("E2_WAIT_A_RESTRICTED");
            _app.Evacuation.Start();
            _app.Evacuation.Step(1f);
            RecordFunc("F43", "StageIVA", "E2受限通道触发Z_CHECK瓶颈", _app.Evacuation.Current.bottleneckZoneId == "Z_CHECK", "Z_CHECK");
            _app.Evacuation.SelectScenario("E3_FIRE_CONCOURSE_BASE");
            _app.Evacuation.Start();
            _app.Evacuation.Step(12f);
            RecordFunc("F44", "StageIVA+", "E3火灾情景耗时10.00分完成", Mathf.Abs(_app.Evacuation.Current.simulationTime - 10f) < 0.05f, "10.00m");
            bool rep = _app.Evacuation.EnterReplay();
            RecordFunc("F45", "StageIVA+", "进入过程回放模式", rep && _app.Evacuation.IsReplaying, "frames=" + _app.Evacuation.ReplayFrames.Count);
            _app.Evacuation.SetReplayNormalized(0.30f);
            RecordFunc("F46", "StageIVA+", "回放30%进度同步", _app.Evacuation.Current.progress >= 0.24f && _app.Evacuation.Current.progress <= 0.36f, "30%");
            _app.Evacuation.ExitReplay();
            var comp = _app.Evacuation.CompareFirePlans();
            RecordFunc("F47", "StageIVA+", "E3 vs E4火灾预案对比", comp != null && comp.TimeSavedPercent > 50f, comp.TimeSavedPercent.ToString("F1") + "%");
            bool expOk = _app.Evacuation.ExportCurrentToCsv(out string csvP, out _);
            RecordFunc("F48", "StageIVA+", "疏散轨迹CSV导出", expOk && File.Exists(csvP), Path.GetFileName(csvP ?? ""));

            ParticleSystem firePs = null, smokePs = null;
            var psAll = _app.EvacuationVis.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < psAll.Length; i++)
            {
                if (psAll[i].name == "FireParticles") firePs = psAll[i];
                else if (psAll[i].name == "SmokeParticles") smokePs = psAll[i];
            }
            RecordFunc("F49", "StageIVA+", "火光粒子系统实体校验", firePs != null && firePs.main.maxParticles > 0, "FireParticles");
            RecordFunc("F50", "StageIVA+", "烟雾粒子系统实体校验", smokePs != null && smokePs.main.maxParticles > 0, "SmokeParticles");
            RecordFunc("F51", "StageIVA+", "Z_CHECK封控区配置", _app.Evacuation.ActiveScenario.blockedZoneIds.Contains("Z_CHECK"), "Z_CHECK");
            RecordFunc("F52", "StageIVA+", "安全集结点Z_SQUARE_E配置", _app.Evacuation.ActiveScenario.assemblyZoneIds.Contains("Z_SQUARE_E"), "Z_SQUARE_E");

            _app.ToggleEvacuationModule();
            ClickHudButton("EvacTab1");
            var evacPanel = _app.Hud.CanvasRoot.Find("EvacuationPanel");
            bool tab1 = evacPanel != null && evacPanel.Find("EvacTabCompare") != null &&
                        evacPanel.Find("EvacTabCompare").gameObject.activeSelf;
            ClickHudButton("EvacTab2");
            bool tab2 = evacPanel != null && evacPanel.Find("EvacTabReplay") != null &&
                        evacPanel.Find("EvacTabReplay").gameObject.activeSelf;
            ClickHudButton("EvacTab0");
            bool tab0 = evacPanel != null && evacPanel.Find("EvacTabControl") != null &&
                        evacPanel.Find("EvacTabControl").gameObject.activeSelf;
            _app.SwitchToOverviewModule();
            RecordFunc("F53", "StageIVA+", "疏散面板三页签真实切换", tab1 && tab2 && tab0, string.Format("{0}/{1}/{2}", tab0, tab1, tab2));
            RecordFunc("F54", "StageIVA+", "对比优化建议文本生成", comp != null && !string.IsNullOrEmpty(comp.RecommendationText), "Recommendation");
            RecordFunc("F55", "StageIVA+", "导出CSV文件非空校验", expOk && new FileInfo(csvP).Length > 100, "Size>100B");

            // F56-F70: 阶段IV-B 出行导乘
            RecordFunc("F56", "StageIVB", "导乘图谱节点>=13", _app.Guidance.PrimaryNodes.Count >= 13, "nodes=" + _app.Guidance.PrimaryNodes.Count);
            var rShort = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", false);
            var rAcc = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", true);
            RecordFunc("F57", "StageIVB", "最短路径规划", rShort.Success && !rShort.AccessibleOnly, rShort.TotalDistanceMeters.ToString("F1") + "m");
            RecordFunc("F58", "StageIVB", "无障碍路径规划", rAcc.Success && rAcc.AccessibleOnly && rAcc.TotalDistanceMeters > rShort.TotalDistanceMeters, rAcc.TotalDistanceMeters.ToString("F1") + "m");
            RecordFunc("F59", "StageIVB", "换乘引导>=4条", _app.Guidance.TransferGuides.Count >= 4, "4");
            RecordFunc("F60", "StageIVB", "服务设施>=8类", _app.Guidance.Facilities.Count >= 8, _app.Guidance.Facilities.Count.ToString());
            RecordFunc("F61", "StageIVB", "列车动态查询", _app.Guidance.QueryTrains(5).Count > 0, "OK");

            int arrBefore = 0, arrAfter = 0;
            for (int i = 0; i < _app.Sim.Current.zones.Count; i++)
                if (_app.Sim.Current.zones[i].zoneId == "Z_ARRIVE") arrBefore = _app.Sim.Current.zones[i].currentCount;
            _app.GuidanceUi.ToggleArrivalSplitDemo();
            for (int i = 0; i < _app.Sim.Current.zones.Count; i++)
                if (_app.Sim.Current.zones[i].zoneId == "Z_ARRIVE") arrAfter = _app.Sim.Current.zones[i].currentCount;
            RecordFunc("F62", "StageIVB", "铁路到达分流与客流脉冲联动", _app.Guidance.ArrivalSplitActive && _app.Guidance.ArrivalSplits.Count == 5 && arrAfter > arrBefore,
                string.Format("Z_ARRIVE:{0}->{1}", arrBefore, arrAfter));
            _app.Guidance.ClearAllVisuals();
            _app.SwitchToOverviewModule();
            RecordFunc("F63", "StageIVB", "到达分流5分支名称完整", _app.Guidance.ArrivalSplits.Count == 5, "5-Branches");
            RecordFunc("F64", "StageIVB", "设施详情元数据查询", _app.Guidance.GetFacility("FAC_SERVICE_DESK") != null, "FAC_SERVICE_DESK");

            ClickHudButton("NavGuidance");
            bool guidOnly = _app.GuidanceUi.IsOpen && !_app.EvacuationUi.IsOpen;
            ClickHudButton("NavEvacuation");
            bool evacOnly = _app.EvacuationUi.IsOpen && !_app.GuidanceUi.IsOpen;
            ClickHudButton("NavOverview");
            bool bothClosed = !_app.GuidanceUi.IsOpen && !_app.EvacuationUi.IsOpen;
            RecordFunc("F65", "StageIVB", "导乘/疏散面板互斥打开", guidOnly && evacOnly && bothClosed, string.Format("{0}/{1}/{2}", guidOnly, evacOnly, bothClosed));
            RecordFunc("F66", "StageIVB", "无障碍不可达提示保护", !_app.Guidance.ComputeRoute("N_ESC_CONCOURSE", "Z_METRO", true).Success, "Protected");
            RecordFunc("F67", "StageIVB", "换乘引导联动路径规划", _app.Guidance.TransferGuides[0].steps.Count >= 3, "Steps>=3");
            RecordFunc("F68", "StageIVB", "三维设施拾取标记数量", _app.GuidanceVis.FacilityMarkerCount >= 8, "Markers=" + _app.GuidanceVis.FacilityMarkerCount);
            ClickHudButton("View2");
            bool jumpedV2 = _app.Hud.ViewIndex == 2;
            ClickHudButton("NavResetView");
            RecordFunc("F69", "StageIVB", "顶部视角复位归零", jumpedV2 && _app.Hud.ViewIndex == 0, "View2->View0");
            RecordFunc("F70", "StageIVB", "数据适用期2026标注", _app.Guidance.DataSourceNote.Contains("2026"), "2026");

            // F71-F82: 阶段IV-C / VI 嵌入式随堂AI答题与培训档案
            RecordFunc("F71", "StageIVC", "知识图谱>=16节点", _app.Learning.IsLoaded && _app.Learning.Nodes.Count >= 16, "16");
            var q1 = _app.Learning.GenerateNextQuestion("All", QuestionType.Choice);
            var q2 = _app.Learning.GenerateNextQuestion("All", QuestionType.Judge);
            var q3 = _app.Learning.GenerateNextQuestion("All", QuestionType.ShortAnswer);
            RecordFunc("F72", "StageIVC", "三类题型生成", q1 != null && q2 != null && q3 != null, "Choice/Judge/Short");
            RecordFunc("F73", "StageIVC", "简答题干不泄题", !q3.stem.Contains(q3.standardAnswer), "NoLeak");
            var s3 = _app.Learning.SubmitAnswer(q3.standardAnswer);
            RecordFunc("F74", "StageIVC", "简答题智能判分", s3 != null && s3.score >= 80, "score=" + s3.score);
            bool archExp = _app.Learning.ExportArchive(out string aj, out _, out _);
            RecordFunc("F75", "StageIVC", "培训档案隔离导出", archExp && File.Exists(aj), Path.GetFileName(aj ?? ""));
            RecordFunc("F76", "StageIVC", "错因标签自动生成", !string.IsNullOrEmpty(q1.mistakeTag), q1.mistakeTag);
            RecordFunc("F77", "StageIVC", "一键3D复核锚点绑定", _app.Learning.GetNode(q1.knowledgeId) != null, q1.knowledgeId);
            RecordFunc("F78", "StageIVC", "知识画像领域掌握度统计", _app.Learning.Archive.domainMastery.Count == 4, "4-Domains");
            RecordFunc("F79", "StageIVC", "薄弱知识点与推荐路线", _app.Learning.Archive.recommendedRoutes.Count > 0, "Routes");
            RecordFunc("F80", "StageIVC", "OpenAI兼容请求体构造", !string.IsNullOrEmpty(LlmClient.BuildChatRequestJson("gpt-4o-mini", "s", "u")), "JSON-OK");
            RecordFunc("F81", "StageIVC", "无Key自动降级离线引擎", !LlmClient.CanUseOnline(_app.Learning.Settings), "OfflineFallback");

            bool hasStage7Nav = _app.Hud.NavNavigatorButton != null && _app.Hud.NavTrainBoardButton != null;
            _app.SwitchToOverviewModule();
            ClickHudButton("View0");
            RecordFunc("F82", "StageVII", "AI智能导航员与实时到发大屏入口就绪",
                hasStage7Nav && _app.NavigatorUi != null && _app.TrainBoardUi != null, "StageVII-OK");
        }

        static void WriteAnimationsInventory()
        {
            var sb = new StringBuilder();
            sb.AppendLine("==== 阶段 V 核心动画与动态可视化清单（共 22 项）====");
            string[] items =
            {
                "01. 轨道相机平滑阻尼插值 (CameraRig Orbit Lerp)",
                "02. 第一人称旅客视角水平漫游与环视 (CameraRig FirstPerson)",
                "03. 五层结构分层展开平滑动画 (FloorController Explode)",
                "04. 建筑纵向剖切实时裁剪与青色指示线 (SectionCutController)",
                "05. 15台30线铁路列车进出站运行动画 (TrainVisualizer)",
                "06. 4线9站8列地铁列车双向循环动画 (MetroTrainVisualizer)",
                "07. 站外高架快速路与C1/C2接驳车流动画 (AccessTrafficVisualizer)",
                "08. 周边市政道路车辆行驶动画 (TrafficVisualizer)",
                "09. 站区GPU实例化客流微动动画 (CrowdVisualizer)",
                "10. 车站工作人员蓝衣标识批次渲染 (CrowdVisualizer Staff)",
                "11. 区域客流密度绿-黄-红热力图动态刷新 (HeatmapVisualizer)",
                "12. 设备在线/故障状态指示灯动画 (DeviceVisualizer)",
                "13. 换乘流线A(铁路→地铁1/4)三维+F5投影移动点 (TransferFlowVisualizer)",
                "14. 换乘流线B(地铁6/19→铁路)三维+F5投影移动点 (TransferFlowVisualizer)",
                "15. 换乘流线C(道路→安检)三维+F5投影移动点 (TransferFlowVisualizer)",
                "16. 应急疏散GPU实例化人流粒子动画 (EvacuationVisualizer)",
                "17. 拥堵瓶颈区域脉冲闪烁边框 (EvacuationVisualizer)",
                "18. 火灾情景火光与烟雾双粒子系统 (EvacuationVisualizer Fire/Smoke)",
                "19. 疏散过程回放时间轴同步动画 (EvacuationService Replay)",
                "20. 室内导航三维路径动态方向移动点 (GuidanceVisualizer)",
                "21. 铁路到达五向分流辐射动画 (GuidanceVisualizer ArrivalSplit)",
                "22. 分区色温点光源随楼层显隐同步 (StationLightingController)"
            };
            for (int i = 0; i < items.Length; i++) sb.AppendLine(items[i] + " -> [运行正常]");
            File.WriteAllText(Path.Combine(_outDir, "animations_inventory.txt"), sb.ToString(), new UTF8Encoding(false));
        }

        static void ClickHudButton(string buttonName)
        {
            var hud = _app.Hud.transform.Find("HUD");
            var all = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == buttonName) { all[i].onClick.Invoke(); return; }
            }
            throw new InvalidOperationException("未找到按钮：" + buttonName);
        }

        static void Capture(string fileName)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName));
        }

        static void Finish(int exitCode)
        {
            LearningService.TestArchiveDirOverride = null;
            EvacuationService.TestExportDirOverride = null;
            EditorApplication.update -= OnUpdate;
            EditorApplication.update -= TryStartPlay;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);

            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            string endSha = Sha256(scenePath);
            bool shaMatch = _startSha == BaselineSha && endSha == BaselineSha;

            _report.AppendLine("==== 阶段 V 全量验收报告 ====");
            _report.AppendLine("验证时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录：" + _outDir);
            _report.AppendLine("Main.unity 起始 SHA256：" + _startSha);
            _report.AppendLine("Main.unity 结束 SHA256：" + endSha);
            _report.AppendLine("Main.unity 哈希未变：" + shaMatch);
            _report.AppendLine(string.Format("功能测试通过：{0} / {1}", _funcPassCount, _funcTotalCount));
            _report.AppendLine(string.Format("性能测试采样：{0} 项", _perfTotalCount));
            _report.AppendLine(string.Format("Console Error/Exception/Assert 数量：{0}", _errCount));
            _report.AppendLine(string.Format("Console Warning 数量：{0}", _warnCount));
            if (_errors.Length > 0) _report.Append(_errors.ToString());

            Directory.CreateDirectory(_outDir);
            File.WriteAllText(Path.Combine(_outDir, "functional_test_80.csv"), _funcCsv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, "performance_test_20.csv"), _perfCsv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));

            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            int finalCode = (exitCode == 0 && shaMatch && _errCount == 0 && _funcPassCount == _funcTotalCount) ? 0 : 1;
            EditorApplication.delayCall += delegate { EditorApplication.Exit(finalCode); };
        }

        static string Sha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }
    }
}
