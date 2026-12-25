using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.View;
using UnityEngine;

namespace HubTwin.Evacuation
{
    /// <summary>
    /// 应急疏散三维叠加可视化：
    /// 1) 事件区域边界框与指示信标；
    /// 2) 疏散出口方向路径线；
    /// 3) 拥堵/受限节点颜色动态变化；
    /// 4) 基于 GPU Instancing 的疏散人流点数量与颜色随剩余人数/拥堵比变化；
    /// 5) 出口与受限通道状态标签。
    /// 默认在进入 Play 时隐藏，不干扰阶段 III 默认 F1–F6 视图与既有对象。
    /// </summary>
    public class EvacuationVisualizer : MonoBehaviour
    {
        private const int MaxDots = 120;
        private const int PathSampleDots = 36;
        private const float FloorLift = 0.75f;
        private const float RoofBeaconY = StationDimensions.RoofHighY + 1.8f;

        private EvacuationService _service;
        private SimulationRunner _sim;
        private FloorController _floors;

        private bool _overlayEnabled;
        public bool OverlayEnabled
        {
            get { return _overlayEnabled; }
            set
            {
                _overlayEnabled = value;
                if (_root != null && _root.gameObject.activeSelf != value)
                    _root.gameObject.SetActive(value);
            }
        }

        private Transform _root;
        private LineRenderer _eventBorder;
        private LineRenderer _roofRing;
        private GameObject _eventBeacon;
        private Material _eventBeaconMat;
        private TextMesh _eventLabel;
        private TextMesh _roofLabel;

        private sealed class ExitVisual
        {
            public string ZoneId;
            public int Level;
            public Vector3 Center;
            public LineRenderer Border;
            public LineRenderer RouteLine;
            public GameObject Beacon;
            public Material BeaconMat;
            public TextMesh Label;
            public Vector3[] Waypoints;
        }

        private readonly List<ExitVisual> _exits = new List<ExitVisual>();
        private readonly List<ExitVisual> _blockedZones = new List<ExitVisual>();
        private readonly List<ExitVisual> _assemblyZones = new List<ExitVisual>();
        private ParticleSystem _fireParticles;
        private ParticleSystem _smokeParticles;
        private string _builtScenarioId;

        private readonly Matrix4x4[] _dotMatrices = new Matrix4x4[MaxDots];
        private Vector3[] _zoneDotOffsets;
        private float[] _zoneDotPhases;
        private Material _dotMat;
        private MaterialPropertyBlock _mpb;

        public void Bind(EvacuationService service, SimulationRunner sim, FloorController floors)
        {
            _service = service;
            _sim = sim;
            _floors = floors;

            _root = new GameObject("EvacuationOverlay").transform;
            _root.SetParent(transform, false);
            _root.gameObject.SetActive(false);

            _mpb = new MaterialPropertyBlock();
            _dotMat = MeshFactory.Solid(Color.white, 0.05f, 0.35f, 0.45f);

            InitZoneDots();
            BuildReusableMarkers();

            if (_service != null)
            {
                _service.StateChanged += OnStateChanged;
                RebuildForScenario(_service.ActiveScenario);
            }
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= OnStateChanged;
        }

        private void OnStateChanged(EvacuationState state)
        {
            if (_service != null && _service.ActiveScenario != null &&
                _service.ActiveScenario.id != _builtScenarioId)
            {
                RebuildForScenario(_service.ActiveScenario);
            }
        }

        private void InitZoneDots()
        {
            int zoneDots = MaxDots - PathSampleDots;
            _zoneDotOffsets = new Vector3[zoneDots];
            _zoneDotPhases = new float[zoneDots];
            var rng = new System.Random(20261213);
            for (int i = 0; i < zoneDots; i++)
            {
                _zoneDotOffsets[i] = new Vector3(
                    (float)rng.NextDouble() * 2f - 1f,
                    0f,
                    (float)rng.NextDouble() * 2f - 1f);
                _zoneDotPhases[i] = (float)rng.NextDouble() * 100f;
            }
        }

