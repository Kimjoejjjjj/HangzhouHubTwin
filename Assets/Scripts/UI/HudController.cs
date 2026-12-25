using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;
using Selectable = HubTwin.View.Selectable;   // 与 UnityEngine.UI.Selectable 区分

namespace HubTwin.UI
{
    /// <summary>
    /// 数字孪生大屏：顶部状态栏、左侧 KPI 与趋势、右侧告警与对象详情、底部视角/图层/楼层控制。
    /// 全部代码生成，数据完全来自 HubSnapshot。
    /// </summary>
    public class HudController : MonoBehaviour
    {
        private Bootstrap _app;
        private SimulationRunner _sim;

        private Text _clockText;
        private Text _sourceText;
        private Button _pauseButton;
        private readonly List<Button> _speedButtons = new List<Button>();
        private readonly float[] _speeds = { 1f, 10f, 60f, 300f };
        private readonly Text[] _kpiValues = new Text[6];
        private LineChart _chart;
        private Text _chartScaleText;
        private readonly List<float> _history = new List<float>();
        private float _sampleTimer;

        private readonly Text[] _rowNames = new Text[5];
        private readonly Text[] _rowValues = new Text[5];
        private readonly RectTransform[] _rowBars = new RectTransform[5];

        private readonly Button[] _alarmButtons = new Button[8];
        private readonly Text[] _alarmTexts = new Text[8];
        private HubSnapshot _snap;
        private Text _detailText;
        private Selectable _selected;
        private Slider _explodeSlider;
        private Text _distanceText;

        // 阶段 III · J1：F5 联运投影与城市楼块的原始状态记录（只记录一次，避免重复进入时被已隐藏状态覆盖）
        private readonly List<GameObject> _cityBlocks = new List<GameObject>();
        private readonly List<bool> _cityBlockActive = new List<bool>();
        private bool _cityRecorded;

        // 阶段 III · J1 收尾：F5 总图展示模式的显式状态，以及三个侧面板的进入前记录
        public const float IntermodalDistance = 1650f;
        private RectTransform _hudRoot;
        private GameObject _intermodalLayer;
        private readonly List<GameObject> _sidePanels = new List<GameObject>();
        private readonly List<bool> _sidePanelActive = new List<bool>();
        private bool _sidePanelsRecorded;
        public bool IntermodalMode { get; private set; }
        public int ViewIndex { get; private set; } = -1;
        private Button _firstPersonButton;
        private Button _sectionCutButton;
        private Slider _sectionCutSlider;
        public RectTransform CanvasRoot { get { return _hudRoot; } }
        public Button EvacuationButton { get; private set; }
        public Button NavOverviewButton { get; private set; }
        public Button NavTrainBoardButton { get; private set; }
        public Button NavNavigatorButton { get; private set; }
        public Button NavEvacuationButton { get; private set; }
        public Button NavGuidanceButton { get; private set; }
        public Button NavResetViewButton { get; private set; }

        public void Bind(Bootstrap app)
        {
            _app = app;
            _sim = app.Sim;
            RecordCityBlocks();
            SetIntermodalVisible(false);
            BuildCanvas(out RectTransform root);
            BuildTopBar(root);
            BuildLeftPanel(root);
            BuildRightPanel(root);
            BuildBottomBar(root);
            BuildIntermodalLayer(root);
            _sim.SnapshotUpdated += OnSnapshot;
            _app.Picking.Selected += OnSelected;
            OnSelected(null);
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
            if (_app != null && _app.Picking != null) _app.Picking.Selected -= OnSelected;
        }

