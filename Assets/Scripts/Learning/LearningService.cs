using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace HubTwin.Learning
{
    public class LearningService
    {
        private const string PrefBaseUrl = "HubTwin.Learning.BaseUrl";
        private const string PrefModel = "HubTwin.Learning.Model";
        private const string PrefUseOnline = "HubTwin.Learning.UseOnline";
        private const string PrefApiKey = "HubTwin.Learning.ApiKey";

        private KnowledgeGraphDataset _dataset;
        private readonly Dictionary<string, KnowledgeNodeDef> _nodeMap = new Dictionary<string, KnowledgeNodeDef>();
        private readonly HashSet<string> _usedStemKeys = new HashSet<string>();
        private readonly TrainingArchiveData _archive = new TrainingArchiveData();
        private int _questionSeq;

        public bool IsLoaded { get; private set; }
        public string LoadError { get; private set; }
        public LlmSettings Settings { get; private set; } = new LlmSettings();
        public IReadOnlyList<KnowledgeNodeDef> Nodes
        {
            get { return _dataset != null ? (IReadOnlyList<KnowledgeNodeDef>)_dataset.nodes : Array.Empty<KnowledgeNodeDef>(); }
        }
        public QuizQuestion CurrentQuestion { get; private set; }
        public QuizScoreResult LastScore { get; private set; }
        public TrainingArchiveData Archive { get { return _archive; } }

        public event Action StateChanged;

        public void Initialize()
        {
            LoadSettings();
            _nodeMap.Clear();
            _usedStemKeys.Clear();

            KnowledgeGraphDataset data;
            string err;
            if (!KnowledgeGraphLoader.TryLoad(out data, out err))
            {
                IsLoaded = false;
                LoadError = err;
                _dataset = null;
                NotifyChanged();
                return;
            }

            _dataset = data;
            IsLoaded = true;
            LoadError = null;
            for (int i = 0; i < _dataset.nodes.Count; i++)
                _nodeMap[_dataset.nodes[i].id] = _dataset.nodes[i];

            RebuildArchiveStats();
            NotifyChanged();
        }

        public void LoadSettings()
        {
            Settings.baseUrl = PlayerPrefs.GetString(PrefBaseUrl, "https://api.openai.com/v1");
            Settings.model = PlayerPrefs.GetString(PrefModel, "gpt-4o-mini");
            Settings.useOnlineLlm = PlayerPrefs.GetInt(PrefUseOnline, 0) == 1;
            Settings.apiKey = PlayerPrefs.GetString(PrefApiKey, "");
        }

        public void SaveSettings(string baseUrl, string model, string apiKey, bool useOnline)
        {
            Settings.baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.Trim();
            Settings.model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model.Trim();
            Settings.apiKey = apiKey == null ? "" : apiKey.Trim();
            Settings.useOnlineLlm = useOnline;

            PlayerPrefs.SetString(PrefBaseUrl, Settings.baseUrl);
            PlayerPrefs.SetString(PrefModel, Settings.model);
            PlayerPrefs.SetString(PrefApiKey, Settings.apiKey);
            PlayerPrefs.SetInt(PrefUseOnline, Settings.useOnlineLlm ? 1 : 0);
            PlayerPrefs.Save();
            NotifyChanged();
        }

        public KnowledgeNodeDef GetNode(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            KnowledgeNodeDef n;
            return _nodeMap.TryGetValue(id, out n) ? n : null;
        }

        public void RecordModuleVisit(string moduleName)
        {
            if (string.IsNullOrEmpty(moduleName)) return;
            if (!_archive.visitedModules.Contains(moduleName))
            {
                _archive.visitedModules.Add(moduleName);
                RebuildArchiveStats();
            }
        }

        /// <summary>供自动化验收脚本隔离培训档案目录，避免测试污染用户正式档案。</summary>
        public static string TestArchiveDirOverride;

        public static bool MatchesDomainFilter(string nodeDomain, string domainFilter)
        {
            if (string.IsNullOrEmpty(domainFilter) || domainFilter == "All") return true;
            string[] parts = domainFilter.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(nodeDomain, parts[i].Trim(), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public KnowledgeNodeDef PickCandidateNode(string domainFilter = "All")
        {
            if (!IsLoaded || _dataset == null || _dataset.nodes.Count == 0) return null;
            var candidates = new List<KnowledgeNodeDef>();
            for (int i = 0; i < _dataset.nodes.Count; i++)
            {
                if (MatchesDomainFilter(_dataset.nodes[i].domain, domainFilter))
                    candidates.Add(_dataset.nodes[i]);
            }
            if (candidates.Count == 0) candidates.AddRange(_dataset.nodes);
            return candidates[_questionSeq % candidates.Count];
        }

        public QuestionType NextCycledQuestionType()
        {
            QuestionType[] cycle = { QuestionType.Choice, QuestionType.Judge, QuestionType.ShortAnswer };
            return cycle[_questionSeq % cycle.Length];
        }

        public QuizQuestion GenerateNextQuestion(string domainFilter = "All", QuestionType? preferredType = null)
        {
            if (!IsLoaded || _dataset == null || _dataset.nodes.Count == 0) return null;

            var candidates = new List<KnowledgeNodeDef>();
            for (int i = 0; i < _dataset.nodes.Count; i++)
            {
                var n = _dataset.nodes[i];
                if (MatchesDomainFilter(n.domain, domainFilter))
                {
                    candidates.Add(n);
                }
            }
            if (candidates.Count == 0) candidates.AddRange(_dataset.nodes);

            QuestionType qType = preferredType.HasValue ? preferredType.Value : NextCycledQuestionType();

            KnowledgeNodeDef chosen = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                int idx = (_questionSeq + i) % candidates.Count;
                string key = candidates[idx].id + "_" + qType;
                if (!_usedStemKeys.Contains(key))
                {
                    chosen = candidates[idx];
                    _usedStemKeys.Add(key);
                    break;
                }
            }

            if (chosen == null)
            {
                _usedStemKeys.Clear();
                chosen = candidates[_questionSeq % candidates.Count];
                _usedStemKeys.Add(chosen.id + "_" + qType);
            }

            _questionSeq++;
            CurrentQuestion = BuildOfflineQuestion(chosen, qType);
            LastScore = null;
            NotifyChanged();
            return CurrentQuestion;
        }

        private QuizQuestion BuildOfflineQuestion(KnowledgeNodeDef node, QuestionType type)
        {
            string modeTag = LlmClient.CanUseOnline(Settings) ? "OnlineLLM(降级离线)" : "OfflineKG";
            var q = new QuizQuestion
            {
                questionId = "Q_" + _questionSeq,
                knowledgeId = node.id,
                domain = node.domain,
                type = type,
                mistakeTag = string.IsNullOrEmpty(node.mistakeTag) ? "概念混淆" : node.mistakeTag,
                keyPoints = new List<string>(node.keyFacts),
                explanation = node.summary + "（常见误区：" + node.commonMistake + "）",
                sourceMode = modeTag
            };

            if (type == QuestionType.Choice)
            {
                q.stem = string.Format("【单选·{0}】关于“{1}”，以下哪项描述符合枢纽运行规范？", DomainLabel(node.domain), node.title);
                string[] letters = { "A", "B", "C", "D" };
                int correctIdx = (_questionSeq - 1) % 4;
                string[] distractors =
                {
                    StripMistakePrefix(node.commonMistake),
                    "该环节仅在夜间停运时段生效，日常不启用",
                    "与三维空间楼层及区域容量无任何关联"
                };
                int dIdx = 0;
                for (int i = 0; i < 4; i++)
                {
                    string body = (i == correctIdx) ? node.summary : distractors[dIdx++];
                    q.options.Add(letters[i] + ". " + body);
                }
                q.standardAnswer = letters[correctIdx];
            }
            else if (type == QuestionType.Judge)
            {
                bool isTrue = ((_questionSeq - 1) % 2) == 0;
                q.stem = string.Format("【判断·{0}】{1}", DomainLabel(node.domain),
                    isTrue ? node.summary : StripMistakePrefix(node.commonMistake));
                q.options.Add("正确");
                q.options.Add("错误");
                q.standardAnswer = isTrue ? "正确" : "错误";
            }
            else
            {
                q.stem = string.Format("【简答·{0}】请结合杭州东站实际，简述“{1}”的核心机制或处理原则。",
                    DomainLabel(node.domain), node.title);
                q.standardAnswer = string.Join("；", node.keyFacts.ToArray());
            }

            return q;
        }

        private static string StripMistakePrefix(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string[] prefixes = { "概念混淆：", "流线记忆偏差：", "处置顺序错误：", "阈值误判：" };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (text.StartsWith(prefixes[i], StringComparison.Ordinal))
                    return text.Substring(prefixes[i].Length);
            }
            return text;
        }

        public void SetExternalQuestion(QuizQuestion q)
        {
            if (q == null) return;
            _questionSeq++;
            CurrentQuestion = q;
            LastScore = null;
            NotifyChanged();
        }

        public void ApplyExternalScore(QuizQuestion q, QuizScoreResult res)
        {
            if (q == null || res == null) return;
            LastScore = res;
            _archive.records.Add(new TrainingAttemptRecord
            {
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                knowledgeId = q.knowledgeId,
                domain = q.domain,
                questionType = q.type.ToString(),
                score = res.score,
                isCorrect = res.isCorrect,
                mistakeTag = res.isCorrect ? "" : q.mistakeTag
            });
            RebuildArchiveStats();
            NotifyChanged();
        }

        public QuizScoreResult SubmitAnswer(string userAnswer)
        {
            if (CurrentQuestion == null) return null;
            var q = CurrentQuestion;
            var node = GetNode(q.knowledgeId);
            string ans = userAnswer == null ? string.Empty : userAnswer.Trim();

            QuizScoreResult res;
            if (q.type == QuestionType.Choice || q.type == QuestionType.Judge)
            {
                bool ok = string.Equals(ans, q.standardAnswer, StringComparison.OrdinalIgnoreCase)
                          || (q.type == QuestionType.Choice && (
                              ans.StartsWith(q.standardAnswer + ".", StringComparison.OrdinalIgnoreCase) ||
                              ans.StartsWith(q.standardAnswer + "、", StringComparison.OrdinalIgnoreCase) ||
                              ans.StartsWith(q.standardAnswer + " ", StringComparison.OrdinalIgnoreCase) ||
                              q.standardAnswer.StartsWith(ans + ".", StringComparison.OrdinalIgnoreCase) ||
                              q.standardAnswer.StartsWith(ans + "、", StringComparison.OrdinalIgnoreCase)));
                res = new QuizScoreResult
                {
                    score = ok ? 100 : 0,
                    grade = ok ? "优秀" : "需加强",
                    confidence = 1.0f,
                    isCorrect = ok,
                    feedback = ok ? "回答正确！标准答案：" + q.standardAnswer : "回答有误。标准答案：" + q.standardAnswer,
                    mistakeAnalysis = ok ? "未命中错因，概念掌握准确。" : string.Format("命中错因【{0}】：{1}", q.mistakeTag, node != null ? node.commonMistake : q.explanation),
                    suggestion = ok ? "可继续挑战其他领域题目。" : "建议点击“回到三维场景复核”实地观察对应区域。",
                    modeUsed = "离线知识图谱"
                };
            }
            else
            {
                int matched = 0;
                int total = Mathf.Max(1, q.keyPoints.Count);
                for (int i = 0; i < q.keyPoints.Count; i++)
                {
                    if (ContainsKeyPoint(ans, q.keyPoints[i])) matched++;
                }
                int score = Mathf.RoundToInt((float)matched / total * 100f);
                string grade = score >= 85 ? "优秀" : (score >= 75 ? "良好" : (score >= 60 ? "及格" : "需加强"));
                bool ok = score >= 60;
                res = new QuizScoreResult
                {
                    score = score,
                    grade = grade,
                    confidence = 0.85f,
                    isCorrect = ok,
                    feedback = string.Format("要点覆盖 {0}/{1} 项，得分 {2} 分（{3}）。标准要点：{4}",
                        matched, total, score, grade, q.standardAnswer),
                    mistakeAnalysis = ok ? "核心要点覆盖较完整。" : string.Format("要点覆盖不足，可能存在【{0}】：{1}", q.mistakeTag, node != null ? node.commonMistake : q.explanation),
                    suggestion = ok ? "可结合三维场景进一步巩固空间位置。" : "建议对照标准要点补充记忆，并点击“回到三维场景复核”。",
                    modeUsed = "离线知识图谱"
                };
            }

            LastScore = res;
            _archive.records.Add(new TrainingAttemptRecord
            {
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                knowledgeId = q.knowledgeId,
                domain = q.domain,
                questionType = q.type.ToString(),
                score = res.score,
                isCorrect = res.isCorrect,
                mistakeTag = res.isCorrect ? "" : q.mistakeTag
            });
            RebuildArchiveStats();
            NotifyChanged();
            return res;
        }

        private static bool ContainsKeyPoint(string answer, string keyPoint)
        {
            if (string.IsNullOrWhiteSpace(answer) || string.IsNullOrWhiteSpace(keyPoint)) return false;
            if (answer.IndexOf(keyPoint, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            // 宽松关键词匹配：提取关键子词（>=2字符）
            string[] tokens = keyPoint.Split(new[] { '、', ' ', '(', ')', '（', '）', '/', '与', '和' }, StringSplitOptions.RemoveEmptyEntries);
            int hits = 0;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i].Length >= 2 && answer.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    hits++;
            }
            return tokens.Length > 0 && hits >= Mathf.CeilToInt(tokens.Length * 0.5f);
        }

        private void RebuildArchiveStats()
        {
            _archive.updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _archive.totalAttempts = _archive.records.Count;

            string[] domains = { "Overview", "Monitor", "Evacuation", "Guidance" };
            _archive.domainMastery.Clear();
            _archive.masteredKnowledgeIds.Clear();
            _archive.weakKnowledgeIds.Clear();
            _archive.recommendedRoutes.Clear();

            float totalScore = 0f;
            var kgScores = new Dictionary<string, List<int>>();
            for (int i = 0; i < _archive.records.Count; i++)
            {
                var r = _archive.records[i];
                totalScore += r.score;
                if (!kgScores.ContainsKey(r.knowledgeId)) kgScores[r.knowledgeId] = new List<int>();
                kgScores[r.knowledgeId].Add(r.score);
            }
            _archive.averageScore = _archive.totalAttempts > 0 ? totalScore / _archive.totalAttempts : 0f;

            for (int d = 0; d < domains.Length; d++)
            {
                string dom = domains[d];
                int cnt = 0, ok = 0;
                for (int i = 0; i < _archive.records.Count; i++)
                {
                    if (_archive.records[i].domain == dom)
                    {
                        cnt++;
                        if (_archive.records[i].isCorrect) ok++;
                    }
                }
                float pct = cnt > 0 ? (float)ok / cnt * 100f : 0f;
                _archive.domainMastery.Add(new DomainMasteryItem
                {
                    domain = dom,
                    totalAnswered = cnt,
                    correctCount = ok,
                    masteryPercent = pct
                });
                if (cnt == 0 || pct < 70f)
                {
                    _archive.recommendedRoutes.Add(string.Format("建议复训【{0}】领域知识点并完成对应三维操作演练", DomainLabel(dom)));
                }
            }

            foreach (var kv in kgScores)
            {
                float avg = 0f;
                for (int i = 0; i < kv.Value.Count; i++) avg += kv.Value[i];
                avg /= kv.Value.Count;
                if (avg >= 75f) _archive.masteredKnowledgeIds.Add(kv.Key);
                else _archive.weakKnowledgeIds.Add(kv.Key);
            }
        }

        public bool ExportArchive(out string jsonPath, out string csvPath, out string error)
        {
            jsonPath = null;
            csvPath = null;
            error = null;
            try
            {
                string dir = HubTwin.Core.HubPaths.ResolveExportDirectory("TrainingArchive", TestArchiveDirOverride);
                jsonPath = Path.Combine(dir, "training_archive.json");
                csvPath = Path.Combine(dir, string.Format("training_archive_{0}.csv", DateTime.Now.ToString("yyyyMMdd_HHmmss")));

                File.WriteAllText(jsonPath, JsonUtility.ToJson(_archive, true), new UTF8Encoding(false));

                var sb = new StringBuilder();
                sb.AppendLine("timestamp,knowledgeId,domain,questionType,score,isCorrect,mistakeTag");
                for (int i = 0; i < _archive.records.Count; i++)
                {
                    var r = _archive.records[i];
                    sb.AppendLine(string.Format("{0},{1},{2},{3},{4},{5},{6}",
                        r.timestamp, r.knowledgeId, r.domain, r.questionType, r.score, r.isCorrect, r.mistakeTag));
                }
                File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[Learning] 培训档案导出成功：" + jsonPath);
                return true;
            }
            catch (Exception ex)
            {
                error = "导出培训档案失败：" + ex.Message;
                Debug.LogError("[Learning] " + error);
                return false;
            }
        }

        public static string DomainLabel(string domain)
        {
            switch (domain)
            {
                case "Overview": return "空间布局";
                case "Monitor": return "态势监测";
                case "Overview+Monitor": return "总览与态势";
                case "Evacuation": return "应急疏散";
                case "Guidance": return "出行导乘";
                default: return "综合";
            }
        }

        private void NotifyChanged()
        {
            if (StateChanged != null) StateChanged();
        }
    }
}
