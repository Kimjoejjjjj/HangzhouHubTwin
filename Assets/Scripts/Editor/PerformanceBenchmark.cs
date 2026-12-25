using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using HubTwin.Core;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 性能基准测试驱动（第一阶段：只测不优化）。
    /// 依据 docs/性能测试与优化实施计划.md 实现：
    ///   - 场景：V01 车站全景 / V02 候车大厅近景 / V03 检票单元序列 / V04 安检设备近景 / V05 五层展开，
    ///     并可附加 V06（300x 压力）/ V07（10 分钟浸泡）。
    ///   - 采样：进入 Play 后每轮 10 秒预热，每场景连续采样 30 秒，每场景 3 轮，轮次中位数为场景结果。
    ///   - 输出 Artifacts/Performance/baseline_时间戳/ 下的原始 CSV、environment.json、config.json、
    ///     summary.md 与各场景截图。
    /// 约束：不修改任何模型/布局/材质/灯光/业务逻辑；工具自身不做每帧全场景查找、大数组分配或文件 IO。
    /// </summary>
    public static class PerformanceBenchmark
    {
        [MenuItem("HubTwin/性能基准测试/运行 V01-V05（3轮×30s）")]
        public static void RunV01ToV05() { Begin(new[] { "V01", "V02", "V03", "V04", "V05" }); }

        [MenuItem("HubTwin/性能基准测试/运行全部 V01-V07")]
        public static void RunV01ToV07() { Begin(new[] { "V01", "V02", "V03", "V04", "V05", "V06", "V07" }); }

        [MenuItem("HubTwin/性能基准测试/立即取消并恢复")]
        public static void Cancel()
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(KeyRun);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            Debug.Log("[PerfBench] 已取消。");
        }

        [MenuItem("HubTwin/性能基准测试/说明")]
        private static void Help()
        {
            Debug.Log("[PerfBench] 遵循《性能测试与优化实施计划》。默认 V01–V05，每场景 3 轮 ×（10s 预热 + 30s 采样），输出到 "
                      + "Artifacts/Performance/baseline_<时间戳>/。可选环境变量：HUBTWIN_PERF_RUN=1 编辑器打开即自动开始、"
                      + "HUBTWIN_PERF_QUIT=1 完成后退出编辑器、HUBTWIN_PERF_OH=1 附带工具开销自检。");
        }

        private const string KeyRun = "HubTwin.Perf.Run";
        private const string KeyConfig = "HubTwin.Perf.ConfigJson";
        internal const string KeyActualScreen = "HubTwin.Perf.ActualScreen";
        private const string KeyStallRetry = "HubTwin.Perf.StallRetry";   // 当前轮连续卡死重试次数
        private const string KeyStage = "HubTwin.Perf.Stage";
        private const string KeyStageStart = "HubTwin.Perf.StageStart";
        private const string KeyScenario = "HubTwin.Perf.Scenario";
        private const string KeyRound = "HubTwin.Perf.Round";

        private static PerfConfig _cfg;
        private static BenchmarkRecorder _rec;
        private static FrameSniffer _sniffer;

        [Serializable]
        internal class ScenarioDef
        {
            public string id;
            public string label;
            public float targetX, targetY, targetZ;
            public float distance, pitch, yaw;
            public float speed;
            public float explode;
            public bool shellOn;
            public float sampleSec;   // 0 = 用全局采样时长
            public int rounds;        // 0 = 用全局轮数
            public string note;
        }

        [Serializable]
        internal class PerfConfig
        {
            public string projectPath;
            public string unityVersion;
            public string planTemplate;
            public string outDir;
            public int gameWidth = 1920;
            public int gameHeight = 1080;
            public float warmupSec = 10f;
            public float sampleSec = 30f;
            public int rounds = 3;
            public bool selfOverhead;
            public bool quitWhenDone;
            public int mockSeed = 20261112;
            public double startMinutes = 450;
            public List<ScenarioDef> scenarios = new List<ScenarioDef>();
        }

        private static readonly List<ScenarioDef> AllScenarios = new List<ScenarioDef>
        {
            new ScenarioDef { id = "V01", label = "车站全景",     targetX = 0f,     targetY = 18f,  targetZ = 0f,    distance = 900f, pitch = 48f, yaw = 28f,  speed = 60f,  explode = 0f, shellOn = true,  note = "默认图层、外壳显示" },
            new ScenarioDef { id = "V02", label = "候车大厅近景", targetX = -150f,  targetY = 21f,  targetZ = -42f,   distance = 68f,  pitch = 4f,  yaw = 155f, speed = 60f,  explode = 0f, shellOn = true,  note = "TextMesh/灯光/座椅/人流" },
            new ScenarioDef { id = "V03", label = "检票单元序列", targetX = 0f,     targetY = 20f,  targetZ = -45f,   distance = 270f, pitch = 24f, yaw = 155f, speed = 60f,  explode = 0f, shellOn = false, note = "外壳隐藏，覆盖56个检票单元" },
            new ScenarioDef { id = "V04", label = "安检设备近景", targetX = -9f,    targetY = 20.2f, targetZ = -129f,  distance = 16f,  pitch = 8f,  yaw = 180f, speed = 60f,  explode = 0f, shellOn = false, note = "外壳隐藏，安检小部件" },
            new ScenarioDef { id = "V05", label = "五层展开",     targetX = 0f,     targetY = 85f,  targetZ = 0f,    distance = 850f, pitch = 35f, yaw = 25f,  speed = 60f,  explode = 1f, shellOn = false, note = "展开值1.0，外壳隐藏" },
            new ScenarioDef { id = "V06", label = "高倍速压力",   targetX = 0f,     targetY = 20f,  targetZ = -45f,   distance = 270f, pitch = 24f, yaw = 155f, speed = 300f, explode = 0f, shellOn = false, note = "同V03，300x，不与60x混算" },
            new ScenarioDef { id = "V07", label = "稳定性浸泡",   targetX = 0f,     targetY = 20f,  targetZ = -45f,   distance = 270f, pitch = 24f, yaw = 155f, speed = 60f,  explode = 0f, shellOn = false, note = "60x，连续10分钟，记录内存趋势", sampleSec = 600f, rounds = 1 }
        };

        private static readonly Dictionary<string, string> SfxMap = new Dictionary<string, string>
        {
            { "车站全景", "overview" }, { "候车大厅近景", "concourse" }, { "检票单元序列", "gates" },
            { "安检设备近景", "security" }, { "五层展开", "exploded" }, { "高倍速压力", "gates_300x" }, { "稳定性浸泡", "gates_soak" }
        };

        // ---------------- 入口 ----------------
        public static void Begin(string[] scenarioIds)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[PerfBench] 已处于 Play/切换状态，本次不重复启动。");
                return;
            }

            string envScenarios = Environment.GetEnvironmentVariable("HUBTWIN_PERF_SCENARIOS");
            string envSample = Environment.GetEnvironmentVariable("HUBTWIN_PERF_SAMPLE");
            string envRounds = Environment.GetEnvironmentVariable("HUBTWIN_PERF_ROUNDS");
            bool oh = Environment.GetEnvironmentVariable("HUBTWIN_PERF_OH") == "1";
            bool quit = Environment.GetEnvironmentVariable("HUBTWIN_PERF_QUIT") == "1";
            if (!string.IsNullOrEmpty(envScenarios))
                scenarioIds = envScenarios.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);

            _cfg = new PerfConfig
            {
                projectPath = Directory.GetCurrentDirectory().Replace('\\', '/'),
                unityVersion = Application.unityVersion,
                planTemplate = "docs/性能测试与优化实施计划.md",
                outDir = Path.Combine(Path.Combine(Directory.GetCurrentDirectory(), "Artifacts"), "Performance"),
                selfOverhead = oh,
                quitWhenDone = quit
            };
            float sample;
            int rounds;
            if (float.TryParse(envSample, NumberStyles.Float, CultureInfo.InvariantCulture, out sample) && sample > 0f) _cfg.sampleSec = sample;
            if (int.TryParse(envRounds, NumberStyles.Integer, CultureInfo.InvariantCulture, out rounds) && rounds > 0) _cfg.rounds = rounds;
            string envOut = Environment.GetEnvironmentVariable("HUBTWIN_PERF_OUTDIR");
            if (!string.IsNullOrEmpty(envOut)) _cfg.outDir = envOut;

            var byId = new Dictionary<string, ScenarioDef>();
            foreach (var s in AllScenarios) byId[s.id] = s;
            foreach (var id in scenarioIds)
            {
                ScenarioDef def;
                if (byId.TryGetValue(id.Trim().ToUpperInvariant(), out def) && !_cfg.scenarios.Exists(x => x.id == def.id))
                    _cfg.scenarios.Add(def);
            }
            if (_cfg.scenarios.Count == 0) { _cfg.scenarios.Add(AllScenarios[0]); Debug.LogWarning("[PerfBench] 未识别的场景集，回落为 V01。"); }

            _cfg.outDir = _cfg.outDir.Replace('\\', '/').TrimEnd('/') + "/baseline_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);

            if (!EnsureSceneBuilt()) { Debug.LogError("[PerfBench] 场景准备失败，终止。"); return; }
            SetGameViewSize(_cfg.gameWidth, _cfg.gameHeight);

            Directory.CreateDirectory(_cfg.outDir);
            WriteEnvironmentJson(_cfg.outDir);
            WriteConfigJson(_cfg.outDir);

            SessionState.SetString(KeyConfig, JsonUtility.ToJson(_cfg));
            SessionState.SetInt(KeyStage, 0);
            SessionState.SetInt(KeyScenario, 0);
            SessionState.SetInt(KeyRound, 0);
            SessionState.SetFloat(KeyStageStart, (float)EditorApplication.timeSinceStartup);
            SessionState.SetBool(KeyRun, true);

            // 退出播放模式会触发域重载，状态机靠 InitializeOnLoadMethod + SessionState 自动恢复。
            if (SetGameViewSize(_cfg.gameWidth, _cfg.gameHeight))
            {
                EnterPlayNow();
            }
            else
            {
                Debug.Log("[PerfBench] 分辨率未立即就绪，稍后自动重试（最多 5 次）后进入 Play。");
                _resRetries = 5;
                EditorApplication.update -= RetryResolutionAndEnterPlay;
                EditorApplication.update += RetryResolutionAndEnterPlay;
            }
            Debug.Log("[PerfBench] 基准测试启动：" + _cfg.scenarios.Count + " 个场景 × " + _cfg.rounds + " 轮 × ("
                      + _cfg.warmupSec + "s 预热 + " + _cfg.sampleSec + "s 采样)。输出目录 " + _cfg.outDir);
        }

        private static int _resRetries;

        private static void RetryResolutionAndEnterPlay()
        {
            bool ok = SetGameViewSize(_cfg.gameWidth, _cfg.gameHeight);
            if (!ok) _resRetries--;
            if (ok || _resRetries <= 0)
            {
                EditorApplication.update -= RetryResolutionAndEnterPlay;
                if (!ok) Debug.LogWarning("[PerfBench] 分辨率重试耗尽，使用当前 Game 视图分辨率继续采样。");
                EnterPlayNow();
            }
        }

        private static void EnterPlayNow()
        {
            EditorApplication.delayCall += delegate { EditorApplication.isPlaying = true; };
        }

        private static bool EnsureSceneBuilt()
        {
            // 与 DemoSceneMenu.BuildScene 等价但不出现任何对话框（自动化安全）。
            try
            {
                DemoSceneMenu.EnsureInputSettings();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                StationBuilder.BuildStaticScene();
                if (!ModelValidation.ValidateLayout())
                    throw new InvalidOperationException("模型尺寸或数据校验未通过，场景未保存。");
                var system = new GameObject("System");
                system.AddComponent<Bootstrap>();
                Directory.CreateDirectory("Assets/Scenes");
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, DemoSceneMenu.ScenePath);
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(DemoSceneMenu.ScenePath, true) };
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PerfBench] 构建演示场景失败：" + e);
                return false;
            }
        }

        // ---------------- 域重载恢复 ----------------
        [InitializeOnLoadMethod]
        private static void ResumeAfterDomainReload()
        {
            if (!SessionState.GetBool(KeyRun, false)) return;
            try
            {
                _cfg = JsonUtility.FromJson<PerfConfig>(SessionState.GetString(KeyConfig, ""));
                if (_cfg == null || string.IsNullOrEmpty(_cfg.outDir)) { SessionState.EraseBool(KeyRun); return; }
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
            catch (Exception e)
            {
                Debug.LogError("[PerfBench] 恢复状态失败：" + e);
                SessionState.EraseBool(KeyRun);
            }
        }

        // 环境变量 HUBTWIN_PERF_RUN=1 时编辑器打开即自动开始默认 V01–V05 基准；
        // 配合 HUBTWIN_PERF_QUIT=1 可在跑完后自动退出，用于无人干预的完整运行。
        private const string KeyAutoStarted = "HubTwin.Perf.AutoStarted";

        [InitializeOnLoadMethod]
        private static void AutoStartOnRequest()
        {
            if (Environment.GetEnvironmentVariable("HUBTWIN_PERF_RUN") != "1") return;
            if (SessionState.GetBool(KeyAutoStarted, false)) return;   // 只在同一会话里启动一次
            SessionState.SetBool(KeyAutoStarted, true);
            EditorApplication.delayCall += delegate { Begin(new[] { "V01", "V02", "V03", "V04", "V05" }); };
        }

        private static int Scn { get { return Mathf.Clamp(SessionState.GetInt(KeyScenario, 0), 0, _cfg.scenarios.Count - 1); } }
        private static int CurRound { get { return SessionState.GetInt(KeyRound, 0); } }
        private static double Now { get { return EditorApplication.timeSinceStartup; } }
        private static void SetStage(int stage) { SessionState.SetInt(KeyStage, stage); SessionState.SetFloat(KeyStageStart, (float)Now); }
        private static double StageElapsed() { return Now - SessionState.GetFloat(KeyStageStart, 0f); }

        // ---------------- 状态机 ----------------
        private static void Tick()
        {
            if (_cfg == null || !SessionState.GetBool(KeyRun, false)) return;
            int stage = SessionState.GetInt(KeyStage, 0);
            float onAvgMs = 0f, offAvgMs = 0f;

            // Play 退出过渡本身也可能卡住。不能只在采样阶段设看门狗，
            // 否则状态机会永远停在“等待 Play 完全退出”，没有任何失败输出。
            if ((stage == 8 || stage == 11) && StageElapsed() > 30d)
            {
                Debug.LogError("[PerfBench] Play 状态切换超时（stage=" + stage
                    + "，等待超过 30s），停止等待并生成未完成报告。请改用独立进程分轮测试。");
                FinalizeRun();
                return;
            }

            switch (stage)
            {
                case 0: // 等待进入 Play
                    if (EditorApplication.isPlaying) SetStage(1);
                    break;

                case 1: // 等待场景对象与录制器就绪，然后准备当前场景轮次
                    if (!EditorApplication.isPlaying) break;
                    if (EnsureRecorder() == null) break;
                    if (PrepareCurrentScenario()) SetStage(2);
                    break;

                case 2: // 预热
                    if (StageElapsed() >= _cfg.warmupSec)
                    {
                        _rec.BeginSample();
                        SetStage(3);
                    }
                    break;

                case 3: // 采样
                    if (StageElapsed() >= CurrentSampleSec()) EndRoundAndAdvance();
                    break;

                case 4: // 工具开销自检：预热
                    if (StageElapsed() < 8d) break;
                    _sniffer = new FrameSniffer();
                    _sniffer.Start();
                    _rec.BeginSample();                 // 录制器 ON
                    SetStage(5);
                    break;

                case 5: // 开销自检：ON 15s
                    if (StageElapsed() < 15d) break;
                    onAvgMs = _sniffer.OnAvgMs();
                    _rec.StopAllSampling();
                    _sniffer.SwitchToOff();
                    SetStage(6);
                    break;

                case 6: // 开销自检：OFF 15s
                    if (StageElapsed() < 15d) break;
                    offAvgMs = _sniffer.OffAvgMs();
                    WriteOverheadNote(onAvgMs, offAvgMs);
                    SetStage(7);
                    break;

                case 7: // 结束 Play
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                    SetStage(8);
                    break;

                case 8: // 退出播放完成后汇总（可能经历域重载）
                    if (EditorApplication.isPlaying) break;
                    if (EditorApplication.isPlayingOrWillChangePlaymode) break;
                    FinalizeRun();
                    break;

                case 9:
                    break;

                case 10: // 卡死恢复：退出 Play
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                    SetStage(11);
                    break;

                case 11: // 等待 Play 完全退出
                    if (EditorApplication.isPlaying) break;
                    if (EditorApplication.isPlayingOrWillChangePlaymode) break;
                    SetStage(12);
                    EditorApplication.delayCall += delegate { EditorApplication.isPlaying = true; };
                    break;

                case 12: // 重新进入 Play，等待场景与录制器就绪后回到 stage 1 重试当前轮
                    if (!EditorApplication.isPlaying) break;
                    if (EnsureRecorder() == null) break;
                    SetStage(1);
                    break;
            }
        }

        private static float CurrentSampleSec()
        {
            var s = _cfg.scenarios[Scn];
            return s.sampleSec > 0f ? s.sampleSec : _cfg.sampleSec;
        }

        private static BenchmarkRecorder EnsureRecorder()
        {
            if (_rec != null) return _rec;
            var host = UnityEngine.Object.FindObjectOfType<Bootstrap>();
            if (host == null) return null;
            _rec = host.gameObject.GetComponent<BenchmarkRecorder>();
            if (_rec == null) _rec = host.gameObject.AddComponent<BenchmarkRecorder>();
            return _rec;
        }

        private static bool PrepareCurrentScenario()
        {
            try
            {
                var s = _cfg.scenarios[Scn];
                int rounds = s.rounds > 0 ? s.rounds : _cfg.rounds;
                if (CurRound >= rounds) return true;

                var b = UnityEngine.Object.FindObjectOfType<Bootstrap>();
                if (b == null || b.Rig == null || b.Sim == null || b.Floors == null) return false;

                // 相机按计划文档直接定位（immediate），测试期间不手动旋转/缩放/点击。
                b.Rig.SetHome(new Vector3(s.targetX, s.targetY, s.targetZ), s.distance, s.pitch, s.yaw, true);
                b.Sim.SetSpeed(s.speed);

                // 统一恢复默认图层与楼层，再按场景调整外壳与展开值。
                if (b.Crowd != null) b.Crowd.Enabled = true;
                if (b.Heatmap != null) b.Heatmap.Enabled = false;
                if (b.Trains != null) b.Trains.Enabled = true;
                if (b.Traffic != null) b.Traffic.Enabled = true;
                if (b.Devices != null) b.Devices.Enabled = true;
                if (b.Floors != null)
                {
                    b.Floors.ToggleLevel(0, true);
                    b.Floors.ToggleLevel(1, true);
                    b.Floors.ToggleLevel(2, false);
                    b.Floors.ToggleLevel(3, false);
                    b.Floors.ToggleLevel(4, false);
                    b.Floors.SetExplode(s.explode);
                    b.Floors.ToggleShell(s.shellOn);
                }

                EnsureRecorder().ConfigureRound(s.id, CurRound + 1);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PerfBench] 准备场景失败：" + e);
                return false;
            }
        }

        private static void EndRoundAndAdvance()
        {
            var s = _cfg.scenarios[Scn];
            int roundNum = CurRound + 1;

            // 看门狗同时识别两类停摆：
            // ① 整轮没有任何更新；② 采到少量帧后，后半程长时间没有新 Update。
            // 仅检查 0 帧会把 V02 这种残缺样本误判为成功。
            bool noFramesAtAll = _rec != null && _rec.UpdateInvoked == 0 && _rec.SampledFrames == 0;
            float noProgressLimit = Mathf.Max(5f, CurrentSampleSec() * 0.5f);
            bool stoppedMidway = _rec != null && _rec.UpdateInvoked > 0 && _rec.LastUpdateRealtime > 0d
                && Time.realtimeSinceStartupAsDouble - _rec.LastUpdateRealtime > noProgressLimit;
            bool stalled = noFramesAtAll || stoppedMidway;
            if (stalled)
            {
                int attempts = SessionState.GetInt(KeyStallRetry, 0);
                if (attempts < 2)
                {
                    SessionState.SetInt(KeyStallRetry, attempts + 1);
                    Debug.LogWarning("[PerfBench] " + s.id + " 第 " + roundNum + " 轮采样中途无游戏循环更新"
                        + "（已采帧=" + (_rec != null ? _rec.SampledFrames : 0)
                        + "，最后更新距今=" + (_rec != null ? (Time.realtimeSinceStartupAsDouble - _rec.LastUpdateRealtime).ToString("F1") : "NA")
                        + "s），自动重启 Play 后重试（第 " + (attempts + 1) + " 次）。");
                    _rec?.ResetRound();
                    SetStage(10);
                    return;
                }
                Debug.LogError("[PerfBench] " + s.id + " 第 " + roundNum + " 轮连续卡死，放弃并记入未采集。");
            }
            else if (_rec != null && _rec.SampledFrames > 0)
            {
                SessionState.SetInt(KeyStallRetry, 0);
            }

            if (_rec != null)
            {
                _rec.FinishAndWriteCsv(Path.Combine(_cfg.outDir, s.id + "_" + Sfx(s.label) + "_round" + roundNum + ".csv"));
                if (CurRound == 0)
                    _rec.CaptureScreenshot(Path.Combine(_cfg.outDir, s.id + "_" + Sfx(s.label) + ".png"));
                _rec.ResetRound();
            }

            int rounds = s.rounds > 0 ? s.rounds : _cfg.rounds;
            if (CurRound + 1 < rounds)
            {
                SessionState.SetInt(KeyRound, CurRound + 1);
                SetStage(10);   // 每轮独立进入 Play（退出→重入），初始仿真一致、统计可比、抗偶发卡死
                return;
            }

            SessionState.SetInt(KeyRound, 0);
            int next = Scn + 1;
            if (next < _cfg.scenarios.Count)
            {
                SessionState.SetInt(KeyScenario, next);
                SetStage(10);
                return;
            }

            // 全部场景结束。
            if (_cfg.selfOverhead) SetStage(4);
            else SetStage(7);
        }

        private static string Sfx(string label)
        {
            string v;
            return SfxMap.TryGetValue(label, out v) ? v : label;
        }

        private static void FinalizeRun()
        {
            try
            {
                AmendEnvironmentJson(_cfg.outDir);
                string summary = SummaryBuilder.Build(_cfg);
                File.WriteAllText(Path.Combine(_cfg.outDir, "summary.md"), summary, new UTF8Encoding(false));
                Debug.Log("[PerfBench] 基准测试完成，结果目录：" + _cfg.outDir);
            }
            catch (Exception e)
            {
                Debug.LogError("[PerfBench] 生成报告失败：" + e);
            }

            bool quit = _cfg.quitWhenDone;
            EditorApplication.update -= Tick;
            SessionState.EraseBool(KeyRun);
            SessionState.SetInt(KeyStage, 9);
            if (quit)
            {
                Debug.Log("[PerfBench] 完成后退出编辑器。");
                // 报告已落盘，直接退出一次；不再把退出动作排入 delayCall 队列，
                // 也不再额外保存/刷新资产，避免退出阶段的重载与模态等待。
                EditorApplication.Exit(0);
            }
        }

        // ---------------- GameView 分辨率 ----------------
        private static bool SetGameViewSize(int width, int height)
        {
            try
            {
                var asm = Assembly.GetAssembly(typeof(EditorWindow));
                var gameViewType = asm.GetType("UnityEditor.GameView");
                if (gameViewType == null) { Debug.LogWarning("[PerfBench] 找不到 GameView 类型。"); return false; }
                var gameView = EditorWindow.GetWindow(gameViewType, false, "Game", true); // focus=true 确保窗口先激活
                gameView.Focus();
                gameView.Repaint();

                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var sizeGroupType = asm.GetType("UnityEditor.GameViewSizeGroup");
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var enumType = asm.GetType("UnityEditor.GameViewSizeGroupType");
                if (sizesType == null || sizeGroupType == null || sizeType == null) { Debug.LogWarning("[PerfBench] GameView 工具类型缺失。"); return false; }

                var mix = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                // 兼容多种编码方式获取 GameViewSizes 单例。
                object sizesInstance = GetStaticMemberValue(sizesType, new[] { "instance", "s_Instance", "s_GameViewSizes", "current" },
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (sizesInstance == null)
                {
                    DumpStaticMembers(sizesType, "[PerfBench] GameViewSizes 静态成员：");
                    Debug.LogWarning("[PerfBench] GameViewSizes 单例不可用，尝试 Free Aspect 方式。");
                }

                int found = -1;
                if (sizesInstance != null)
                {
                    var getGroup = sizesType.GetMethod("GetGroup", mix);
                    string[] groupNames = { "Standalone", "FixedResolution" };
                    foreach (var gName in groupNames)
                    {
                        object group = null;
                        try
                        {
                            object key = enumType != null ? Enum.Parse(enumType, gName, true) : (object)(gName == "Standalone" ? 1 : 0);
                            group = getGroup.Invoke(sizesInstance, new[] { key });
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning("[PerfBench] GetGroup(" + gName + ") 失败：" + e.Message);
                            continue;
                        }
                        if (group == null) continue;

                        int total = (int)sizeGroupType.GetProperty("totalCount", mix).GetValue(group);
                        var getSize = sizeGroupType.GetMethod("GetGameViewSize", mix);
                        for (int i = 0; i < total && found < 0; i++)
                        {
                            var size = getSize.Invoke(group, new object[] { i });
                            int w = (int)sizeType.GetProperty("width", mix).GetValue(size);
                            int h = (int)sizeType.GetProperty("height", mix).GetValue(size);
                            if (w == width && h == height) found = i;
                        }
                        if (found < 0)
                        {
                            try
                            {
                                var size = Activator.CreateInstance(sizeType, new object[] { 1, width, height, "Perf " + width + "x" + height });
                                found = (int)sizeGroupType.GetProperty("totalCount", mix).GetValue(group);
                                sizeGroupType.GetMethod("AddCustomSize", mix).Invoke(group, new object[] { size });
                                Debug.Log("[PerfBench] 已在 " + gName + " 组追加 " + width + "×" + height + "（索引 " + found + "）");
                            }
                            catch (Exception e)
                            {
                                Debug.LogWarning("[PerfBench] AddCustomSize(" + gName + ") 失败：" + e.Message);
                                found = -1;
                            }
                        }
                        if (found >= 0) break;
                    }
                }

                if (found >= 0)
                {
                    var selProp = gameViewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (selProp != null) selProp.SetValue(gameView, found, null);
                    else
                    {
                        var selField = gameViewType.GetField("m_SelectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (selField != null) selField.SetValue(gameView, found);
                        else { Debug.LogWarning("[PerfBench] 找不到 selectedSizeIndex 属性/字段。"); return false; }
                    }
                    gameView.Repaint();
                    Debug.Log("[PerfBench] Game 视图分辨率已设为 " + width + "×" + height);
                    return true;
                }

                // 保底：选 Free Aspect(索引 0)，把窗口内容区调整到目标尺寸，渲染分辨率即随内容区变化。
                bool freeAspectOk = TryFreeAspectResize(gameView, gameViewType, width, height);
                if (freeAspectOk)
                {
                    Debug.Log("[PerfBench] 已采用 Free Aspect + 窗口缩放近似 " + width + "×" + height + "（实际以采样时 Screen 值为准）。");
                    return true;
                }

                Debug.LogWarning("[PerfBench] 无法自动设置 Game 视图分辨率，按当前默认分辨率继续（报告会记录实际值）。");
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PerfBench] 设置 Game 视图分辨率失败：" + e.Message + "\n" + e.StackTrace);
                return false;
            }
        }

        private static object GetStaticMemberValue(Type t, string[] names, BindingFlags flags)
        {
            foreach (var n in names)
            {
                try
                {
                    var p = t.GetProperty(n, flags);
                    if (p != null)
                    {
                        object v = p.GetValue(null);
                        if (v != null) return v;
                    }
                    var f = t.GetField(n, flags);
                    if (f != null)
                    {
                        object v = f.GetValue(null);
                        if (v != null) return v;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[PerfBench] GetStaticMemberValue(" + n + ") 失败：" + e.Message);
                }
            }
            return null;
        }

        private static void DumpStaticMembers(Type t, string prefix)
        {
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var sb = new StringBuilder(prefix + " ");
            try
            {
                foreach (var f in t.GetFields(flags)) sb.Append("F:").Append(f.Name).Append(' ');
                foreach (var p in t.GetProperties(flags)) sb.Append("P:").Append(p.Name).Append(' ');
            }
            catch (Exception e) { sb.Append("(dump err ").Append(e.Message).Append(')'); }
            Debug.Log(sb.ToString());
        }

        private static bool TryFreeAspectResize(EditorWindow gameView, Type gameViewType, int width, int height)
        {
            try
            {
                var selProp = gameViewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (selProp != null) selProp.SetValue(gameView, 0, null);
                else
                {
                    var selField = gameViewType.GetField("m_SelectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (selField != null) selField.SetValue(gameView, 0);
                }
                // 经验边距（本机/本会话实测）：窗口宽 1920→内容 1693（少 227），宽 1080+22→内容 1017（少 85）。
                // Free Aspect 下渲染分辨率=内容区尺寸，补偿边距使内容区接近目标。
                float marginX = 227f;
                float marginY = 85f;
                gameView.minSize = new Vector2(600f, 400f);
                gameView.position = new Rect(gameView.position.x, gameView.position.y, width + marginX, height + marginY);
                gameView.Repaint();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PerfBench] Free Aspect 缩放失败：" + e.Message);
                return false;
            }
        }

        // ---------------- JSON ----------------
        private static void WriteEnvironmentJson(string dir)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"timestamp\": \"").AppendEsc(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", inv)).Append("\",\n");
            sb.Append("  \"mode\": \"Editor Play Mode\",\n");
            sb.Append("  \"unityVersion\": \"").AppendEsc(Application.unityVersion).Append("\",\n");
            sb.Append("  \"cpu\": \"").AppendEsc(SystemInfo.processorType).Append("\",\n");
            sb.Append("  \"cpuCoreCount\": ").Append(SystemInfo.processorCount).Append(",\n");
            sb.Append("  \"systemMemoryMB\": ").Append(SystemInfo.systemMemorySize).Append(",\n");
            sb.Append("  \"gpu\": \"").AppendEsc(SystemInfo.graphicsDeviceName).Append("\",\n");
            sb.Append("  \"gpuVendor\": \"").AppendEsc(SystemInfo.graphicsDeviceVendor).Append("\",\n");
            sb.Append("  \"gpuMemoryMB\": ").Append(SystemInfo.graphicsMemorySize).Append(",\n");
            sb.Append("  \"graphicsApi\": \"").AppendEsc(SystemInfo.graphicsDeviceType.ToString()).Append("\",\n");
            sb.Append("  \"os\": \"").AppendEsc(SystemInfo.operatingSystem).Append("\",\n");
            sb.Append("  \"runtimeVersion\": \"").AppendEsc(System.Environment.Version.ToString()).Append("\",\n");
            sb.Append("  \"activeColorSpace\": \"").AppendEsc(QualitySettings.activeColorSpace.ToString()).Append("\",\n");
            sb.Append("  \"antiAliasing\": ").Append(QualitySettings.antiAliasing).Append(",\n");
            sb.Append("  \"shadowDistance\": ").Append(QualitySettings.shadowDistance.ToString("F1", inv)).Append(",\n");
            sb.Append("  \"targetFrameRate\": ").Append(Application.targetFrameRate.ToString(inv)).Append(",\n");
            sb.Append("  \"vSyncCount\": ").Append(QualitySettings.vSyncCount).Append(",\n");
            sb.Append("  \"renderPipeline\": \"Built-in\",\n");
            sb.Append("  \"resolution\": \"").AppendEsc(_cfg.gameWidth + "x" + _cfg.gameHeight).Append("\"\n");
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(dir, "environment.json"), sb.ToString(), new UTF8Encoding(false));
        }

        private static void WriteConfigJson(string dir)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"project\": \"").AppendEsc(_cfg.projectPath).Append("\",\n");
            sb.Append("  \"plan\": \"").AppendEsc(_cfg.planTemplate).Append("\",\n");
            sb.Append("  \"unityVersion\": \"").AppendEsc(_cfg.unityVersion).Append("\",\n");
            sb.Append("  \"resolution\": \"").Append(_cfg.gameWidth).Append("x").Append(_cfg.gameHeight).Append("\",\n");
            sb.Append("  \"warmupSeconds\": ").Append(_cfg.warmupSec.ToString("F1", inv)).Append(",\n");
            sb.Append("  \"sampleSeconds\": ").Append(_cfg.sampleSec.ToString("F1", inv)).Append(",\n");
            sb.Append("  \"rounds\": ").Append(_cfg.rounds).Append(",\n");
            sb.Append("  \"seed\": ").Append(_cfg.mockSeed).Append(",\n");
            sb.Append("  \"startSimTime\": \"07:30\",\n");
            sb.Append("  \"selfOverheadCheck\": ").Append(_cfg.selfOverhead ? "true" : "false").Append(",\n");
            sb.Append("  \"quitWhenDone\": ").Append(_cfg.quitWhenDone ? "true" : "false").Append(",\n");
            sb.Append("  \"scenarios\": [\n");
            for (int i = 0; i < _cfg.scenarios.Count; i++)
            {
                var s = _cfg.scenarios[i];
                sb.Append("    { \"id\": \"").AppendEsc(s.id)
                  .Append("\", \"note\": \"").AppendEsc(s.note)
                  .Append("\", \"target\": [").Append(s.targetX.ToString("F1", inv)).Append(", ")
                    .Append(s.targetY.ToString("F1", inv)).Append(", ").Append(s.targetZ.ToString("F1", inv)).Append("]")
                  .Append(", \"distance\": ").Append(s.distance.ToString("F1", inv))
                  .Append(", \"pitch\": ").Append(s.pitch.ToString("F1", inv))
                  .Append(", \"yaw\": ").Append(s.yaw.ToString("F1", inv))
                  .Append(", \"speed\": ").Append(s.speed.ToString("F1", inv))
                  .Append(", \"explode\": ").Append(s.explode.ToString("F1", inv))
                  .Append(", \"shellVisible\": ").Append(s.shellOn ? "true" : "false")
                  .Append(", \"sampleSeconds\": ").Append((s.sampleSec > 0f ? s.sampleSec : _cfg.sampleSec).ToString("F1", inv))
                  .Append(", \"rounds\": ").Append(s.rounds > 0 ? s.rounds : _cfg.rounds).Append(" }");
                if (i < _cfg.scenarios.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(dir, "config.json"), sb.ToString(), new UTF8Encoding(false));
        }

        private static void AmendEnvironmentJson(string dir)
        {
            string path = Path.Combine(dir, "environment.json");
            try
            {
                if (!File.Exists(path)) return;
                string actual = SessionState.GetString(KeyActualScreen, "");
                if (string.IsNullOrEmpty(actual)) return;
                string content = File.ReadAllText(path);
                if (content.Contains("actualGameViewResolution")) return;
                int idx = content.LastIndexOf('}');
                if (idx <= 0) return;
                string insert = "  , \"actualGameViewResolution\": \"" + actual.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"\n";
                File.WriteAllText(path, content.Insert(idx, insert), new UTF8Encoding(false));
                Debug.Log("[PerfBench] 环境信息已补录实际 Game 视图分辨率：" + actual);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PerfBench] 更新环境信息失败：" + e.Message);
            }
        }

        private static StringBuilder AppendEsc(this StringBuilder sb, string s)
        {
            sb.Append(s.Replace("\\", "\\\\").Replace("\"", "\\\""));
            return sb;
        }

        private static void WriteOverheadNote(float onAvgMs, float offAvgMs)
        {
            bool valid = onAvgMs > 0.0001f && offAvgMs > 0.0001f;
            float pct = valid ? (onAvgMs - offAvgMs) / offAvgMs * 100f : 0f;
            string path = Path.Combine(_cfg.outDir, "tool_overhead.md");
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            sb.AppendLine("# 测量工具自身开销检查");
            sb.AppendLine();
            sb.AppendLine("- 场景：V02 候车大厅近景（评估样本，60x，编辑器 Play）");
            sb.AppendLine("- 开启测量器平均帧耗时：").Append(onAvgMs.ToString("F2", inv)).AppendLine(" ms");
            sb.AppendLine("- 关闭测量器平均帧耗时：").Append(offAvgMs.ToString("F2", inv)).AppendLine(" ms");
            sb.AppendLine("- 相对开销：").Append(pct.ToString("F1", inv)).AppendLine(" %");
            sb.AppendLine();
            sb.AppendLine("> ON/OFF 均使用同一个 EditorApplication.update 采样器，统计口径一致；与渲染帧存在近似差异。");
            if (!valid)
                sb.AppendLine("> 结果：样本不足或均值为 0，开销自检无效，不作为性能结论依据。");
            else
                sb.AppendLine(pct > 5f
                    ? "> 结果：开销超过 5%，解读采样数据时需要扣除该开销区间。"
                    : "> 结果：开销未超过 5%，测量工具自身开销满足限制。");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[PerfBench] 开销自检 ON " + onAvgMs.ToString("F2", inv) + "ms / OFF "
                      + offAvgMs.ToString("F2", inv) + "ms / " + pct.ToString("F1", inv) + "%");
        }
    }

    /// <summary>
    /// 每帧采样录制器（编辑器内运行）。不做每帧全场景查找/大数组分配/文件 IO；
    /// 对象数量在每轮采样开始前统计一次。CSV 缓冲在内存中，轮末一次性写盘。
    /// </summary>
    [ExecuteAlways]
    public sealed class BenchmarkRecorder : MonoBehaviour
    {
        private static bool _statsResolved;
        private static PropertyInfo _pDrawCalls, _pBatches, _pTriangles, _pVertices;

        private readonly List<double> _ts = new List<double>(8192);
        private readonly List<float> _ms = new List<float>(8192);
        private readonly List<int> _dc = new List<int>(8192);
        private readonly List<int> _bc = new List<int>(8192);
        private readonly List<int> _tc = new List<int>(8192);
        private readonly List<int> _vc = new List<int>(8192);
        private readonly List<float> _mem = new List<float>(8192);

        private bool _sampling;
        private double _sampleStart;
        private double _lastFrame;
        private int _frameIdx;
        private int _memTick;
        private string _scenarioId;
        private int _round;
        private ObjCounts _objs;

        // 临时诊断计数器（定位采样 0 帧）
        private int _updateCalls;
        private int _droppedBig;
        private int _droppedNonPos;

        private struct ObjCounts
        {
            public int gameObjects;
            public int meshRenderers;
            public int textMeshes;
            public int lights;
            public int pointLights;
            public int shadowLights;
            public int activeGates;
        }

        private void OnEnable() { ResolveStats(); }

        private static void ResolveStats()
        {
            if (_statsResolved) return;
            _statsResolved = true;
            try
            {
                var t = Type.GetType("UnityEditor.UnityStats, UnityEditor.CoreModule");
                if (t == null) return;
                var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                _pDrawCalls = t.GetProperty("drawCalls", flags);
                _pBatches = t.GetProperty("batches", flags);
                _pTriangles = t.GetProperty("triangles", flags);
                _pVertices = t.GetProperty("vertices", flags);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PerfBench] UnityStats 反射失败（相关指标将记录为 NA）：" + e.Message);
            }
        }

        public void ConfigureRound(string scenarioId, int round) { _scenarioId = scenarioId; _round = round; }

        public void BeginSample()
        {
            _frameIdx = 0;
            _memTick = 0;
            _updateCalls = 0;
            _droppedBig = 0;
            _droppedNonPos = 0;
            _sampling = false;
            _sampleStart = Time.realtimeSinceStartupAsDouble;
            _lastFrame = _sampleStart;
            _ts.Clear(); _ms.Clear(); _dc.Clear(); _bc.Clear(); _tc.Clear(); _vc.Clear(); _mem.Clear();
            _objs = CountObjects();   // 预热完成后、采样开始前统计一次
            _sampling = true;
            // 记录真实 Game 视图像素分辨率（跨域重载存活，供报告如实标注）。
            try { SessionState.SetString(PerformanceBenchmark.KeyActualScreen, Screen.width + "x" + Screen.height); }
            catch (Exception) { }
            Debug.Log("[PerfBench] BeginSample scenario=" + _scenarioId + " round=" + _round + " rt=" + _sampleStart.ToString("F3", CultureInfo.InvariantCulture));
        }

        public void ResetRound() { _sampling = false; }
        public void StopAllSampling() { _sampling = false; }

        public int SampledFrames { get { return _ms.Count; } }
        public int UpdateInvoked { get { return _updateCalls; } }
        /// <summary>最后一次游戏 Update 的真实时间，用于识别“采了几帧后中途停摆”。</summary>
        public double LastUpdateRealtime { get { return _lastFrame; } }

        private void Update()
        {
            if (!Application.isPlaying) return;
            _updateCalls++;
            if (!_sampling) return;
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = now - _lastFrame;
            _lastFrame = now;
            if (dt <= 0d) { _droppedNonPos++; return; }
            if (dt > 2d) { _droppedBig++; return; }
            if (_frameIdx % 120 == 1 && _frameIdx > 0)
                Debug.Log("[PerfBench] 采样心跳 scenario=" + _scenarioId + " round=" + _round + " frames=" + _frameIdx
                          + " calls=" + _updateCalls + " rt=" + now.ToString("F3", CultureInfo.InvariantCulture));

            float ms = (float)(dt * 1000.0);
            _ts.Add(now - _sampleStart);
            _ms.Add(ms);
            _dc.Add(ReadStat(_pDrawCalls));
            _bc.Add(ReadStat(_pBatches));
            _tc.Add(ReadStat(_pTriangles));
            _vc.Add(ReadStat(_pVertices));

            float memMb;
            if (_memTick++ % 20 == 0 || _mem.Count == 0)
                memMb = Profiler.GetTotalAllocatedMemoryLong() / 1048576f;
            else
                memMb = _mem[_mem.Count - 1];
            _mem.Add(memMb);
            _frameIdx++;
        }

        private static int ReadStat(PropertyInfo pi)
        {
            try { return pi == null ? -1 : (int)pi.GetValue(null); }
            catch { return -1; }
        }

        private ObjCounts CountObjects()
        {
            var c = new ObjCounts();
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            foreach (var root in roots) CountRec(root, ref c);
            return c;
        }

        private static void CountRec(GameObject go, ref ObjCounts c)
        {
            if (!go.activeInHierarchy) return;
            c.gameObjects++;
            if (go.GetComponent<MeshRenderer>() != null) c.meshRenderers++;
            if (go.GetComponent<TextMesh>() != null) c.textMeshes++;
            var li = go.GetComponent<Light>();
            if (li != null)
            {
                c.lights++;
                if (li.type == LightType.Point) c.pointLights++;
                if (li.shadows != LightShadows.None) c.shadowLights++;
            }
            if (IsGateUnitRoot(go.name)) c.activeGates++;
            var t = go.transform;
            for (int i = 0; i < t.childCount; i++) CountRec(t.GetChild(i).gameObject, ref c);
        }

        /// <summary>
        /// R-1 计数口径：只认检票单元的根对象（构建名为「&lt;编号&gt;检票口_A03_A04_A05」）。
        /// 文字对象（Text_ 前缀）、检票口补光、以及闸门/屏幕/编号盒/扶梯等子件一律不计，
        /// 避免旧的 Contains("检票口") 把文字与补光重复计入。
        /// </summary>
        private static bool IsGateUnitRoot(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.StartsWith("Text_", StringComparison.Ordinal)) return false;
            if (name == "检票口补光") return false;
            return name.EndsWith("检票口_A03_A04_A05", StringComparison.Ordinal);
        }

        /// <summary>
    /// 按目标分辨率渲染到 PNG：使用独立的临时相机，不触碰主相机的 targetTexture/启用状态，
    /// 避免干扰正在进行的游戏循环渲染（编辑器内更稳定）。
    /// </summary>
    public void CaptureScreenshot(string path, int width = 1920, int height = 1080)
    {
        try
        {
            var cam = Camera.main;
            if (cam == null) { Debug.LogWarning("[PerfBench] 截图失败：找不到主相机"); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var cloneGo = new GameObject("__PerfShotCam__");
            var shotCam = cloneGo.AddComponent<Camera>();
            shotCam.CopyFrom(cam);
            cloneGo.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            shotCam.targetTexture = rt;
            shotCam.enabled = false;

            RenderTexture.active = rt;
            shotCam.Render();
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            UnityEngine.Object.Destroy(cloneGo);
            Debug.Log("[PerfBench] 截图：" + path + "（" + width + "×" + height + "）");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[PerfBench] 截图失败 " + path + "：" + e.Message);
        }
    }

        public float EndSampleAvgMs()
        {
            float sum = 0f;
            for (int i = 0; i < _ms.Count; i++) sum += _ms[i];
            return _ms.Count > 0 ? sum / _ms.Count : 0f;
        }

        public void FinishAndWriteCsv(string path)
        {
            _sampling = false;
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(_ms.Count * 56);
            sb.Append("timestamp,scenario,round,frame,frameMs,fps,drawCalls,batches,triangles,vertices,gameObjects,meshRenderers,textMeshes,lights,activeGates,pointLights,shadowLights,allocatedMb\n");
            int n = _ms.Count;
            for (int i = 0; i < n; i++)
            {
                float ms = _ms[i];
                sb.Append(_ts[i].ToString("F3", inv)).Append(',')
                  .Append(_scenarioId).Append(',')
                  .Append(_round).Append(',')
                  .Append((i + 1)).Append(',')
                  .Append(ms.ToString("F3", inv)).Append(',')
                  .Append((1000f / (ms > 0.0001f ? ms : 0.0001f)).ToString("F1", inv)).Append(',')
                  .Append(IntOrNa(_dc[i])).Append(',')
                  .Append(IntOrNa(_bc[i])).Append(',')
                  .Append(IntOrNa(_tc[i])).Append(',')
                  .Append(IntOrNa(_vc[i])).Append(',')
                  .Append(_objs.gameObjects).Append(',')
                  .Append(_objs.meshRenderers).Append(',')
                  .Append(_objs.textMeshes).Append(',')
                  .Append(_objs.lights).Append(',')
                  .Append(_objs.activeGates).Append(',')
                  .Append(_objs.pointLights).Append(',')
                  .Append(_objs.shadowLights).Append(',')
                  .Append(_mem[i].ToString("F3", inv)).Append('\n');
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[PerfBench] 已写入：" + path + "（" + n + " 帧，Update调用=" + _updateCalls
                          + "，丢大间隔=" + _droppedBig + "，丢非正=" + _droppedNonPos + "）");
            }
            catch (Exception e)
            {
                Debug.LogError("[PerfBench] CSV 写入失败 " + path + "：" + e);
            }
        }

        private static string IntOrNa(int v) { return v < 0 ? "NA" : v.ToString(CultureInfo.InvariantCulture); }
    }

    /// <summary>开销自检 OFF 窗口的帧间隔采样（编辑器外壳刷新近似帧节奏）。</summary>
    internal class FrameSniffer
    {
        private readonly List<float> _on = new List<float>(1024);
        private readonly List<float> _off = new List<float>(1024);
        private double _lastT;
        private bool _offWindow;

        public void Start() { _lastT = EditorApplication.timeSinceStartup; EditorApplication.update += Sniff; }
        private void Sniff()
        {
            double now = EditorApplication.timeSinceStartup;
            double dt = now - _lastT;
            _lastT = now;
            if (dt <= 0d || dt > 2d) return;
            if (_offWindow) _off.Add((float)(dt * 1000.0));
            else _on.Add((float)(dt * 1000.0));
        }
        public void SwitchToOff() { _offWindow = true; _lastT = EditorApplication.timeSinceStartup; }
        public float OnAvgMs() { return Average(_on); }
        public float OffAvgMs()
        {
            EditorApplication.update -= Sniff;
            return Average(_off);
        }
        private static float Average(List<float> values)
        {
            if (values.Count == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < values.Count; i++) sum += values[i];
            return sum / values.Count;
        }
    }

    /// <summary>
    /// 汇总报告生成器：读取各场景各轮 CSV（量化标准全部来自原始数据），
    /// 以轮次中位数作为场景结果，按计划要求给出最差场景证据与内存趋势结论。
    /// 只做瓶颈分析，不虚构优化后的数据。
    /// </summary>
    internal static class SummaryBuilder
    {
        private class RoundStats
        {
            public string scenario;
            public int round;
            public int frames;
            public float avgFps;
            public float low1PctFps;
            public float p95Ms;
            public float p99Ms;
            public float maxMs;
            public int over333, over50, over100;
            public float avgDrawCalls = float.NaN, avgBatches = float.NaN, avgTriangles = float.NaN, avgVertices = float.NaN;
            public long startMemMb;          // 字节
            public long endMemMb;            // 字节
            public int gameObjects, meshRenderers, textMeshes, lights, activeGates, pointLights, shadowLights;
            public bool NA_drawCalls, NA_batches, NA_triangles, NA_vertices;

            public readonly List<float> _ms = new List<float>(4096);
            public readonly List<int> _dc = new List<int>(4096);
            public readonly List<int> _bc = new List<int>(4096);
            public readonly List<int> _tc = new List<int>(4096);
            public readonly List<int> _vc = new List<int>(4096);
            public long startMemMs;
            public long endMemMs;
            public int objectsSet;
        }

        private class ScenarioAgg
        {
            public string id;
            public string label;
            public string note;
            public float medianAvgFps;
            public float medianLow1PctFps;
            public float medianP95, medianP99, medianMaxMs;
            public float avgDrawCalls = float.NaN, avgTriangles = float.NaN;
            public int gameObjects, meshRenderers, textMeshes, lights, activeGates, pointLights, shadowLights;
            public long memStart, memEnd;
            public float memDeltaMb;
            public int roundsDone;
        }

        public static string Build(PerformanceBenchmark.PerfConfig cfg)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("# 性能基准测试报告（基线）");
            sb.AppendLine();
            sb.AppendLine("- 项目：").AppendLine(cfg.projectPath);
            sb.AppendLine("- Unity：").AppendLine(Application.unityVersion);
            string actualScreen = SessionState.GetString(PerformanceBenchmark.KeyActualScreen, "");
            sb.AppendLine("- 分辨率：").Append(cfg.gameWidth).Append('x').Append(cfg.gameHeight)
              .AppendLine("（目标值；实际采样时 Game 视图 " + (actualScreen.Length > 0 ? actualScreen : "未记录") + "）");
            sb.AppendLine("- 场景集：").AppendLine(string.Join(", ", cfg.scenarios.ConvertAll(s => s.id).ToArray()));
            sb.AppendLine("- 采样方式：每轮 ").Append(cfg.warmupSec.ToString("F1", inv)).AppendLine("s 预热 + " + cfg.sampleSec.ToString("F1", inv) + "s 采样，每场景 " + cfg.rounds + " 轮，取轮次中位数。");
            sb.AppendLine("- 轮次方式：每轮独立进入 Play（初始仿真时间 07:30、固定种子 20261112），保证轮次可比；遇编辑器 Play 循环卡死自动重启重试。");
            sb.AppendLine("- 固定种子：").AppendLine(cfg.mockSeed.ToString(inv));
            sb.AppendLine("- 初始仿真时间：07:30，倍速按各场景配置。");
            sb.AppendLine();
            sb.AppendLine("> 本报告仅包含基线测量与原因分析，不包含任何优化后的数值。");

            // ---------- 解析 CSV ----------
            var files = Directory.GetFiles(cfg.outDir, "V0?_*.csv");
            var rounds = new List<RoundStats>();
            string[] csvFiles = files;
            Array.Sort(csvFiles);
            foreach (var f in csvFiles)
            {
                try { rounds.AddRange(ParseCsv(f, inv)); }
                catch (Exception e) { sb.AppendLine("- 解析失败：" + Path.GetFileName(f) + " → " + e.Message); }
            }
            if (rounds.Count == 0)
            {
                sb.AppendLine();
                sb.AppendLine("## 结果\n\n**未找到任何有效采样 CSV，无法生成统计。**");
                return sb.ToString();
            }
            rounds.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.scenario, b.scenario);
                return c != 0 ? c : a.round.CompareTo(b.round);
            });

            // ---- 临时诊断：输出每个解析轮次的实际统计值 ----
            for (int i = 0; i < rounds.Count; i++)
            {
                var r = rounds[i];
                Debug.Log("[PerfSum] parsed scenario=" + r.scenario + " round=" + r.round + " frames=" + r.frames
                    + " avgMs=" + (r.frames > 0 ? Avg(r._ms).ToString("F3", inv) : "NA")
                    + " avgFps=" + r.avgFps.ToString("F3", inv)
                    + " p95=" + r.p95Ms.ToString("F2", inv)
                    + " p99=" + r.p99Ms.ToString("F2", inv)
                    + " max=" + r.maxMs.ToString("F2", inv)
                    + " over100=" + r.over100);
            }
            Debug.Log("[PerfSum] fmtTest(71.03,\"0.1\")=[" + (71.03f).ToString("F1", inv) + "]  SrcHas0_1=" + System.IO.Path.GetFileName(new System.Diagnostics.StackTrace(true).GetFrame(0).GetFileName()));
            // ---- /临时诊断 ----

            // ---------- 场景聚合 ----------
            var agg = new Dictionary<string, ScenarioAgg>();
            var order = cfg.scenarios.ConvertAll(s => s.id);
            foreach (var s in cfg.scenarios) agg[s.id] = new ScenarioAgg { id = s.id, label = s.label, note = s.note };

            var byScenario = new Dictionary<string, List<RoundStats>>();
            foreach (var r in rounds)
            {
                List<RoundStats> list;
                if (!byScenario.TryGetValue(r.scenario, out list)) { list = new List<RoundStats>(); byScenario[r.scenario] = list; }
                list.Add(r);
            }
            foreach (var kv in byScenario)
            {
                ScenarioAgg a;
                if (!agg.TryGetValue(kv.Key, out a)) continue;
                var list = kv.Value;
                a.roundsDone = list.Count;
                var medFps = Med(list.ConvertAll(r => r.avgFps));
                var medLow = Med(list.ConvertAll(r => r.low1PctFps));
                var medP95 = Med(list.ConvertAll(r => r.p95Ms));
                var medP99 = Med(list.ConvertAll(r => r.p99Ms));
                var medMax = Med(list.ConvertAll(r => r.maxMs));
                a.medianAvgFps = medFps;
                a.medianLow1PctFps = medLow;
                a.medianP95 = medP95;
                a.medianP99 = medP99;
                a.medianMaxMs = medMax;
                float dc = 0f, tr = 0f, dcN = 0f, trN = 0f;
                foreach (var r in list)
                {
                    if (!float.IsNaN(r.avgDrawCalls)) { dc += r.avgDrawCalls; dcN++; }
                    if (!float.IsNaN(r.avgTriangles)) { tr += r.avgTriangles; trN++; }
                }
                if (dcN > 0f) a.avgDrawCalls = dc / dcN;
                if (trN > 0f) a.avgTriangles = tr / trN;
                list.Sort((x, y) => x.round.CompareTo(y.round));
                var first = list[0];
                var last = list[list.Count - 1];
                a.gameObjects = first.gameObjects;
                a.meshRenderers = first.meshRenderers;
                a.textMeshes = first.textMeshes;
                a.lights = first.lights;
                a.activeGates = first.activeGates;
                a.pointLights = first.pointLights;
                a.shadowLights = first.shadowLights;
                a.memStart = first.startMemMb;
                a.memEnd = last.endMemMb;
                a.memDeltaMb = (a.memEnd - a.memStart) / 1048576f;
            }

            // ---------- 表格 ----------
            sb.AppendLine();
            sb.AppendLine("## 一、各场景结果（轮次中位数）");
            sb.AppendLine();
            sb.AppendLine("| 场景 | 平均FPS | 1% Low | P95(ms) | P99(ms) | 最大帧(ms) | DrawCalls | 三角面 | >33.3ms帧占比 | >100ms帧占比 |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            foreach (var id in order)
            {
                var a = agg[id];
                if (a.roundsDone == 0) { sb.AppendLine("| ").Append(id).Append(" | - | - | - | - | - | - | - | - | - |（未采样）"); continue; }
                var totals = AddOver(byScenario[id]);
                sb.Append("| ").Append(id).Append(' ').Append(a.label)
                  .Append(" | ").Append(F(a.medianAvgFps, "F1", inv))
                  .Append(" | ").Append(F(a.medianLow1PctFps, "F1", inv))
                  .Append(" | ").Append(F(a.medianP95, "F1", inv))
                  .Append(" | ").Append(F(a.medianP99, "F1", inv))
                  .Append(" | ").Append(F(a.medianMaxMs, "F1", inv))
                  .Append(" | ").Append(F(a.avgDrawCalls, "0", inv))
                  .Append(" | ").Append(F(a.avgTriangles, "0", inv))
                  .Append(" | ").Append(pct(totals[0], totals[3], inv))
                  .Append(" | ").Append(pct(totals[2], totals[3], inv))
                  .AppendLine(" |");
            }
            sb.AppendLine();
            sb.AppendLine("> 1% Low FPS = 最慢 1% 帧的平均帧耗时换算的 FPS；>33.3ms 与 >100ms 帧占比按该场景全部帧统计。");

            sb.AppendLine();
            sb.AppendLine("## 二、对象与灯光数量（每场景采样开始前统计的活跃值）");
            sb.AppendLine();
            sb.AppendLine("| 场景 | 活跃GameObject | MeshRenderer | TextMesh | Light | 点光源 | 实时投影灯 | 活跃检票单元（组） |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
            foreach (var id in order)
            {
                var a = agg[id];
                sb.Append("| ").Append(id).Append(" | ").Append(a.gameObjects).Append(" | ").Append(a.meshRenderers).Append(" | ")
                  .Append(a.textMeshes).Append(" | ").Append(a.lights).Append(" | ").Append(a.pointLights).Append(" | ")
                  .Append(a.shadowLights).Append(" | ").Append(a.activeGates).AppendLine(" |");
            }

            sb.AppendLine();
            sb.AppendLine("## 三、内存趋势");
            long runStart = long.MaxValue, runEnd = 0;
            foreach (var id in order)
            {
                var a = agg[id];
                if (a.roundsDone == 0) { sb.AppendLine("- ").Append(id).Append("：未采样。"); continue; }
                sb.AppendLine("- ").Append(id).Append("：开始 ").Append(Mb(a.memStart)).Append(" → 结束 ").Append(Mb(a.memEnd))
                  .Append("（变化 ").Append(Sign(a.memDeltaMb)).Append(" MB）");
                if (a.memStart < runStart) runStart = a.memStart;
                if (a.memEnd > runEnd) runEnd = a.memEnd;
            }
            float runDelta = (runEnd - runStart) / 1048576f;
            if (runStart != long.MaxValue)
                sb.AppendLine().AppendLine("- 全流程（首个场景起至最后场景止）：" + Mb(runStart) + " → " + Mb(runEnd) + "，变化 " + Sign(runDelta) + " MB。")
                  .AppendLine("- 判定：V07 连续 10 分钟浸泡未执行时，本项仅反映各场景采样窗口内的分配情况，不足以下“内存持续增长”结论；若读入数据随仿真推进无显著上升，记为“未见持续增长”。");
            else
                sb.AppendLine().AppendLine("- 全流程：无有效数据。");

            // ---------- 最差场景 ----------
            sb.AppendLine();
            sb.AppendLine("## 四、最差的两个场景及证据");
            var ranked = new List<ScenarioAgg>();
            foreach (var id in order) if (agg[id].roundsDone > 0) ranked.Add(agg[id]);
            ranked.Sort((x, y) => x.medianAvgFps.CompareTo(y.medianAvgFps));
            if (ranked.Count == 0) sb.AppendLine("- 无有效场景。");
            else
            {
                int worst = Math.Min(2, ranked.Count);
                for (int i = 0; i < worst; i++)
                {
                    var a = ranked[i];
                    sb.AppendLine("- ").Append(a.id).Append("（").Append(a.label).Append("，" + a.note + "）：平均 FPS ").Append(F(a.medianAvgFps, "F1", inv))
                      .Append("，1% Low ").Append(F(a.medianLow1PctFps, "F1", inv)).Append("，P95 ").Append(F(a.medianP95, "F1", inv))
                      .Append(" ms，最大帧 ").Append(F(a.medianMaxMs, "F1", inv)).Append(" ms。");
                }
                sb.AppendLine();
                if (ranked[0].medianAvgFps < 45f) sb.AppendLine("> 最差场景平均 FPS 低于 45，未达到计划中 60 的目标线，属于当前优先优化的证据。");
            }

            // ---------- 未采集与异常 ----------
            sb.AppendLine();
            sb.AppendLine("## 五、未采集指标与异常");
            bool naDraw = FalseAny(byScenario, (r) => r.NA_drawCalls);
            bool naBatch = FalseAny(byScenario, (r) => r.NA_batches);
            bool naTri = FalseAny(byScenario, (r) => r.NA_triangles);
            bool naVert = FalseAny(byScenario, (r) => r.NA_vertices);
            if (naDraw || naBatch || naTri || naVert)
            {
                sb.AppendLine("- Draw Calls：").AppendLine(naDraw ? "未采集（编辑器 UnityStats 不可用或被拒）" : "已采集");
                sb.AppendLine("- Batches：").AppendLine(naBatch ? "未采集" : "已采集");
                sb.AppendLine("- Triangles：").AppendLine(naTri ? "未采集" : "已采集");
                sb.AppendLine("- Vertices：").AppendLine(naVert ? "未采集" : "已采集");
            }
            else
            {
                sb.AppendLine("- Draw Calls / Batches / Triangles / Vertices：均来自 UnityStats（编辑器内）。");
            }
            sb.AppendLine("- 每帧 GC 分配：编辑器 Profiler 未启用时标记为“未采集”，本报告的分配以 Profiler.GetTotalAllocatedMemory 的总分配抽样为准。");
            sb.AppendLine("- 帧计费采样：基于 Time.realtimeSinceStartup 帧间差，不受仿真倍速影响。");
            sb.AppendLine();

            var envFile = Path.Combine(cfg.outDir, "environment.json");
            if (File.Exists(envFile)) { sb.AppendLine("## 附录 A：环境信息"); sb.AppendLine(); sb.AppendLine("```json"); sb.AppendLine(File.ReadAllText(envFile).Trim()); sb.AppendLine("```"); }
            var cfgFile = Path.Combine(cfg.outDir, "config.json");
            if (File.Exists(cfgFile)) { sb.AppendLine(); sb.AppendLine("## 附录 B：测试配置"); sb.AppendLine(); sb.AppendLine("```json"); sb.AppendLine(File.ReadAllText(cfgFile).Trim()); sb.AppendLine("```"); }
            var ohFile = Path.Combine(cfg.outDir, "tool_overhead.md");
            if (File.Exists(ohFile)) { sb.AppendLine(); sb.AppendLine("## 附录 C：测量工具开销自检"); sb.AppendLine(); sb.AppendLine(File.ReadAllText(ohFile).Trim()); }

            return sb.ToString();
        }

        private static List<RoundStats> ParseCsv(string path, CultureInfo inv)
        {
            var result = new List<RoundStats>();
            var lines = File.ReadAllLines(path);
            RoundStats cur = null;
            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                var c = line.Split(',');
                if (c.Length < 18) continue;
                RoundStats r;
                if (cur == null || cur.round != ParseIntSafe(c[2]))
                {
                    r = new RoundStats { scenario = c[1], round = ParseIntSafe(c[2]) };
                    cur = r;
                    result.Add(r);
                }
                else r = cur;
                float ms;
                if (!float.TryParse(c[4], NumberStyles.Float, inv, out ms) || ms <= 0f) continue;
                long memBytes = 0;
                float memMb;
                if (float.TryParse(c[17], NumberStyles.Float, inv, out memMb) && memMb > 0f)
                    memBytes = (long)(memMb * 1048576d);
                string[] naCols = { c[6], c[7], c[8], c[9] };
                int dc = ParseIntSafe(naCols[0]); if (dc < 0) r.NA_drawCalls = true;
                int bc = ParseIntSafe(naCols[1]); if (bc < 0) r.NA_batches = true;
                int tc = ParseIntSafe(naCols[2]); if (tc < 0) r.NA_triangles = true;
                int vc = ParseIntSafe(naCols[3]); if (vc < 0) r.NA_vertices = true;

                r.frames++;
                r.avgFps = 1000f / ms;      // 后处理时退化为平均帧耗时换算
                r.maxMs = ms > r.maxMs ? ms : r.maxMs;
                if (ms > 33.3f) r.over333++;
                if (ms > 50f) r.over50++;
                if (ms > 100f) r.over100++;
                r._ms.Add(ms);
                if (r.startMemMs <= 0L) r.startMemMs = memBytes;
                r.endMemMs = memBytes;
                if (dc >= 0) { r._dc.Add(dc); }
                if (bc >= 0) { r._bc.Add(bc); }
                if (tc >= 0) { r._tc.Add(tc); }
                if (vc >= 0) { r._vc.Add(vc); }
                if (r.objectsSet == 0)
                {
                    r.gameObjects = ParseIntSafe(c[10]);
                    r.meshRenderers = ParseIntSafe(c[11]);
                    r.textMeshes = ParseIntSafe(c[12]);
                    r.lights = ParseIntSafe(c[13]);
                    r.activeGates = ParseIntSafe(c[14]);
                    r.pointLights = ParseIntSafe(c[15]);
                    r.shadowLights = ParseIntSafe(c[16]);
                    r.objectsSet = 1;
                }
            }
            foreach (var r in result) Finalize(r, inv);
            return result;
        }

        private static void Finalize(RoundStats r, CultureInfo inv)
        {
            if (r.frames == 0) return;
            r.avgFps = 1000f / Avg(r._ms);
            var arr = r._ms.ToArray();
            Array.Sort(arr);
            r.p95Ms = Percentile(arr, 0.95f);
            r.p99Ms = Percentile(arr, 0.99f);
            int slowN = Math.Max(1, (int)(arr.Length * 0.01f));
            float sumSlow = 0f;
            for (int i = arr.Length - slowN; i < arr.Length; i++) sumSlow += arr[i];
            r.low1PctFps = 1000f / (sumSlow / slowN);
            if (r._dc.Count > 0) r.avgDrawCalls = Avg(r._dc);
            if (r._bc.Count > 0) r.avgBatches = Avg(r._bc);
            if (r._tc.Count > 0) r.avgTriangles = Avg(r._tc);
            if (r._vc.Count > 0) r.avgVertices = Avg(r._vc);
            r.startMemMb = r.startMemMs;
            r.endMemMb = r.endMemMs;
        }

        private static long[] AddOver(List<RoundStats> list)
        {
            long[] ret = { 0, 0, 0, 0 };
            foreach (var r in list) { ret[0] += r.over333; ret[1] += r.over50; ret[2] += r.over100; ret[3] += r.frames; }
            return ret;
        }

        private static bool FalseAny(Dictionary<string, List<RoundStats>> m, Func<RoundStats, bool> pred)
        {
            foreach (var kv in m) foreach (var r in kv.Value) if (pred(r)) return true;
            return false;
        }

        private static float Med(List<float> values)
        {
            if (values.Count == 0) return 0f;
            var a = values.ToArray();
            Array.Sort(a);
            int mid = a.Length / 2;
            return a.Length % 2 == 1 ? a[mid] : (a[mid - 1] + a[mid]) * 0.5f;
        }

        private static float Percentile(float[] sorted, float q)
        {
            int idx = Mathf.Clamp((int)(sorted.Length * q), 0, sorted.Length - 1);
            return sorted[idx];
        }

        private static float Avg(List<int> v)
        {
            if (v.Count == 0) return float.NaN;
            long sum = 0;
            foreach (var x in v) sum += x;
            return (float)((double)sum / v.Count);
        }
        private static float Avg(List<float> v)
        {
            if (v.Count == 0) return float.NaN;
            double sum = 0d;
            foreach (var x in v) sum += x;
            return (float)(sum / v.Count);
        }

        private static int ParseIntSafe(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1;
        }
        private static string F(float v, string fmt, CultureInfo inv) { return v >= 0f ? v.ToString(fmt, inv) : "-"; }
        private static string pct(long n, long total, CultureInfo inv)
        {
            if (total <= 0) return "-";
            return (n * 100d / total).ToString("F1", inv) + "%";
        }
        private static string Mb(long bytes) { return (bytes / 1048576d).ToString("F1", CultureInfo.InvariantCulture) + " MB"; }
        private static string Sign(float v) { return v.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture); }
    }
}