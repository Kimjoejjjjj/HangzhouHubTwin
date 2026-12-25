using System;
using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.Guidance
{
    public class GuidanceService
    {
        private sealed class EdgeLink
        {
            public string TargetId;
            public float Distance;
            public bool IsAccessible;
            public string ChannelNote;
        }

        private SimulationRunner _sim;
        private GuidanceDataset _dataset;
        private readonly Dictionary<string, GuidanceNodeDef> _nodeMap = new Dictionary<string, GuidanceNodeDef>();
        private readonly Dictionary<string, List<EdgeLink>> _adj = new Dictionary<string, List<EdgeLink>>();
        private readonly List<GuidanceNodeDef> _primaryNodes = new List<GuidanceNodeDef>();

        public bool IsLoaded { get; private set; }
        public string LoadError { get; private set; }
        public string DataSourceNote
        {
            get
            {
                return _dataset != null && !string.IsNullOrEmpty(_dataset.dataSourceNote)
                    ? _dataset.dataSourceNote
                    : "仿真演示数据 · 公开资料近似建模（适用期：2026）";
            }
        }

        public IReadOnlyList<GuidanceNodeDef> PrimaryNodes { get { return _primaryNodes; } }
        public IReadOnlyList<TransferGuideDef> TransferGuides
        {
            get { return _dataset != null ? (IReadOnlyList<TransferGuideDef>)_dataset.transferGuides : Array.Empty<TransferGuideDef>(); }
        }
        public IReadOnlyList<FacilityDef> Facilities
        {
            get { return _dataset != null ? (IReadOnlyList<FacilityDef>)_dataset.facilities : Array.Empty<FacilityDef>(); }
        }
        public IReadOnlyList<ArrivalSplitBranchDef> ArrivalSplits
        {
            get { return _dataset != null ? (IReadOnlyList<ArrivalSplitBranchDef>)_dataset.arrivalSplits : Array.Empty<ArrivalSplitBranchDef>(); }
        }

        public GuidanceRouteResult ActiveRoute { get; private set; }
        public string SelectedTransferId { get; private set; }
        public string SelectedFacilityId { get; private set; }
        public bool ArrivalSplitActive { get; private set; }

        public event Action StateChanged;

        public void Initialize(SimulationRunner sim)
        {
            _sim = sim;
            _nodeMap.Clear();
            _adj.Clear();
            _primaryNodes.Clear();

            GuidanceDataset loaded;
            string err;
            if (!GuidanceConfigLoader.TryLoad(out loaded, out err))
            {
                IsLoaded = false;
                LoadError = err;
                _dataset = null;
                NotifyChanged();
                return;
            }

            _dataset = loaded;
            IsLoaded = true;
            LoadError = null;

            for (int i = 0; i < _dataset.nodes.Count; i++)
            {
                var n = _dataset.nodes[i];
                _nodeMap[n.id] = n;
                _adj[n.id] = new List<EdgeLink>();
                if (!n.id.StartsWith("N_"))
                    _primaryNodes.Add(n);
            }

            for (int i = 0; i < _dataset.edges.Count; i++)
            {
                var e = _dataset.edges[i];
                var a = _nodeMap[e.from];
                var b = _nodeMap[e.to];
                float dist = Vector3.Distance(a.Position, b.Position);
                _adj[e.from].Add(new EdgeLink
                {
                    TargetId = e.to,
                    Distance = dist,
                    IsAccessible = e.isAccessible,
                    ChannelNote = e.channelNote
                });
                _adj[e.to].Add(new EdgeLink
                {
                    TargetId = e.from,
                    Distance = dist,
                    IsAccessible = e.isAccessible,
                    ChannelNote = e.channelNote
                });
            }

            NotifyChanged();
        }

        public GuidanceNodeDef GetNode(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            GuidanceNodeDef n;
            return _nodeMap.TryGetValue(id, out n) ? n : null;
        }

        public FacilityDef GetFacility(string idOrZoneId)
        {
            if (_dataset == null || string.IsNullOrEmpty(idOrZoneId)) return null;
            for (int i = 0; i < _dataset.facilities.Count; i++)
            {
                if (_dataset.facilities[i].id == idOrZoneId) return _dataset.facilities[i];
            }
            for (int i = 0; i < _dataset.facilities.Count; i++)
            {
                if (_dataset.facilities[i].zoneId == idOrZoneId) return _dataset.facilities[i];
            }
            return null;
        }

        public TransferGuideDef GetTransferGuide(string id)
        {
            if (_dataset == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _dataset.transferGuides.Count; i++)
            {
                if (_dataset.transferGuides[i].id == id) return _dataset.transferGuides[i];
            }
            return null;
        }

        public GuidanceRouteResult ComputeRoute(string startId, string endId, bool accessibleOnly)
        {
            var res = new GuidanceRouteResult
            {
                AccessibleOnly = accessibleOnly,
                StartNodeId = startId,
                EndNodeId = endId
            };

            if (!IsLoaded)
            {
                res.Success = false;
                res.ErrorMessage = LoadError ?? "导乘数据未加载";
                return res;
            }

            if (string.IsNullOrEmpty(startId) || string.IsNullOrEmpty(endId) ||
                !_nodeMap.ContainsKey(startId) || !_nodeMap.ContainsKey(endId))
            {
                res.Success = false;
                res.ErrorMessage = "请选择有效的起点和终点";
                return res;
            }

            if (startId == endId)
            {
                res.Success = false;
                res.ErrorMessage = "起点与终点相同，无需规划路径";
                return res;
            }

            if (accessibleOnly && (!_nodeMap[startId].isAccessible || !_nodeMap[endId].isAccessible))
            {
                res.Success = false;
                res.ErrorMessage = "所选起终点包含非无障碍扶梯节点，无法生成无障碍路径";
                return res;
            }

            var dist = new Dictionary<string, float>();
            var prev = new Dictionary<string, string>();
            var prevEdge = new Dictionary<string, EdgeLink>();
            var unvisited = new List<string>();

            foreach (var kv in _nodeMap)
            {
                dist[kv.Key] = float.PositiveInfinity;
                unvisited.Add(kv.Key);
            }
            dist[startId] = 0f;

            while (unvisited.Count > 0)
            {
                int bestIdx = -1;
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < unvisited.Count; i++)
                {
                    float d = dist[unvisited[i]];
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0 || float.IsPositiveInfinity(bestDist)) break;

                string u = unvisited[bestIdx];
                unvisited.RemoveAt(bestIdx);
                if (u == endId) break;

                var links = _adj[u];
                for (int i = 0; i < links.Count; i++)
                {
                    var link = links[i];
                    if (accessibleOnly && (!link.IsAccessible || !_nodeMap[link.TargetId].isAccessible))
                        continue;

                    float alt = dist[u] + link.Distance;
                    if (alt < dist[link.TargetId])
                    {
                        dist[link.TargetId] = alt;
                        prev[link.TargetId] = u;
                        prevEdge[link.TargetId] = link;
                    }
                }
            }

            if (float.IsPositiveInfinity(dist[endId]))
            {
                res.Success = false;
                res.ErrorMessage = accessibleOnly
                    ? "所选起终点之间无可达无障碍路径，请改用最短路径或联系无障碍服务台"
                    : "所选起终点之间暂无连通路径";
                return res;
            }

            var pathIds = new List<string>();
            var edgesUsed = new List<EdgeLink>();
            string cur = endId;
            while (cur != null)
            {
                pathIds.Add(cur);
                if (cur == startId) break;
                EdgeLink el;
                if (prevEdge.TryGetValue(cur, out el)) edgesUsed.Add(el);
                string p;
                cur = prev.TryGetValue(cur, out p) ? p : null;
            }
            pathIds.Reverse();
            edgesUsed.Reverse();

            res.Success = true;
            res.TotalDistanceMeters = dist[endId];
            float walkSpeedMetersPerMin = accessibleOnly ? 55f : 70f;
            res.EstimatedMinutes = Mathf.Max(1, Mathf.CeilToInt(res.TotalDistanceMeters / walkSpeedMetersPerMin));

            for (int i = 0; i < pathIds.Count; i++)
                res.Nodes.Add(_nodeMap[pathIds[i]]);

            for (int i = 0; i < edgesUsed.Count; i++)
            {
                var fromNode = res.Nodes[i];
                var toNode = res.Nodes[i + 1];
                var e = edgesUsed[i];
                res.EdgeAccessibleFlags.Add(e.IsAccessible);

                string levelTag = fromNode.level == toNode.level
                    ? HubLayout.LevelNames[fromNode.level]
                    : string.Format("{0}→{1}", HubLayout.LevelNames[fromNode.level], HubLayout.LevelNames[toNode.level]);
                string accTag = e.IsAccessible ? "无障碍" : "扶梯";
                res.StepTexts.Add(string.Format("{0}. {1} → {2}（{3} · {4:F0}m · {5}）",
                    i + 1, fromNode.name, toNode.name, levelTag, e.Distance, accTag));
            }

            return res;
        }

        public GuidanceRouteResult PlanAndActivateRoute(string startId, string endId, bool accessibleOnly)
        {
            ArrivalSplitActive = false;
            ActiveRoute = ComputeRoute(startId, endId, accessibleOnly);
            NotifyChanged();
            return ActiveRoute;
        }

        public void ActivateRouteResult(GuidanceRouteResult res)
        {
            if (res == null) return;
            ArrivalSplitActive = false;
            ActiveRoute = res;
            NotifyChanged();
        }

        public GuidanceRouteResult ComputeComfortRoute(string startId, string endId,
            Func<string, float> getZoneDensity, HashSet<string> penaltyEdges = null)
        {
            var res = new GuidanceRouteResult { AccessibleOnly = true, StartNodeId = startId, EndNodeId = endId };
            if (!IsLoaded || string.IsNullOrEmpty(startId) || string.IsNullOrEmpty(endId) ||
                !_nodeMap.ContainsKey(startId) || !_nodeMap.ContainsKey(endId) || startId == endId)
                return ComputeRoute(startId, endId, true);

            var dist = new Dictionary<string, float>();
            var realDist = new Dictionary<string, float>();
            var prev = new Dictionary<string, string>();
            var prevEdge = new Dictionary<string, EdgeLink>();
            var unvisited = new List<string>();

            foreach (var kv in _nodeMap)
            {
                dist[kv.Key] = float.PositiveInfinity;
                realDist[kv.Key] = 0f;
                unvisited.Add(kv.Key);
            }
            dist[startId] = 0f;

            while (unvisited.Count > 0)
            {
                int bestIdx = -1;
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < unvisited.Count; i++)
                {
                    float d = dist[unvisited[i]];
                    if (d < bestDist) { bestDist = d; bestIdx = i; }
                }
                if (bestIdx < 0 || float.IsPositiveInfinity(bestDist)) break;
                string u = unvisited[bestIdx];
                unvisited.RemoveAt(bestIdx);
                if (u == endId) break;

                var links = _adj[u];
                for (int i = 0; i < links.Count; i++)
                {
                    var link = links[i];
                    if (!link.IsAccessible || !_nodeMap[link.TargetId].isAccessible) continue;
                    float density = getZoneDensity != null ? getZoneDensity(_nodeMap[link.TargetId].zoneId) : 0.25f;
                    float penalty = (penaltyEdges != null && (penaltyEdges.Contains(u + "->" + link.TargetId) || penaltyEdges.Contains(link.TargetId + "->" + u))) ? 1.45f : 1.0f;
                    float cost = link.Distance * (1f + 3.0f * density) * penalty;
                    float alt = dist[u] + cost;
                    if (alt < dist[link.TargetId])
                    {
                        dist[link.TargetId] = alt;
                        realDist[link.TargetId] = realDist[u] + link.Distance;
                        prev[link.TargetId] = u;
                        prevEdge[link.TargetId] = link;
                    }
                }
            }

            if (float.IsPositiveInfinity(dist[endId])) return ComputeRoute(startId, endId, true);

            var pathIds = new List<string>();
            var edgesUsed = new List<EdgeLink>();
            string cur = endId;
            while (cur != null)
            {
                pathIds.Add(cur);
                if (cur == startId) break;
                EdgeLink el;
                if (prevEdge.TryGetValue(cur, out el)) edgesUsed.Add(el);
                string p;
                cur = prev.TryGetValue(cur, out p) ? p : null;
            }
            pathIds.Reverse();
            edgesUsed.Reverse();

            res.Success = true;
            res.TotalDistanceMeters = realDist[endId];
            res.EstimatedMinutes = Mathf.Max(1, Mathf.CeilToInt(res.TotalDistanceMeters / 55f));
            for (int i = 0; i < pathIds.Count; i++) res.Nodes.Add(_nodeMap[pathIds[i]]);
            for (int i = 0; i < edgesUsed.Count; i++)
            {
                res.EdgeAccessibleFlags.Add(edgesUsed[i].IsAccessible);
                res.StepTexts.Add(string.Format("{0}. {1} → {2}（{3:F0}m · 错峰避堵）",
                    i + 1, res.Nodes[i].name, res.Nodes[i + 1].name, edgesUsed[i].Distance));
            }
            return res;
        }

        public void SelectTransferGuide(string guideId, bool alsoPlanRoute = true)
        {
            SelectedTransferId = guideId;
            var guide = GetTransferGuide(guideId);
            if (guide != null && alsoPlanRoute)
            {
                ArrivalSplitActive = false;
                ActiveRoute = ComputeRoute(guide.startNodeId, guide.endNodeId, false);
            }
            NotifyChanged();
        }

        public void SelectFacility(string facilityId)
        {
            SelectedFacilityId = facilityId;
            NotifyChanged();
        }

        public void SetArrivalSplitActive(bool active)
        {
            ArrivalSplitActive = active;
            if (active) ActiveRoute = null;
            NotifyChanged();
        }

        public void ClearAllVisuals()
        {
            ActiveRoute = null;
            ArrivalSplitActive = false;
            NotifyChanged();
        }

        public List<TrainState> QueryTrains(int maxCount = 8)
        {
            var list = new List<TrainState>();
            if (_sim == null || _sim.Current == null || _sim.Current.trains == null)
                return list;

            var src = _sim.Current.trains;
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i].status != (int)TrainStatus.Finished)
                    list.Add(src[i]);
            }
            if (list.Count == 0)
                list.AddRange(src);

            list.Sort(delegate(TrainState a, TrainState b)
            {
                int cmp = a.status.CompareTo(b.status);
                if (cmp != 0) return cmp;
                return string.Compare(a.arriveTime, b.arriveTime, StringComparison.Ordinal);
            });

            if (list.Count > maxCount)
                list.RemoveRange(maxCount, list.Count - maxCount);
            return list;
        }

        private void NotifyChanged()
        {
            if (StateChanged != null) StateChanged();
        }
    }
}
