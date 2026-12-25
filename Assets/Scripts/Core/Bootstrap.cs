using HubTwin.Core;
using HubTwin.Evacuation;
using HubTwin.Guidance;
using HubTwin.Learning;
using HubTwin.Navigator;
using HubTwin.UI;
using HubTwin.View;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HubTwin.Core
{
    /// <summary>
    /// 系统总装：负责把静态场景、仿真调度、各类可视化与 HUD 连接起来。
    /// 场景中只需要一个挂载本组件的空物体（可用菜单 HubTwin/生成演示场景 自动创建）。
    /// </summary>
    public class Bootstrap : MonoBehaviour
    {
        public SimulationRunner Sim { get; private set; }
        public FloorController Floors { get; private set; }
        public CameraRig Rig { get; private set; }
        public TrainVisualizer Trains { get; private set; }
        public CrowdVisualizer Crowd { get; private set; }
        public HeatmapVisualizer Heatmap { get; private set; }
        public TrafficVisualizer Traffic { get; private set; }
        public DeviceVisualizer Devices { get; private set; }
        public PickingController Picking { get; private set; }
        public HudController Hud { get; private set; }

        /// <summary>阶段 III · J1 静态联运总图投影层（仅 F5 显示，由 HudController 控制显隐）。</summary>
        public Transform Intermodal { get; private set; }

        /// <summary>阶段 III · J2 地下地铁实体（四线九站、两组枢纽站、一条实体换乘通道）。</summary>
        public MetroNetworkBuilder.BuildResult Metro { get; private set; }

        /// <summary>阶段 III · J2 八列常驻地铁列车（每线 2 列、双向各 1 列）。</summary>
        public MetroTrainVisualizer MetroTrains { get; private set; }

        /// <summary>阶段 III · J3 站外铁路走廊：30 条股道两端各 370 m 实体延伸（共 60 段），合并为 2 个 Mesh。</summary>
        public RailCorridorBuilder.BuildResult Rail { get; private set; }

        /// <summary>阶段 III · J4 快速路实体与进出站接驳（三条高架 + 四角节点 + 德胜过渡 + C1/C2 路径）。</summary>
        public RoadAccessBuilder.BuildResult Access { get; private set; }

        /// <summary>阶段 III · J4 新增快速路与 C1/C2 的示意车流（独立于原有 6 条道路车流）。</summary>
        public AccessTrafficVisualizer AccessTraffic { get; private set; }

        /// <summary>阶段 III · J5 三类换乘关系流线（三维 + F5 投影同源）。</summary>
        public TransferFlowVisualizer TransferFlows { get; private set; }

        /// <summary>阶段 IV-A · 应急疏散最小闭环服务、三维叠层与面板。</summary>
        public EvacuationService Evacuation { get; private set; }
        public EvacuationVisualizer EvacuationVis { get; private set; }
        public EvacuationPanel EvacuationUi { get; private set; }

        /// <summary>阶段 IV-B · 公众出行导乘服务、三维叠层与面板。</summary>
        public GuidanceService Guidance { get; private set; }
        public GuidanceVisualizer GuidanceVis { get; private set; }
        public GuidancePanel GuidanceUi { get; private set; }

        /// <summary>阶段 IV-C · AI 答题互动与培训档案服务及面板。</summary>
        public LearningService Learning { get; private set; }
        public LearningPanel LearningUi { get; private set; }

        /// <summary>阶段 V · 纵向剖切、分区灯光与 2K 程序化导视。</summary>
        public SectionCutController SectionCut { get; private set; }
        public StationLightingController Lighting { get; private set; }
        public HubSignageBuilder Signage { get; private set; }
        public RuntimePerfOptimizer PerfOptimizer { get; private set; }

        /// <summary>阶段 VII · 导师意见专项升级（AI智能导航员、实时列车大屏、大巴/地库、实时人流看板）。</summary>
        public PlazaTransportBuilder PlazaTransport { get; private set; }
        public ZoneFlowBadgeVisualizer FlowBadges { get; private set; }
        public ConcourseTrainBoard3D ConcourseBoard3D { get; private set; }
        public NavigatorService Navigator { get; private set; }
        public NavigatorPanel NavigatorUi { get; private set; }
        public TrainBoardPanel TrainBoardUi { get; private set; }

        private void Awake()
        {
            Application.targetFrameRate = 60;

            Floors = StationBuilder.BuildStaticScene();
            WorldText.RebindAllInScene(Floors != null ? Floors.transform : null);
            SecurityAreaBuilder.AttachRuntimePickables(Floors != null ? Floors.transform : null);

            // 静态联运总图：只在 Play 时生成，默认隐藏，不写入场景、不保存 Main.unity。
            Intermodal = IntermodalNetworkBuilder.Build(Floors.transform);

            // 阶段 III · J3：站外铁路走廊实体（60 段延伸，合并 2 个 Mesh），挂在既有 Level0 站台层根下，
            // 不改动 Main.unity 中的 Ballast/RailL/RailR 原始对象。
            Rail = RailCorridorBuilder.Build(Floors);

            // 阶段 III · J4：先把 J3 遗留的 4 栋占压走廊的城市楼块成对平移到 |X|=880，
            // 再补三条快速路实体（桥面顶 Y=11.80）、四角节点、德胜两侧过渡段与 C1/C2 接驳路径。
            Access = RoadAccessBuilder.Build(Floors);

            var cam = Camera.main;
            if (cam == null)
            {
                StationBuilder.SetupEnvironment();
                cam = Camera.main;
            }
            Rig = cam.GetComponent<CameraRig>();
            if (Rig == null) Rig = cam.gameObject.AddComponent<CameraRig>();
            Rig.BindFloors(Floors);

            Sim = gameObject.AddComponent<SimulationRunner>();
            EnsureEventSystem();

            Trains = gameObject.AddComponent<TrainVisualizer>();
            Trains.Bind(Sim, Floors);
            Crowd = gameObject.AddComponent<CrowdVisualizer>();
            Crowd.Bind(Sim, Floors);
            Heatmap = gameObject.AddComponent<HeatmapVisualizer>();
            Heatmap.Bind(Sim, Floors);
            Traffic = gameObject.AddComponent<TrafficVisualizer>();
            Traffic.Bind(Sim, Floors);

            // 阶段 III · J4：新增快速路与 C1/C2 的示意车流，独立组件，不订阅 snap.roads。
            AccessTraffic = gameObject.AddComponent<AccessTrafficVisualizer>();
            AccessTraffic.Bind(Sim, Access);
            Devices = gameObject.AddComponent<DeviceVisualizer>();
            Devices.Bind(Sim, Floors);

            // 阶段 III · J2：地下地铁实体与八列常驻列车。只在 Play 时生成；
            // 旧地铁占位（MetroConcourse/MetroPlatform/MetroTrack 等）在此逐个隐藏，不删除场景对象。
            Metro = MetroNetworkBuilder.Build(Floors);
            MetroTrains = gameObject.AddComponent<MetroTrainVisualizer>();
            MetroTrains.Bind(Sim, Metro);

            // 阶段 III · J5：三类换乘关系流线。只在 Play 时生成，默认隐藏（explode=0 且非 F5）。
            TransferFlows = gameObject.AddComponent<TransferFlowVisualizer>();
            TransferFlows.Bind(Sim, Floors);

            Picking = gameObject.AddComponent<PickingController>();
            Picking.Bind(cam);

            Hud = gameObject.AddComponent<HudController>();
            Hud.Bind(this);
            TransferFlows.AttachLegend(Hud.InfoLayer == null ? null : Hud.InfoLayer.GetComponent<RectTransform>());

            // 阶段 IV-A：应急疏散最小闭环（独立演示状态，默认隐藏三维图层与面板）
            Evacuation = new EvacuationService();
            Evacuation.Initialize(Sim);
            EvacuationVis = gameObject.AddComponent<EvacuationVisualizer>();
            EvacuationVis.Bind(Evacuation, Sim, Floors);
            EvacuationUi = gameObject.AddComponent<EvacuationPanel>();
            EvacuationUi.Bind(Hud.CanvasRoot, Evacuation, EvacuationVis, Rig, Floors, Hud.EvacuationButton);

            // 阶段 IV-B：公众出行导乘（独立面板与三维叠层，默认隐藏）
            Guidance = new GuidanceService();
            Guidance.Initialize(Sim);
            GuidanceVis = gameObject.AddComponent<GuidanceVisualizer>();
            GuidanceVis.Bind(Guidance, Floors);
            GuidanceUi = gameObject.AddComponent<GuidancePanel>();
            GuidanceUi.Bind(Hud.CanvasRoot, Guidance, GuidanceVis, Sim, Rig, Floors, Picking,
                Hud.NavGuidanceButton, delegate
                {
                    if (EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
                    if (Hud != null) Hud.SetActiveModule(2);
                });

            // 阶段 VII：AI 智能导航员、实时列车播报大屏（HUD + 3D）、大巴站与地下车库、实时人流看板
            PlazaTransport = gameObject.AddComponent<PlazaTransportBuilder>();
            PlazaTransport.Bind(Floors);

            FlowBadges = gameObject.AddComponent<ZoneFlowBadgeVisualizer>();
            FlowBadges.Bind(Sim, Floors, Hud);

            ConcourseBoard3D = gameObject.AddComponent<ConcourseTrainBoard3D>();
            ConcourseBoard3D.Bind(Sim, Floors);

            Navigator = new NavigatorService();
            Navigator.Initialize(Sim, Guidance);
            NavigatorUi = gameObject.AddComponent<NavigatorPanel>();
            NavigatorUi.Bind(Hud.CanvasRoot, Navigator, GuidanceVis, Rig, Floors, Hud.NavNavigatorButton,
                delegate
                {
                    if (EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
                    if (GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
                    if (TrainBoardUi != null && TrainBoardUi.IsOpen) TrainBoardUi.SetOpen(false);
                    if (Hud != null) Hud.SetActiveModule(3);
                });

            TrainBoardUi = gameObject.AddComponent<TrainBoardPanel>();
            TrainBoardUi.Bind(Hud.CanvasRoot, Sim, Rig, Floors, Hud.NavTrainBoardButton,
                delegate
                {
                    if (EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
                    if (GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
                    if (NavigatorUi != null && NavigatorUi.IsOpen) NavigatorUi.SetOpen(false);
                    if (Hud != null) Hud.SetActiveModule(4);
                },
                delegate(string query, string startId, string endId)
                {
                    if (NavigatorUi != null) NavigatorUi.OpenWithQuery(query, startId, endId);
                });

            // 阶段 V：纵向剖切、分区色温灯光与 2048×2048 程序化导视
            SectionCut = gameObject.AddComponent<SectionCutController>();
            SectionCut.Bind(Floors);
            Lighting = gameObject.AddComponent<StationLightingController>();
            Lighting.Bind(Floors);
            Signage = gameObject.AddComponent<HubSignageBuilder>();
            Signage.Bind(Floors);

            if (Hud.NavEvacuationButton != null)
                Hud.NavEvacuationButton.onClick.AddListener(ToggleEvacuationModule);
            if (Hud.NavGuidanceButton != null)
                Hud.NavGuidanceButton.onClick.AddListener(ToggleGuidanceModule);
            if (Hud.NavOverviewButton != null)
                Hud.NavOverviewButton.onClick.AddListener(SwitchToOverviewModule);
            if (Hud.NavNavigatorButton != null)
                Hud.NavNavigatorButton.onClick.AddListener(ToggleNavigatorModule);
            if (Hud.NavTrainBoardButton != null)
                Hud.NavTrainBoardButton.onClick.AddListener(ToggleTrainBoardModule);

            // 阶段 V+：轻量化静态合批与远景微件 LOD
            PerfOptimizer = gameObject.AddComponent<RuntimePerfOptimizer>();
            PerfOptimizer.Initialize(Floors, Rig, Hud,
                Metro != null ? Metro.Root : null,
                Rail != null ? Rail.Root : null,
                Access != null ? Access.Root : null);
        }

        public void SwitchToOverviewModule()
        {
            if (EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
            if (GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
            if (NavigatorUi != null && NavigatorUi.IsOpen) NavigatorUi.SetOpen(false);
            if (TrainBoardUi != null && TrainBoardUi.IsOpen) TrainBoardUi.SetOpen(false);
            if (Hud != null) Hud.SetActiveModule(0);
        }

        public void ToggleNavigatorModule()
        {
            bool next = NavigatorUi != null && !NavigatorUi.IsOpen;
            if (next && EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
            if (next && GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
            if (next && TrainBoardUi != null && TrainBoardUi.IsOpen) TrainBoardUi.SetOpen(false);
            if (NavigatorUi != null) NavigatorUi.SetOpen(next);
            if (Hud != null) Hud.SetActiveModule(next ? 3 : 0);
        }

        public void ToggleTrainBoardModule()
        {
            bool next = TrainBoardUi != null && !TrainBoardUi.IsOpen;
            if (next && EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
            if (next && GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
            if (next && NavigatorUi != null && NavigatorUi.IsOpen) NavigatorUi.SetOpen(false);
            if (TrainBoardUi != null) TrainBoardUi.SetOpen(next);
            if (Hud != null) Hud.SetActiveModule(next ? 4 : 0);
        }

        public void ToggleEvacuationModule()
        {
            bool next = EvacuationUi != null && !EvacuationUi.IsOpen;
            if (next && GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
            if (next && LearningUi != null && LearningUi.IsOpen) LearningUi.SetOpen(false);
            if (EvacuationUi != null) EvacuationUi.SetOpen(next);
            if (next && Learning != null) Learning.RecordModuleVisit("应急疏散");
            if (Hud != null) Hud.SetActiveModule(next ? 1 : 0);
        }

        public void ToggleGuidanceModule()
        {
            bool next = GuidanceUi != null && !GuidanceUi.IsOpen;
            if (next && EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
            if (next && LearningUi != null && LearningUi.IsOpen) LearningUi.SetOpen(false);
            if (GuidanceUi != null) GuidanceUi.SetOpen(next);
            if (next && Learning != null) Learning.RecordModuleVisit("出行导乘");
            if (Hud != null) Hud.SetActiveModule(next ? 2 : 0);
        }

        public void OpenContextualQuiz(string domainFilter, int hostModuleIndex = 0)
        {
            if (EvacuationUi != null && EvacuationUi.IsOpen) EvacuationUi.SetOpen(false);
            if (GuidanceUi != null && GuidanceUi.IsOpen) GuidanceUi.SetOpen(false);
            if (LearningUi != null) LearningUi.OpenContextualQuiz(domainFilter);
            if (Hud != null) Hud.SetActiveModule(hostModuleIndex);
        }

        public void ToggleArchivePanel()
        {
            if (LearningUi != null) LearningUi.OpenArchiveTab();
            if (Hud != null) Hud.SetActiveModule(0);
        }

        public void ToggleLearningModule()
        {
            ToggleArchivePanel();
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }
    }
}
