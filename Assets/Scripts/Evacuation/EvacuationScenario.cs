using System;
using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.Evacuation
{
    /// <summary>应急疏散仿真运行状态枚举。</summary>
    public enum EvacuationRunState
    {
        Idle = 0,
        Running = 1,
        Paused = 2,
        Completed = 3,
        Reset = 4
    }

    /// <summary>单个应急疏散演示情景定义（对应 Resources/Evacuation/scenarios.json）。</summary>
    [Serializable]
    public class EvacuationScenario
    {
        public string id;
        public string displayName;
        public string eventType = "Surge";
        public string compareGroup;
        public string planLabel;
        public string eventZoneId;
        public int initialPeople;
        public List<string> exitZoneIds = new List<string>();
        public string restrictedZoneId;
        public string restrictedChannelNote;
        public List<string> blockedZoneIds = new List<string>();
        public List<string> assemblyZoneIds = new List<string>();
        public float channelCapacityPerMin;
        public float effectiveQueueCapacity;
        public float congestionThreshold;
        public string description;

        public bool HasRestriction
        {
            get { return !string.IsNullOrEmpty(restrictedZoneId); }
        }

        public bool IsFireScenario
        {
            get { return string.Equals(eventType, "Fire", StringComparison.OrdinalIgnoreCase); }
        }
    }

    [Serializable]
    public class EvacuationReplayFrame
    {
        public float simulationTime;
        public int evacuatedPeople;
        public int remainingPeople;
        public float progress;
        public string bottleneckZoneId;
        public float bottleneckRatio;
        public bool isCongested;
    }

    [Serializable]
    public class EvacuationScenarioSummary
    {
        public string scenarioId;
        public string planLabel;
        public string compareGroup;
        public int initialPeople;
        public int evacuatedPeople;
        public float durationMinutes;
        public float evacuationRate;
        public float peakBottleneckRatio;
        public string peakBottleneckZoneId;
        public bool completed;
    }

    public class EvacuationPlanComparison
    {
        public EvacuationScenarioSummary BaseSummary;
        public EvacuationScenarioSummary OptSummary;
        public float TimeSavedPercent;
        public float PeakCongestionDelta;
        public string RecommendationText;
    }

    [Serializable]
    public class EvacuationScenarioCatalog
    {
        public string notice;
        public List<EvacuationScenario> scenarios = new List<EvacuationScenario>();
    }

    /// <summary>应急疏散当前仿真步状态快照（独立于正常态势 HubSnapshot）。</summary>
    [Serializable]
    public class EvacuationState
    {
        public string scenarioId;
        public string scenarioName;
        public string eventZoneId;
        public string restrictedZoneId;
        public float simulationTime;       // 累计模拟耗时（模拟分钟）
        public int initialPeople;
        public int evacuatedPeople;
        public int remainingPeople;
        public float progress;             // 0..1
        public EvacuationRunState state;
        public string bottleneckZoneId;    // 无瓶颈时为 ""
        public float bottleneckRatio;      // 当前等待人数 / 通道有效容量
        public float congestionThreshold;
        public bool isCongested;
        public float channelCapacityPerMin;
        public float effectiveQueueCapacity;
        public float lastStepThroughput;   // 最近一仿真步通过人数

        public EvacuationState Clone()
        {
            return (EvacuationState)MemberwiseClone();
        }
    }

    /// <summary>情景加载与校验工具。读取失败时返回明确错误，不静默回退为空数据。</summary>
    public static class EvacuationScenarioLoader
    {
        public const string ResourcePath = "Evacuation/scenarios";

        public static List<EvacuationScenario> LoadFromResources(out string error)
        {
            error = null;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                error = string.Format("未能从 Resources/{0}.json 加载应急疏散情景文件。", ResourcePath);
                Debug.LogError("[Evacuation] " + error);
                return null;
            }

            if (string.IsNullOrEmpty(asset.text))
            {
                error = string.Format("应急疏散情景文件 Resources/{0}.json 内容为空。", ResourcePath);
                Debug.LogError("[Evacuation] " + error);
                return null;
            }

            EvacuationScenarioCatalog catalog;
            try
            {
                catalog = JsonUtility.FromJson<EvacuationScenarioCatalog>(asset.text);
            }
            catch (Exception ex)
            {
                error = string.Format("解析 Resources/{0}.json 失败：{1}", ResourcePath, ex.Message);
                Debug.LogError("[Evacuation] " + error);
                return null;
            }

            if (catalog == null || catalog.scenarios == null || catalog.scenarios.Count == 0)
            {
                error = string.Format("Resources/{0}.json 未包含任何有效情景。", ResourcePath);
                Debug.LogError("[Evacuation] " + error);
                return null;
            }

            var seenIds = new HashSet<string>();
            for (int i = 0; i < catalog.scenarios.Count; i++)
            {
                var s = catalog.scenarios[i];
                if (s == null || string.IsNullOrEmpty(s.id) || string.IsNullOrEmpty(s.eventZoneId) ||
                    s.initialPeople <= 0 || s.channelCapacityPerMin <= 0f || s.effectiveQueueCapacity <= 0f ||
                    s.congestionThreshold <= 0f || s.exitZoneIds == null || s.exitZoneIds.Count == 0)
                {
                    error = string.Format("情景索引 {0}（{1}）存在非法或缺失字段。", i, s == null ? "null" : s.id);
                    Debug.LogError("[Evacuation] " + error);
                    return null;
                }
                if (!seenIds.Add(s.id))
                {
                    error = string.Format("存在重复的应急情景 ID：{0}", s.id);
                    Debug.LogError("[Evacuation] " + error);
                    return null;
                }
            }

            Debug.Log(string.Format("[Evacuation] 情景数据加载成功：Resources/{0}.json，共 {1} 个情景。",
                ResourcePath, catalog.scenarios.Count));
            return catalog.scenarios;
        }
    }
}