        private void BuildCanvas(out RectTransform root)
        {
            var go = new GameObject("HUD", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            root = go.GetComponent<RectTransform>();
            _hudRoot = root;
        }

        private void BuildTopBar(RectTransform root)
        {
            var bar = UiKit.Rect(root, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -64f), Vector2.zero);
            var img = bar.gameObject.AddComponent<Image>();
            img.color = Palette.Panel;

            UiKit.Label(bar, "Title", "杭州东站交通枢纽数字孪生可视化系统", 25, Palette.TextMain,
                new Vector2(0f, 0.5f), new Vector2(24f, 8f), new Vector2(760f, 32f));
            UiKit.Label(bar, "SubTitle", "HANGZHOU EAST RAILWAY STATION · DIGITAL TWIN OPERATION CENTER", 12, Palette.TextDim,
                new Vector2(0f, 0.5f), new Vector2(26f, -18f), new Vector2(760f, 20f));

            // 阶段 VII：公共场景导航入口（运行总览 / 实时到发大屏 / AI智能导航员 / 应急疏散 / 出行导乘 / 视角复位）
            NavOverviewButton = UiKit.Button(bar, "NavOverview", "运行总览", new Vector2(0f, 0.5f),
                new Vector2(610f, 0f), new Vector2(82f, 32f), null, 13);
            NavTrainBoardButton = UiKit.Button(bar, "NavTrainBoard", "实时到发大屏", new Vector2(0f, 0.5f),
                new Vector2(698f, 0f), new Vector2(96f, 32f), null, 13);
            NavNavigatorButton = UiKit.Button(bar, "NavNavigator", "AI智能导航员", new Vector2(0f, 0.5f),
                new Vector2(800f, 0f), new Vector2(98f, 32f), null, 13);
            NavEvacuationButton = UiKit.Button(bar, "NavEvacuation", "应急疏散", new Vector2(0f, 0.5f),
                new Vector2(904f, 0f), new Vector2(82f, 32f), null, 13);
            NavGuidanceButton = UiKit.Button(bar, "NavGuidance", "出行导乘", new Vector2(0f, 0.5f),
                new Vector2(992f, 0f), new Vector2(82f, 32f), null, 13);
            NavResetViewButton = UiKit.Button(bar, "NavResetView", "视角复位", new Vector2(0f, 0.5f),
                new Vector2(1080f, 0f), new Vector2(82f, 32f), delegate { ResetView(); }, 13);
            SetActiveModule(0);

            _clockText = UiKit.Label(bar, "Clock", "--:--:--", 28, Palette.Cyan,
                new Vector2(1f, 0.5f), new Vector2(-360f, 10f), new Vector2(190f, 34f), TextAnchor.MiddleRight);
            _sourceText = UiKit.Label(bar, "Source", "", 12, Palette.TextDim,
                new Vector2(1f, 0.5f), new Vector2(-360f, -18f), new Vector2(320f, 20f), TextAnchor.MiddleRight);

            _pauseButton = UiKit.Button(bar, "Pause", "暂停", new Vector2(1f, 0.5f), new Vector2(-20f, 0f),
                new Vector2(72f, 32f), delegate { _sim.TogglePause(); });
            string[] names = { "1x", "10x", "60x", "300x" };
            for (int i = 0; i < _speeds.Length; i++)
            {
                float speed = _speeds[i];
                var btn = UiKit.Button(bar, "Speed" + names[i], names[i], new Vector2(1f, 0.5f),
                    new Vector2(-102f - i * 62f, 0f), new Vector2(56f, 32f), delegate { _sim.SetSpeed(speed); });
                _speedButtons.Add(btn);
            }
        }

        private void BuildLeftPanel(RectTransform root)
        {
            var panel = UiKit.Panel(root, "LeftPanel", new Vector2(0f, 1f), new Vector2(16f, -80f),
                new Vector2(340f, 700f), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.35f));
            UiKit.Label(rt, "KpiTitle", "运行态势 / OPERATION KPI", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(310f, 24f));

            string[] names = { "实时在站人数", "今日到发列车", "列车正点率", "路网拥堵指数", "设备在线率", "活动告警" };
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2, row = i / 2;
                var card = UiKit.Panel(rt, "Kpi" + i, new Vector2(0f, 1f),
                    new Vector2(14f + col * 162f, -46f - row * 84f), new Vector2(150f, 74f),
                    new Color(0.07f, 0.15f, 0.24f, 0.9f));
                UiKit.Label(card.rectTransform, "Name", names[i], 13, Palette.TextDim,
                    new Vector2(0f, 1f), new Vector2(10f, -8f), new Vector2(132f, 20f));
                _kpiValues[i] = UiKit.Label(card.rectTransform, "Value", "-", i == 1 ? 19 : 26, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(10f, -32f), new Vector2(134f, 36f));
            }

