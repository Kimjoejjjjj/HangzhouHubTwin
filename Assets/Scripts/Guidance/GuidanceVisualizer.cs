using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.View;
using UnityEngine;

namespace HubTwin.Guidance
{
    /// <summary>
    /// 公众出行导乘三维叠加可视化：
    /// 1) 室内导航路径线（最短路 Cyan / 无障碍 Green）与动态方向移动点；
    /// 2) 起点、终点与跨层转乘节点标记；
    /// 3) 铁路到达分流专题分支线与分流比例标注；
    /// 4) 枢纽服务设施轻量可拾取标记（挂载 SelectableKind.Zone）。
    /// 默认在 Play Mode 启动时隐藏，不干扰阶段 III。
    /// </summary>
    public class GuidanceVisualizer : MonoBehaviour
    {
        private const float LineLift = 0.85f;
        private const int RouteDots = 12;
        private const int SplitDotsPerBranch = 5;

        private GuidanceService _service;
        private FloorController _floors;

        private Transform _root;
        private Transform _routeGroup;
        private Transform _splitGroup;
        private Transform _facilityGroup;

        private LineRenderer _routeLine;
        private readonly List<GuidanceNodeDef> _routeNodes = new List<GuidanceNodeDef>();
        private readonly List<GameObject> _routeMarkers = new List<GameObject>();
        private readonly List<TextMesh> _routeLabels = new List<TextMesh>();

        private sealed class SplitBranchVis
        {
            public GuidanceNodeDef Start;
            public GuidanceNodeDef End;
            public LineRenderer Line;
            public GameObject EndMarker;
            public TextMesh Label;
            public Color Color;
        }

        private readonly List<SplitBranchVis> _splitBranches = new List<SplitBranchVis>();
        private GameObject _splitOriginMarker;
        private TextMesh _splitOriginLabel;

        private sealed class FacilityMarkerVis
        {
            public FacilityDef Def;
            public GameObject Marker;
            public TextMesh Label;
            public Vector3 BaseLabelScale;
        }

        private readonly List<FacilityMarkerVis> _facilityMarkers = new List<FacilityMarkerVis>();

        private Material _dotMat;
        private MaterialPropertyBlock _mpb;
        private readonly Matrix4x4[] _dotMatrices = new Matrix4x4[32];
        private float _animPhase;

        public static bool AnyOverlayActive { get; private set; }

        private bool _overlayEnabled;
        public bool OverlayEnabled
        {
            get { return _overlayEnabled; }
            set
            {
                _overlayEnabled = value;
                AnyOverlayActive = value;
                if (_root != null && _root.gameObject.activeSelf != value)
                    _root.gameObject.SetActive(value);
            }
        }

        public bool HasActiveRouteLine
        {
            get { return _overlayEnabled && _routeGroup != null && _routeGroup.gameObject.activeSelf && _routeNodes.Count >= 2; }
        }

        public bool ArrivalSplitVisible
        {
            get { return _overlayEnabled && _splitGroup != null && _splitGroup.gameObject.activeSelf && _splitBranches.Count > 0; }
        }

        public int FacilityMarkerCount { get { return _facilityMarkers.Count; } }

        public void Bind(GuidanceService service, FloorController floors)
        {
            _service = service;
            _floors = floors;

            _root = new GameObject("GuidanceOverlay").transform;
            _root.SetParent(transform, false);
            _root.gameObject.SetActive(false);

            _routeGroup = new GameObject("GuidanceRoute").transform;
            _routeGroup.SetParent(_root, false);

            _splitGroup = new GameObject("GuidanceArrivalSplit").transform;
            _splitGroup.SetParent(_root, false);
            _splitGroup.gameObject.SetActive(false);

            _facilityGroup = new GameObject("GuidanceFacilities").transform;
            _facilityGroup.SetParent(_root, false);

            _mpb = new MaterialPropertyBlock();
            _dotMat = MeshFactory.Solid(Color.white, 0.1f, 0.4f, 0.5f);

            BuildFacilityMarkers();
            BuildArrivalSplitVisuals();

            if (_service != null)
                _service.StateChanged += RebuildFromService;

            RebuildFromService();
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= RebuildFromService;
        }

