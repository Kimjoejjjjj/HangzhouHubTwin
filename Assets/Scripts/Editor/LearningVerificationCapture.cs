using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HubTwin.Core;
using HubTwin.Learning;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 阶段 IV-C AI 答题互动、知识图谱与培训档案自动化验证脚本（纯离线本地自测，不发起外网请求）。
    /// </summary>
    public static class LearningVerificationCapture
    {
        const string ActiveKey = "HubTwin.StageIVC.Verify.Active";
        const string OutDirKey = "HubTwin.StageIVC.Verify.OutDir";
        const string StartShaKey = "HubTwin.StageIVC.Verify.StartSha";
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
        static readonly StringBuilder _testLog = new StringBuilder();
        static readonly StringBuilder _report = new StringBuilder();

        static Bootstrap _app;
        static bool _t1Pass, _t2Pass, _t3Pass, _t3ScoreOk, _t4Pass, _t5Pass, _t6Pass;
        static string _t1Note, _t2Note, _t3Note, _t4Note, _t5Note, _t6Note;
        static Vector3 _camBeforeReview;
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

        [MenuItem("HubTwin/Stage IV-C/运行AI答题与培训档案验证 (T1-T6)")]
        public static void Run()
        {
            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            _startSha = Sha256(scenePath);
            _outDir = @"D:\data\HangzhouHubTwin\Artifacts\StageIV\IV-C_Learning\"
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
                    if (_app == null || _app.Learning == null || _app.LearningUi == null || _app.Hud == null)
                        throw new InvalidOperationException("Bootstrap / Learning 未就绪");

                    // T1：初始隐藏与图谱加载（禁止独立一级模块 NavLearning，改为嵌入式随堂AI测评）
                    LearningService.TestArchiveDirOverride = Path.Combine(_outDir, "TestTrainingArchive");
                    bool noLevel1Learn = _app.Hud.transform.Find("HUD/TopBar/NavLearning") == null;
                    bool initHidden = !_app.LearningUi.IsOpen;
                    ClickHudButton("OverviewQuizBtn");
                    _t1Pass = noLevel1Learn && initHidden && _app.LearningUi.IsOpen && _app.Learning.IsLoaded && _app.Learning.Nodes.Count >= 16;
                    _t1Note = string.Format("noLevel1={0}, initHidden={1}, open={2}, loaded={3}, nodes={4}",
                        noLevel1Learn, initHidden, _app.LearningUi.IsOpen, _app.Learning.IsLoaded, _app.Learning.Nodes.Count);
                    _testLog.AppendLine("[T1] " + _t1Note);
                    Next(1);
                    break;

                case 1:
                    if (elapsed < 0.6d) return;
                    Capture("01_learning_quiz_init.png");
                    Next(2);
                    break;

                case 2:
                    if (elapsed < 0.25d) return;
                    // T2：连续生成 >= 6 题（覆盖 Choice / Judge / ShortAnswer），校验去重、分布、不泄题与耗时 < 0.5s
                    double tStart = EditorApplication.timeSinceStartup;
                    var stems = new HashSet<string>();
                    var types = new HashSet<QuestionType>();
                    var choiceAnswers = new HashSet<string>();
                    var judgeAnswers = new HashSet<string>();
                    bool shortNoLeak = true;
                    for (int i = 0; i < 12; i++)
                    {
                        var q = _app.Learning.GenerateNextQuestion("All");
                        if (q != null)
                        {
                            stems.Add(q.stem);
                            types.Add(q.type);
                            if (q.type == QuestionType.Choice) choiceAnswers.Add(q.standardAnswer);
                            if (q.type == QuestionType.Judge) judgeAnswers.Add(q.standardAnswer);
                            if (q.type == QuestionType.ShortAnswer && q.stem.Contains(q.standardAnswer)) shortNoLeak = false;
                        }
                    }
                    double genSec = EditorApplication.timeSinceStartup - tStart;
                    _t2Pass = stems.Count == 12 && types.Count == 3 && genSec < 0.5d
                              && choiceAnswers.Count >= 2 && judgeAnswers.Contains("正确") && judgeAnswers.Contains("错误") && shortNoLeak;
                    _t2Note = string.Format("uniqueStems={0}/12, types={1}/3, choiceAns={2}, judgeAns={3}, shortNoLeak={4}, genSec={5:F4}s",
                        stems.Count, types.Count, choiceAnswers.Count, judgeAnswers.Count, shortNoLeak, genSec);
                    _testLog.AppendLine("[T2] " + _t2Note);

                    // T3：客观题 + 简答题判分
                    var qChoice = _app.Learning.GenerateNextQuestion("Overview", QuestionType.Choice);
                    string wrongChoice = string.Equals(qChoice.standardAnswer, "A", StringComparison.OrdinalIgnoreCase) ? "B" : "A";
                    var sChoiceOk = _app.Learning.SubmitAnswer(qChoice.standardAnswer);
                    var sChoiceErr = _app.Learning.SubmitAnswer(wrongChoice);

                    var qShort = _app.Learning.GenerateNextQuestion("Evacuation", QuestionType.ShortAnswer);
                    var sShortHigh = _app.Learning.SubmitAnswer(qShort.standardAnswer);
                    var sShortLow = _app.Learning.SubmitAnswer("不知道");

                    _t3ScoreOk = sChoiceOk.score == 100 && sChoiceErr.score == 0
                                   && sShortHigh.score >= 80 && sShortLow.score < 60 && sShortHigh.confidence > 0f;
                    _t3Note = string.Format("choice={0}/{1}, shortHigh={2}(conf={3:F2}), shortLow={4}",
                        sChoiceOk.score, sChoiceErr.score, sShortHigh.score, sShortHigh.confidence, sShortLow.score);
                    Next(3);
                    break;

                case 3:
                    if (elapsed < 0.6d) return;
                    Capture("02_scoring_and_feedback.png");
                    Next(4);
                    break;

                case 4:
                    if (elapsed < 0.25d) return;
                    _camBeforeReview = _app.Rig.Target;
                    ClickHudButton("LearnReview3DBtn");
                    Next(5);
                    break;

                case 5:
                    if (elapsed < 1.0d) return;
                    bool camMoved = Vector3.Distance(_camBeforeReview, _app.Rig.Target) > 1f;
                    _t3Pass = _t3ScoreOk && camMoved;
                    _t3Note += ", camMoved=" + camMoved;
                    _testLog.AppendLine("[T3] " + _t3Note);
                    Capture("03_review_in_3d.png");
                    Next(6);
                    break;

                case 6:
                    if (elapsed < 0.25d) return;
                    // T4：知识画像、公共培训档案入口与导出（隔离目录）
                    _app.SwitchToOverviewModule();
                    _app.ToggleGuidanceModule();
                    ClickHudButton("NavArchive");
                    ClickHudButton("LearnTab1");
                    ClickHudButton("LearnExportBtn");
                    Next(7);
                    break;

                case 7:
                    if (elapsed < 0.6d) return;
                    string archDir = LearningService.TestArchiveDirOverride;
                    string jsonPath = Path.Combine(archDir, "training_archive.json");
                    bool archExists = File.Exists(jsonPath) && new FileInfo(jsonPath).Length > 50;
                    _t4Pass = archExists && _app.Learning.Archive.totalAttempts >= 4 && _app.Learning.Archive.domainMastery.Count == 4;
                    _t4Note = string.Format("attempts={0}, avg={1:F1}, visited={2}, jsonExists={3}",
                        _app.Learning.Archive.totalAttempts, _app.Learning.Archive.averageScore,
                        _app.Learning.Archive.visitedModules.Count, archExists);
                    _testLog.AppendLine("[T4] " + _t4Note);
                    Capture("04_training_archive.png");
                    Next(8);
                    break;

                case 8:
                    if (elapsed < 0.25d) return;
                    // T5：OpenAI 兼容协议本地自测与真实 UnityWebRequest 不可达降级
                    string mockQJson = "{\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"type\\\":\\\"Choice\\\",\\\"stem\\\":\\\"测试题干\\\",\\\"options\\\":[\\\"A.对\\\",\\\"B.错\\\"],\\\"answer\\\":\\\"A\\\",\\\"keyPoints\\\":[\\\"要点1\\\"],\\\"explanation\\\":\\\"解析\\\"}\"}}]}";
                    string mockSJson = "{\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"score\\\":88,\\\"grade\\\":\\\"优秀\\\",\\\"confidence\\\":0.92,\\\"feedback\\\":\\\"很好\\\",\\\"mistakeAnalysis\\\":\\\"无\\\",\\\"suggestion\\\":\\\"继续\\\"}\"}}]}";
                    bool parsedQ = LlmClient.TryParseQuestionFromCompletion(mockQJson, "KG_OV_01", "Overview", out QuizQuestion pq);
                    bool parsedS = LlmClient.TryParseScoreFromCompletion(mockSJson, out QuizScoreResult ps);
                    _app.Learning.SaveSettings("http://127.0.0.1:1/v1", "gpt-4o-mini", "test-dummy", true);
                    _app.LearningUi.OpenContextualQuiz("Overview+Monitor");
                    _t5Pass = parsedQ && parsedS && pq.stem == "测试题干" && ps.score == 88;
                    _t5Note = string.Format("parsedQ={0}, parsedS={1}(score={2})", parsedQ, parsedS, ps != null ? ps.score : 0);
                    Next(81);
                    break;

                case 81:
                    if (elapsed < 2.5d) return;
                    bool fallbackOk = _app.Learning.CurrentQuestion != null;
                    _app.Learning.SaveSettings("https://api.openai.com/v1", "gpt-4o-mini", "", false);
                    _t5Pass = _t5Pass && fallbackOk;
                    _t5Note += ", realCoroutineFallback=" + fallbackOk;
                    _testLog.AppendLine("[T5] " + _t5Note);

                    // T6：全系统防回退
                    ClickHudButton("LearnClose");
                    ClickHudButton("View4");
                    Next(9);
                    break;

                case 9:
                    if (elapsed < 1.0d) return;
                    _f5InOk = _app.Hud.IntermodalMode && _app.Hud.InfoLayerVisible && _app.Hud.SidePanelCount == 3 && _app.Hud.SidePanelsVisible() == 0;
                    ClickHudButton("View0");
                    Next(10);
                    break;

                case 10:
                    if (elapsed < 0.4d) return;
                    bool f5OutOk = !_app.Hud.IntermodalMode && !_app.Hud.InfoLayerVisible && _app.Hud.SidePanelMismatch() == 0;
                    var comp = _app.Evacuation.CompareFirePlans();
                    var gShort = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", false);
                    var gAcc = _app.Guidance.ComputeRoute("Z_WAIT_A", "Z_METRO", true);
                    _t6Pass = _f5InOk && f5OutOk && comp != null && comp.TimeSavedPercent > 40f && gShort.Success && gAcc.Success;
                    _t6Note = string.Format("f5In={0}, f5Out={1}, fireSaved={2:F1}%, guid={3:F1}m/{4:F1}m",
                        _f5InOk, f5OutOk, comp != null ? comp.TimeSavedPercent : 0f, gShort.TotalDistanceMeters, gAcc.TotalDistanceMeters);
                    _testLog.AppendLine("[T6] " + _t6Note);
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

        static void Capture(string fileName)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_outDir, fileName));
        }

        static void Finish(int exitCode)
        {
            LearningService.TestArchiveDirOverride = null;
            EditorApplication.update -= OnUpdate;
            EditorApplication.update -= TryStartPlay;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);

            string scenePath = Path.Combine(Application.dataPath, "Scenes/Main.unity");
            string endSha = Sha256(scenePath);
            bool shaMatch = _startSha == BaselineSha && endSha == BaselineSha;

            _report.AppendLine("==== 阶段 IV-C AI 答题与培训档案验证报告 ====");
            _report.AppendLine("验证时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine("输出目录：" + _outDir);
            _report.AppendLine("Main.unity 起始 SHA256：" + _startSha);
            _report.AppendLine("Main.unity 结束 SHA256：" + endSha);
            _report.AppendLine("Main.unity 哈希未变：" + shaMatch);
            _report.AppendLine();
            _report.AppendLine("T1 初始状态与图谱加载：" + (_t1Pass ? "PASS" : "FAIL") + " | " + _t1Note);
            _report.AppendLine("T2 三类题型生成与去重：" + (_t2Pass ? "PASS" : "FAIL") + " | " + _t2Note);
            _report.AppendLine("T3 智能判分与三维复核：" + (_t3Pass ? "PASS" : "FAIL") + " | " + _t3Note);
            _report.AppendLine("T4 知识画像与档案导出：" + (_t4Pass ? "PASS" : "FAIL") + " | " + _t4Note);
            _report.AppendLine("T5 OpenAI协议自测与降级：" + (_t5Pass ? "PASS" : "FAIL") + " | " + _t5Note);
            _report.AppendLine("T6 全系统防回退：" + (_t6Pass ? "PASS" : "FAIL") + " | " + _t6Note);
            _report.AppendLine();
            _report.AppendLine(string.Format("Console Error/Exception/Assert 数量：{0}", _errCount));
            _report.AppendLine(string.Format("Console Warning 数量：{0}", _warnCount));
            if (_errors.Length > 0) _report.Append(_errors.ToString());

            Directory.CreateDirectory(_outDir);
            File.WriteAllText(Path.Combine(_outDir, "verification_report.txt"), _report.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, "learning_test_log.txt"), _testLog.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, "implementation_notes.md"),
                "# 阶段 IV-C 实现说明\n\n- 知识图谱：`Assets/Resources/Learning/knowledge_graph.json`（16 个知识点，覆盖 4 大领域）。\n- 双模式 AI 引擎：`LlmClient` + `LearningService`，支持 OpenAI 兼容协议解析与无 Key/超时自动降级离线。\n- 培训档案：支持知识画像统计、薄弱点识别、再培训路线与 JSON/CSV 导出。\n",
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
