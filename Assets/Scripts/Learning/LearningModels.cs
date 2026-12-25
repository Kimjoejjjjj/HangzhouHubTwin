using System;
using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.Learning
{
    public enum QuestionType
    {
        Choice = 0,
        Judge = 1,
        ShortAnswer = 2
    }

    [Serializable]
    public class KnowledgeNodeDef
    {
        public string id;
        public string domain;          // Overview / Monitor / Evacuation / Guidance
        public string title;
        public string summary;
        public List<string> keyFacts = new List<string>();
        public string commonMistake;
        public string mistakeTag;
        public List<string> relatedIds = new List<string>();
        public string targetModule;    // Overview / Evacuation / Guidance
        public int viewIndex;
        public string zoneId;
        public float explodeLevel;
    }

    [Serializable]
    public class KnowledgeGraphDataset
    {
        public string version;
        public string notice;
        public List<KnowledgeNodeDef> nodes = new List<KnowledgeNodeDef>();
    }

    [Serializable]
    public class QuizQuestion
    {
        public string questionId;
        public string knowledgeId;
        public string domain;
        public QuestionType type;
        public string stem;
        public List<string> options = new List<string>();
        public string standardAnswer;
        public List<string> keyPoints = new List<string>();
        public string explanation;
        public string mistakeTag;
        public string sourceMode; // "OfflineKG" or "OnlineLLM"
    }

    [Serializable]
    public class QuizScoreResult
    {
        public int score;           // 0..100
        public string grade;        // 优秀 / 良好 / 及格 / 需加强
        public float confidence;    // 0..1
        public bool isCorrect;
        public string feedback;
        public string mistakeAnalysis;
        public string suggestion;
        public string modeUsed;     // "离线知识图谱" / "在线大模型"
    }

    [Serializable]
    public class LlmSettings
    {
        public string baseUrl = "https://api.openai.com/v1";
        public string model = "gpt-4o-mini";
        public string apiKey = "";
        public bool useOnlineLlm = false;
        public float timeoutSeconds = 2.0f;
    }

    [Serializable]
    public class DomainMasteryItem
    {
        public string domain;
        public int totalAnswered;
        public int correctCount;
        public float masteryPercent;
    }

    [Serializable]
    public class TrainingAttemptRecord
    {
        public string timestamp;
        public string knowledgeId;
        public string domain;
        public string questionType;
        public int score;
        public bool isCorrect;
        public string mistakeTag;
    }

    [Serializable]
    public class TrainingArchiveData
    {
        public string updatedAt;
        public int totalAttempts;
        public float averageScore;
        public List<string> visitedModules = new List<string>();
        public List<DomainMasteryItem> domainMastery = new List<DomainMasteryItem>();
        public List<string> masteredKnowledgeIds = new List<string>();
        public List<string> weakKnowledgeIds = new List<string>();
        public List<string> recommendedRoutes = new List<string>();
        public List<TrainingAttemptRecord> records = new List<TrainingAttemptRecord>();
    }

    public static class KnowledgeGraphLoader
    {
        public const string ResourcePath = "Learning/knowledge_graph";

        public static bool TryLoad(out KnowledgeGraphDataset dataset, out string error)
        {
            dataset = null;
            error = null;

            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                error = "未找到知识图谱文件 Resources/" + ResourcePath + ".json";
                Debug.LogError("[Learning] " + error);
                return false;
            }

            try
            {
                dataset = JsonUtility.FromJson<KnowledgeGraphDataset>(asset.text);
            }
            catch (Exception ex)
            {
                error = "知识图谱 JSON 解析失败：" + ex.Message;
                Debug.LogError("[Learning] " + error);
                return false;
            }

            if (dataset == null || dataset.nodes == null || dataset.nodes.Count < 16)
            {
                error = "知识图谱节点数量不足 16 个";
                Debug.LogError("[Learning] " + error);
                dataset = null;
                return false;
            }

            var ids = new HashSet<string>();
            for (int i = 0; i < dataset.nodes.Count; i++)
            {
                var n = dataset.nodes[i];
                if (n == null || string.IsNullOrEmpty(n.id) || string.IsNullOrEmpty(n.title) ||
                    n.keyFacts == null || n.keyFacts.Count == 0)
                {
                    error = "知识图谱存在空节点或缺少关键字段：" + (n == null ? "null" : n.id);
                    Debug.LogError("[Learning] " + error);
                    dataset = null;
                    return false;
                }
                if (!ids.Add(n.id))
                {
                    error = "知识图谱节点 ID 重复：" + n.id;
                    Debug.LogError("[Learning] " + error);
                    dataset = null;
                    return false;
                }
            }

            Debug.Log(string.Format("[Learning] 知识图谱加载成功（版本 {0}）：共 {1} 个知识点。",
                dataset.version, dataset.nodes.Count));
            return true;
        }
    }
}