        private void BuildReusableMarkers()
        {
            _eventBorder = MeshFactory.Line(_root, "EventZoneBorder",
                new Vector3[4], Palette.Cyan, 2.4f, true);

            _roofRing = MeshFactory.Line(_root, "EventRoofIndicator",
                BuildCirclePoints(Vector3.zero, 16f, 24), Palette.Cyan, 2.0f, true);

            _eventBeaconMat = new Material(Shader.Find("Standard"));
            _eventBeaconMat.EnableKeyword("_EMISSION");
            _eventBeacon = MeshFactory.Box(_root, "EventBeacon", Vector3.zero,
                new Vector3(6f, 8f, 6f), _eventBeaconMat);

            _eventLabel = MeshFactory.Label(_root, "事件区域", Vector3.zero, 6.5f, Palette.Cyan);
            _roofLabel = MeshFactory.Label(_root, "应急事件区", Vector3.zero, 8.0f, Palette.Cyan);

            _fireParticles = CreateFireParticleSystem(_root, "FireParticles", new Color(1f, 0.42f, 0.12f, 0.9f), 45, 4.5f, 6f);
            _smokeParticles = CreateFireParticleSystem(_root, "SmokeParticles", new Color(0.75f, 0.78f, 0.82f, 0.45f), 50, 7.5f, 12f);
        }

        private static ParticleSystem CreateFireParticleSystem(Transform parent, string name, Color color,
            int maxParticles, float startSize, float speed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.maxParticles = maxParticles;
            main.startLifetime = 2.2f;
            main.startSpeed = speed;
            main.startSize = startSize;
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 18f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 8f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader);
            mat.color = color;
            renderer.sharedMaterial = mat;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.SetActive(false);
            return ps;
        }

        private void ClearExits()
        {
            ClearVisualList(_exits);
            ClearVisualList(_blockedZones);
            ClearVisualList(_assemblyZones);
        }

