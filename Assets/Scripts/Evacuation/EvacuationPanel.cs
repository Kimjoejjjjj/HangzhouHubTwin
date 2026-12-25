using System.Collections.Generic;
using System.IO;
using System.Text;
using HubTwin.Core;
using HubTwin.UI;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.Evacuation
{
    /// <summary>
    /// 应急疏散演练 HUD 面板（396×560）：
    /// 拆分为 [演练控制] / [预案对比] / [过程回放] 三个紧凑页签，支持火灾预案对比与 CSV 导出。
    /// 默认关闭，与 GuidancePanel 互斥显示。
    /// </summary>
    public class EvacuationPanel : MonoBehaviour
    {
        private EvacuationService _service;
        private EvacuationVisualizer _visualizer;
        private CameraRig _rig;
        private FloorController _floors;
        private Button _entryButton;

        private GameObject _panelRoot;
        private readonly Button[] _tabButtons = new Button[3];
        private readonly GameObject[] _tabRoots = new GameObject[3];
        private int _activeTab;

        private readonly List<Button> _scenarioButtons = new List<Button>();
        private readonly List<string> _scenarioIds = new List<string>();
        private Text _scenarioInfoText;

        private Button _startButton;
        private Button _pauseResumeButton;
        private Text _pauseResumeLabel;
        private Button _resetButton;
        private Toggle _overlayToggle;
        private Text _exportStatusText;

        private Text _statusValue;
        private Text _timeValue;
        private Text _initialValue;
        private Text _evacuatedValue;
        private Text _remainingValue;
        private Text _progressValue;
        private RectTransform _progressFill;
        private Text _bottleneckValue;
        private Text _congestionValue;
        private Text _errorText;

        // Tab 1: Plan Comparison
        private Text _compareResultText;

        // Tab 2: Replay
        private Button _replayToggleButton;
        private Text _replayToggleLabel;
        private Slider _replaySlider;
        private Text _replayInfoText;

        public bool IsOpen { get { return _panelRoot != null && _panelRoot.activeSelf; } }
        public Button QuizButton { get; private set; }

        public void Bind(RectTransform canvasRoot, EvacuationService service, EvacuationVisualizer visualizer,
            CameraRig rig, FloorController floors, Button entryButton)
        {
            _service = service;
            _visualizer = visualizer;
            _rig = rig;
            _floors = floors;
            _entryButton = entryButton;

            BuildUi(canvasRoot);

            if (_service != null)
            {
                _service.StateChanged += OnStateChanged;
                RefreshUi(_service.Current);
            }
            SetTab(0);
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= OnStateChanged;
        }

        public void ToggleOpen()
        {
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            if (_panelRoot != null && _panelRoot.activeSelf != open)
                _panelRoot.SetActive(open);

            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, open);

            if (_visualizer != null)
            {
                if (open)
                {
                    bool wantOverlay = _overlayToggle == null || _overlayToggle.isOn;
                    _visualizer.OverlayEnabled = wantOverlay;
                }
                else if (_service == null || _service.Current.state == EvacuationRunState.Idle ||
                         _service.Current.state == EvacuationRunState.Reset)
                {
                    _visualizer.OverlayEnabled = false;
                }
            }

            if (open && _service != null)
                RefreshUi(_service.Current);
        }

        public void SetTab(int index)
        {
            _activeTab = Mathf.Clamp(index, 0, 2);
            for (int i = 0; i < 3; i++)
            {
                if (_tabRoots[i] != null) _tabRoots[i].SetActive(i == _activeTab);
                if (_tabButtons[i] != null) UiKit.SetButtonActive(_tabButtons[i], i == _activeTab);
            }
            if (_service != null) RefreshUi(_service.Current);
        }

        private void BuildUi(RectTransform canvasRoot)
        {
            const float width = 396f;
            const float height = 560f;

            var panel = UiKit.Panel(canvasRoot, "EvacuationPanel", new Vector2(1f, 1f),
                new Vector2(-392f, -80f), new Vector2(width, height), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.55f));
            _panelRoot = panel.gameObject;

            UiKit.Label(rt, "EvacHeader", "应急疏散 / EVACUATION", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(228f, 24f));

            QuizButton = UiKit.Button(rt, "EvacQuizBtn", "AI导航员", new Vector2(1f, 1f),
                new Vector2(-46f, -10f), new Vector2(96f, 26f), null, 12);

            UiKit.Button(rt, "EvacClose", "×", new Vector2(1f, 1f), new Vector2(-12f, -10f),
                new Vector2(28f, 26f), delegate { SetOpen(false); }, 16);

            _errorText = UiKit.Label(rt, "EvacLoadError", "", 13, Palette.Red,
                new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(368f, 44f), TextAnchor.UpperLeft);
            _errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _errorText.gameObject.SetActive(false);

            string[] tabs = { "演练控制", "预案对比", "过程回放" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _tabButtons[i] = UiKit.Button(rt, "EvacTab" + i, tabs[i], new Vector2(0f, 1f),
                    new Vector2(14f + i * 124f, -42f), new Vector2(118f, 28f),
                    delegate { SetTab(idx); }, 13);
            }

            BuildControlTab(rt);
            BuildCompareTab(rt);
            BuildReplayTab(rt);

            var disclaimer = UiKit.Label(rt, "EvacDisclaimer",
                "声明：本模块为确定性仿真演示参数，不代表真实火灾扩散或真实疏散时间。",
                11, Palette.TextDim, new Vector2(0f, 0f), new Vector2(14f, 8f), new Vector2(368f, 20f));
            disclaimer.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildControlTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "EvacTabControl", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[0] = root.gameObject;

            int scenarioCount = _service != null && _service.Scenarios != null ? _service.Scenarios.Count : 0;
            for (int i = 0; i < scenarioCount; i++)
            {
                var sc = _service.Scenarios[i];
                string scId = sc.id;
                int col = i % 2;
                int row = i / 2;
                float btnW = 180f;
                float btnX = 14f + col * (btnW + 8f);
                float btnY = -78f - row * 32f;
                string shortCap = sc.id.StartsWith("E1") ? "E1 候车厅B区大客流"
                    : (sc.id.StartsWith("E2") ? "E2 候车厅A区受限"
                    : (sc.id.StartsWith("E3") ? "E3 火灾基准预案"
                    : (sc.id.StartsWith("E4") ? "E4 火灾增援预案" : sc.displayName)));
                var btn = UiKit.Button(root, "EvacScenario" + i, shortCap, new Vector2(0f, 1f),
                    new Vector2(btnX, btnY), new Vector2(btnW, 28f),
                    delegate { if (_service != null) _service.SelectScenario(scId); }, 12);
                _scenarioButtons.Add(btn);
                _scenarioIds.Add(scId);
            }

            _scenarioInfoText = UiKit.Label(root, "ScenarioInfo", "", 11, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(14f, -144f), new Vector2(368f, 36f), TextAnchor.UpperLeft);
            _scenarioInfoText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _startButton = UiKit.Button(root, "EvacStart", "开始推演", new Vector2(0f, 1f),
                new Vector2(14f, -184f), new Vector2(114f, 30f),
                delegate
                {
                    if (_visualizer != null && (_overlayToggle == null || _overlayToggle.isOn))
                        _visualizer.OverlayEnabled = true;
                    if (_service != null) _service.Start();
                }, 13);

            _pauseResumeButton = UiKit.Button(root, "EvacPauseResume", "暂停", new Vector2(0f, 1f),
                new Vector2(140f, -184f), new Vector2(114f, 30f),
                delegate
                {
                    if (_service == null) return;
                    if (_service.Current.state == EvacuationRunState.Running) _service.Pause();
                    else if (_service.Current.state == EvacuationRunState.Paused) _service.Resume();
                }, 13);
            _pauseResumeLabel = _pauseResumeButton.GetComponentInChildren<Text>();

            _resetButton = UiKit.Button(root, "EvacReset", "重置", new Vector2(0f, 1f),
                new Vector2(266f, -184f), new Vector2(114f, 30f),
                delegate { if (_service != null) _service.Reset(); }, 13);

            _overlayToggle = UiKit.Toggle(root, "EvacOverlayToggle", "显示三维态势", true,
                new Vector2(0f, 1f), new Vector2(14f, -220f), new Vector2(140f, 24f),
                delegate(bool on) { if (_visualizer != null) _visualizer.OverlayEnabled = on; });

            UiKit.Button(root, "EvacFocus", "定位事件区", new Vector2(0f, 1f),
                new Vector2(170f, -220f), new Vector2(100f, 24f), FocusEventZone, 12);

            UiKit.Button(root, "EvacExportBtn", "导出结果", new Vector2(1f, 1f),
                new Vector2(-14f, -220f), new Vector2(100f, 24f), OnExportClicked, 12);

            var card = UiKit.Panel(root, "MetricsCard", new Vector2(0f, 1f),
                new Vector2(14f, -250f), new Vector2(368f, 252f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            var crt = card.rectTransform;

            _statusValue = AddMetricRow(crt, "Status", "当前状态", -10f);
            _timeValue = AddMetricRow(crt, "SimTime", "模拟耗时", -36f);
            _initialValue = AddMetricRow(crt, "Initial", "初始人数", -62f);
            _evacuatedValue = AddMetricRow(crt, "Evacuated", "已疏散人数", -88f);
            _remainingValue = AddMetricRow(crt, "Remaining", "剩余人数", -114f);
            _progressValue = AddMetricRow(crt, "Progress", "疏散进度", -140f);

            var progBack = UiKit.Panel(crt, "ProgressBack", new Vector2(0f, 1f),
                new Vector2(12f, -166f), new Vector2(344f, 8f), new Color(0.14f, 0.24f, 0.34f, 1f));
            progBack.raycastTarget = false;
            var progFill = UiKit.Panel(crt, "ProgressFill", new Vector2(0f, 1f),
                new Vector2(12f, -166f), new Vector2(0f, 8f), Palette.Cyan);
            progFill.raycastTarget = false;
            _progressFill = progFill.rectTransform;

            _bottleneckValue = AddMetricRow(crt, "Bottleneck", "瓶颈区域", -182f);
            _congestionValue = AddMetricRow(crt, "Congestion", "拥堵状态", -208f);

            _exportStatusText = UiKit.Label(crt, "ExportStatus", "", 11, Palette.Green,
                new Vector2(0f, 1f), new Vector2(12f, -230f), new Vector2(344f, 18f));
        }

        private void BuildCompareTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "EvacTabCompare", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[1] = root.gameObject;

            UiKit.Button(root, "EvacCompareBtn", "对比火灾预案 (E3 vs E4)", new Vector2(0f, 1f),
                new Vector2(14f, -82f), new Vector2(368f, 34f), OnCompareClicked, 14);

            var card = UiKit.Panel(root, "CompareCard", new Vector2(0f, 1f),
                new Vector2(14f, -124f), new Vector2(368f, 390f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _compareResultText = UiKit.Label(card.rectTransform, "CompareResultText",
                "点击上方按钮，一键对比同火情同人数同封控条件下的“基准预案 (E3)”与“增援预案 (E4)”疏散效果。",
                13, Palette.TextMain, new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(344f, 366f),
                TextAnchor.UpperLeft);
            _compareResultText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildReplayTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "EvacTabReplay", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[2] = root.gameObject;

            _replayToggleButton = UiKit.Button(root, "EvacReplayToggleBtn", "进入回放", new Vector2(0f, 1f),
                new Vector2(14f, -82f), new Vector2(180f, 32f), OnReplayToggleClicked, 14);
            _replayToggleLabel = _replayToggleButton.GetComponentInChildren<Text>();

            UiKit.Button(root, "EvacReplayExportBtn", "导出当前轨迹", new Vector2(1f, 1f),
                new Vector2(-14f, -82f), new Vector2(180f, 32f), OnExportClicked, 14);

            UiKit.Label(root, "ReplaySliderLabel", "回放时间轴（0% → 100%）：", 13, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(14f, -126f), new Vector2(240f, 22f));

            _replaySlider = UiKit.Slider(root, "EvacReplaySlider", 0f, 1f, 1f, new Vector2(0f, 1f),
                new Vector2(14f, -154f), new Vector2(368f, 24f), delegate(float v)
                {
                    if (_service != null && _service.IsReplaying)
                        _service.SetReplayNormalized(v);
                });

            var card = UiKit.Panel(root, "ReplayCard", new Vector2(0f, 1f),
                new Vector2(14f, -190f), new Vector2(368f, 324f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _replayInfoText = UiKit.Label(card.rectTransform, "ReplayInfoText",
                "推演暂停或完成后，点击“进入回放”即可拖动时间轴查看任意历史时刻，三维粒子与路径颜色同步更新。",
                13, Palette.TextMain, new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(344f, 300f),
                TextAnchor.UpperLeft);
            _replayInfoText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private static Text AddMetricRow(RectTransform parent, string key, string labelText, float y)
        {
            UiKit.Label(parent, key + "Label", labelText, 13, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(120f, 20f));
            return UiKit.Label(parent, key + "Value", "-", 13, Palette.TextMain,
                new Vector2(1f, 1f), new Vector2(-12f, y), new Vector2(226f, 20f), TextAnchor.MiddleRight);
        }

        private void FocusEventZone()
        {
            if (_rig == null || _service == null || _service.ActiveScenario == null) return;
            var zone = HubLayout.GetZone(_service.ActiveScenario.eventZoneId);
            if (zone == null) return;
            float offset = _floors != null ? _floors.OffsetOf(zone.Level) : 0f;
            if (_floors != null) _floors.ToggleLevel(zone.Level, true);
            _rig.FocusOn(zone.Center + Vector3.up * (offset + 4f), 280f);
        }

        private void OnCompareClicked()
        {
            if (_service == null) return;
            var comp = _service.CompareFirePlans();
            if (comp == null)
            {
                _compareResultText.text = "未能找到 E3/E4 火灾对比情景。";
                return;
            }

            var b = comp.BaseSummary;
            var o = comp.OptSummary;
            var sb = new StringBuilder();
            sb.AppendLine("<color=#4DD8FF>火灾预案对比结果（E3 vs E4）</color>");
            sb.AppendLine();
            sb.AppendLine(string.Format("1) {0} ({1})", b.planLabel, b.scenarioId));
            sb.AppendLine(string.Format("   耗时：{0:F2} 模拟分钟 | 疏散率：{1:P0} | 峰值拥堵比：{2:F2}",
                b.durationMinutes, b.evacuationRate, b.peakBottleneckRatio));
            sb.AppendLine();
            sb.AppendLine(string.Format("2) {0} ({1})", o.planLabel, o.scenarioId));
            sb.AppendLine(string.Format("   耗时：{0:F2} 模拟分钟 | 疏散率：{1:P0} | 峰值拥堵比：{2:F2}",
                o.durationMinutes, o.evacuationRate, o.peakBottleneckRatio));
            sb.AppendLine();
            sb.AppendLine(string.Format("耗时缩短：<color=#38E680>{0:F1}%</color>", comp.TimeSavedPercent));
            sb.AppendLine(comp.RecommendationText);
            _compareResultText.text = sb.ToString();
        }

        private void OnReplayToggleClicked()
        {
            if (_service == null) return;
            if (_service.IsReplaying)
            {
                _service.ExitReplay();
            }
            else
            {
                if (_service.EnterReplay())
                {
                    if (_visualizer != null) _visualizer.OverlayEnabled = true;
                    if (_replaySlider != null) _replaySlider.SetValueWithoutNotify(1f);
                }
                else if (_replayInfoText != null)
                {
                    _replayInfoText.text = "当前无可回放轨迹：请先运行推演至暂停或完成（至少 2 帧轨迹）。";
                }
            }
        }

        private void OnExportClicked()
        {
            if (_service == null) return;
            string path, err;
            if (_service.ExportCurrentToCsv(out path, out err))
            {
                string fileName = Path.GetFileName(path);
                if (_exportStatusText != null)
                {
                    _exportStatusText.color = Palette.Green;
                    _exportStatusText.text = "已导出：" + fileName;
                }
                if (_replayInfoText != null && _activeTab == 2)
                    _replayInfoText.text = "导出成功：" + path;
            }
            else
            {
                if (_exportStatusText != null)
                {
                    _exportStatusText.color = Palette.Yellow;
                    _exportStatusText.text = err;
                }
                if (_replayInfoText != null && _activeTab == 2)
                    _replayInfoText.text = err;
            }
        }

        private void OnStateChanged(EvacuationState state)
        {
            RefreshUi(state);
        }

        private void RefreshUi(EvacuationState state)
        {
            if (_panelRoot == null || _service == null) return;

            if (!_service.IsLoaded)
            {
                _errorText.gameObject.SetActive(true);
                _errorText.text = "情景数据加载失败：" + (_service.LoadError ?? "未知错误");
                _startButton.interactable = false;
                _pauseResumeButton.interactable = false;
                _resetButton.interactable = false;
                return;
            }
            _errorText.gameObject.SetActive(false);

            for (int i = 0; i < _scenarioButtons.Count; i++)
                UiKit.SetButtonActive(_scenarioButtons[i], _scenarioIds[i] == state.scenarioId);

            var active = _service.ActiveScenario;
            if (active != null)
            {
                string exits = active.exitZoneIds != null ? string.Join("、", active.exitZoneIds.ToArray()) : "-";
                string restricted = string.IsNullOrEmpty(active.restrictedZoneId) ? "无" : active.restrictedChannelNote;
                _scenarioInfoText.text = string.Format("事件区：{0} | 出口：{1}\n受限：{2} | 容量：{3:F0}/分",
                    active.eventZoneId, exits, restricted, active.channelCapacityPerMin);
            }

            _statusValue.text = _service.IsReplaying ? "过程回放中 (Replay)" : FormatStateName(state.state);
            _statusValue.color = _service.IsReplaying ? Palette.Yellow : FormatStateColor(state.state);
            _timeValue.text = string.Format("{0:F2} 模拟分钟", state.simulationTime);
            _initialValue.text = string.Format("{0:N0} 人", state.initialPeople);
            _evacuatedValue.text = string.Format("{0:N0} 人", state.evacuatedPeople);
            _remainingValue.text = string.Format("{0:N0} 人", state.remainingPeople);
            _progressValue.text = string.Format("{0:P1}", state.progress);
            _progressFill.sizeDelta = new Vector2(Mathf.Clamp01(state.progress) * 344f, 8f);
            _progressFill.GetComponent<Image>().color = state.state == EvacuationRunState.Completed
                ? Palette.Green
                : (state.isCongested ? Palette.Red : Palette.Cyan);

            if (string.IsNullOrEmpty(state.bottleneckZoneId))
            {
                _bottleneckValue.text = "无";
                _bottleneckValue.color = Palette.TextMain;
            }
            else
            {
                var bz = HubLayout.GetZone(state.bottleneckZoneId);
                _bottleneckValue.text = bz != null ? string.Format("{0} ({1})", bz.Name, bz.Id) : state.bottleneckZoneId;
                _bottleneckValue.color = Palette.Red;
            }

            if (state.state == EvacuationRunState.Idle || state.state == EvacuationRunState.Reset)
            {
                _congestionValue.text = string.Format("待命（阈值 {0:F2}）", state.congestionThreshold);
                _congestionValue.color = Palette.TextDim;
            }
            else if (state.state == EvacuationRunState.Completed && !_service.IsReplaying)
            {
                _congestionValue.text = "已清空（0.00）";
                _congestionValue.color = Palette.Green;
            }
            else if (state.isCongested)
            {
                _congestionValue.text = string.Format("拥堵（{0:F2} >= {1:F2}）", state.bottleneckRatio, state.congestionThreshold);
                _congestionValue.color = Palette.Red;
            }
            else
            {
                _congestionValue.text = string.Format("畅通（{0:F2} / {1:F2}）", state.bottleneckRatio, state.congestionThreshold);
                _congestionValue.color = Palette.Green;
            }

            _startButton.interactable = !_service.IsReplaying && state.state != EvacuationRunState.Running && state.state != EvacuationRunState.Paused;
            _pauseResumeButton.interactable = !_service.IsReplaying && (state.state == EvacuationRunState.Running || state.state == EvacuationRunState.Paused);
            _pauseResumeLabel.text = state.state == EvacuationRunState.Paused ? "继续" : "暂停";
            _resetButton.interactable = true;

            if (_replayToggleLabel != null)
                _replayToggleLabel.text = _service.IsReplaying ? "退出回放" : "进入回放";
            if (_replaySlider != null)
                _replaySlider.interactable = _service.IsReplaying;
            if (_replayInfoText != null && _service.IsReplaying)
            {
                _replayInfoText.text = string.Format(
                    "回放进度：{0:P0}（共 {1} 帧）\n模拟时刻：{2:F2} 分\n已疏散：{3:N0} 人 | 剩余：{4:N0} 人\n疏散进度：{5:P1}\n拥堵比：{6:F2}（{7}）",
                    _service.ReplayNormalized, _service.ReplayFrames.Count,
                    state.simulationTime, state.evacuatedPeople, state.remainingPeople,
                    state.progress, state.bottleneckRatio, state.isCongested ? "拥堵" : "畅通");
            }
        }

        private static string FormatStateName(EvacuationRunState s)
        {
            switch (s)
            {
                case EvacuationRunState.Running: return "推演中 (Running)";
                case EvacuationRunState.Paused: return "已暂停 (Paused)";
                case EvacuationRunState.Completed: return "已完成 (Completed)";
                case EvacuationRunState.Reset: return "已重置 (Reset)";
                default: return "未开始 (Idle)";
            }
        }

        private static Color FormatStateColor(EvacuationRunState s)
        {
            switch (s)
            {
                case EvacuationRunState.Running: return Palette.Cyan;
                case EvacuationRunState.Paused: return Palette.Yellow;
                case EvacuationRunState.Completed: return Palette.Green;
                default: return Palette.TextDim;
            }
        }
    }
}
