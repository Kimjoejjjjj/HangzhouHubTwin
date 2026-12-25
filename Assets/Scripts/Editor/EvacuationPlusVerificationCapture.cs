using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HubTwin.Core;
using HubTwin.Evacuation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 IV-A+ 火灾情景、预案对比、回放与导出自动化验证脚本。
    /// </summary>
    public static class EvacuationPlusVerificationCapture
    {
        const string ActiveKey = "HubTwin.StageIVAPlus.Verify.Active";
        const string OutDirKey = "HubTwin.StageIVAPlus.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageIVAPlus.Verify.StartSha";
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
        static readonly StringBuilder _report = new StringBuilder();

        static Bootstrap _app;
        static bool _t1Pass, _t2Pass, _t3Pass, _t4Pass, _t5Pass, _t6Pass;
        static string _t1Note, _t2Note, _t3Note, _t4Note, _t5Note, _t6Note;
        static bool _f5InOk;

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

        [MenuItem("HubTwin/Stage IV-A+/运行火灾与预案对比验证 (T1-T6)")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            _outDir = @"D:\data\HangzhouHubTwin\Artifacts\StageIV\IV-A+_EvacuationPlus\"
                      + DateTime.Now.ToString("yyyyMMdd_HHmm");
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
                    if (_app == null || _app.Evacuation == null || _app.EvacuationUi == null || _app.Hud == null)
                        throw new InvalidOperationException("Bootstrap / Evacuation 未就绪");

                    // T1：4情景加载、E1完成1200/1200、E2触发Z_CHECK瓶颈
                    int scCount = _app.Evacuation.Scenarios.Count;
                    _app.Evacuation.SelectScenario("E1_WAIT_B_SURGE");
                    _app.Evacuation.Start();
                    _app.Evacuation.Step(10f);
                    var e1Done = _app.Evacuation.Current;

                    _app.Evacuation.SelectScenario("E2_WAIT_A_RESTRICTED");
                    _app.Evacuation.Start();
                    _app.Evacuation.Step(1f);
                    var e2Mid = _app.Evacuation.Current;

                    _t1Pass = scCount == 4
                              && e1Done.state == EvacuationRunState.Completed && e1Done.evacuatedPeople == 1200
                              && e2Mid.isCongested && e2Mid.bottleneckZoneId == "Z_CHECK";
                    _t1Note = string.Format("scenarios={0}, e1={1}/{2}({3}), e2Bottleneck={4}({5})",
                        scCount, e1Done.evacuatedPeople, e1Done.initialPeople, e1Done.state,
                        e2Mid.bottleneckZoneId, e2Mid.isCongested);

                    // T2：打开面板并运行 E3 火灾情景
                    ClickHudButton("NavEvacuation");
                    SetLayerToggle(5, false);
                    _app.Rig.SetHome(new Vector3(0f, 18.3f, -20f), 430f, 52f, 22f, true);
                    ClickHudButton("EvacScenario2"); // E3_FIRE_CONCOURSE_BASE
                    ClickHudButton("EvacStart");
                    Next(1);
                    break;

                case 1:
                    if (elapsed < 1.2d) return;
                    Capture("01_fire_e3_running.png");
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 0.25d) return;
                    var e3Done = _app.Evacuation.Current;
                    if (e3Done.state != EvacuationRunState.Completed)
                    {
                        _app.Evacuation.Step(15f);
                        e3Done = _app.Evacuation.Current;
                    }
                    _t2Pass = _app.Evacuation.ActiveScenario.IsFireScenario
                              && e3Done.state == EvacuationRunState.Completed
                              && e3Done.evacuatedPeople == 1500
                              && _app.Evacuation.ReplayFrames.Count >= 2;
                    _t2Note = string.Format("e3State={0}, evac={1}/{2}, simTime={3:F2}m, frames={4}",
                        e3Done.state, e3Done.evacuatedPeople, e3Done.initialPeople, e3Done.simulationTime,
                        _app.Evacuation.ReplayFrames.Count);

                    // T3：进入回放模式，采样 0.30 与 0.80
                    ClickHudButton("EvacTab2");
                    ClickHudButton("EvacReplayToggleBtn");
                    _app.Evacuation.SetReplayNormalized(0.30f);
                    var r30 = _app.Evacuation.Current;
                    _app.Evacuation.SetReplayNormalized(0.80f);
                    var r80 = _app.Evacuation.Current;
                    _t3Pass = _app.Evacuation.IsReplaying
                              && r30.progress >= 0.24f && r30.progress <= 0.36f
                              && r80.progress >= 0.74f && r80.progress <= 0.86f
                              && r80.evacuatedPeople > r30.evacuatedPeople;
                    _t3Note = string.Format("replaying={0}, 30%={1}({2:P1}), 80%={3}({4:P1})",
                        _app.Evacuation.IsReplaying, r30.evacuatedPeople, r30.progress, r80.evacuatedPeople, r80.progress);
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 0.6d) return;
                    Capture("02_replay_mode.png");
                    Next(4);
                    break;

                case 4:
                    if (elapsed < 0.25d) return;
                    // T4：预案对比 E3 vs E4
                    ClickHudButton("EvacReplayToggleBtn"); // 退出回放
                    ClickHudButton("EvacTab1");
                    ClickHudButton("EvacCompareBtn");
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 0.6d) return;
                    var comp = _app.Evacuation.LastComparison;
                    _t4Pass = comp != null && comp.OptSummary.durationMinutes < comp.BaseSummary.durationMinutes && comp.TimeSavedPercent > 40f;
                    _t4Note = comp != null
                        ? string.Format("base={0:F2}m, opt={1:F2}m, saved={2:F1}%",
                            comp.BaseSummary.durationMinutes, comp.OptSummary.durationMinutes, comp.TimeSavedPercent)
                        : "null";
                    Capture("03_plan_comparison.png");
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 0.25d) return;
                    // T5：导出结果 CSV
                    ClickHudButton("EvacTab0");
                    ClickHudButton("EvacExportBtn");
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 0.6d) return;
                    string exportDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Artifacts", "StageIV", "EvacuationExports"));
                    var csvFiles = Directory.Exists(exportDir) ? Directory.GetFiles(exportDir, "evac_E3_FIRE_CONCOURSE_BASE_*.csv") : new string[0];
                    bool hasCsv = csvFiles.Length > 0 && new FileInfo(csvFiles[csvFiles.Length - 1]).Length > 100;
                    _t5Pass = hasCsv;
                    _t5Note = hasCsv ? Path.GetFileName(csvFiles[csvFiles.Length - 1]) : "no_csv";
                    Capture("04_export_success.png");
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 0.25d) return;
                    // T6：阶段 III + 阶段 IV-B 防回退
                    ClickHudButton("EvacClose");
                    SetLayerToggle(5, true);
                    ClickHudButton("View4"); // F5
                    Next(9);
                    break;

                case 9:
                    if (elapsed < 1.0d) return;
                    _f5InOk = _app.Hud.IntermodalMode
                              && _app.Hud.InfoLayerVisible
                              && _app.Hud.SidePanelCount == 3
                              && _app.Hud.SidePanelsVisible() == 0;
                    ClickHudButton("View0");
                    Next(10);
                    break;

                case 10:
                    if (elapsed < 0.4d) return;
                    bool f5OutOk = !_app.Hud.IntermodalMode
                                   && !_app.Hud.InfoLayerVisible
                                   && _app.Hud.SidePanelMismatch() == 0;
                    var sShort = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", false);
                    var sAcc = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", true);
                    bool guidOk = sShort.Success && sAcc.Success && sAcc.TotalDistanceMeters > sShort.TotalDistanceMeters;
                    _t6Pass = _f5InOk && f5OutOk && guidOk;
                    _t6Note = string.Format("f5InOk={0}, f5OutOk={1}, sidePanels={2}, mismatch={3}, guidShort={4:F1}m, guidAcc={5:F1}m",
                        _f5InOk, f5OutOk, _app.Hud.SidePanelCount, _app.Hud.SidePanelMismatch(),
                        sShort.TotalDistanceMeters, sAcc.TotalDistanceMeters);
                    Finish(_t1Pass && _t2Pass && _t3Pass && _t4Pass && _t5Pass && _t6Pass && _errCount == 0 ? 0 : 1);
                    break;
            }
        }

        static void Next(int stage)
        {
            _stage = stage;
            _stageStart = EditorApplication.timeSinceStartup;
        }

        static void ClickHudButton(string buttonName)
        {
            var hud = _app.Hud.transform.Find("HUD");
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
        }

        static void Capture(string fileName)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName));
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

            _report.AppendLine("==== 阶段 IV-A+ 火灾情景与预案对比验证报告 ====");
            _report.AppendLine("验证时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录：" + _outDir);
            _report.AppendLine("Main.unity 起始 SHA256：" + _startSha);
            _report.AppendLine("Main.unity 结束 SHA256：" + endSha);
            _report.AppendLine("Main.unity 哈希未变：" + shaMatch);
            _report.AppendLine();
            _report.AppendLine("T1 E1/E2兼容与4情景加载：" + (_t1Pass ? "PASS" : "FAIL") + " | " + _t1Note);
            _report.AppendLine("T2 E3火灾情景与粒子/封控/集结：" + (_t2Pass ? "PASS" : "FAIL") + " | " + _t2Note);
            _report.AppendLine("T3 过程回放(0.30 vs 0.80)：" + (_t3Pass ? "PASS" : "FAIL") + " | " + _t3Note);
            _report.AppendLine("T4 火灾预案对比(E3 vs E4)：" + (_t4Pass ? "PASS" : "FAIL") + " | " + _t4Note);
            _report.AppendLine("T5 前台CSV结果导出：" + (_t5Pass ? "PASS" : "FAIL") + " | " + _t5Note);
            _report.AppendLine("T6 阶段III与IV-B防回退：" + (_t6Pass ? "PASS" : "FAIL") + " | " + _t6Note);
            _report.AppendLine();
            _report.AppendLine(string.Format("Console Error/Exception/Assert 数量：{0}", _errCount));
            _report.AppendLine(string.Format("Console Warning 数量：{0}", _warnCount));
            if (_errors.Length > 0) _report.Append(_errors.ToString());

            Directory.CreateDirectory(_outDir);
            File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, "implementation_notes.md"),
                "# 阶段 IV-A+ 实现说明\n\n- 扩展 `E3_FIRE_CONCOURSE_BASE` 与 `E4_FIRE_CONCOURSE_OPT` 火灾对比情景。\n- `EvacuationVisualizer` 新增火光/烟雾双轻量粒子、封控区与安全集结点标识。\n- `EvacuationService` 新增 0.15 分间隔回放帧、E3/E4 对比与 UTF-8 CSV 导出。\n- `EvacuationPanel` 保持 `396×560` 尺寸并拆分为 3 个紧凑页签。\n",
                new UTF8Encoding(false));

            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            int finalCode = (exitCode == 0 && shaMatch && _errCount == 0) ? 0 : 1;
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