        private void BuildFacilityMarkers()
        {
            if (_service == null || _service.Facilities == null) return;
            var mat = MeshFactory.Solid(new Color(0.2f, 0.85f, 1f), 0.1f, 0.5f, 0.4f);

            for (int i = 0; i < _service.Facilities.Count; i++)
            {
                var f = _service.Facilities[i];
                var go = MeshFactory.Box(_facilityGroup, "Facility_" + f.id,
                    f.Position + Vector3.up * 2.5f, new Vector3(5.5f, 5.0f, 5.5f), mat);

                var col = go.GetComponent<Collider>();
                if (col == null) go.AddComponent<BoxCollider>();

                var sel = go.AddComponent<Selectable>();
                sel.Kind = SelectableKind.Zone;
                sel.Id = f.id;
                sel.DisplayName = f.name;
                sel.Level = f.level;

                var lbl = MeshFactory.Label(_facilityGroup, f.name,
                    f.Position + Vector3.up * 7.5f, 4.2f, Palette.TextMain);

                _facilityMarkers.Add(new FacilityMarkerVis
                {
                    Def = f,
                    Marker = go,
                    Label = lbl,
                    BaseLabelScale = lbl != null ? lbl.transform.localScale : Vector3.one
                });
            }
        }

        private void BuildArrivalSplitVisuals()
        {
            if (_service == null || _service.ArrivalSplits == null) return;
            var origin = _service.GetNode("Z_ARRIVE");
            if (origin == null) return;

            _splitOriginMarker = MeshFactory.Box(_splitGroup, "SplitOrigin",
                origin.Position + Vector3.up * 3f, new Vector3(10f, 6f, 10f),
                MeshFactory.Solid(Palette.Yellow, 0.1f, 0.5f, 0.5f));
            _splitOriginLabel = MeshFactory.Label(_splitGroup, "出站到达大厅（分流起点）",
                origin.Position + Vector3.up * 10f, 5.8f, Palette.Yellow);

            Color[] colors =
            {
                Palette.Cyan,
                new Color(0.28f, 0.72f, 1f),
                Palette.Green,
                Palette.Yellow,
                new Color(0.95f, 0.55f, 0.25f)
            };

            for (int i = 0; i < _service.ArrivalSplits.Count; i++)
            {
                var b = _service.ArrivalSplits[i];
                var target = _service.GetNode(b.targetNodeId);
                if (target == null) continue;

                Color col = colors[i % colors.Length];
                var line = MeshFactory.Line(_splitGroup, "SplitLine_" + b.targetNodeId,
                    new[] { origin.Position, target.Position }, col, 2.2f, false);
                line.useWorldSpace = true;

                var marker = MeshFactory.Box(_splitGroup, "SplitTarget_" + b.targetNodeId,
                    target.Position + Vector3.up * 2.5f, new Vector3(8f, 5f, 8f),
                    MeshFactory.Solid(col, 0.1f, 0.5f, 0.45f));

                var lbl = MeshFactory.Label(_splitGroup, string.Format("{0} {1}%", b.label, b.ratioPercent),
                    target.Position + Vector3.up * 9f, 5.2f, col);

                _splitBranches.Add(new SplitBranchVis
                {
                    Start = origin,
                    End = target,
                    Line = line,
                    EndMarker = marker,
                    Label = lbl,
                    Color = col
                });
            }
        }

        private void ClearRouteVisuals()
        {
            if (_routeLine != null)
            {
                Destroy(_routeLine.gameObject);
                _routeLine = null;
            }
            for (int i = 0; i < _routeMarkers.Count; i++)
                if (_routeMarkers[i] != null) Destroy(_routeMarkers[i]);
            _routeMarkers.Clear();

            for (int i = 0; i < _routeLabels.Count; i++)
                if (_routeLabels[i] != null) Destroy(_routeLabels[i].gameObject);
            _routeLabels.Clear();

            _routeNodes.Clear();
        }

