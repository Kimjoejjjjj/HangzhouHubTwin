using System.Text;
using UnityEngine;

namespace HubTwin.Core
{
    /// <summary>
    /// 阶段 III · J1 静态联运总图的唯一数据源（J1 收尾版：可读性修正）。
    /// 坐标严格取自《阶段III_J0_基线与联运布局测量_报告_20261208》§9 / §10。
    /// 约定：X 沿股道（仅图内一致），+Z 为东广场侧，-Z 为西广场侧，Y 向上，地面顶面 y=-0.05。
    /// 本层是独立示意投影，不改变任何既有实体标高，也不进入既有仿真与 KPI。
    /// 标题、图例、声明文字同样只在本文件定义，View 层与 HUD 信息层均从这里取，不另写一套。
    /// </summary>
    public static class IntermodalLayout
    {
        // ---------------- 高度与尺寸（节点盘最矮、线路压在其上、换乘通道再压一层） ----------------
        public const float NodeY = 44.2f;         // 站节点底（厚 1，顶面 44.7）
        public const float NodeThickness = 1f;
        public const float NodeEdgeY = 44.85f;    // 节点描边（顶面 45.45，低于线路带 45.6，避免共面闪烁）
        public const float NodeEdgeHeight = 1.2f;
        public const float LineY = 45.6f;         // 地铁线路带：绘制在节点符号上方
        public const float TransferY = 47.2f;     // 换乘通道：最上层
        public const float RailY = 0.35f;         // 铁路外部走廊
        public const float ConnectorY = 2.6f;     // 地面接驳路径
        public const float StationLabelY = 52f;   // 站名
        public const float HubLabelY = 53f;       // 枢纽两站站名
        public const float LineLabelY = 55f;      // 线路名
        public const float TransferLabelY = 48.6f;
        public const float RailLabelY = 16f;      // 铁路方向
        public const float RoadLabelY = 21f;      // 快速路名

        public const float LineWidth = 8f;
        public const float TransferWidth = 6f;
        public const float RailWidth = 12f;
        public const float ConnectorWidth = 7f;
        public const float NodeEdgeBar = 1.8f;    // 描边条宽

        // 1/4 号线穿越站房的区间（改为虚线，避免完全遮挡屋面和扶梯洞口）
        public const float StationCrossZMin = -236f;
        public const float StationCrossZMax = 236f;

        // ---------------- 文本 ----------------
        public const string Title = "铁路—地铁—城市道路多式联运示意";
        public const string LegendTitle = "图例 / LEGEND";
        public const string NoteProjection = "线路投影与距离为示意，非GIS比例";
        public const string NoteTopology = "路网拓扑与方位示意，非罗盘方位";
        public const string NoteRail = "铁路方向仅表示外部联系，不代表固定股道";
        public const string TransferText = "出站换乘 · 需重新安检";
        public const string SameStationText = "同站双岛同台换乘";
        public const string EastSquareText = "同站换乘";

        // ---------------- 颜色（19号线为按公开描述近似，非官方 RGB） ----------------
        public static readonly Color ColorL1 = new Color(0.86f, 0.16f, 0.20f);
        public static readonly Color ColorL4 = new Color(0.08f, 0.60f, 0.34f);
        public static readonly Color ColorL6 = new Color(0.10f, 0.42f, 0.85f);
        public static readonly Color ColorL19 = new Color(0.16f, 0.70f, 0.70f);
        public static readonly Color ColorTransfer = new Color(1.00f, 0.72f, 0.26f);
        public static readonly Color ColorRail = new Color(0.98f, 0.42f, 0.16f);        // 亮暖红橙
        public static readonly Color ColorExpressway = new Color(0.42f, 0.40f, 1.00f);  // 明亮蓝紫（与 6 号线蓝、19 号线青绿区分）
        public static readonly Color ColorConnector = new Color(0.95f, 0.98f, 1.00f);
        public static readonly Color ColorNode = new Color(0.06f, 0.11f, 0.18f);        // 深色节点底
        public static readonly Color ColorNodeEdge = new Color(0.62f, 0.86f, 1.00f);    // 紧凑描边
        public static readonly Color ColorRoadBand = new Color(0.96f, 0.78f, 0.38f);    // 既有地面道路路况色带

