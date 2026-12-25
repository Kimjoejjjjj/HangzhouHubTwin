using System;
using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.UI;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;
using Selectable = HubTwin.View.Selectable;

namespace HubTwin.Guidance
{
    /// <summary>
    /// 公众出行导乘独立面板（深色科技风）：
    /// 仅负责接收用户操作与展示导乘状态，不直接包含寻路算法。
    /// 默认关闭，与 EvacuationPanel 互斥显示，不与 LeftPanel/RightPanel/DetailPanel 重叠。
    /// </summary>
    public class GuidancePanel : MonoBehaviour
    {
        public enum TabKind
        {
            Navigation = 0,
            Transfer = 1,
            InfoAndFacilities = 2,
            ArrivalSplit = 3
        }

        private GuidanceService _service;
        private GuidanceVisualizer _visualizer;
        private SimulationRunner _sim;
        private CameraRig _rig;
        private FloorController _floors;
        private PickingController _picking;
        private Button _entryButton;
        private Action _onOpenNotify;

        private GameObject _panelRoot;
        private Text _errorText;

        private readonly Button[] _tabButtons = new Button[3];
        private Button _splitDemoButton;
        private GameObject[] _tabRoots = new GameObject[4];

        // Tab 0: Navigation
        private int _startIndex;
        private int _endIndex;
        private bool _accessibleOnly;
        private Text _startLabel;
        private Text _endLabel;
        private Button _modeShortestBtn;
        private Button _modeAccessibleBtn;
        private Text _routeSummaryText;
        private Text _routeStepsText;

        // Tab 1: Transfer
        private readonly List<Button> _transferButtons = new List<Button>();
        private Text _transferDetailText;

        // Tab 2: Info & Facilities
        private Text _trainInfoText;
        private int _facilityPage;
        private const int FacilitiesPerPage = 5;
        private readonly List<Button> _facilityButtons = new List<Button>();
        private readonly List<Text> _facilityBtnLabels = new List<Text>();
        private Text _facilityPageText;
        private Text _facilityDetailText;

        // Tab 3: Arrival Split Demo
        private Text _splitDetailText;

        public TabKind CurrentTab { get; private set; } = TabKind.Navigation;
        public bool IsOpen { get { return _panelRoot != null && _panelRoot.activeSelf; } }
        public Button QuizButton { get; private set; }

        public void Bind(RectTransform canvasRoot, GuidanceService service, GuidanceVisualizer visualizer,
            SimulationRunner sim, CameraRig rig, FloorController floors, PickingController picking,
            Button entryButton, Action onOpenNotify = null)
        {
            _service = service;
            _visualizer = visualizer;
            _sim = sim;
            _rig = rig;
            _floors = floors;
            _picking = picking;
            _entryButton = entryButton;
            _onOpenNotify = onOpenNotify;

            InitDefaultNodeIndices();
            BuildUi(canvasRoot);

            if (_service != null) _service.StateChanged += OnServiceChanged;
            if (_sim != null) _sim.SnapshotUpdated += OnSnapshotUpdated;

            SetTab(TabKind.Navigation);
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= OnServiceChanged;
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshotUpdated;
        }

        private void InitDefaultNodeIndices()
        {
            _startIndex = 0;
            _endIndex = 1;
            if (_service == null || _service.PrimaryNodes == null) return;
            for (int i = 0; i < _service.PrimaryNodes.Count; i++)
            {
                if (_service.PrimaryNodes[i].id == "Z_WAIT_A") _startIndex = i;
                if (_service.PrimaryNodes[i].id == "Z_METRO") _endIndex = i;
            }
        }

        public void ToggleOpen()
        {
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            if (open && _onOpenNotify != null)
                _onOpenNotify();

            if (_panelRoot != null && _panelRoot.activeSelf != open)
                _panelRoot.SetActive(open);

            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, open);