        private void RebuildFromService()
        {
            ClearRouteVisuals();
            if (_service == null) return;

            bool showSplit = _service.ArrivalSplitActive;
            if (_splitGroup != null) _splitGroup.gameObject.SetActive(showSplit);

            var route = _service.ActiveRoute;
            bool showRoute = !showSplit && route != null && route.Success && route.Nodes.Count >= 2;
            if (_routeGroup != null) _routeGroup.gameObject.SetActive(showRoute);

            if (showRoute)
            {
                Color routeColor = route.AccessibleOnly ? Palette.Green : Palette.Cyan;
                var pts = new Vector3[route.Nodes.Count];
                for (int i = 0; i < route.Nodes.Count; i++)
                {
                    _routeNodes.Add(route.Nodes[i]);
                    pts[i] = WorldPos(route.Nodes[i]);
                }

                _routeLine = MeshFactory.Line(_routeGroup, "ActiveRouteLine", pts, routeColor, 2.6f, false);
                _routeLine.useWorldSpace = true;

                for (int i = 0; i < _routeNodes.Count; i++)
                {
                    bool isEndpoint = (i == 0 || i == _routeNodes.Count - 1);
                    Color c = i == 0 ? Palette.Green : (i == _routeNodes.Count - 1 ? Palette.Yellow : routeColor);
                    float s = isEndpoint ? 8f : 4.5f;
                    var marker = MeshFactory.Box(_routeGroup, "RouteNode_" + i,
                        pts[i] + Vector3.up * 2f, new Vector3(s, s * 0.7f, s),
                        MeshFactory.Solid(c, 0.1f, 0.5f, 0.55f));
                    _routeMarkers.Add(marker);

                    string tag = i == 0 ? "起点: " + _routeNodes[i].name
                        : (i == _routeNodes.Count - 1 ? "终点: " + _routeNodes[i].name : _routeNodes[i].name);
                    var lbl = MeshFactory.Label(_routeGroup, tag, pts[i] + Vector3.up * 8.5f,
                        isEndpoint ? 5.2f : 3.8f, c);
                    _routeLabels.Add(lbl);
                }
            }

            UpdateVisualPositions();
        }

        private Vector3 WorldPos(GuidanceNodeDef n)
        {
            float off = _floors != null ? _floors.OffsetOf(n.level) : 0f;
            return n.Position + Vector3.up * (off + LineLift);
        }

        private void Update()
        {
            if (!_overlayEnabled) return;

            _animPhase += Time.deltaTime * 0.35f;
            UpdateVisualPositions();
            DrawAnimatedDots();
        }

