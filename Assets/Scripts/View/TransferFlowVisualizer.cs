using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using HubTwin.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J5：三类换乘关系流线（铁路到达→地铁、地铁→铁路出发、道路→安检）。
    /// 只做“关系示意”，不是步行导航：水平段为窄带 + 方向箭头，跨层段为竖向连线 + 竖向箭头，
    /// 移动点仅表示方向，不映射真实人数、不写 KPI。
    /// 三维（分层展开）与 F5 投影共用同一份 Route/Node 定义，投影只做 XZ 合并，不另写一套路径。
    /// 收拢且非 F5 时默认隐藏；楼层手动关闭时该层线段与节点同步隐藏。
    /// </summary>
    public class TransferFlowVisualizer : MonoBehaviour
    {
        // ---------------- 视觉常量 ----------------
        public const float BandWidth = 3.2f;
        public const float BandLift = 0.10f;          // 贴面抬升，避免与楼板/路面板共面闪烁
        public const float DotScale = 1.05f;
        public const float DotLift = 0.55f;
        public const int DotsPerRoute = 8;
        public const float DotSpeedPerMinute = 26f;   // 每仿真分钟推进的弧长（米），仅作示意速度

        // F5 投影高度：计划建议 36~38，但主站房屋面最高 39.90 m，36~38 会被屋面遮挡中部三段；
        // 为保证 F5 可读，抬到屋面上方 41.3 m（仍低于 J1 地铁线路带 45.6 m 与站名 52/53 m）。
        public const float ProjY = 41.3f;
        public const float ProjStep = 0.25f;          // 三条线错开，避免共面
        public const float ProjDotY = 42.0f;
        public const float ProjLabelY = 43.6f;

        // ---------------- 数据结构 ----------------
        public class NodeDef
        {
            public int Level;
            public Vector3 Base;     // 收拢态世界坐标（未加 OffsetOf）
        }

        public class RouteDef
        {
            public string Id;
            public string Name;          // 完整名称（图例/校验用）
            public string ProjLabel;     // F5 投影用短标签
            public string StartLabel;    // 起点世界文字
            public string EndLabel;      // 终点世界文字
            public Color Color;
            public NodeDef[] Nodes;
            public int EndNode;          // 终点标签所挂节点
            public string Note;          // 额外标签（仅 Route B 出站换乘段）
            public int NoteLevel = -1;
            public Vector3 NoteBase;
            public Vector2 ProjLabelXZ;
            public Vector2 StartOffsetXZ;   // 三维起点标记 XZ 偏移（避免与其他路线共用节点叠字）
            public Vector2 EndOffsetXZ;     // 三维终点标记 XZ 偏移
        }

        private sealed class SegVis
        {
            public int Route;
            public int From;
            public int To;
            public int LevelA;
            public int LevelB;
            public Renderer Renderer;
            public float Length;
        }

        private sealed class NodeVis
        {
            public int Route;
            public int Index;
            public int Level;
            public Renderer Renderer;
        }

        public class BuildResult
        {
            public int RouteCount;
            public int NodeTotal;
            public int SegmentTotal;
            public int HorizontalSegments;
            public int VerticalLinks;
            public int ArrowTotal;
            public int Dots;
            public float LengthA, LengthB, LengthC;
            public int BrokenSegments;
            public int ProjectionPointsA, ProjectionPointsB, ProjectionPointsC;
            public int CreatedObjects;
            public bool SameDefinition;
            public string TextPolicy;
            public string Dump;
        }

        public bool Enabled = true;
        public BuildResult Result { get; private set; }

        private SimulationRunner _sim;
        private FloorController _floors;

        private Transform _root3D;
        private Transform _projRoot;
        private readonly List<Transform> _levelRoots = new List<Transform>();
        private readonly List<SegVis> _segs = new List<SegVis>();
        private readonly List<SegVis> _links = new List<SegVis>();
        private readonly List<NodeVis> _nodes = new List<NodeVis>();
        private readonly List<GameObject> _linkArrows = new List<GameObject>();
        private readonly List<GameObject> _labelObjs = new List<GameObject>();

        private readonly Matrix4x4[][] _dot3D = new Matrix4x4[3][];
        private readonly Matrix4x4[][] _dotProj = new Matrix4x4[3][];
        private readonly Matrix4x4[] _dotBuf = new Matrix4x4[DotsPerRoute];
        private readonly Material[] _dotMat = new Material[3];
        private readonly float[][] _dotArc = new float[3][];
        private int _arrowTotal;
        private int _created;
        private int _broken;
        private bool _intermodal;
        private GameObject _legend;
        private int _attachFrame = -1;

        // ---------------- 三条流线（唯一数据源） ----------------
        public static readonly RouteDef[] Routes = BuildRoutes();

        private static RouteDef[] BuildRoutes()
        {
            float gz5 = HubLayout.GroupZ(5);
            const float AY = HubLayout.ArrivalY;
            const float MY = HubLayout.MetroY;
            const float MCY = HubLayout.MetroConcourseY;
            const float CY = HubLayout.ConcourseY;

            var a = new RouteDef
            {
                Id = "A",
                Name = "铁路到达 → 地铁1/4号线",
                ProjLabel = "A 铁路→地铁",
                StartLabel = "A 铁路",
                EndLabel = "A 地铁",
                StartOffsetXZ = new Vector2(-12f, -5f),
                Color = new Color(0.20f, 0.92f, 1.00f),
                EndNode = 6,
                ProjLabelXZ = new Vector2(-215f, 120f),
                Nodes = new[]
                {
                    new NodeDef { Level = 0, Base = new Vector3(-100f, HubLayout.PlatformHeight + 0.50f, gz5) },
                    new NodeDef { Level = 2, Base = new Vector3(-100f, AY + 0.60f, gz5) },
                    new NodeDef { Level = 2, Base = new Vector3(-100f, AY + 0.60f, 170f) },
                    new NodeDef { Level = 2, Base = new Vector3(0f, AY + 0.60f, 190f) },
                    new NodeDef { Level = 3, Base = new Vector3(0f, MCY + 0.60f, 190f) },
                    new NodeDef { Level = 3, Base = new Vector3(-13f, MCY + 0.60f, 40f) },
                    new NodeDef { Level = 4, Base = new Vector3(-13f, MY + 1.25f + 0.50f, 40f) }
                }
            };

            var b = new RouteDef
            {
                Id = "B",
                Name = "地铁6/19号线 → 铁路出发",
                ProjLabel = "B 地铁→铁路",
                StartLabel = "B 6/19",
                EndLabel = "B 铁路",
                EndOffsetXZ = new Vector2(12f, 5f),
                StartOffsetXZ = new Vector2(25f, -10f),
                Color = new Color(1.00f, 0.60f, 0.18f),
                EndNode = 10,
                Note = "出站换乘 · 重新安检",
                NoteLevel = 2,
                NoteBase = new Vector3(6f, AY + 0.60f + 2.4f, 278f),
                ProjLabelXZ = new Vector2(215f, 300f),
                Nodes = new[]
                {
                    new NodeDef { Level = 4, Base = new Vector3(0f, MY + 6f + 1.25f + 0.50f, 407f) },
                    new NodeDef { Level = 3, Base = new Vector3(0f, MCY + 6f + 0.60f, 407f) },
                    new NodeDef { Level = 3, Base = new Vector3(0f, MCY + 6f + 0.60f, 365f) },
                    new NodeDef { Level = 2, Base = new Vector3(0f, AY + 0.60f, 365f) },
                    new NodeDef { Level = 2, Base = new Vector3(0f, AY + 0.60f, 190f) },
                    new NodeDef { Level = 3, Base = new Vector3(0f, MCY + 0.60f, 190f) },
                    new NodeDef { Level = 3, Base = new Vector3(-100f, MCY + 0.60f, 100f) },
                    new NodeDef { Level = 1, Base = new Vector3(-100f, CY + 0.60f, 100f) },
                    new NodeDef { Level = 1, Base = new Vector3(-100f, CY + 0.60f, -137f) },
                    new NodeDef { Level = 1, Base = new Vector3(-100f, CY + 0.60f, gz5) },
                    new NodeDef { Level = 0, Base = new Vector3(-100f, HubLayout.PlatformHeight + 0.50f, gz5) }
                }
            };

            var c = new RouteDef
            {
                Id = "C",
                Name = "道路进站 → 东广场 → 候车层安检",
                ProjLabel = "C 道路→安检",
                StartLabel = "C 道路",
                EndLabel = "C 安检",
                Color = new Color(0.35f, 0.95f, 0.45f),
                EndNode = 6,
                ProjLabelXZ = new Vector2(255f, 210f),
                Nodes = new[]
                {
                    // 前三点复用 Access.C1 地面段，不另建道路几何
                    new NodeDef { Level = 0, Base = new Vector3(350f, RoadAccessBuilder.GroundAccessY, 390f) },
                    new NodeDef { Level = 0, Base = new Vector3(0f, RoadAccessBuilder.GroundAccessY, 390f) },
                    new NodeDef { Level = 0, Base = new Vector3(0f, RoadAccessBuilder.GroundAccessY, 367f) },
                    new NodeDef { Level = 0, Base = new Vector3(0f, 0.60f, 300f) },
                    new NodeDef { Level = 0, Base = new Vector3(0f, 0.60f, 116f) },
                    new NodeDef { Level = 1, Base = new Vector3(0f, CY + 0.60f, 116f) },
                    new NodeDef { Level = 1, Base = new Vector3(0f, CY + 0.60f, -137f) }
                }
            };

            return new[] { a, b, c };
        }

        // ---------------- 构建 ----------------
        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;

            _root3D = new GameObject("TransferFlow3D").transform;
            _root3D.SetParent(transform, false);
            _root3D.gameObject.SetActive(false);

            _projRoot = new GameObject("TransferFlowProjection").transform;
            _projRoot.SetParent(transform, false);
            _projRoot.gameObject.SetActive(false);

            for (int lv = 0; lv < 5; lv++)
            {
                var t = new GameObject("TransferLevel" + lv).transform;
                t.SetParent(_root3D, false);
                _levelRoots.Add(t);
            }

            for (int r = 0; r < Routes.Length; r++)
                BuildRoute(Routes[r], r);

            BuildProjection();
            BuildDots();

            Result = Summarize();
            Debug.Log("[J5] 换乘流线构建完成：" + Result.RouteCount + " 条 / 节点 " + Result.NodeTotal
                      + " / 段 " + Result.SegmentTotal + " / 箭头 " + Result.ArrowTotal + " / 移动点 " + Result.Dots);
        }

        private void BuildRoute(RouteDef route, int index)
        {
            var mat = MeshFactory.Unlit(route.Color);

            for (int i = 0; i < route.Nodes.Length - 1; i++)
            {
                Vector3 p0 = route.Nodes[i].Base;
                Vector3 p1 = route.Nodes[i + 1].Base;
                int la = route.Nodes[i].Level;
                int lb = route.Nodes[i + 1].Level;
                float len = Vector3.Distance(p0, p1);
                if (len < 0.05f) { _broken++; continue; }

                var seg = new SegVis { Route = index, From = i, To = i + 1, LevelA = la, LevelB = lb, Length = len };
                if (la == lb)
                {
                    var buf = new MeshBuf();
                    Vector3 q0 = p0 + Vector3.up * BandLift;
                    Vector3 q1 = p1 + Vector3.up * BandLift;
                    buf.RibbonXZ(q0, q1, BandWidth);
                    int arrows = Mathf.Max(1, Mathf.CeilToInt(len / 110f));
                    for (int k = 0; k < arrows; k++)
                    {
                        float f = (k + 0.5f) / arrows;
                        Vector3 mid = Vector3.Lerp(q0, q1, f);
                        Vector3 dir = (q1 - q0).normalized;
                        buf.ArrowXZ(mid, dir, 7.0f, 3.0f);
                        _arrowTotal++;
                    }
                    var go = buf.Commit(_levelRoots[la], "FlowSeg_" + route.Id + "_" + i, mat);
                    if (go != null)
                    {
                        seg.Renderer = go.GetComponent<MeshRenderer>();
                        _created++;
                    }
                    _segs.Add(seg);
                }
                else
                {
                    // 跨层：竖向连线 + 竖向箭头（不伪造电梯/楼梯）
                    var shaft = MeshFactory.Box(_levelRoots[0], "FlowLink_" + route.Id + "_" + i,
                        Vector3.zero, Vector3.one, mat);
                    shaft.transform.SetParent(transform, false);
                    shaft.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var cone = new GameObject("FlowLinkArrow_" + route.Id + "_" + i);
                    cone.transform.SetParent(transform, false);
                    cone.AddComponent<MeshFilter>().sharedMesh = PyramidMesh;
                    var cmr = cone.AddComponent<MeshRenderer>();
                    cmr.sharedMaterial = mat;
                    cmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    cmr.receiveShadows = false;
                    _created += 2;
                    seg.Renderer = shaft.GetComponent<MeshRenderer>();
                    _links.Add(seg);
                    _linkArrows.Add(cone);
                }
            }

            // 节点标记：起点小盘、终点带立柱，均随楼层偏移
            for (int i = 0; i < route.Nodes.Length; i++)
            {
                int lv = route.Nodes[i].Level;
                var buf = new MeshBuf();
                Vector3 p = route.Nodes[i].Base + Vector3.up * BandLift;
                bool end = i == route.EndNode;
                buf.Box(p, new Vector3(end ? 4.6f : 3.4f, 0.30f, end ? 4.6f : 3.4f));
                buf.Box(p + Vector3.up * (end ? 1.6f : 1.2f), new Vector3(0.55f, end ? 3.2f : 2.4f, 0.55f));
                var go = buf.Commit(_levelRoots[lv], "FlowNode_" + route.Id + "_" + i, mat);
                if (go == null) continue;
                _created++;
                _nodes.Add(new NodeVis { Route = index, Index = i, Level = lv, Renderer = go.GetComponent<MeshRenderer>() });
            }

            // 起终点紧凑标记（白字 + 深色底牌 + 路线色描边）；Route B 的 Note 元数据保留，但不再生成第二条世界文字
            AddTag(route.StartLabel, route.Nodes[0], route.Color, route.Id + "_Start", route.StartOffsetXZ);
            AddTag(route.EndLabel, route.Nodes[route.EndNode], route.Color, route.Id + "_End", route.EndOffsetXZ);
        }

        private void AddTag(string text, NodeDef node, Color accent, string name, Vector2 offsetXZ)
        {
            Vector3 pos = node.Base + new Vector3(offsetXZ.x, 7.0f, offsetXZ.y);
            var go = CreatePlateLabel(_levelRoots[node.Level], text, pos, 7.0f, accent, "FlowLabel_" + name);
            _labelObjs.Add(go);
            _created += 4;
        }

        /// <summary>白字 + 深色底牌 + 路线色描边；字高按 size（米）换算，便于在亮地板与屋面上读清。</summary>
        private GameObject CreatePlateLabel(Transform parent, string text, Vector3 pos, float size, Color accent, string name)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);

            float w = MeasureWidth(text, size);
            float h = size * 1.55f;
            CreateQuad(root.transform, "Border", w + size * 0.55f, h + size * 0.45f, 0.30f, accent);
            CreateQuad(root.transform, "Plate", w, h, 0.24f, new Color(0.02f, 0.04f, 0.07f));

            var tm = root.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = MeshFactory.Font;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.97f, 0.98f, 1.00f);
            WorldText.Apply(tm, size, 0f);
            var mr = root.GetComponent<MeshRenderer>();
            if (mr == null) mr = root.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        private static float MeasureWidth(string s, float size)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == ' ') w += size * 0.42f;
                else if (c > 0x2E80) w += size * 1.00f;
                else w += size * 0.55f;
            }
            return Mathf.Max(size * 2.2f, w + size * 0.5f);
        }

        private static void CreateQuad(Transform parent, string name, float w, float h, float z, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "Mesh_" + name };
            float hx = w * 0.5f, hy = h * 0.5f;
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(-hx, -hy, z), new Vector3(hx, -hy, z),
                new Vector3(hx, hy, z), new Vector3(-hx, hy, z)
            });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MeshFactory.Unlit(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        // ---------------- F5 投影（与三维同源：同一 Route/Node，只合并重复 XZ） ----------------
        private void BuildProjection()
        {
            for (int r = 0; r < Routes.Length; r++)
            {
                var route = Routes[r];
                var xz = MergeXZ(route);
                var mat = MeshFactory.Unlit(route.Color);
                var buf = new MeshBuf();
                float y = ProjY + r * ProjStep;
                int arrows = 0;
                for (int i = 0; i < xz.Count - 1; i++)
                {
                    Vector3 p0 = new Vector3(xz[i].x, y, xz[i].y);
                    Vector3 p1 = new Vector3(xz[i + 1].x, y, xz[i + 1].y);
                    // B 与 C 在 x=0 走廊共线，B 加宽带形成橙色包边，避免被 C 完全遮蔽
                    float bw = route.Id == "B" ? BandWidth * 2.0f : BandWidth * 1.15f;
                    buf.RibbonXZ(p0, p1, bw);
                    float len = Vector3.Distance(p0, p1);
                    int n = Mathf.Max(1, Mathf.CeilToInt(len / 120f));
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 mid = Vector3.Lerp(p0, p1, (k + 0.5f) / n);
                        buf.ArrowXZ(mid, (p1 - p0).normalized, 9.0f, 3.8f);
                        arrows++;
                    }
                }
                // 起终点方框
                buf.Box(new Vector3(xz[0].x, y, xz[0].y), new Vector3(7f, 0.4f, 7f));
                buf.Box(new Vector3(xz[xz.Count - 1].x, y, xz[xz.Count - 1].y), new Vector3(9f, 0.4f, 9f));
                var go = buf.Commit(_projRoot, "FlowProj_" + route.Id, mat);
                if (go != null) _created++;
                _arrowTotal += arrows;

                CreatePlateLabel(_projRoot, route.ProjLabel,
                    new Vector3(route.ProjLabelXZ.x, ProjLabelY, route.ProjLabelXZ.y), 26f, route.Color,
                    "FlowProjLabel_" + route.Id);
                _created += 4;
            }
        }

        /// <summary>投影用：按 XZ 合并连续重复点，避免竖向段在投影中形成零长度。</summary>
        public static List<Vector2> MergeXZ(RouteDef route)
        {
            var list = new List<Vector2>();
            for (int i = 0; i < route.Nodes.Length; i++)
            {
                var v = new Vector2(route.Nodes[i].Base.x, route.Nodes[i].Base.z);
                if (list.Count > 0 && (list[list.Count - 1] - v).sqrMagnitude < 0.0001f) continue;
                list.Add(v);
            }
            return list;
        }

        private void BuildDots()
        {
            for (int r = 0; r < Routes.Length; r++)
            {
                _dot3D[r] = new Matrix4x4[DotsPerRoute];
                _dotProj[r] = new Matrix4x4[DotsPerRoute];
                _dotArc[r] = new float[DotsPerRoute];
                _dotMat[r] = MeshFactory.Solid(new Color(1f, 1f, 1f), 0f, 0.2f, 1.4f);
            }
        }

        // ---------------- 每帧 ----------------
        private void LateUpdate()
        {
            if (_sim == null || _floors == null) return;

            bool show3D = Enabled && !_intermodal && _floors.CurrentExplode > 0.02f;
            bool showProj = Enabled && _intermodal;

            if (_root3D.gameObject.activeSelf != show3D) _root3D.gameObject.SetActive(show3D);
            if (_projRoot.gameObject.activeSelf != showProj) _projRoot.gameObject.SetActive(showProj);

            if (_legend != null)
            {
                bool want = _intermodal && Enabled;
                if (_legend.activeSelf != want) _legend.SetActive(want);
            }

            if (!show3D && !showProj) return;

            for (int lv = 0; lv < _levelRoots.Count; lv++)
            {
                var t = _levelRoots[lv];
                t.localPosition = new Vector3(0f, _floors.OffsetOf(lv), 0f);
                bool vis = _floors.IsVisible(lv);
                if (t.gameObject.activeSelf != vis) t.gameObject.SetActive(vis);
            }

            UpdateLinks();
            UpdateDots(show3D, showProj);

            bool hideFlowLabels = HubTwin.Guidance.GuidanceVisualizer.AnyOverlayActive;
            for (int i = 0; i < _labelObjs.Count; i++)
            {
                if (_labelObjs[i] != null && _labelObjs[i].activeSelf == hideFlowLabels)
                    _labelObjs[i].SetActive(!hideFlowLabels);
            }
        }

        private void UpdateLinks()
        {
            for (int i = 0; i < _links.Count; i++)
            {
                var s = _links[i];
                Vector3 a = NodeWorld(s.Route, s.From);
                Vector3 b = NodeWorld(s.Route, s.To);
                Vector3 dir = b - a;
                float len = dir.magnitude;
                bool vis = len > 0.01f && _floors.IsVisible(s.LevelA) && _floors.IsVisible(s.LevelB);
                if (s.Renderer != null) s.Renderer.enabled = vis;
                var arrow = i < _linkArrows.Count ? _linkArrows[i] : null;
                if (arrow != null)
                {
                    arrow.SetActive(vis);
                    if (vis)
                    {
                        Vector3 nd = dir / len;
                        arrow.transform.position = b - nd * 2.0f + Vector3.up * 0f;
                        arrow.transform.rotation = Quaternion.FromToRotation(Vector3.up, nd);
                        arrow.transform.localScale = new Vector3(1.5f, 2.8f, 1.5f);
                    }
                }
                if (s.Renderer != null && s.Renderer.enabled)
                {
                    var shaft = s.Renderer.transform;
                    shaft.position = (a + b) * 0.5f;
                    shaft.rotation = Quaternion.FromToRotation(Vector3.up, dir / len);
                    shaft.localScale = new Vector3(0.6f, len, 0.6f);
                }
            }
        }

        private void UpdateDots(bool show3D, bool showProj)
        {
            double t = _sim.Clock.TimeMinutes;
            for (int r = 0; r < Routes.Length; r++)
            {
                var route = Routes[r];
                int n = route.Nodes.Length;
                float total = 0f;
                var lens = new float[n];
                for (int i = 0; i < n - 1; i++)
                {
                    lens[i] = Vector3.Distance(NodeWorld(r, i), NodeWorld(r, i + 1));
                    total += lens[i];
                }
                if (total < 0.01f) continue;

                for (int d = 0; d < DotsPerRoute; d++)
                {
                    float arc = (float)((t * DotSpeedPerMinute + d * total / DotsPerRoute) % total);
                    _dotArc[r][d] = arc;
                    float s = 0f;
                    int seg = 0;
                    for (; seg < n - 1; seg++)
                    {
                        if (s + lens[seg] >= arc || seg == n - 2) break;
                        s += lens[seg];
                    }
                    float f = lens[seg] > 0.0001f ? Mathf.Clamp01((arc - s) / lens[seg]) : 0f;
                    Vector3 a = NodeWorld(r, seg);
                    Vector3 b = NodeWorld(r, seg + 1);
                    Vector3 pos = Vector3.Lerp(a, b, f) + Vector3.up * DotLift;
                    bool vis3 = _floors.IsVisible(route.Nodes[seg].Level) && _floors.IsVisible(route.Nodes[seg + 1].Level);
                    _dot3D[r][d] = vis3
                        ? Matrix4x4.TRS(pos, Quaternion.Euler(45f, 0f, 45f), Vector3.one * DotScale)
                        : Matrix4x4.zero;

                    var proj = _dotProj[r][d];
                    Vector2 p0 = new Vector2(a.x, a.z);
                    Vector2 p1 = new Vector2(b.x, b.z);
                    Vector2 pp = Vector2.Lerp(p0, p1, f);
                    proj = Matrix4x4.TRS(new Vector3(pp.x, ProjY + r * ProjStep + 0.7f, pp.y),
                        Quaternion.Euler(45f, 0f, 45f), Vector3.one * DotScale);
                    _dotProj[r][d] = proj;
                }

                if (show3D)
                {
                    int cnt = 0;
                    for (int d = 0; d < DotsPerRoute; d++)
                        if (_dot3D[r][d] != Matrix4x4.zero) _dotBuf[cnt++] = _dot3D[r][d];
                    if (cnt > 0)
                        Graphics.DrawMeshInstanced(MeshFactory.BoxMesh, 0, _dotMat[r], _dotBuf, cnt,
                            null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                }
                if (showProj)
                {
                    Graphics.DrawMeshInstanced(MeshFactory.BoxMesh, 0, _dotMat[r], _dotProj[r], DotsPerRoute,
                        null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                }
            }
        }

        // ---------------- 对外查询 ----------------
        public void SetIntermodal(bool on)
        {
            _intermodal = on;
        }

        public bool ThreeDVisible { get { return _root3D != null && _root3D.gameObject.activeSelf; } }
        public bool ProjectionVisible { get { return _projRoot != null && _projRoot.gameObject.activeSelf; } }
        public bool LegendVisible { get { return _legend != null && _legend.activeSelf; } }

        public Vector3 NodeWorld(int route, int node)
        {
            var n = Routes[route].Nodes[node];
            return n.Base + Vector3.up * _floors.OffsetOf(n.Level);
        }

        public float DotArc(int route, int dot) { return _dotArc[route][dot]; }

        public int VisibleHorizontalSegments()
        {
            int n = 0;
            for (int i = 0; i < _segs.Count; i++)
            {
                var r = _segs[i].Renderer;
                if (r != null && r.enabled && r.gameObject.activeInHierarchy) n++;
            }
            return n;
        }

        public int VisibleNodes()
        {
            int n = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                var r = _nodes[i].Renderer;
                if (r != null && r.enabled && r.gameObject.activeInHierarchy) n++;
            }
            return n;
        }

        public int VisibleLinks()
        {
            int n = 0;
            for (int i = 0; i < _links.Count; i++)
            {
                var r = _links[i].Renderer;
                if (r != null && r.enabled && r.gameObject.activeInHierarchy) n++;
            }
            return n;
        }

        /// <summary>挂到 F5 信息层下的紧凑图例（随信息层一起显隐，不新增常驻面板）。</summary>
        public void AttachLegend(RectTransform infoLayer)
        {
            if (infoLayer == null || _legend != null) return;
            var panel = UiKit.Panel(infoLayer, "TransferLegendPanel", new Vector2(0f, 1f), new Vector2(16f, -536f),
                new Vector2(240f, 176f), new Color(0.03f, 0.07f, 0.12f, 0.88f));
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.45f));
            UiKit.Label(panel.rectTransform, "Header", "换乘流线 / TRANSFER", 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -9f), new Vector2(212f, 22f));

            string[] names = { "铁路到达 → 地铁", "地铁 → 铁路出发", "道路 → 进站安检" };
            for (int i = 0; i < Routes.Length; i++)
            {
                var chip = UiKit.Panel(panel.rectTransform, "Chip" + i, new Vector2(0f, 1f),
                    new Vector2(14f, -38f - i * 26f), new Vector2(24f, 10f), Routes[i].Color);
                chip.raycastTarget = false;
                var txt = UiKit.Label(panel.rectTransform, "Text" + i, names[i], 16, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(46f, -50f - i * 26f), new Vector2(186f, 22f));
                txt.alignment = TextAnchor.MiddleLeft;
            }

            var note = UiKit.Label(panel.rectTransform, "Note", "换乘流线为关系示意，非实际导航路径", 12,
                Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -128f), new Vector2(212f, 18f));
            note.alignment = TextAnchor.MiddleLeft;

            _legend = panel.gameObject;
            _legend.SetActive(false);
            _attachFrame = Time.frameCount;
            _created += 1;
        }

        public bool LegendAttached { get { return _legend != null; } }

        // ---------------- 汇总 ----------------
        private BuildResult Summarize()
        {
            var r = new BuildResult();
            r.RouteCount = Routes.Length;
            int nodeTotal = 0;
            for (int i = 0; i < Routes.Length; i++) nodeTotal += Routes[i].Nodes.Length;
            r.NodeTotal = nodeTotal;
            r.HorizontalSegments = _segs.Count;
            r.VerticalLinks = _links.Count;
            r.SegmentTotal = _segs.Count + _links.Count;
            r.ArrowTotal = _arrowTotal;
            r.Dots = Routes.Length * DotsPerRoute;
            r.LengthA = RouteLength(0);
            r.LengthB = RouteLength(1);
            r.LengthC = RouteLength(2);
            r.BrokenSegments = _broken;
            r.ProjectionPointsA = MergeXZ(Routes[0]).Count;
            r.ProjectionPointsB = MergeXZ(Routes[1]).Count;
            r.ProjectionPointsC = MergeXZ(Routes[2]).Count;
            r.CreatedObjects = _created;
            r.SameDefinition = true;

            var sb = new StringBuilder();
            sb.AppendLine("Route数量=" + r.RouteCount);
            for (int i = 0; i < Routes.Length; i++)
            {
                var route = Routes[i];
                var s = route.Nodes[0].Base;
                var e = route.Nodes[route.Nodes.Length - 1].Base;
                sb.AppendLine(string.Format("Route {0}={1} 颜色={2} 节点数={3} 起={4} 终={5} 长度={6:F2}m",
                    route.Id, route.Name, ColorName(route.Color), route.Nodes.Length,
                    string.Format("({0:F1},{1:F2},{2:F1})", s.x, s.y, s.z),
                    string.Format("({0:F1},{1:F2},{2:F1})", e.x, e.y, e.z), RouteLength(i)));
                sb.AppendLine("  方向=" + DirectionText(i) + " 投影点数=" + MergeXZ(route).Count
                              + "（三维节点 " + route.Nodes.Length + "，合并重复 XZ）");
            }
            sb.AppendLine("三维短标签=" + Routes[0].StartLabel + " / " + Routes[0].EndLabel + " | "
                          + Routes[1].StartLabel + " / " + Routes[1].EndLabel + " | "
                          + Routes[2].StartLabel + " / " + Routes[2].EndLabel + "（字高 7m，白字深底，路线色描边）");
            sb.AppendLine("F5 短标签=" + Routes[0].ProjLabel + " | " + Routes[1].ProjLabel + " | " + Routes[2].ProjLabel
                          + "（白字深底小牌，路线色边）");
            sb.AppendLine("出站换乘世界文字=J5 不生成（沿用 J2 既有标签）；Route B Note 元数据保留（Z="
                          + Routes[1].NoteBase.z.ToString("F0") + "），仅用于校验");
            sb.AppendLine("段合计=" + r.SegmentTotal + "（同层带 " + r.HorizontalSegments + " + 跨层竖向 " + r.VerticalLinks + "）");
            sb.AppendLine("箭头合计=" + r.ArrowTotal + "（三维带箭头 + 投影箭头）");
            sb.AppendLine("移动点=" + r.Dots + "（每线 " + DotsPerRoute + " 个，单向循环，DrawMeshInstanced）");
            sb.AppendLine("非预期断点=" + r.BrokenSegments);
            sb.AppendLine("文本政策=" + TextPolicy());
            r.TextPolicy = TextPolicy();
            r.Dump = sb.ToString();
            return r;
        }

        private static string ColorName(Color c)
        {
            if (c.r < 0.3f && c.g > 0.8f) return "青";
            if (c.r > 0.9f && c.g > 0.4f) return "橙";
            if (c.r < 0.5f && c.g > 0.9f) return "绿";
            return "自定义";
        }

        public float RouteLength(int route)
        {
            float len = 0f;
            for (int i = 0; i < Routes[route].Nodes.Length - 1; i++)
                len += Vector3.Distance(Routes[route].Nodes[i].Base, Routes[route].Nodes[i + 1].Base);
            return len;
        }

        public string DirectionText(int route)
        {
            switch (route)
            {
                case 0: return "铁路站台 → 地下到达层 → 地铁1/4号线站厅 → 站台（单向）";
                case 1: return "6/19号线站台 → 东广场站厅 → 换乘通道 → 1/4号线站厅 → 候车层安检 → 铁路站台（单向）";
                default: return "空港高架地面段 → 东广场 → 候车层安检（单向）";
            }
        }

        public static string TextPolicy()
        {
            string[] bad = { "分钟", "min", "步行", "公里", "km", "约10" };
            for (int i = 0; i < Routes.Length; i++)
            {
                string all = Routes[i].Name + Routes[i].StartLabel + Routes[i].EndLabel + (Routes[i].Note ?? "");
                for (int k = 0; k < bad.Length; k++)
                    if (all.ToLower().Contains(bad[k])) return "FAIL：" + bad[k];
            }
            return "无换乘时间/里程/导航宣称";
        }

        // ---------------- 网格工具 ----------------
        private sealed class MeshBuf
        {
            private readonly List<Vector3> _v = new List<Vector3>(512);
            private readonly List<int> _t = new List<int>(1024);

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
                _t.Add(i); _t.Add(i + 3); _t.Add(i + 2);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c);
                _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
            }

            public void Box(Vector3 center, Vector3 size)
            {
                float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
                Vector3 p000 = center + new Vector3(-hx, -hy, -hz);
                Vector3 p100 = center + new Vector3(hx, -hy, -hz);
                Vector3 p110 = center + new Vector3(hx, hy, -hz);
                Vector3 p010 = center + new Vector3(-hx, hy, -hz);
                Vector3 p001 = center + new Vector3(-hx, -hy, hz);
                Vector3 p101 = center + new Vector3(hx, -hy, hz);
                Vector3 p111 = center + new Vector3(hx, hy, hz);
                Vector3 p011 = center + new Vector3(-hx, hy, hz);
                Quad(p010, p110, p111, p011);
                Quad(p001, p101, p100, p000);
                Quad(p000, p100, p110, p010);
                Quad(p001, p011, p111, p101);
                Quad(p000, p010, p011, p001);
                Quad(p100, p101, p111, p110);
            }

            public void RibbonXZ(Vector3 p0, Vector3 p1, float width)
            {
                Vector3 dir = p1 - p0; dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) return;
                dir.Normalize();
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * (width * 0.5f);
                Quad(p0 - perp, p0 + perp, p1 + perp, p1 - perp);
            }

            public void ArrowXZ(Vector3 center, Vector3 dir, float len, float half)
            {
                Vector3 d = dir; d.y = 0f;
                if (d.sqrMagnitude < 0.0001f) return;
                d.Normalize();
                Vector3 perp = new Vector3(-d.z, 0f, d.x) * half;
                Vector3 tip = center + d * (len * 0.5f);
                Vector3 back = center - d * (len * 0.5f);
                Tri(tip, back + perp, back - perp);
            }

            public GameObject Commit(Transform parent, string name, Material mat)
            {
                if (_v.Count == 0) return null;
                var mesh = new Mesh { name = "Mesh_" + name };
                mesh.SetVertices(_v);
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                return go;
            }
        }

        private static Mesh _pyramid;

        private static Mesh PyramidMesh
        {
            get
            {
                if (_pyramid != null) return _pyramid;
                var v = new List<Vector3>
                {
                    new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                    new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f),
                    new Vector3(0f, 1f, 0f)
                };
                var t = new List<int> { 0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0, 0, 1, 2, 0, 2, 3 };
                _pyramid = new Mesh { name = "TransferArrow" };
                _pyramid.SetVertices(v);
                _pyramid.SetTriangles(t, 0);
                _pyramid.RecalculateNormals();
                _pyramid.RecalculateBounds();
                return _pyramid;
            }
        }
    }
}