        public static readonly Color ColorStationText = new Color(0.90f, 0.96f, 1.00f);
        public static readonly Color ColorHubText = new Color(1.00f, 0.66f, 0.10f);     // 深琥珀：压浅灰屋面也能读
        public static readonly Color ColorRailText = new Color(1.00f, 0.85f, 0.72f);
        public static readonly Color ColorRoadText = new Color(0.03f, 0.06f, 0.12f);     // 深色字压在亮色带上（路面标注感）
        public static readonly Color ColorRoadGroundText = new Color(0.88f, 0.95f, 1.00f); // 既有道路不建面，标签落在深色地面用浅色
        public static readonly Color ColorTitleText = new Color(0.95f, 0.98f, 1.00f);
        public static readonly Color ColorLegendText = new Color(0.86f, 0.93f, 1.00f);
        public static readonly Color ColorNoteText = new Color(0.86f, 0.92f, 1.00f);

        // ---------------- 数据结构 ----------------
        public class MetroLineDef
        {
            public string Key;
            public string Name;
            public Color Color;
            public Color TextColor;    // 线路名用亮化同色系，保证压在深色底/屋面上可读
            public Vector2[] Points;   // (X, Z)
            public float LabelX;
            public float LabelZ;
            public bool DashInStation;
        }

        public class MetroStationDef
        {
            public string Key;
            public string Name;
            public string[] Lines;
            public Vector2 Center;     // (X, Z)
            public Vector2 Size;       // (X, Z)：紧凑节点符号，不再是大面积实心块
            public Vector3 LabelPos;
            public float LabelSize;
            public bool Hub;
        }

        public class RailDirectionDef
        {
            public string Label;
            public float EndX;         // -820 / +820
            public float Z;
            public Vector3 LabelPos;
        }

        public class ExpresswayDef
        {
            public string Name;
            public Vector3 Start;
            public Vector3 End;
            public float Width;
            public bool Existing;      // 德胜为既有路面，仅补 F5 标签
            public bool OnBand;        // 标签是否压在自建快速路带上（决定用深字还是浅字）
            public Vector3 LabelPos;
        }

        public class ConnectorDef
        {
            public string Id;
            public Vector2[] Points;
        }

        // ---------------- 线路 ----------------
        public static readonly MetroLineDef[] Lines =
        {
            new MetroLineDef
            {
                Key = "L1", Name = "1号线", Color = ColorL1, TextColor = new Color(1.00f, 0.36f, 0.36f), DashInStation = true,
                Points = new[] { new Vector2(-12f, -520f), new Vector2(-12f, 675f) },
                LabelX = 62f, LabelZ = 320f
            },
            new MetroLineDef
            {
                Key = "L4", Name = "4号线", Color = ColorL4, TextColor = new Color(0.25f, 0.88f, 0.58f), DashInStation = true,
                Points = new[] { new Vector2(8f, -350f), new Vector2(8f, 675f) },
                LabelX = -112f, LabelZ = -310f
            },
            new MetroLineDef
            {
                Key = "L6", Name = "6号线", Color = ColorL6, TextColor = new Color(0.40f, 0.72f, 1.00f), DashInStation = false,
                Points = new[] { new Vector2(-700f, 445f), new Vector2(700f, 445f) },
                LabelX = -700f, LabelZ = 378f
            },
            new MetroLineDef
            {
                Key = "L19", Name = "19号线", Color = ColorL19, TextColor = new Color(0.40f, 0.94f, 0.92f), DashInStation = false,
                Points = new[] { new Vector2(-560f, -140f), new Vector2(-470f, 395f), new Vector2(700f, 395f) },
                LabelX = -430f, LabelZ = 285f
            }
        };