        private static void ClearVisualList(List<ExitVisual> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var ex = list[i];
                if (ex.Border != null) Destroy(ex.Border.gameObject);
                if (ex.RouteLine != null) Destroy(ex.RouteLine.gameObject);
                if (ex.Beacon != null) Destroy(ex.Beacon);
                if (ex.Label != null) Destroy(ex.Label.gameObject);
            }
            list.Clear();
        }

        private void RebuildForScenario(EvacuationScenario scenario)
        {
            ClearExits();
            if (scenario == null)
            {
                _builtScenarioId = null;
                return;
            }
            _builtScenarioId = scenario.id;

            var eventZone = HubLayout.GetZone(scenario.eventZoneId);
            if (eventZone == null) return;

            for (int i = 0; i < scenario.exitZoneIds.Count; i++)
            {
                string exitId = scenario.exitZoneIds[i];
                var exitZone = HubLayout.GetZone(exitId);
                if (exitZone == null) continue;

                var border = MeshFactory.Line(_root, "ExitBorder_" + exitId,
                    new Vector3[4], Palette.Green, 2.0f, true);

                var waypoints = BuildWaypoints(eventZone, exitZone);
                var route = MeshFactory.Line(_root, "EvacRoute_" + exitId,
                    waypoints, Palette.Cyan, 2.8f, false);

                var bMat = new Material(Shader.Find("Standard"));
                bMat.EnableKeyword("_EMISSION");
                var beacon = MeshFactory.Box(_root, "ExitBeacon_" + exitId, Vector3.zero,
                    new Vector3(5f, 5f, 5f), bMat);

                var label = MeshFactory.Label(_root, exitZone.Name, Vector3.zero, 5.5f, Palette.TextMain);

                _exits.Add(new ExitVisual
                {
                    ZoneId = exitId,
                    Level = exitZone.Level,
                    Center = exitZone.Center,
                    Border = border,
                    RouteLine = route,
                    Beacon = beacon,
                    BeaconMat = bMat,
                    Label = label,
                    Waypoints = waypoints
                });
            }

            if (scenario.blockedZoneIds != null)
            {
                for (int i = 0; i < scenario.blockedZoneIds.Count; i++)
                {
                    string bId = scenario.blockedZoneIds[i];
                    var bz = HubLayout.GetZone(bId);
                    if (bz == null) continue;
                    var border = MeshFactory.Line(_root, "BlockedBorder_" + bId, new Vector3[4], Palette.Red, 2.4f, true);
                    var label = MeshFactory.Label(_root, "通道封控禁行 (" + bz.Name + ")", Vector3.zero, 5.5f, Palette.Red);
                    _blockedZones.Add(new ExitVisual
                    {
                        ZoneId = bId,
                        Level = bz.Level,
                        Center = bz.Center,
                        Border = border,
                        Label = label
                    });
                }
            }

            if (scenario.assemblyZoneIds != null)
            {
                for (int i = 0; i < scenario.assemblyZoneIds.Count; i++)
                {
                    string aId = scenario.assemblyZoneIds[i];
                    var az = HubLayout.GetZone(aId);
                    if (az == null) continue;
                    var border = MeshFactory.Line(_root, "AssemblyBorder_" + aId, new Vector3[4], Palette.Green, 2.4f, true);
                    var label = MeshFactory.Label(_root, "安全集结点 (" + az.Name + ")", Vector3.zero, 5.5f, Palette.Green);
                    _assemblyZones.Add(new ExitVisual
                    {
                        ZoneId = aId,
                        Level = az.Level,
                        Center = az.Center,
                        Border = border,
                        Label = label
                    });
                }
            }
        }

        private static Vector3[] BuildWaypoints(ZoneDef from, ZoneDef to)
        {
            if (from.Level == to.Level)
            {
                return new[]
                {
                    from.Center + Vector3.up * FloorLift,
                    to.Center + Vector3.up * FloorLift
                };
            }

            // 跨层出口（例如候车层 Level 1 -> 地下到达大厅 Level 2）：经南侧垂直换乘区衔接
            Vector3 portalTop = new Vector3(0f, HubLayout.FloorY(from.Level) + FloorLift, 116f);
            Vector3 portalBottom = new Vector3(0f, HubLayout.FloorY(to.Level) + FloorLift, 136f);
            return new[]
            {
                from.Center + Vector3.up * FloorLift,
                portalTop,
                portalBottom,
                to.Center + Vector3.up * FloorLift
            };
        }

        private void Update()
        {
            if (_service != null)
            {
                _service.Tick(Time.deltaTime);
            }
        }

        private void LateUpdate()
        {
            if (!_overlayEnabled || _service == null || _service.ActiveScenario == null)
            {
                if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
                SetFireParticlesActive(false, Vector3.zero);
                return;
            }

            if (_root != null && !_root.gameObject.activeSelf) _root.gameObject.SetActive(true);

            var scenario = _service.ActiveScenario;
            if (scenario.id != _builtScenarioId) RebuildForScenario(scenario);

            var state = _service.Current;
            var eventZone = HubLayout.GetZone(scenario.eventZoneId);
            if (eventZone == null) return;

            UpdateEventMarker(eventZone, scenario, state);
            UpdateExitMarkers(eventZone, scenario, state);
            UpdateZoneMarkers(_blockedZones, Palette.Red);
            UpdateZoneMarkers(_assemblyZones, Palette.Green);

            bool fireActive = scenario.IsFireScenario && (state.state != EvacuationRunState.Idle && state.state != EvacuationRunState.Reset || _service.IsReplaying);
            float evOff = _floors != null ? _floors.OffsetOf(eventZone.Level) : 0f;
            SetFireParticlesActive(fireActive, eventZone.Center + Vector3.up * (evOff + 2.5f));

            DrawEvacuationDots(eventZone, scenario, state);
        }

        private void SetFireParticlesActive(bool active, Vector3 worldPos)
        {
            UpdateParticle(_fireParticles, active, worldPos);
            UpdateParticle(_smokeParticles, active, worldPos + Vector3.up * 3f);
        }

        private static void UpdateParticle(ParticleSystem ps, bool active, Vector3 pos)
        {
            if (ps == null) return;
            ps.transform.position = pos;
            if (active)
            {
                if (!ps.gameObject.activeSelf) ps.gameObject.SetActive(true);
                if (!ps.isPlaying) ps.Play();
            }
            else
            {
                if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (ps.gameObject.activeSelf) ps.gameObject.SetActive(false);
            }
        }

        private void UpdateZoneMarkers(List<ExitVisual> list, Color color)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                var z = HubLayout.GetZone(item.ZoneId);
                if (z == null) continue;
                bool vis = _floors == null || _floors.IsVisible(item.Level);
                float off = _floors != null ? _floors.OffsetOf(item.Level) : 0f;
                float y = item.Center.y + off + FloorLift;
                if (item.Border != null)
                {
                    item.Border.gameObject.SetActive(vis);
                    if (vis)
                    {
                        float rx = z.RadiusX * 0.75f;
                        float rz = z.RadiusZ * 0.75f;
                        item.Border.SetPosition(0, new Vector3(z.Center.x - rx, y, z.Center.z - rz));
                        item.Border.SetPosition(1, new Vector3(z.Center.x + rx, y, z.Center.z - rz));
                        item.Border.SetPosition(2, new Vector3(z.Center.x + rx, y, z.Center.z + rz));
                        item.Border.SetPosition(3, new Vector3(z.Center.x - rx, y, z.Center.z + rz));
                        item.Border.startColor = color;
                        item.Border.endColor = color;
                    }
                }
                if (item.Label != null)
                {
                    item.Label.gameObject.SetActive(vis);
                    if (vis) item.Label.transform.position = new Vector3(z.Center.x, y + 6.5f, z.Center.z);
                }
            }
        }

        private void UpdateEventMarker(ZoneDef eventZone, EvacuationScenario scenario, EvacuationState state)
        {
            bool floorVisible = _floors == null || _floors.IsVisible(eventZone.Level);
            float offset = _floors != null ? _floors.OffsetOf(eventZone.Level) : 0f;
            float y = eventZone.Center.y + offset + FloorLift;
            Color c = ResolveEventColor(state);
            float pulse = state.isCongested ? (0.65f + 0.35f * Mathf.Sin(Time.time * 6f)) : 0.7f;

            _eventBorder.gameObject.SetActive(floorVisible);
            _eventBeacon.SetActive(floorVisible);
            _eventLabel.gameObject.SetActive(floorVisible);

            if (floorVisible)
            {
                float rx = eventZone.RadiusX * 0.85f;
                float rz = eventZone.RadiusZ * 0.85f;
                Vector3 center = new Vector3(eventZone.Center.x, y, eventZone.Center.z);
                _eventBorder.SetPosition(0, center + new Vector3(-rx, 0f, -rz));
                _eventBorder.SetPosition(1, center + new Vector3(rx, 0f, -rz));
                _eventBorder.SetPosition(2, center + new Vector3(rx, 0f, rz));
                _eventBorder.SetPosition(3, center + new Vector3(-rx, 0f, rz));
                SetLineColor(_eventBorder, c);

                _eventBeacon.transform.position = center + Vector3.up * 4.2f;
                _eventBeaconMat.color = c;
                _eventBeaconMat.SetColor("_EmissionColor", c * pulse);

                _eventLabel.transform.position = center + Vector3.up * 10.5f;
                _eventLabel.text = string.Format("事件区：{0} ({1}人)", eventZone.Name, state.remainingPeople);
                _eventLabel.color = c;
            }

            // 屋顶未被拆解且外壳显示时，在主屋面上方给出轻量级轮廓环提示，不遮挡站房主体
            bool showRoofPin = _floors != null && _floors.ShellVisible && _floors.CurrentExplode < 0.05f;
            _roofRing.gameObject.SetActive(showRoofPin);
            _roofLabel.gameObject.SetActive(showRoofPin);
            if (showRoofPin)
            {
                Vector3 topCenter = new Vector3(eventZone.Center.x, RoofBeaconY, eventZone.Center.z);
                var circle = BuildCirclePoints(topCenter, 18f, 24);
                _roofRing.positionCount = circle.Length;
                _roofRing.SetPositions(circle);
                SetLineColor(_roofRing, c);

                _roofLabel.transform.position = topCenter + Vector3.up * 5.0f;
                _roofLabel.text = state.isCongested
                    ? string.Format("应急拥堵：{0} → {1}", eventZone.Name, state.bottleneckZoneId)
                    : string.Format("应急演示：{0}（余{1}人）", eventZone.Name, state.remainingPeople);
                _roofLabel.color = c;
            }
        }

        private void UpdateExitMarkers(ZoneDef eventZone, EvacuationScenario scenario, EvacuationState state)
        {
            float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * 6f);
            bool eventVisible = _floors == null || _floors.IsVisible(eventZone.Level);
            float eventOffset = _floors != null ? _floors.OffsetOf(eventZone.Level) : 0f;

            for (int i = 0; i < _exits.Count; i++)
            {
                var ex = _exits[i];
                var exitZone = HubLayout.GetZone(ex.ZoneId);
                if (exitZone == null) continue;

                bool exitVisible = _floors == null || _floors.IsVisible(ex.Level);
                float exitOffset = _floors != null ? _floors.OffsetOf(ex.Level) : 0f;
                Color exitColor = ResolveExitColor(ex.ZoneId, scenario, state);

                ex.Border.gameObject.SetActive(exitVisible);
                ex.Beacon.SetActive(exitVisible);
                ex.Label.gameObject.SetActive(exitVisible);

                if (exitVisible)
                {
                    float y = exitZone.Center.y + exitOffset + FloorLift;
                    float rx = exitZone.RadiusX * 0.7f;
                    float rz = exitZone.RadiusZ * 0.7f;
                    Vector3 c = new Vector3(exitZone.Center.x, y, exitZone.Center.z);
                    ex.Border.SetPosition(0, c + new Vector3(-rx, 0f, -rz));
                    ex.Border.SetPosition(1, c + new Vector3(rx, 0f, -rz));
                    ex.Border.SetPosition(2, c + new Vector3(rx, 0f, rz));
                    ex.Border.SetPosition(3, c + new Vector3(-rx, 0f, rz));
                    SetLineColor(ex.Border, exitColor);

                    ex.Beacon.transform.position = c + Vector3.up * 2.8f;
                    ex.BeaconMat.color = exitColor;
                    bool isBottleneck = state.isCongested && state.bottleneckZoneId == ex.ZoneId;
                    ex.BeaconMat.SetColor("_EmissionColor", exitColor * (isBottleneck ? pulse * 1.4f : 0.65f));

                    ex.Label.transform.position = c + Vector3.up * 8.0f;
                    ex.Label.text = isBottleneck
                        ? string.Format("拥堵瓶颈：{0} ({1:F2})", exitZone.Name, state.bottleneckRatio)
                        : (scenario.restrictedZoneId == ex.ZoneId
                            ? string.Format("受限通道：{0}", exitZone.Name)
                            : string.Format("疏散出口：{0}", exitZone.Name));
                    ex.Label.color = exitColor;
                }

                bool routeVisible = eventVisible && exitVisible;
                ex.RouteLine.gameObject.SetActive(routeVisible);
                if (routeVisible)
                {
                    if (ex.Level == eventZone.Level)
                    {
                        ex.RouteLine.positionCount = 2;
                        ex.RouteLine.SetPosition(0, eventZone.Center + Vector3.up * (eventOffset + FloorLift));
                        ex.RouteLine.SetPosition(1, exitZone.Center + Vector3.up * (exitOffset + FloorLift));
                    }
                    else
                    {
                        ex.RouteLine.positionCount = 4;
                        ex.RouteLine.SetPosition(0, eventZone.Center + Vector3.up * (eventOffset + FloorLift));
                        ex.RouteLine.SetPosition(1, new Vector3(0f, eventZone.Center.y + eventOffset + FloorLift, 116f));
                        ex.RouteLine.SetPosition(2, new Vector3(0f, exitZone.Center.y + exitOffset + FloorLift, 136f));
                        ex.RouteLine.SetPosition(3, exitZone.Center + Vector3.up * (exitOffset + FloorLift));
                    }
                    Color routeColor = state.state == EvacuationRunState.Completed
                        ? Palette.Green
                        : (state.isCongested && state.bottleneckZoneId == ex.ZoneId ? Palette.Red : Palette.Cyan);
                    SetLineColor(ex.RouteLine, routeColor);
                }
            }
        }

        private void DrawEvacuationDots(ZoneDef eventZone, EvacuationScenario scenario, EvacuationState state)
        {
            if (_dotMat == null || state.initialPeople <= 0) return;

            bool eventVisible = _floors == null || _floors.IsVisible(eventZone.Level);
            if (!eventVisible) return;

            float ratio = Mathf.Clamp01((float)state.remainingPeople / state.initialPeople);
            int totalZoneDots = _zoneDotOffsets.Length;
            int activeZoneDots = Mathf.RoundToInt(totalZoneDots * ratio);
            if (state.remainingPeople > 0 && activeZoneDots < 4) activeZoneDots = 4;
            if (state.state == EvacuationRunState.Completed) activeZoneDots = 0;

            float eventOffset = _floors != null ? _floors.OffsetOf(eventZone.Level) : 0f;
            float baseY = eventZone.Center.y + eventOffset + 0.35f;
            var personScale = new Vector3(1.4f, 3.0f, 1.4f);
            float simT = state.simulationTime;

            int count = 0;
            for (int i = 0; i < activeZoneDots && count < MaxDots; i++)
            {
                Vector3 o = _zoneDotOffsets[i];
                float phase = _zoneDotPhases[i];
                float wx = eventZone.Center.x + o.x * (eventZone.RadiusX * 0.78f) + Mathf.Sin(simT * 2.2f + phase) * 1.6f;
                float wz = eventZone.Center.z + o.z * (eventZone.RadiusZ * 0.78f) + Mathf.Cos(simT * 1.9f + phase) * 1.6f;
                _dotMatrices[count++] = Matrix4x4.TRS(new Vector3(wx, baseY, wz), Quaternion.identity, personScale);
            }

            if ((state.state == EvacuationRunState.Running || state.state == EvacuationRunState.Paused) &&
                state.remainingPeople > 0 && _exits.Count > 0)
            {
                int perRoute = PathSampleDots / _exits.Count;
                for (int r = 0; r < _exits.Count; r++)
                {
                    var ex = _exits[r];
                    if (!ex.RouteLine.gameObject.activeSelf || ex.RouteLine.positionCount < 2) continue;
                    for (int k = 0; k < perRoute && count < MaxDots; k++)
                    {
                        float f = Mathf.Repeat(simT * 0.45f + (float)k / perRoute, 1f);
                        Vector3 pos = SampleLine(ex.RouteLine, f);
                        _dotMatrices[count++] = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(1.1f, 2.5f, 1.1f));
                    }
                }
            }

            if (count > 0)
            {
                _mpb.SetColor("_Color", ResolveEventColor(state));
                Graphics.DrawMeshInstanced(MeshFactory.PersonMesh, 0, _dotMat, _dotMatrices, count, _mpb,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
        }

        private static Color ResolveEventColor(EvacuationState state)
        {
            if (state.state == EvacuationRunState.Completed) return Palette.Green;
            if (state.state == EvacuationRunState.Idle || state.state == EvacuationRunState.Reset) return Palette.Cyan;
            if (state.isCongested) return Palette.Red;
            if (state.congestionThreshold > 0f && state.bottleneckRatio >= state.congestionThreshold * 0.75f)
                return Palette.Yellow;
            return Palette.Green;
        }

        private static Color ResolveExitColor(string exitZoneId, EvacuationScenario scenario, EvacuationState state)
        {
            if (state.state == EvacuationRunState.Completed) return Palette.Green;
            if (state.isCongested && state.bottleneckZoneId == exitZoneId) return Palette.Red;
            if (!string.IsNullOrEmpty(scenario.restrictedZoneId) && scenario.restrictedZoneId == exitZoneId)
                return Palette.Yellow;
            if (state.state == EvacuationRunState.Idle || state.state == EvacuationRunState.Reset) return Palette.Cyan;
            return Palette.Green;
        }

        private static Vector3 SampleLine(LineRenderer lr, float t)
        {
            int n = lr.positionCount;
            if (n <= 1) return n == 1 ? lr.GetPosition(0) : Vector3.zero;
            float total = 0f;
            for (int i = 0; i < n - 1; i++)
                total += Vector3.Distance(lr.GetPosition(i), lr.GetPosition(i + 1));
            if (total < 0.001f) return lr.GetPosition(0);
            float target = Mathf.Clamp01(t) * total;
            float acc = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 a = lr.GetPosition(i);
                Vector3 b = lr.GetPosition(i + 1);
                float seg = Vector3.Distance(a, b);
                if (acc + seg >= target || i == n - 2)
                {
                    float u = seg > 0.001f ? Mathf.Clamp01((target - acc) / seg) : 0f;
                    return Vector3.Lerp(a, b, u);
                }
                acc += seg;
            }
            return lr.GetPosition(n - 1);
        }

        private static void SetLineColor(LineRenderer lr, Color c)
        {
            if (lr == null) return;
            lr.startColor = c;
            lr.endColor = c;
            lr.sharedMaterial = MeshFactory.Unlit(c);
        }

        private static Vector3[] BuildCirclePoints(Vector3 center, float radius, int segments)
        {
            var pts = new Vector3[segments];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                pts[i] = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            return pts;
        }
    }
}