            UiKit.Label(rt, "ChartTitle", "在站人数趋势（近 120 秒）", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -306f), new Vector2(180f, 22f));
            _chartScaleText = UiKit.Label(rt, "ChartScale", "区间 -", 11, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(188f, -306f), new Vector2(138f, 22f), TextAnchor.MiddleRight);
            var chartRt = UiKit.Place(rt, "Chart", new Vector2(0f, 1f), new Vector2(14f, -334f), new Vector2(312f, 120f));
            _chart = chartRt.gameObject.AddComponent<LineChart>();
            _chart.color = Color.white;
            _chart.raycastTarget = false;

            UiKit.Label(rt, "TopTitle", "重点区域客流 TOP5", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -470f), new Vector2(310f, 22f));
            for (int i = 0; i < 5; i++)
            {
                float y = -500f - i * 34f;
                _rowNames[i] = UiKit.Label(rt, "RowName" + i, "-", 14, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(14f, y), new Vector2(140f, 22f));
                _rowValues[i] = UiKit.Label(rt, "RowValue" + i, "-", 14, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(150f, y), new Vector2(80f, 22f), TextAnchor.MiddleRight);
                var back = UiKit.Panel(rt, "RowBack" + i, new Vector2(0f, 1f), new Vector2(14f, y - 24f),
                    new Vector2(216f, 4f), new Color(0.15f, 0.25f, 0.35f, 1f));
                back.raycastTarget = false;
                var fill = UiKit.Panel(rt, "RowFill" + i, new Vector2(0f, 1f), new Vector2(14f, y - 24f),
                    new Vector2(0f, 4f), Palette.Cyan);
                fill.raycastTarget = false;
                _rowBars[i] = fill.rectTransform;
            }
        }

        private void BuildRightPanel(RectTransform root)
        {
            var panel = UiKit.Panel(root, "RightPanel", new Vector2(1f, 1f), new Vector2(-16f, -80f),
                new Vector2(360f, 560f), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.35f));
            UiKit.Label(rt, "AlarmTitle", "实时告警事件（点击定位）", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(330f, 24f));

            for (int i = 0; i < _alarmButtons.Length; i++)
            {
                int index = i;
                var btn = UiKit.Button(rt, "Alarm" + i, "", new Vector2(0f, 1f), new Vector2(12f, -46f - i * 62f),
                    new Vector2(336f, 56f), delegate { FocusAlarm(index); }, 13);
                var txt = btn.GetComponentInChildren<Text>();
                txt.alignment = TextAnchor.UpperLeft;
                txt.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                txt.rectTransform.pivot = new Vector2(0f, 1f);
                txt.rectTransform.anchorMin = new Vector2(0f, 1f);
                txt.rectTransform.anchorMax = new Vector2(0f, 1f);
                txt.rectTransform.anchoredPosition = new Vector2(8f, -6f);
                txt.rectTransform.sizeDelta = new Vector2(322f, 46f);
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                _alarmTexts[i] = txt;
                _alarmButtons[i] = btn;
            }

            var detail = UiKit.Panel(root, "DetailPanel", new Vector2(1f, 1f), new Vector2(-16f, -656f),
                new Vector2(360f, 250f), Palette.Panel);
            UiKit.AddBorder(detail, new Color(0.16f, 0.62f, 0.86f, 0.35f));
            UiKit.Label(detail.rectTransform, "DetailTitle", "对象详情", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(330f, 24f));
            _detailText = UiKit.Label(detail.rectTransform, "DetailText", "", 14, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(332f, 190f), TextAnchor.UpperLeft);
            _detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildBottomBar(RectTransform root)
        {
            var bar = UiKit.Rect(root, "BottomBar", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 120f));
            var img = bar.gameObject.AddComponent<Image>();
            img.color = Palette.Panel;

            string[] views = { "全景总览", "站台层", "候车层", "到达层", "枢纽联运", "安检区" };
            for (int i = 0; i < views.Length; i++)
            {
                int index = i;
                UiKit.Button(bar, "View" + i, views[i], Vector2.zero, new Vector2(20f + i * 80f, 76f),
                    new Vector2(76f, 32f), delegate { SetView(index); });
            }

            UiKit.Label(bar, "ExplodeLabel", "分层展开", 15, Palette.TextMain, Vector2.zero,
                new Vector2(516f, 80f), new Vector2(90f, 24f));
            _explodeSlider = UiKit.Slider(bar, "Explode", 0f, 1f, 0f, Vector2.zero, new Vector2(610f, 80f),
                new Vector2(220f, 24f), delegate(float v) { _app.Floors.SetExplode(v); });
            _distanceText = UiKit.Label(bar, "CameraDistance", "视距 -- m", 14, Palette.Cyan,
                Vector2.zero, new Vector2(850f, 80f), new Vector2(140f, 24f));
            _firstPersonButton = UiKit.Button(bar, "FirstPersonToggle", "第一人称漫游", Vector2.zero,
                new Vector2(1010f, 76f), new Vector2(126f, 32f), ToggleFirstPerson, 14);
            _sectionCutButton = UiKit.Button(bar, "SectionCutToggle", "纵向剖切", Vector2.zero,
                new Vector2(1148f, 76f), new Vector2(96f, 32f), ToggleSectionCut, 14);
            _sectionCutSlider = UiKit.Slider(bar, "SectionCutSlider", -260f, 260f, 0f, Vector2.zero,
                new Vector2(1256f, 80f), new Vector2(180f, 24f), delegate(float v)
                {
                    if (_app != null && _app.SectionCut != null) _app.SectionCut.SetCutX(v);
                });

            string[] layers = { "人流", "热力图", "列车", "车流", "设备", "站房外壳" };
            bool[] defaults = { true, false, true, true, true, true };
            for (int i = 0; i < layers.Length; i++)
            {
                int index = i;
                UiKit.Toggle(bar, "Layer" + i, layers[i], defaults[i], Vector2.zero,
                    new Vector2(20f + i * 110f, 40f), new Vector2(104f, 24f),
                    delegate(bool on) { SetLayer(index, on); });
            }
            UiKit.Toggle(bar, "LayerFlowBadge", "客流标注", true, Vector2.zero,
                new Vector2(685f, 40f), new Vector2(104f, 24f),
                delegate(bool on) { if (_app != null && _app.FlowBadges != null) _app.FlowBadges.Enabled = on; });

            for (int i = 0; i < HubLayout.LevelNames.Length; i++)
            {
                int level = i;
                UiKit.Toggle(bar, "Floor" + i, HubLayout.LevelNames[i], _app.Floors.LevelVisible[i], Vector2.zero,
                    new Vector2(20f + i * 115f, 8f), new Vector2(110f, 24f),
                    delegate(bool on) { _app.Floors.ToggleLevel(level, on); });
            }

            UiKit.Button(bar, "SwitchSource", "切换数据源", Vector2.zero, new Vector2(620f, 8f),
                new Vector2(130f, 26f), delegate
                {
                    _sim.SetMode(_sim.Mode == SimulationRunner.SourceMode.Mock
                        ? SimulationRunner.SourceMode.Http : SimulationRunner.SourceMode.Mock);
                }, 14);

            UiKit.Label(bar, "Attribution", "仿真演示数据 · 公开资料近似建模（适用期：2026）", 12, Palette.TextDim,
                new Vector2(1f, 0f), new Vector2(-20f, 40f), new Vector2(460f, 22f), TextAnchor.MiddleRight);

            UiKit.Label(bar, "Hint", "滚轮缩放 · Ctrl+滚轮加速 · PageUp/Down缩放 · “安检区”直达近景", 13, Palette.TextDim,
                new Vector2(1f, 0f), new Vector2(-20f, 12f), new Vector2(700f, 22f), TextAnchor.MiddleRight);
        }

        private void SetLayer(int index, bool on)
        {
            switch (index)
            {
                case 0:
                    // 阶段 III · J5：“人流”图层同时控制既有区域人流与三条换乘流线
                    _app.Crowd.Enabled = on;
                    if (_app.TransferFlows != null) _app.TransferFlows.Enabled = on;
                    break;
                case 1: _app.Heatmap.Enabled = on; break;
                case 2:
                    // 阶段 III · J2：“列车”图层同时控制既有铁路列车与新增地铁列车（不新增图层按钮）
                    _app.Trains.Enabled = on;
                    if (_app.MetroTrains != null) _app.MetroTrains.Enabled = on;
                    break;
                case 3:
                    // 阶段 III · J4：“车流”图层同时控制既有 6 条道路车流与新增快速路 / C1·C2 车流
                    _app.Traffic.Enabled = on;
                    if (_app.AccessTraffic != null) _app.AccessTraffic.Enabled = on;
                    break;
                case 4: _app.Devices.Enabled = on; break;
                case 5: _app.Floors.ToggleShell(on); break;
            }
        }

        public void ToggleFirstPerson()
        {
            if (_app == null || _app.Rig == null) return;
            bool next = _app.Rig.Mode != CameraMode.FirstPerson;
            _app.Rig.SetFirstPerson(next, 1);
            if (_firstPersonButton != null) UiKit.SetButtonActive(_firstPersonButton, next);
        }

        public void ToggleSectionCut()
        {
            if (_app == null || _app.SectionCut == null) return;
            bool next = !_app.SectionCut.IsEnabled;
            _app.SectionCut.SetEnabled(next);
            if (_sectionCutButton != null) UiKit.SetButtonActive(_sectionCutButton, next);
        }

        public void ResetView()
        {
            SetView(0);
        }

        public void JumpToView(int index)
        {
            SetView(index);
        }

        public void SetActiveModule(int mode)
        {
            if (NavOverviewButton != null) UiKit.SetButtonActive(NavOverviewButton, mode == 0);
            if (NavEvacuationButton != null) UiKit.SetButtonActive(NavEvacuationButton, mode == 1);
            if (NavGuidanceButton != null) UiKit.SetButtonActive(NavGuidanceButton, mode == 2);
            if (NavNavigatorButton != null) UiKit.SetButtonActive(NavNavigatorButton, mode == 3);
            if (NavTrainBoardButton != null) UiKit.SetButtonActive(NavTrainBoardButton, mode == 4);
            if (EvacuationButton != null) UiKit.SetButtonActive(EvacuationButton, mode == 1);
        }

        private void SetView(int index)
        {
            var rig = _app.Rig;
            // 离开 F5：统一关闭投影与信息层、恢复城市楼块与三个侧面板，再执行其他视角原有逻辑。
            if (index != 4 && IntermodalMode) ExitIntermodal();
            switch (index)
            {
                case 0:
                    _app.Floors.SetExplode(0f);
                    _explodeSlider.SetValueWithoutNotify(0f);
                    rig.SetHome(new Vector3(0f, 18f, 0f), 900f, 48f, 28f);
                    break;
                case 1:
                    rig.SetHome(new Vector3(-40f, 0f, 0f), 230f, 40f, 20f);
                    break;
                case 2:
                    rig.SetHome(new Vector3(0f, HubLayout.ConcourseY + _app.Floors.OffsetOf(1), 0f), 360f, 58f, 0f);
                    break;
                case 3:
                    _app.Floors.SetExplode(1f);
                    _explodeSlider.SetValueWithoutNotify(1f);
                    rig.SetHome(new Vector3(0f, HubLayout.ArrivalY + HubLayout.FloorExplodeOffset(2), 170f), 380f, 45f, 0f);
                    break;
                case 4:
                    EnterIntermodal();
                    break;
                case 5:
                    _app.Floors.SetExplode(0f);
                    _explodeSlider.SetValueWithoutNotify(0f);
                    _app.Floors.ToggleLevel(1, true);
                    rig.SetHome(new Vector3(0f, 21f, -130f), 18f, 8f, 180f);
                    break;
            }
            ViewIndex = index;
        }

        private void RecordCityBlocks()
        {
            if (_cityRecorded) return;
            _cityRecorded = true;
            _cityBlocks.Clear();
            _cityBlockActive.Clear();
            var env = GameObject.Find("Environment");
            if (env == null) return;
            var all = env.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t.name == "CityBlock" || t.name == "CityBlockTop")
                {
                    _cityBlocks.Add(t.gameObject);
                    _cityBlockActive.Add(t.gameObject.activeSelf);
                }
            }
        }

        private void SetIntermodalVisible(bool on)
        {
            if (_app == null || _app.Intermodal == null) return;
            if (_app.Intermodal.gameObject.activeSelf != on) _app.Intermodal.gameObject.SetActive(on);
        }

        /// <summary>进入 F5：临时隐藏城市楼块，只改 activeSelf，不动 LevelVisible 手动开关。</summary>
        private void HideCityBlocks()
        {
            for (int i = 0; i < _cityBlocks.Count; i++)
            {
                var go = _cityBlocks[i];
                if (go != null && go.activeSelf) go.SetActive(false);
            }
        }

        /// <summary>退出 F5：按进入前记录的 activeSelf 逐个恢复，不一律置真。</summary>
        private void RestoreCityBlocks()
        {
            for (int i = 0; i < _cityBlocks.Count; i++)
            {
                var go = _cityBlocks[i];
                if (go == null) continue;
                if (go.activeSelf != _cityBlockActive[i]) go.SetActive(_cityBlockActive[i]);
            }
        }

        // ---------------- F5 总图展示模式 ----------------
        private void BuildIntermodalLayer(RectTransform root)
        {
            _intermodalLayer = IntermodalNetworkBuilder.BuildInfoLayer(root);
        }

        /// <summary>三个侧面板只在“非 F5 进入 F5”时记录一次，重复进入不会用已隐藏状态覆盖。</summary>
        private void RecordSidePanels()
        {
            if (_sidePanelsRecorded || _hudRoot == null) return;
            _sidePanelsRecorded = true;
            _sidePanels.Clear();
            _sidePanelActive.Clear();
            string[] names = { "LeftPanel", "RightPanel", "DetailPanel" };
            for (int i = 0; i < names.Length; i++)
            {
                var t = _hudRoot.Find(names[i]);
                if (t == null) continue;
                _sidePanels.Add(t.gameObject);
                _sidePanelActive.Add(t.gameObject.activeSelf);
            }
        }

        private void HideSidePanels()
        {
            for (int i = 0; i < _sidePanels.Count; i++)
            {
                var go = _sidePanels[i];
                if (go != null && go.activeSelf) go.SetActive(false);
            }
        }

        private void RestoreSidePanels()
        {
            for (int i = 0; i < _sidePanels.Count; i++)
            {
                var go = _sidePanels[i];
                if (go == null) continue;
                if (go.activeSelf != _sidePanelActive[i]) go.SetActive(_sidePanelActive[i]);
            }
        }

        /// <summary>与进入前记录不符的侧面板数量（供数值校验）。</summary>
        public int SidePanelMismatch()
        {
            int n = 0;
            for (int i = 0; i < _sidePanels.Count; i++)
            {
                if (_sidePanels[i] == null) continue;
                if (_sidePanels[i].activeSelf != _sidePanelActive[i]) n++;
            }
            return n;
        }

        public int SidePanelCount { get { return _sidePanels.Count; } }

        public int SidePanelsVisible()
        {
            int n = 0;
            for (int i = 0; i < _sidePanels.Count; i++)
                if (_sidePanels[i] != null && _sidePanels[i].activeSelf) n++;
            return n;
        }

        public GameObject InfoLayer { get { return _intermodalLayer; } }

        public bool InfoLayerVisible { get { return _intermodalLayer != null && _intermodalLayer.activeSelf; } }

        private void SetInfoLayerVisible(bool on)
        {
            if (_intermodalLayer == null) return;
            if (_intermodalLayer.activeSelf != on) _intermodalLayer.SetActive(on);
        }

        /// <summary>进入 F5：显示投影与总图信息层、隐藏三个侧面板和城市楼块、强制收拢。</summary>
        private void EnterIntermodal()
        {
            RecordSidePanels();
            SetIntermodalVisible(true);
            SetInfoLayerVisible(true);
            HideSidePanels();
            HideCityBlocks();
            _app.Floors.SetExplode(0f);
            _explodeSlider.SetValueWithoutNotify(0f);
            IntermodalMode = true;
            if (_app.TransferFlows != null) _app.TransferFlows.SetIntermodal(true);
            _app.Rig.SetHome(new Vector3(0f, 0f, 30f), IntermodalDistance, 78f, 0f);
        }

        /// <summary>离开 F5：关闭投影与信息层，按记录恢复城市楼块与三个侧面板。</summary>
        private void ExitIntermodal()
        {
            SetIntermodalVisible(false);
            SetInfoLayerVisible(false);
            RestoreCityBlocks();
            RestoreSidePanels();
            if (_app.TransferFlows != null) _app.TransferFlows.SetIntermodal(false);
            IntermodalMode = false;
        }

        private void FocusAlarm(int index)
        {
            if (_snap == null || index >= _snap.alarms.Count) return;
            var alarm = _snap.alarms[index];
            Vector3 pos;
            int level;
            if (!HubLayout.TryGetPosition(alarm.deviceId, alarm.zoneId, out pos, out level)) return;
            if (level >= 2 && _app.Floors.TargetExplode < 0.5f)
            {
                _app.Floors.SetExplode(1f);
                _explodeSlider.SetValueWithoutNotify(1f);
            }
            pos.y += HubLayout.FloorExplodeOffset(level) * _app.Floors.TargetExplode;
            _app.Rig.FocusOn(pos + Vector3.up * 3f, 170f);
            _detailText.text = string.Format("<color=#4DD8FF>告警定位</color>\n时间：{0}\n级别：{1}\n类型：{2}\n内容：{3}",
                alarm.time, LevelName(alarm.level), alarm.title, alarm.detail);
        }

        private void OnSelected(Selectable sel)
        {
            _selected = sel;
            RefreshDetail();
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            _snap = snap;
            var k = snap.kpi;
            _clockText.text = k.simTime;
            _kpiValues[0].text = k.inStationPassengers.ToString("N0");
            _kpiValues[1].text = string.Format("到 {0} / 发 {1}", k.todayArrivals, k.todayDepartures);
            _kpiValues[2].text = k.punctuality.ToString("P1");
            _kpiValues[2].color = k.punctuality > 0.9f ? Palette.Green : Palette.Yellow;
            _kpiValues[3].text = k.trafficIndex.ToString("F1");
            _kpiValues[3].color = Palette.Density(k.trafficIndex / 10f);
            _kpiValues[4].text = k.deviceOnlineRate.ToString("P1");
            _kpiValues[5].text = k.activeAlarms.ToString();
            _kpiValues[5].color = k.activeAlarms > 8 ? Palette.Red : Palette.TextMain;

            var zones = new List<ZoneFlow>(snap.zones);
            zones.Sort(delegate(ZoneFlow a, ZoneFlow b) { return b.currentCount.CompareTo(a.currentCount); });
            for (int i = 0; i < 5; i++)
            {
                if (i >= zones.Count) break;
                var z = zones[i];
                _rowNames[i].text = z.name;
                _rowValues[i].text = z.currentCount.ToString("N0");
                _rowBars[i].sizeDelta = new Vector2(Mathf.Clamp01(z.density) * 216f, 4f);
                var fill = _rowBars[i].GetComponent<Image>();
                fill.color = Palette.Density(z.density);
            }

            for (int i = 0; i < _alarmButtons.Length; i++)
            {
                bool has = i < snap.alarms.Count;
                _alarmButtons[i].gameObject.SetActive(has);
                if (!has) continue;
                var a = snap.alarms[i];
                _alarmTexts[i].text = string.Format("{0}  [{1}] {2}\n{3}", a.time, LevelName(a.level), a.title, a.detail);
                _alarmTexts[i].color = a.level == 2 ? Palette.Red : a.level == 1 ? Palette.Yellow : Palette.TextDim;
            }

            _sourceText.text = _sim.Source.SourceName + (_sim.Mode == SimulationRunner.SourceMode.Mock ? " · 仿真运行" : " · 实时接入");
            if (!string.IsNullOrEmpty(_sim.Source.LastError))
            {
                _sourceText.text = "数据源错误：" + _sim.Source.LastError;
                _sourceText.color = Palette.Red;
            }
            else _sourceText.color = Palette.TextDim;

            if (_chart != null)
            {
                if (_history.Count == 0)
                {
                    _history.Add(k.inStationPassengers * 0.985f);
                    _history.Add(k.inStationPassengers * 0.994f);
                }
                if (_history.Count < 8)
                {
                    _history.Add(k.inStationPassengers);
                    _chart.SetValues(_history);
                    UpdateChartScaleText();
                }
            }

            RefreshDetail();
        }

        private void RefreshDetail()
        {
            if (_snap == null || _selected == null)
            {
                if (_selected == null)
                    _detailText.text = "点击站台、列车、安检设备或检票口查看详情。\n\n提示：\n· 底部可切换视角与图层\n· 拖动“分层展开”查看五层结构\n· 点击顶栏“AI智能导航员”可智能规划多方案路线";
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("<color=#4DD8FF>" + _selected.DisplayName + "</color>");
            switch (_selected.Kind)
            {
                case SelectableKind.Train:
                    for (int i = 0; i < _snap.trains.Count; i++)
                    {
                        var t = _snap.trains[i];
                        if (t.trainNo != _selected.Id) continue;
                        sb.AppendLine(string.Format("运行区间：{0} → {1}", t.origin, t.destination));
                        sb.AppendLine(string.Format("到发时刻：{0} / {1}", t.arriveTime, t.departTime));
                        sb.AppendLine(string.Format("站台股道：{0} 站台 {1} 道", t.platform, t.track));
                        sb.AppendLine(string.Format("运行状态：{0}", TrainStatusName(t.status)));
                        sb.AppendLine(string.Format("晚点时间：{0} 分钟", t.delayMinutes));
                        sb.AppendLine(string.Format("下车/上车：{0} / {1} 人", t.passengerCount, t.boardingCount));
                        break;
                    }
                    break;
                case SelectableKind.Platform:
                    int platform;
                    int.TryParse(_selected.Id, out platform);
                    sb.AppendLine("停靠列车：");
                    int shown = 0;
                    for (int i = 0; i < _snap.trains.Count && shown < 5; i++)
                    {
                        var t = _snap.trains[i];
                        if (t.platform != platform) continue;
                        sb.AppendLine(string.Format("  {0}  {1}→{2}  {3}", t.trainNo, t.origin, t.destination, TrainStatusName(t.status)));
                        shown++;
                    }
                    if (shown == 0) sb.AppendLine("  当前站台无列车");
                    break;
                case SelectableKind.Device:
                    bool foundDev = false;
                    for (int i = 0; i < _snap.devices.Count; i++)
                    {
                        var d = _snap.devices[i];
                        if (d.deviceId != _selected.Id) continue;
                        foundDev = true;
                        sb.AppendLine("设备编号：" + d.deviceId);
                        sb.AppendLine("设备类型：" + d.kind);
                        sb.AppendLine("运行状态：" + DeviceStatusName(d.status));
                        sb.AppendLine("健康度：" + d.health.ToString("P0"));
                        var zone = HubLayout.GetZone(d.zoneId);
                        if (zone != null) sb.AppendLine("所属区域：" + zone.Name);
                        sb.AppendLine("所在楼层：" + HubLayout.LevelNames[_selected.Level]);
                        break;
                    }
                    if (!foundDev) SecurityAreaBuilder.TryFormatDeviceDetail(_selected.Id, _selected.Level, sb);
                    break;
                case SelectableKind.Zone:
                    var fac = _app != null && _app.Guidance != null ? _app.Guidance.GetFacility(_selected.Id) : null;
                    string lookupZoneId = fac != null ? fac.zoneId : _selected.Id;
                    if (fac != null)
                    {
                        sb.AppendLine("设施类别：" + fac.category);
                        sb.AppendLine("所在楼层：" + HubLayout.LevelNames[Mathf.Clamp(fac.level, 0, HubLayout.LevelNames.Length - 1)]);
                        sb.AppendLine("位置说明：" + fac.locationDesc);
                        sb.AppendLine("服务功能：" + fac.serviceDesc);
                        sb.AppendLine("开放时段：" + fac.openHours);
                    }
                    for (int i = 0; i < _snap.zones.Count; i++)
                    {
                        var z = _snap.zones[i];
                        if (z.zoneId != lookupZoneId) continue;
                        sb.AppendLine(string.Format("所属区域：{0}（{1}）", z.name, z.zoneId));
                        sb.AppendLine(string.Format("实时客流：{0:N0} / {1:N0} 人（密度 {2:P0}）", z.currentCount, z.capacity, z.density));
                        break;
                    }
                    break;
            }
            _detailText.text = sb.ToString();
        }

        private void Update()
        {
            if (_sim == null) return;
            if (_distanceText != null && _app.Rig != null)
                _distanceText.text = "视距 " + _app.Rig.Distance.ToString("F1") + " m";
            var pauseText = _pauseButton.GetComponentInChildren<Text>();
            pauseText.text = _sim.Clock.Paused ? "继续" : "暂停";
            for (int i = 0; i < _speedButtons.Count; i++)
                UiKit.SetButtonActive(_speedButtons[i], Mathf.Abs(_sim.Clock.TimeScale - _speeds[i]) < 0.01f);

            _sampleTimer += Time.deltaTime;
            if (_sampleTimer >= 1f && _snap != null)
            {
                _sampleTimer = 0f;
                _history.Add(_snap.kpi.inStationPassengers);
                if (_history.Count > 120) _history.RemoveAt(0);
                _chart.SetValues(_history);
                UpdateChartScaleText();
            }
        }

        private void UpdateChartScaleText()
        {
            if (_chartScaleText != null && _chart != null)
                _chartScaleText.text = string.Format("范围 {0:N0}~{1:N0}", _chart.AxisMin, _chart.AxisMax);
        }

        private static string LevelName(int level)
        {
            return level == 2 ? "严重" : level == 1 ? "警告" : "提示";
        }

        private static string TrainStatusName(int status)
        {
            switch ((TrainStatus)status)
            {
                case TrainStatus.Approaching: return "进站中";
                case TrainStatus.Dwelling: return "停靠中";
                case TrainStatus.Departing: return "出站中";
                default: return "已离站";
            }
        }

        private static string DeviceStatusName(int status)
        {
            switch ((DeviceStatus)status)
            {
                case DeviceStatus.Fault: return "故障";
                case DeviceStatus.Maintenance: return "维保中";
                case DeviceStatus.Offline: return "离线";
                default: return "在线";
            }
        }
    }
}