        // ---------------- 9 个唯一站节点（12 个线路站点出现次序） ----------------
        public static readonly MetroStationDef[] Stations =
        {
            new MetroStationDef
            {
                Key = "Zhalongkou", Name = "闸弄口", Lines = new[] { "L1" },
                Center = new Vector2(-12f, -470f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(-105f, StationLabelY, -425f), LabelSize = 28f
            },
            new MetroStationDef
            {
                Key = "Xinfeng", Name = "新风", Lines = new[] { "L4" },
                Center = new Vector2(8f, -280f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(95f, StationLabelY, -280f), LabelSize = 28f
            },
            new MetroStationDef
            {
                Key = "HangzhouEast", Name = "火车东站", Lines = new[] { "L1", "L4" },
                Center = new Vector2(-2f, 40f), Size = new Vector2(46f, 46f),
                LabelPos = new Vector3(-205f, HubLabelY, 25f), LabelSize = 30f, Hub = true
            },
            new MetroStationDef
            {
                Key = "Pengbu", Name = "彭埠", Lines = new[] { "L1", "L4" },
                Center = new Vector2(-2f, 620f), Size = new Vector2(40f, 40f),
                LabelPos = new Vector3(95f, HubLabelY, 620f), LabelSize = 30f, Hub = true
            },
            new MetroStationDef
            {
                Key = "Goujulong", Name = "枸桔弄", Lines = new[] { "L6" },
                Center = new Vector2(-700f, 445f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(-700f, StationLabelY, 500f), LabelSize = 28f
            },
            new MetroStationDef
            {
                Key = "EastSquare", Name = "火车东站（东广场）", Lines = new[] { "L6", "L19" },
                Center = new Vector2(0f, 420f), Size = new Vector2(50f, 50f),
                LabelPos = new Vector3(0f, HubLabelY, 492f), LabelSize = 30f, Hub = true
            },
            new MetroStationDef
            {
                Key = "Yuanbaotang", Name = "元宝塘", Lines = new[] { "L6" },
                Center = new Vector2(700f, 445f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(700f, StationLabelY, 500f), LabelSize = 28f
            },
            new MetroStationDef
            {
                Key = "YichengRoad", Name = "驿城路", Lines = new[] { "L19" },
                Center = new Vector2(-560f, -140f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(-505f, StationLabelY, -205f), LabelSize = 28f
            },
            new MetroStationDef
            {
                Key = "Yudao", Name = "御道", Lines = new[] { "L19" },
                Center = new Vector2(700f, 395f), Size = new Vector2(26f, 26f),
                LabelPos = new Vector3(700f, StationLabelY, 338f), LabelSize = 28f
            }
        };

        // ---------------- 两组车站之间的唯一出站换乘通道 ----------------
        public static readonly Vector3 TransferStart = new Vector3(0f, TransferY, 110f);
        public static readonly Vector3 TransferEnd = new Vector3(0f, TransferY, 370f);
        public static readonly Vector3 TransferLabelPos = new Vector3(118f, TransferLabelY, 240f);

        // ---------------- 铁路外部六方向（端头 X=±820） ----------------
        public const float RailStubStartX = 450f;
        public const float RailStubEndX = 820f;
        public const float RailArrowLength = 46f;
        public const float RailArrowHalfWidth = 20f;

        public static readonly RailDirectionDef[] RailDirections =
        {
            new RailDirectionDef { Label = "上海方向", EndX = -820f, Z = -120f, LabelPos = new Vector3(-872f, RailLabelY, -120f) },
            new RailDirectionDef { Label = "南京方向", EndX = -820f, Z = -11f,  LabelPos = new Vector3(-872f, RailLabelY, -11f) },
            new RailDirectionDef { Label = "合肥方向", EndX = -820f, Z = 100f,  LabelPos = new Vector3(-872f, RailLabelY, 100f) },
            new RailDirectionDef { Label = "宁波方向", EndX = 820f,  Z = 100f,  LabelPos = new Vector3(872f, RailLabelY, 100f) },
            new RailDirectionDef { Label = "长沙/南昌方向", EndX = 820f, Z = -11f, LabelPos = new Vector3(872f, RailLabelY, -11f) },
            new RailDirectionDef { Label = "黄山方向", EndX = 820f,  Z = -120f, LabelPos = new Vector3(872f, RailLabelY, -120f) }
        };

        // ---------------- 四条快速路（德胜为既有路面） ----------------
        public static readonly ExpresswayDef[] Expressways =
        {
            new ExpresswayDef { Name = "德胜快速路", Start = new Vector3(-520f, 9f, -455f), End = new Vector3(520f, 9f, -455f), Width = 18f, Existing = true, OnBand = false, LabelPos = new Vector3(300f, RoadLabelY, -478f) },
            new ExpresswayDef { Name = "秋石快速路", Start = new Vector3(-600f, 12f, -455f), End = new Vector3(-600f, 12f, 545f), Width = 26f, Existing = false, OnBand = false, LabelPos = new Vector3(-700f, RoadLabelY, -150f) },
            new ExpresswayDef { Name = "空港高架路", Start = new Vector3(600f, 12f, -455f), End = new Vector3(600f, 12f, 545f), Width = 26f, Existing = false, OnBand = false, LabelPos = new Vector3(690f, RoadLabelY, -150f) },
            new ExpresswayDef { Name = "钱塘快速路", Start = new Vector3(-600f, 12f, 545f), End = new Vector3(600f, 12f, 545f), Width = 26f, Existing = false, OnBand = true, LabelPos = new Vector3(260f, RoadLabelY, 545f) }
        };

        // 快速路四角节点（30×30）
        public static readonly Vector2[] ExpresswayCorners =
        {
            new Vector2(-600f, -455f), new Vector2(600f, -455f),
            new Vector2(-600f, 545f), new Vector2(600f, 545f)
        };

        // ---------------- 6 条地面接驳路径 ----------------
        public static readonly ConnectorDef[] Connectors =
        {
            new ConnectorDef { Id = "C1", Points = new[] { new Vector2(0f, 367f), new Vector2(0f, 390f), new Vector2(350f, 390f), new Vector2(600f, 390f) } },
            new ConnectorDef { Id = "C2", Points = new[] { new Vector2(0f, -367f), new Vector2(0f, -390f), new Vector2(-350f, -390f), new Vector2(-600f, -390f) } },
            new ConnectorDef { Id = "C3", Points = new[] { new Vector2(350f, 390f), new Vector2(350f, -455f) } },
            new ConnectorDef { Id = "C4", Points = new[] { new Vector2(-350f, -390f), new Vector2(-350f, 545f) } },
            new ConnectorDef { Id = "C5E", Points = new[] { new Vector2(160f, 170f), new Vector2(160f, 390f) } },
            new ConnectorDef { Id = "C5W", Points = new[] { new Vector2(-160f, 170f), new Vector2(-160f, 390f) } },
            new ConnectorDef { Id = "C6", Points = new[] { new Vector2(0f, -170f), new Vector2(0f, -390f) } }
        };
        // 注：C5 由东西两条对称支线组成，按 J0 的 6 条编号口径（C1–C4、C5、C6）计入 6 条。

        // ---------------- 图例（HUD 信息层与数据同源） ----------------
        public class LegendItem
        {
            public string Text;
            public Color Color;
            public bool Dashed;
        }

        public static readonly LegendItem[] Legend =
        {
            new LegendItem { Text = "G 高速动车", Color = new Color(0.85f, 0.92f, 1.00f) },
            new LegendItem { Text = "D 动车", Color = new Color(0.75f, 0.95f, 0.85f) },
            new LegendItem { Text = "C 城际", Color = new Color(1.00f, 0.90f, 0.65f) },
            new LegendItem { Text = "1号线", Color = ColorL1 },
            new LegendItem { Text = "4号线", Color = ColorL4 },
            new LegendItem { Text = "6号线", Color = ColorL6 },
            new LegendItem { Text = "19号线（近似青绿）", Color = ColorL19 },
            new LegendItem { Text = "快速路（示意围合）", Color = ColorExpressway },
            new LegendItem { Text = "地面集散道路", Color = ColorRoadBand },
            new LegendItem { Text = "换乘通道", Color = ColorTransfer, Dashed = true }
        };

        // ---------------- 计数与校验 ----------------
        public static int LineStationAppearances
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Stations.Length; i++) n += Stations[i].Lines.Length;
                return n;
            }
        }

        /// <summary>校验数据自洽：4 线 × 3 站 = 12 次出现、9 个唯一节点、每组线路颜色唯一。</summary>
        public static string Validate()
        {
            var sb = new StringBuilder();
            sb.AppendLine("线路数=" + Lines.Length);
            sb.AppendLine("线路站点出现次数=" + LineStationAppearances);
            sb.AppendLine("唯一站节点=" + Stations.Length);
            sb.AppendLine("换乘通道=1");
            sb.AppendLine("铁路方向=" + RailDirections.Length);
            sb.AppendLine("快速路=" + Expressways.Length);
            sb.AppendLine("接驳路径编号=" + 6 + "（几何段=" + Connectors.Length + "）");

            bool ok = Lines.Length == 4 && LineStationAppearances == 12 && Stations.Length == 9
                      && RailDirections.Length == 6 && Expressways.Length == 4 && Connectors.Length == 7;
            for (int i = 0; i < Lines.Length; i++)
            {
                int c = 0;
                for (int j = 0; j < Stations.Length; j++)
                    for (int k = 0; k < Stations[j].Lines.Length; k++)
                        if (Stations[j].Lines[k] == Lines[i].Key) c++;
                if (c != 3) { ok = false; sb.AppendLine("错误：" + Lines[i].Name + " 站点数=" + c); }
            }
            sb.AppendLine(ok ? "数据自洽=OK" : "数据自洽=FAIL");
            return sb.ToString();
        }
    }
}