        private void UpdateVisualPositions()
        {
            if (_floors == null) return;

            bool hasRouteOrSplit = (_routeGroup != null && _routeGroup.gameObject.activeSelf) ||
                                   (_splitGroup != null && _splitGroup.gameObject.activeSelf);

            for (int i = 0; i < _facilityMarkers.Count; i++)
            {
                var fm = _facilityMarkers[i];
                float off = _floors.OffsetOf(fm.Def.level);
                Vector3 p = fm.Def.Position + Vector3.up * off;
                if (fm.Marker != null) fm.Marker.transform.position = p + Vector3.up * 2.5f;
                if (fm.Label != null)
                {
                    fm.Label.transform.position = p + Vector3.up * (hasRouteOrSplit ? 6.0f : 7.5f);
                    fm.Label.transform.localScale = hasRouteOrSplit ? fm.BaseLabelScale * 0.58f : fm.BaseLabelScale;
                }
                bool vis = _floors.IsVisible(fm.Def.level);
                if (fm.Marker != null && fm.Marker.activeSelf != vis) fm.Marker.SetActive(vis);
                if (fm.Label != null && fm.Label.gameObject.activeSelf != vis) fm.Label.gameObject.SetActive(vis);
            }

            if (_routeLine != null && _routeNodes.Count >= 2)
            {
                for (int i = 0; i < _routeNodes.Count; i++)
                {
                    Vector3 wp = WorldPos(_routeNodes[i]);
                    _routeLine.SetPosition(i, wp);
                    if (i < _routeMarkers.Count && _routeMarkers[i] != null)
                        _routeMarkers[i].transform.position = wp + Vector3.up * 2f;
                    if (i < _routeLabels.Count && _routeLabels[i] != null)
                        _routeLabels[i].transform.position = wp + Vector3.up * 8.8f;
                }
            }

            if (_splitGroup != null && _splitGroup.gameObject.activeSelf && _splitBranches.Count > 0)
            {
                Vector3 op = WorldPos(_splitBranches[0].Start);
                if (_splitOriginMarker != null) _splitOriginMarker.transform.position = op + Vector3.up * 2.5f;
                if (_splitOriginLabel != null) _splitOriginLabel.transform.position = op + Vector3.up * 9.8f;

                for (int i = 0; i < _splitBranches.Count; i++)
                {
                    var br = _splitBranches[i];
                    Vector3 ep = WorldPos(br.End);
                    if (br.Line != null)
                    {
                        br.Line.SetPosition(0, op);
                        br.Line.SetPosition(1, ep);
                    }
                    if (br.EndMarker != null) br.EndMarker.transform.position = ep + Vector3.up * 2.5f;
                    if (br.Label != null) br.Label.transform.position = ep + Vector3.up * (8.2f + (i % 2) * 3.8f);
                }
            }
        }

        private void DrawAnimatedDots()
        {
            if (_dotMat == null || _mpb == null) return;

            if (_routeGroup != null && _routeGroup.gameObject.activeSelf && _routeNodes.Count >= 2)
            {
                Color c = _service != null && _service.ActiveRoute != null && _service.ActiveRoute.AccessibleOnly
                    ? Palette.Green : Palette.Cyan;
                int segCount = _routeNodes.Count - 1;
                for (int i = 0; i < RouteDots; i++)
                {
                    float t = Mathf.Repeat(_animPhase + (float)i / RouteDots, 1f);
                    float segPos = t * segCount;
                    int idx = Mathf.Min(segCount - 1, Mathf.FloorToInt(segPos));
                    float localT = segPos - idx;
                    Vector3 p = Vector3.Lerp(WorldPos(_routeNodes[idx]), WorldPos(_routeNodes[idx + 1]), localT);
                    _dotMatrices[i] = Matrix4x4.TRS(p + Vector3.up * 0.8f, Quaternion.identity, new Vector3(2.2f, 2.2f, 2.2f));
                }
                _mpb.SetColor("_Color", c);
                _mpb.SetColor("_EmissionColor", c * 0.8f);
                Graphics.DrawMeshInstanced(MeshFactory.PersonMesh, 0, _dotMat, _dotMatrices, RouteDots, _mpb);
            }
            else if (_splitGroup != null && _splitGroup.gameObject.activeSelf && _splitBranches.Count > 0)
            {
                for (int b = 0; b < _splitBranches.Count; b++)
                {
                    var br = _splitBranches[b];
                    Vector3 a = WorldPos(br.Start);
                    Vector3 e = WorldPos(br.End);
                    for (int i = 0; i < SplitDotsPerBranch; i++)
                    {
                        float t = Mathf.Repeat(_animPhase + (float)i / SplitDotsPerBranch, 1f);
                        Vector3 p = Vector3.Lerp(a, e, t);
                        _dotMatrices[i] = Matrix4x4.TRS(p + Vector3.up * 0.8f, Quaternion.identity, new Vector3(2.0f, 2.0f, 2.0f));
                    }
                    _mpb.SetColor("_Color", br.Color);
                    _mpb.SetColor("_EmissionColor", br.Color * 0.8f);
                    Graphics.DrawMeshInstanced(MeshFactory.PersonMesh, 0, _dotMat, _dotMatrices, SplitDotsPerBranch, _mpb);
                }
            }
        }
    }
}
