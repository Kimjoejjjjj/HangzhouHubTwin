using System;
using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.Guidance
{
    [Serializable]
    public class GuidanceNodeDef
    {
        public string id;
        public string name;
        public int level;
        public float x;
        public float y;
        public float z;
        public bool isAccessible;
        public string zoneId;

        public Vector3 Position
        {
            get { return new Vector3(x, y, z); }
        }
    }

    [Serializable]
    public class GuidanceEdgeDef
    {
        public string from;
        public string to;
        public bool isAccessible;
        public string channelNote;
    }

    [Serializable]
    public class TransferGuideDef
    {
        public string id;
        public string title;
        public string summary;
        public string startNodeId;
        public string endNodeId;
        public string focusZoneId;
        public List<string> steps = new List<string>();
    }

    [Serializable]
    public class FacilityDef
    {
        public string id;
        public string name;
        public string category;
        public int level;
        public string zoneId;
        public string locationDesc;
        public string serviceDesc;
        public string openHours;
        public float x;
        public float y;
        public float z;

        public Vector3 Position
        {
            get { return new Vector3(x, y, z); }
        }
    }

    [Serializable]
    public class ArrivalSplitBranchDef
    {
        public string targetNodeId;
        public string label;
        public int ratioPercent;
        public string note;
    }

    [Serializable]
    public class GuidanceDataset
    {
        public string version;
        public string dataSourceNote;
        public List<GuidanceNodeDef> nodes = new List<GuidanceNodeDef>();
        public List<GuidanceEdgeDef> edges = new List<GuidanceEdgeDef>();
        public List<TransferGuideDef> transferGuides = new List<TransferGuideDef>();
        public List<FacilityDef> facilities = new List<FacilityDef>();
        public List<ArrivalSplitBranchDef> arrivalSplits = new List<ArrivalSplitBranchDef>();
    }

    public class GuidanceRouteResult
    {
        public bool Success;
        public bool AccessibleOnly;
        public string StartNodeId;
        public string EndNodeId;
        public float TotalDistanceMeters;
        public int EstimatedMinutes;
        public string ErrorMessage;
        public readonly List<GuidanceNodeDef> Nodes = new List<GuidanceNodeDef>();
        public readonly List<string> StepTexts = new List<string>();
        public readonly List<bool> EdgeAccessibleFlags = new List<bool>();
    }

    public static class GuidanceConfigLoader
    {
        public const string ResourcePath = "Guidance/guidance_data";

        public static bool TryLoad(out GuidanceDataset dataset, out string error)
        {
            dataset = null;
            error = null;

            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                error = "未找到导乘配置文件 Resources/" + ResourcePath + ".json";
                Debug.LogError("[Guidance] " + error);
                return false;
            }

            try
            {
                dataset = JsonUtility.FromJson<GuidanceDataset>(asset.text);
            }
            catch (Exception ex)
            {
                error = "导乘 JSON 解析失败：" + ex.Message;
                Debug.LogError("[Guidance] " + error);
                return false;
            }

            if (dataset == null)
            {
                error = "导乘 JSON 反序列化结果为空";
                Debug.LogError("[Guidance] " + error);
                return false;
            }

            if (!Validate(dataset, out error))
            {
                dataset = null;
                Debug.LogError("[Guidance] 导乘配置校验失败：" + error);
                return false;
            }

            Debug.Log(string.Format("[Guidance] 导乘配置加载成功（版本 {0}）：节点 {1} 个，边 {2} 条，换乘引导 {3} 条，服务设施 {4} 类，到达分流分支 {5} 条。",
                dataset.version, dataset.nodes.Count, dataset.edges.Count,
                dataset.transferGuides.Count, dataset.facilities.Count, dataset.arrivalSplits.Count));
            return true;
        }

        private static bool Validate(GuidanceDataset data, out string error)
        {
            if (data.nodes == null || data.nodes.Count < 8)
            {
                error = "连通图节点数量不足";
                return false;
            }
            if (data.edges == null || data.edges.Count < 8)
            {
                error = "连通图边数量不足";
                return false;
            }
            if (data.transferGuides == null || data.transferGuides.Count < 4)
            {
                error = "换乘引导条目不足 4 条";
                return false;
            }
            if (data.facilities == null || data.facilities.Count < 8)
            {
                error = "服务设施条目不足 8 类";
                return false;
            }
            if (data.arrivalSplits == null || data.arrivalSplits.Count < 3)
            {
                error = "到达分流分支配置不足";
                return false;
            }

            var nodeIds = new HashSet<string>();
            for (int i = 0; i < data.nodes.Count; i++)
            {
                var n = data.nodes[i];
                if (n == null || string.IsNullOrEmpty(n.id) || string.IsNullOrEmpty(n.name))
                {
                    error = "存在空节点或缺少 id/name 的节点";
                    return false;
                }
                if (!nodeIds.Add(n.id))
                {
                    error = "节点 ID 重复：" + n.id;
                    return false;
                }
            }

            for (int i = 0; i < data.edges.Count; i++)
            {
                var e = data.edges[i];
                if (e == null || !nodeIds.Contains(e.from) || !nodeIds.Contains(e.to))
                {
                    error = "边引用了不存在的节点：" + (e == null ? "null" : e.from + " -> " + e.to);
                    return false;
                }
            }

            for (int i = 0; i < data.transferGuides.Count; i++)
            {
                var g = data.transferGuides[i];
                if (g == null || !nodeIds.Contains(g.startNodeId) || !nodeIds.Contains(g.endNodeId))
                {
                    error = "换乘引导引用了不存在的节点：" + (g == null ? "null" : g.id);
                    return false;
                }
            }

            for (int i = 0; i < data.arrivalSplits.Count; i++)
            {
                var s = data.arrivalSplits[i];
                if (s == null || !nodeIds.Contains(s.targetNodeId))
                {
                    error = "到达分流引用了不存在的目标节点：" + (s == null ? "null" : s.targetNodeId);
                    return false;
                }
            }

            error = null;
            return true;
        }
    }
}