            if (_visualizer != null)
            {
                if (open)
                {
                    _visualizer.OverlayEnabled = true;
                }
                else
                {
                    if (_service != null) _service.ClearAllVisuals();
                    _visualizer.OverlayEnabled = false;
                }
            }

            if (open) RefreshAll();
        }

        public void SetTab(TabKind tab)
        {
            CurrentTab = tab;
            for (int i = 0; i < _tabRoots.Length; i++)
            {
                if (_tabRoots[i] != null)
                    _tabRoots[i].SetActive((int)tab == i);
            }
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] != null)
                    UiKit.SetButtonActive(_tabButtons[i], (int)tab == i);
            }
            if (_splitDemoButton != null)
                UiKit.SetButtonActive(_splitDemoButton, tab == TabKind.ArrivalSplit || (_service != null && _service.ArrivalSplitActive));

            if (tab == TabKind.InfoAndFacilities) RefreshTrains();
        }

        private void BuildUi(RectTransform canvasRoot)
        {
            const float width = 446f;
            const float height = 650f;

            var panel = UiKit.Panel(canvasRoot, "GuidancePanel", new Vector2(1f, 1f),
                new Vector2(-392f, -80f), new Vector2(width, height), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.55f));
            _panelRoot = panel.gameObject;

            UiKit.Label(rt, "GuidanceHeader", "出行导乘 / GUIDANCE", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(174f, 24f));

            QuizButton = UiKit.Button(rt, "GuidanceQuizBtn", "AI导航员", new Vector2(1f, 1f),
                new Vector2(-166f, -10f), new Vector2(92f, 26f), null, 12);

            _splitDemoButton = UiKit.Button(rt, "GuidanceSplitBtn", "到达分流演示", new Vector2(1f, 1f),
                new Vector2(-46f, -10f), new Vector2(114f, 26f), ToggleArrivalSplitDemo, 13);

            UiKit.Button(rt, "GuidanceClose", "×", new Vector2(1f, 1f), new Vector2(-12f, -10f),
                new Vector2(28f, 26f), delegate { SetOpen(false); }, 16);

            _errorText = UiKit.Label(rt, "GuidanceLoadError", "", 13, Palette.Red,
                new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(402f, 40f), TextAnchor.UpperLeft);
            _errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _errorText.gameObject.SetActive(false);

            string[] tabTitles = { "室内导航", "换乘引导", "信息与设施" };
            for (int i = 0; i < 3; i++)
            {
                TabKind kind = (TabKind)i;
                _tabButtons[i] = UiKit.Button(rt, "GuidanceTab" + i, tabTitles[i], new Vector2(0f, 1f),
                    new Vector2(14f + i * 136f, -46f), new Vector2(130f, 30f),
                    delegate { SetTab(kind); }, 14);
            }

            BuildNavTab(rt);
            BuildTransferTab(rt);
            BuildInfoTab(rt);
            BuildSplitTab(rt);

            string note = _service != null ? _service.DataSourceNote : "仿真演示数据 · 公开资料近似建模（适用期：2026）";
            UiKit.Label(rt, "GuidanceFooter", note, 12, Palette.TextDim,
                new Vector2(0f, 0f), new Vector2(14f, 10f), new Vector2(402f, 20f));
        }

        private void BuildNavTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "TabNavigation", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[0] = root.gameObject;

            UiKit.Label(root, "StartTitle", "起点：", 14, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(14f, -92f), new Vector2(56f, 24f));
            UiKit.Button(root, "StartPrev", "<", new Vector2(0f, 1f), new Vector2(72f, -90f),
                new Vector2(30f, 28f), delegate { CycleStart(-1); }, 14);
            _startLabel = UiKit.Label(root, "StartValue", "-", 14, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(108f, -92f), new Vector2(266f, 24f), TextAnchor.MiddleCenter);
            UiKit.Button(root, "StartNext", ">", new Vector2(0f, 1f), new Vector2(382f, -90f),
                new Vector2(30f, 28f), delegate { CycleStart(1); }, 14);

            UiKit.Label(root, "EndTitle", "终点：", 14, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(14f, -128f), new Vector2(56f, 24f));
            UiKit.Button(root, "EndPrev", "<", new Vector2(0f, 1f), new Vector2(72f, -126f),
                new Vector2(30f, 28f), delegate { CycleEnd(-1); }, 14);
            _endLabel = UiKit.Label(root, "EndValue", "-", 14, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(108f, -128f), new Vector2(266f, 24f), TextAnchor.MiddleCenter);
            UiKit.Button(root, "EndNext", ">", new Vector2(0f, 1f), new Vector2(382f, -126f),
                new Vector2(30f, 28f), delegate { CycleEnd(1); }, 14);

            _modeShortestBtn = UiKit.Button(root, "ModeShortest", "最短路径（含扶梯）", new Vector2(0f, 1f),
                new Vector2(14f, -166f), new Vector2(194f, 32f), delegate { SetAccessibleMode(false); }, 13);
            _modeAccessibleBtn = UiKit.Button(root, "ModeAccessible", "无障碍路径（垂梯）", new Vector2(0f, 1f),
                new Vector2(220f, -166f), new Vector2(194f, 32f), delegate { SetAccessibleMode(true); }, 13);

            UiKit.Button(root, "PlanRouteBtn", "规划并显示三维路径", new Vector2(0f, 1f),
                new Vector2(14f, -208f), new Vector2(260f, 34f), delegate { PlanCurrentRoute(); }, 14);
            UiKit.Button(root, "ClearRouteBtn", "清除路径", new Vector2(0f, 1f),
                new Vector2(286f, -208f), new Vector2(128f, 34f), delegate
                {
                    if (_service != null) _service.ClearAllVisuals();
                }, 14);

            var card = UiKit.Panel(root, "RouteResultCard", new Vector2(0f, 1f),
                new Vector2(14f, -252f), new Vector2(402f, 354f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            var crt = card.rectTransform;

            _routeSummaryText = UiKit.Label(crt, "RouteSummary", "请选择起终点后点击“规划并显示三维路径”。", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(378f, 52f), TextAnchor.UpperLeft);
            _routeSummaryText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _routeStepsText = UiKit.Label(crt, "RouteSteps", "", 13, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(12f, -72f), new Vector2(378f, 270f), TextAnchor.UpperLeft);
            _routeStepsText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildTransferTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "TabTransfer", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[1] = root.gameObject;

            int count = _service != null && _service.TransferGuides != null ? _service.TransferGuides.Count : 0;
            for (int i = 0; i < count; i++)
            {
                var g = _service.TransferGuides[i];
                string gId = g.id;
                var btn = UiKit.Button(root, "TransferCard" + i, g.title, new Vector2(0f, 1f),
                    new Vector2(14f, -92f - i * 42f), new Vector2(402f, 36f),
                    delegate { ActivateTransferGuide(gId); }, 14);
                _transferButtons.Add(btn);
            }

            float detailY = -92f - count * 42f - 8f;
            float detailH = Mathf.Max(180f, 600f + detailY - 40f);
            var card = UiKit.Panel(root, "TransferDetailCard", new Vector2(0f, 1f),
                new Vector2(14f, detailY), new Vector2(402f, detailH), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _transferDetailText = UiKit.Label(card.rectTransform, "TransferDetailText",
                "点击上方换乘方向查看分步指引，并自动同步三维路径与视角。", 13, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(378f, detailH - 24f), TextAnchor.UpperLeft);
            _transferDetailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildInfoTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "TabInfo", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[2] = root.gameObject;

            UiKit.Label(root, "TrainHeader", "实时列车到发动态（来自 HubSnapshot）", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -88f), new Vector2(300f, 22f));
            UiKit.Button(root, "RefreshTrains", "刷新", new Vector2(1f, 1f),
                new Vector2(-14f, -86f), new Vector2(64f, 24f), RefreshTrains, 12);

            var trainCard = UiKit.Panel(root, "TrainInfoCard", new Vector2(0f, 1f),
                new Vector2(14f, -114f), new Vector2(402f, 146f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _trainInfoText = UiKit.Label(trainCard.rectTransform, "TrainInfoText", "-", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -8f), new Vector2(382f, 130f), TextAnchor.UpperLeft);
            _trainInfoText.horizontalOverflow = HorizontalWrapMode.Wrap;

            UiKit.Label(root, "FacHeader", "枢纽服务设施查询（点击三维定位）", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -268f), new Vector2(260f, 22f));

            UiKit.Button(root, "FacPrev", "上一页", new Vector2(1f, 1f),
                new Vector2(-146f, -266f), new Vector2(58f, 24f), delegate { ChangeFacilityPage(-1); }, 12);
            _facilityPageText = UiKit.Label(root, "FacPage", "1/2", 12, Palette.TextDim,
                new Vector2(1f, 1f), new Vector2(-80f, -268f), new Vector2(40f, 22f), TextAnchor.MiddleCenter);
            UiKit.Button(root, "FacNext", "下一页", new Vector2(1f, 1f),
                new Vector2(-14f, -266f), new Vector2(58f, 24f), delegate { ChangeFacilityPage(1); }, 12);

            for (int i = 0; i < FacilitiesPerPage; i++)
            {
                int slot = i;
                var btn = UiKit.Button(root, "FacilityBtn" + i, "-", new Vector2(0f, 1f),
                    new Vector2(14f, -296f - i * 34f), new Vector2(402f, 30f),
                    delegate { OnFacilitySlotClicked(slot); }, 13);
                _facilityButtons.Add(btn);
                _facilityBtnLabels.Add(btn.GetComponentInChildren<Text>());
            }

            var facCard = UiKit.Panel(root, "FacilityDetailCard", new Vector2(0f, 1f),
                new Vector2(14f, -470f), new Vector2(402f, 136f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _facilityDetailText = UiKit.Label(facCard.rectTransform, "FacilityDetailText",
                "点击上方服务设施条目可高亮定位三维坐标并查看服务说明。", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -8f), new Vector2(382f, 120f), TextAnchor.UpperLeft);
            _facilityDetailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildSplitTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "TabSplitDemo", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[3] = root.gameObject;

            var card = UiKit.Panel(root, "SplitCard", new Vector2(0f, 1f),
                new Vector2(14f, -92f), new Vector2(402f, 460f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            var crt = card.rectTransform;

            UiKit.Label(crt, "SplitTitle", "典型铁路到达分流专题演示（演示示意数据）", 15, Palette.Yellow,
                new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(378f, 26f));

            _splitDetailText = UiKit.Label(crt, "SplitDetailText", "", 13, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(12f, -46f), new Vector2(378f, 350f), TextAnchor.UpperLeft);
            _splitDetailText.horizontalOverflow = HorizontalWrapMode.Wrap;

            UiKit.Button(crt, "ExitSplitBtn", "退出到达分流演示", new Vector2(0f, 0f),
                new Vector2(12f, 14f), new Vector2(378f, 34f), delegate
                {
                    if (_service != null) _service.SetArrivalSplitActive(false);
                    SetTab(TabKind.Navigation);
                }, 14);
        }

        public void SelectNodes(string startId, string endId)
        {
            if (_service == null || _service.PrimaryNodes == null) return;
            for (int i = 0; i < _service.PrimaryNodes.Count; i++)
            {
                if (_service.PrimaryNodes[i].id == startId) _startIndex = i;
                if (_service.PrimaryNodes[i].id == endId) _endIndex = i;
            }
            RefreshNavLabels();
        }

        public void SetAccessibleMode(bool accessible)
        {
            _accessibleOnly = accessible;
            RefreshNavLabels();
        }

        public GuidanceRouteResult PlanCurrentRoute()
        {
            if (_service == null || _service.PrimaryNodes == null || _service.PrimaryNodes.Count == 0)
                return null;
            string sId = _service.PrimaryNodes[_startIndex].id;
            string eId = _service.PrimaryNodes[_endIndex].id;
            var res = _service.PlanAndActivateRoute(sId, eId, _accessibleOnly);
            if (res != null && res.Success)
                EnsureRouteFloorsVisible(res);
            return res;
        }

        public void ActivateTransferGuide(string guideId)
        {
            if (_service == null) return;
            _service.SelectTransferGuide(guideId, true);
            SetTab(TabKind.Transfer);

            if (_service.ActiveRoute != null && _service.ActiveRoute.Success)
                EnsureRouteFloorsVisible(_service.ActiveRoute);

            var guide = _service.GetTransferGuide(guideId);
            if (guide != null && _rig != null)
            {
                var node = _service.GetNode(guide.focusZoneId);
                if (node != null)
                {
                    float off = _floors != null ? _floors.OffsetOf(node.level) : 0f;
                    _rig.FocusOn(node.Position + Vector3.up * (off + 4f), 260f);
                }
            }
        }

        public void FocusFacilityById(string facilityId)
        {
            if (_service == null) return;
            var f = _service.GetFacility(facilityId);
            if (f == null) return;

            _service.SelectFacility(f.id);
            if (_floors != null)
            {
                if (f.level >= 2 && _floors.TargetExplode < 0.5f)
                    _floors.SetExplode(1f);
                _floors.ToggleLevel(f.level, true);
            }
            if (_rig != null)
            {
                float off = _floors != null ? _floors.OffsetOf(f.level) : 0f;
                _rig.FocusOn(f.Position + Vector3.up * (off + 3f), 190f);
            }
            if (_picking != null && _visualizer != null)
            {
                var sels = _visualizer.GetComponentsInChildren<Selectable>(true);
                for (int i = 0; i < sels.Length; i++)
                {
                    if (sels[i].Id == f.id)
                    {
                        _picking.Select(sels[i]);
                        break;
                    }
                }
            }
        }

        public void ToggleArrivalSplitDemo()
        {
            if (_service == null) return;
            bool next = !_service.ArrivalSplitActive;
            _service.SetArrivalSplitActive(next);
            if (next)
            {
                if (_sim != null) _sim.TriggerArrivalPulse(650);
                SetTab(TabKind.ArrivalSplit);
                if (_floors != null)
                {
                    _floors.SetExplode(1f);
                    _floors.ToggleLevel(2, true);
                    _floors.ToggleLevel(3, true);
                }
                if (_rig != null)
                {
                    float off = HubLayout.FloorExplodeOffset(2);
                    _rig.SetHome(new Vector3(0f, HubLayout.ArrivalY + off, 170f), 420f, 52f, 15f);
                }
            }
            else
            {
                SetTab(TabKind.Navigation);
            }
        }

        private void EnsureRouteFloorsVisible(GuidanceRouteResult res)
        {
            if (_floors == null || res == null) return;
            bool hasUnderground = false;
            var levels = new HashSet<int>();
            for (int i = 0; i < res.Nodes.Count; i++)
            {
                int lv = res.Nodes[i].level;
                levels.Add(lv);
                if (lv >= 2) hasUnderground = true;
            }
            if (hasUnderground || levels.Count > 1)
                _floors.SetExplode(1f);
            foreach (int lv in levels)
                _floors.ToggleLevel(lv, true);
        }

        private void CycleStart(int delta)
        {
            if (_service == null || _service.PrimaryNodes == null || _service.PrimaryNodes.Count == 0) return;
            int n = _service.PrimaryNodes.Count;
            _startIndex = (_startIndex + delta + n) % n;
            RefreshNavLabels();
        }

        private void CycleEnd(int delta)
        {
            if (_service == null || _service.PrimaryNodes == null || _service.PrimaryNodes.Count == 0) return;
            int n = _service.PrimaryNodes.Count;
            _endIndex = (_endIndex + delta + n) % n;
            RefreshNavLabels();
        }

        private void ChangeFacilityPage(int delta)
        {
            if (_service == null || _service.Facilities == null) return;
            int pages = Mathf.Max(1, Mathf.CeilToInt((float)_service.Facilities.Count / FacilitiesPerPage));
            _facilityPage = (_facilityPage + delta + pages) % pages;
            RefreshFacilities();
        }

        private void OnFacilitySlotClicked(int slot)
        {
            if (_service == null || _service.Facilities == null) return;
            int idx = _facilityPage * FacilitiesPerPage + slot;
            if (idx < 0 || idx >= _service.Facilities.Count) return;
            FocusFacilityById(_service.Facilities[idx].id);
        }

        private void OnServiceChanged()
        {
            RefreshAll();
        }

        private void OnSnapshotUpdated(HubSnapshot snap)
        {
            if (IsOpen && CurrentTab == TabKind.InfoAndFacilities)
                RefreshTrains();
        }

        private void RefreshAll()
        {
            if (_panelRoot == null || _service == null) return;

            if (!_service.IsLoaded)
            {
                _errorText.gameObject.SetActive(true);
                _errorText.text = "导乘数据加载失败：" + (_service.LoadError ?? "未知错误");
                return;
            }
            _errorText.gameObject.SetActive(false);

            RefreshNavLabels();
            RefreshRouteResult();
            RefreshTransferTab();
            RefreshTrains();
            RefreshFacilities();
            RefreshSplitTab();
        }

        private void RefreshNavLabels()
        {
            if (_service == null || _service.PrimaryNodes == null || _service.PrimaryNodes.Count == 0) return;
            var s = _service.PrimaryNodes[_startIndex];
            var e = _service.PrimaryNodes[_endIndex];
            if (_startLabel != null)
                _startLabel.text = string.Format("{0} (L{1})", s.name, s.level);
            if (_endLabel != null)
                _endLabel.text = string.Format("{0} (L{1})", e.name, e.level);
            if (_modeShortestBtn != null)
                UiKit.SetButtonActive(_modeShortestBtn, !_accessibleOnly);
            if (_modeAccessibleBtn != null)
                UiKit.SetButtonActive(_modeAccessibleBtn, _accessibleOnly);
        }

        private void RefreshRouteResult()
        {
            if (_routeSummaryText == null || _routeStepsText == null || _service == null) return;
            var r = _service.ActiveRoute;
            if (r == null)
            {
                _routeSummaryText.color = Palette.Cyan;
                _routeSummaryText.text = "请选择起终点后点击“规划并显示三维路径”。";
                _routeStepsText.text = "";
                return;
            }

            if (!r.Success)
            {
                _routeSummaryText.color = Palette.Red;
                _routeSummaryText.text = "规划失败：" + r.ErrorMessage;
                _routeStepsText.text = "";
                return;
            }

            _routeSummaryText.color = r.AccessibleOnly ? Palette.Green : Palette.Cyan;
            string modeName = r.AccessibleOnly ? "无障碍路径（全程垂梯/平坡）" : "最短路径（含扶梯捷径）";
            _routeSummaryText.text = string.Format("{0}\n总距：{1:F1} m · 预计 {2} 分钟 · 途径 {3} 个节点",
                modeName, r.TotalDistanceMeters, r.EstimatedMinutes, r.Nodes.Count);

            var sb = new StringBuilder();
            for (int i = 0; i < r.StepTexts.Count; i++)
                sb.AppendLine(r.StepTexts[i]);
            _routeStepsText.text = sb.ToString();
        }

        private void RefreshTransferTab()
        {
            if (_service == null || _service.TransferGuides == null) return;
            for (int i = 0; i < _transferButtons.Count && i < _service.TransferGuides.Count; i++)
            {
                UiKit.SetButtonActive(_transferButtons[i], _service.TransferGuides[i].id == _service.SelectedTransferId);
            }

            var g = _service.GetTransferGuide(_service.SelectedTransferId);
            if (g == null && _service.TransferGuides.Count > 0)
                g = _service.TransferGuides[0];

            if (g != null && _transferDetailText != null)
            {
                var sb = new StringBuilder();
                sb.AppendLine("<color=#4DD8FF>" + g.title + "</color>");
                sb.AppendLine(g.summary);
                sb.AppendLine();
                for (int i = 0; i < g.steps.Count; i++)
                    sb.AppendLine(g.steps[i]);
                _transferDetailText.text = sb.ToString();
            }
        }

        private void RefreshTrains()
        {
            if (_trainInfoText == null || _service == null) return;
            var trains = _service.QueryTrains(5);
            if (trains.Count == 0)
            {
                _trainInfoText.text = "当前快照暂无列车动态数据。";
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < trains.Count; i++)
            {
                var t = trains[i];
                string status = t.status == (int)TrainStatus.Approaching ? "进站"
                    : (t.status == (int)TrainStatus.Dwelling ? "停靠"
                    : (t.status == (int)TrainStatus.Departing ? "出站" : "离站"));
                string delay = t.delayMinutes > 0 ? string.Format("晚{0}分", t.delayMinutes) : "正点";
                sb.AppendLine(string.Format("{0}  {1}→{2}  {3}台{4}道  {5}/{6}  [{7}·{8}]",
                    t.trainNo, t.origin, t.destination, t.platform, t.track,
                    t.arriveTime, t.departTime, status, delay));
            }
            _trainInfoText.text = sb.ToString();
        }

        private void RefreshFacilities()
        {
            if (_service == null || _service.Facilities == null) return;
            int total = _service.Facilities.Count;
            int pages = Mathf.Max(1, Mathf.CeilToInt((float)total / FacilitiesPerPage));
            _facilityPage = Mathf.Clamp(_facilityPage, 0, pages - 1);
            if (_facilityPageText != null)
                _facilityPageText.text = string.Format("{0}/{1}", _facilityPage + 1, pages);

            for (int i = 0; i < FacilitiesPerPage; i++)
            {
                int idx = _facilityPage * FacilitiesPerPage + i;
                bool valid = idx < total;
                _facilityButtons[i].gameObject.SetActive(valid);
                if (!valid) continue;
                var f = _service.Facilities[idx];
                _facilityBtnLabels[i].text = string.Format("[L{0}] {1} ({2})", f.level, f.name, f.category);
                UiKit.SetButtonActive(_facilityButtons[i], f.id == _service.SelectedFacilityId);
            }

            var sel = _service.GetFacility(_service.SelectedFacilityId);
            if (sel != null && _facilityDetailText != null)
            {
                _facilityDetailText.text = string.Format(
                    "<color=#4DD8FF>{0}</color>（{1}）\n楼层：{2}\n位置：{3}\n功能：{4}\n开放时间：{5}",
                    sel.name, sel.category, HubLayout.LevelNames[sel.level],
                    sel.locationDesc, sel.serviceDesc, sel.openHours);
            }
        }

        private void RefreshSplitTab()
        {
            if (_splitDetailText == null || _service == null || _service.ArrivalSplits == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("铁路列车到达后，旅客经站台下行至 L2 出站到达大厅（Z_ARRIVE）聚集，随后按以下示意流向分流：");
            sb.AppendLine();
            for (int i = 0; i < _service.ArrivalSplits.Count; i++)
            {
                var b = _service.ArrivalSplits[i];
                sb.AppendLine(string.Format("· {0}：{1}%  —  {2}", b.label, b.ratioPercent, b.note));
            }
            sb.AppendLine();
            sb.AppendLine("注：以上分流比例为演示示意数据，用于展示枢纽立体换乘集散结构，不改写运行总览中的实时仿真统计。");
            _splitDetailText.text = sb.ToString();
        }
    }
}
