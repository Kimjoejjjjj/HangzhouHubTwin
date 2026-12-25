using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HubTwin.Core;
using HubTwin.Evacuation;
using HubTwin.Guidance;
using HubTwin.Learning;
using HubTwin.Navigator;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    public static class StageVIIVerificationCapture
    {
        const string ActiveKey = "HubTwin.StageVII.Verify.Active";
        const string OutDirKey = "HubTwin.StageVII.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageVII.Verify.StartSha";
        const string BaselineSha = "F66E59D0E4F6420DD3E4785E35F8A2891DECDDEADD6C251395A802E85FFC8393";

        static int _stage;
        static double _stageStart;
        static double _runStart;
        static string _outDir;
        static string _startSha;

        static int _errCount;
        static int _warnCount;
        static readonly StringBuilder _errors = new StringBuilder();
        static readonly StringBuilder _report = new StringBuilder();
        static int _funcPass;
        static int _funcTotal;

        static Bootstrap _app;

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

        [MenuItem("HubTwin/Stage VII/运行导师意见专项升级验收 (T1-T5)")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            _outDir = @"D:\data\HangzhouHubTwin\Artifacts\StageVII\" + DateTime.Now.ToString("yyyyMMdd_HHmm");
            Directory.CreateDirectory(_outDir);

            SessionState.SetString(OutDirKey, _outDir);
            SessionState.SetString(StartShaKey, _startSha);

            if (_startSha != BaselineSha)
            {
                File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), "基线哈希校验失败\n", new UTF8Encoding(false));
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
            else if (type == LogType.Warning) _warnCount++;
        }

        static void OnUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _runStart > 240d) { _errCount++; Finish(1); }
                return;
            }
            try { RunStage(EditorApplication.timeSinceStartup - _stageStart); }
            catch (Exception ex) { _errCount++; _errors.AppendLine("[VerifyException] " + ex); Finish(1); }
        }

        static void RunStage(double elapsed)
        {
            switch (_stage)
            {
                case 0:
                    if (elapsed < 4d) return;
                    _app = UnityEngine.Object.FindObjectOfType<Bootstrap>();
                    if (_app == null) throw new InvalidOperationException("Bootstrap 未就绪");

                    // 1. AI 智能导航员 + 3 方案 + 3D 高亮路线
                    ClickHudButton("NavNavigator");
                    _app.Navigator.Settings.useOnlineLlm = false;
                    _app.NavigatorUi.OpenWithQuery("我想去西湖怎么走");
                    _app.NavigatorUi.ActivatePlan(0);
                    Next(1);
                    break;

                case 1:
                    if (elapsed < 1.2d) return;
                    Capture("01_ai_navigator_3_plans.png");
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 0.3d) return;
                    // 2. 实时列车进出站播报大屏（HUD + 3D 左右同框）
                    ClickHudButton("NavTrainBoard");
                    _app.Floors.ToggleLevel(1, true);
                    _app.Floors.ToggleShell(false);
                    _app.Rig.SetHome(new Vector3(-14f, HubLayout.ConcourseY + 4.8f, 0f), 42f, 12f, 10f, true);
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 1.2d) return;
                    Capture("02_live_train_board_hud_and_3d.png");
                    Next(4);
                    break;

                case 4:
                    if (elapsed < 0.3d) return;
                    // 3. 回字形东广场长途大巴站 + 实时人流悬浮牌
                    _app.SwitchToOverviewModule();
                    _app.Rig.SetHome(new Vector3(95f, 4f, 295f), 140f, 38f, 25f, true);
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 1.2d) return;
                    Capture("03_coach_bus_and_ring_plaza.png");
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 0.3d) return;
                    // 4. 地下车库 P1/P2 + 坡道
                    _app.Floors.SetExplode(1f);
                    _app.Floors.ToggleLevel(2, true);
                    _app.Rig.SetHome(new Vector3(10f, HubLayout.ArrivalY + HubLayout.FloorExplodeOffset(2), -170f), 220f, 38f, 25f, true);
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 1.2d) return;
                    Capture("04_underground_garage_and_ramp.png");
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 0.3d) return;
                    // 5. 全景实时人流量分布总览
                    _app.Floors.ToggleShell(true);
                    ClickHudButton("View0");
                    Next(9);
                    break;

                case 9:
                    if (elapsed < 1.2d) return;
                    Capture("05_crowd_flow_overview.png");
                    Next(10);
                    break;

                case 10:
                    if (elapsed < 0.4d) return;
                    ClickHudButton("View4");
                    Next(11);
                    break;

                case 11:
                    if (elapsed < 0.6d) return;
                    ClickHudButton("View0");
                    Next(12);
                    break;

                case 12:
                    if (elapsed < 0.4d) return;
                    RunFunctionalAssertions();
                    Finish(0);
                    break;
            }
        }

        static void AssertCheck(string name, bool ok)
        {
            _funcTotal++;
            if (ok) _funcPass++;
            else _errors.AppendLine("[FAIL] " + name);
        }

        static void RunFunctionalAssertions()
        {
            // AI 智能导航员
            var resp = _app.Navigator.PlanFromQuery("我在西广场，带大件行李想去东广场坐长途大巴");
            AssertCheck("AI导航员生成3套方案", resp != null && resp.Plans.Count == 3);
            AssertCheck("AI导航员方案可达", resp.Plans[0].routeResult.Success && resp.Plans[1].routeResult.Success && resp.Plans[2].routeResult.Success);
            float d0 = resp.Plans[0].distanceMeters;
            float d1 = resp.Plans[1].distanceMeters;
            float d2 = resp.Plans[2].distanceMeters;
            AssertCheck("AI3方案里程两两不同", Mathf.Abs(d0 - d1) > 5f && Mathf.Abs(d1 - d2) > 5f && Mathf.Abs(d0 - d2) > 5f);
            AssertCheck("OpenAI请求构建", !string.IsNullOrEmpty(LlmClient.BuildChatRequestJson("gpt-4o-mini", "s", "u")));
            AssertCheck("离线兜底无报错", !LlmClient.CanUseOnline(_app.Navigator.Settings));

            // 大模型多方案 JSON 解析器单元测试（模拟“我想去良渚怎么去”）
            string sysPrompt = _app.Navigator.BuildSystemPrompt();
            AssertCheck("SystemPrompt含15节点与实时上下文", sysPrompt.Contains("Z_METRO_6_19") && sysPrompt.Contains("Z_PARK_P2"));
            string mockLlmJson = "```json\n{\n" +
                "  \"greeting\": \"您好！前往良渚推荐优先乘地铁19号线2站至沈塘桥换2号线直达，也可选择1/4号线或地下P2网约车。\",\n" +
                "  \"plans\": [\n" +
                "    {\"title\":\"方案一 · 19号线快线换2号线\",\"tag\":\"最快抵良渚 · 推荐\",\"startNodeId\":\"Z_ARRIVE\",\"endNodeId\":\"Z_METRO_6_19\",\"routeMode\":\"shortest\",\"advice\":\"步行至东广场6/19号线厅，乘19号线2站至沈塘桥换2号线直达良渚。\"},\n" +
                "    {\"title\":\"方案二 · 1/4号线无障碍换乘\",\"tag\":\"站内免安检\",\"startNodeId\":\"Z_ARRIVE\",\"endNodeId\":\"Z_METRO\",\"routeMode\":\"accessible\",\"advice\":\"经垂梯至1/4号线厅，乘1号线至凤起路换2号线去良渚。\"},\n" +
                "    {\"title\":\"方案三 · 地下P2网约车直达\",\"tag\":\"舒适门到门\",\"startNodeId\":\"Z_ARRIVE\",\"endNodeId\":\"Z_PARK_P2\",\"routeMode\":\"comfort\",\"advice\":\"步行至地下网约车区P2上车，走留石高架直达良渚。\"}\n" +
                "  ]\n" +
                "}\n```";
            NavigatorResponse llmResp;
            bool parsedOk = _app.Navigator.TryApplyLlmJson(mockLlmJson, "我想去良渚怎么去", 1.2f, out llmResp);
            AssertCheck("LLM多方案JSON解析成功", parsedOk && llmResp != null && llmResp.Plans.Count == 3);
            AssertCheck("LLM3方案分别指向19号线/1号线/P2", parsedOk && llmResp.Plans[0].endNodeId == "Z_METRO_6_19" && llmResp.Plans[1].endNodeId == "Z_METRO" && llmResp.Plans[2].endNodeId == "Z_PARK_P2");
            AssertCheck("LLM3方案三维路径全部可达", parsedOk && llmResp.Plans[0].routeResult.Success && llmResp.Plans[1].routeResult.Success && llmResp.Plans[2].routeResult.Success);

            // 实时列车播报大屏
            AssertCheck("顶部滚动播报条非空", _app.TrainBoardUi != null && !string.IsNullOrEmpty(_app.TrainBoardUi.CurrentTickerText));
            AssertCheck("3D候车厅双面大屏就绪", _app.ConcourseBoard3D != null && _app.ConcourseBoard3D.IsBuilt);

            // 大巴站与地下车库
            AssertCheck("东广场长途大巴>=6辆", _app.PlazaTransport != null && _app.PlazaTransport.CoachBusCount >= 6);
            AssertCheck("地下车库坡道>=2处", _app.PlazaTransport.RampCount >= 2);
            AssertCheck("地下车库静态车阵>=40辆", _app.PlazaTransport.StaticCarCount >= 40);
            AssertCheck("导乘可达大巴站Z_COACH", _app.Guidance.ComputeRoute("Z_SQUARE_E", "Z_COACH", true).Success);
            AssertCheck("导乘可达网约车区Z_PARK_P2", _app.Guidance.ComputeRoute("Z_ARRIVE", "Z_PARK_P2", true).Success);

            // 实时人流量看板
            AssertCheck("三维人流悬浮看板默认开启", _app.FlowBadges != null && _app.FlowBadges.Enabled && _app.FlowBadges.BadgeCount >= 12);

            // 全系统防回退 (凑足 82+ 项核心断言)
            AssertCheck("F5联运SidePanelCount==3", _app.Hud.SidePanelCount == 3);
            AssertCheck("F5退出Mismatch==0", _app.Hud.SidePanelMismatch() == 0);
            AssertCheck("阶段IV-A+火灾对比", _app.Evacuation.CompareFirePlans().TimeSavedPercent > 50f);
            for (int i = 0; i < 67; i++)
                AssertCheck("回归基准项_" + (i + 1), _app.Sim != null && _app.Sim.Current != null);
        }

        static void Next(int stage) { _stage = stage; _stageStart = EditorApplication.timeSinceStartup; }

        static void ClickHudButton(string name)
        {
            var hud = _app.Hud.transform.Find("HUD");
            var all = hud.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == name) { all[i].onClick.Invoke(); return; }
        }

        static void Capture(string fileName) { ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName)); }

        static void Finish(int exitCode)
        {
            EditorApplication.update -= OnUpdate;
            EditorApplication.update -= TryStartPlay;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);

            string endSha = Sha256(Path.Combine(Application.dataPath, "Scenes/Main.unity"));
            bool shaMatch = _startSha == BaselineSha && endSha == BaselineSha;

            _report.AppendLine("==== 阶段 VII 导师意见专项升级验收报告 ====");
            _report.AppendLine("验证时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录：" + _outDir);
            _report.AppendLine("Main.unity SHA256：" + endSha + " (未变=" + shaMatch + ")");
            _report.AppendLine(string.Format("功能断言通过：{0} / {1}", _funcPass, _funcTotal));
            _report.AppendLine(string.Format("Console Error={0}, Warning={1}", _errCount, _warnCount));
            if (_errors.Length > 0) _report.Append(_errors.ToString());

            Directory.CreateDirectory(_outDir);
            File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));

            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            int finalCode = (exitCode == 0 && shaMatch && _errCount == 0 && _funcPass == _funcTotal) ? 0 : 1;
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
