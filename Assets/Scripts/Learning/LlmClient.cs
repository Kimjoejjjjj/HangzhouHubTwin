using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace HubTwin.Learning
{
    /// <summary>
    /// OpenAI 兼容 /chat/completions 协议客户端与 JSON 解析器。
    /// 支持本地协议自测与无网/超时快速降级；禁止在代码中硬编码真实 API Key。
    /// </summary>
    public static class LlmClient
    {
        [Serializable]
        private class ChatMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class ChatRequest
        {
            public string model;
            public float temperature;
            public List<ChatMessage> messages = new List<ChatMessage>();
        }

        [Serializable]
        private class ChatChoice
        {
            public int index;
            public ChatMessage message;
        }

        [Serializable]
        private class ChatResponse
        {
            public List<ChatChoice> choices = new List<ChatChoice>();
        }

        [Serializable]
        private class LlmQuestionPayload
        {
            public string type;
            public string stem;
            public List<string> options = new List<string>();
            public string answer;
            public List<string> keyPoints = new List<string>();
            public string explanation;
        }

        [Serializable]
        private class LlmScorePayload
        {
            public int score;
            public string grade;
            public float confidence;
            public string feedback;
            public string mistakeAnalysis;
            public string suggestion;
        }

        public static string ResolveApiKey(LlmSettings settings)
        {
            if (settings != null && !string.IsNullOrWhiteSpace(settings.apiKey))
                return settings.apiKey.Trim();
            string env = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            return string.IsNullOrWhiteSpace(env) ? string.Empty : env.Trim();
        }

        public static bool CanUseOnline(LlmSettings settings)
        {
            return settings != null
                   && settings.useOnlineLlm
                   && !string.IsNullOrWhiteSpace(settings.baseUrl)
                   && !string.IsNullOrWhiteSpace(ResolveApiKey(settings));
        }

        public static string BuildChatRequestJson(string model, string systemPrompt, string userPrompt)
        {
            var req = new ChatRequest
            {
                model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model,
                temperature = 0.3f
            };
            req.messages.Add(new ChatMessage { role = "system", content = systemPrompt });
            req.messages.Add(new ChatMessage { role = "user", content = userPrompt });
            return JsonUtility.ToJson(req);
        }

        public static bool TryExtractContent(string rawResponseJson, out string content)
        {
            content = null;
            if (string.IsNullOrWhiteSpace(rawResponseJson)) return false;
            try
            {
                var resp = JsonUtility.FromJson<ChatResponse>(rawResponseJson);
                if (resp == null || resp.choices == null || resp.choices.Count == 0 || resp.choices[0].message == null)
                    return false;
                content = resp.choices[0].message.content;
                return !string.IsNullOrWhiteSpace(content);
            }
            catch
            {
                return false;
            }
        }

        private static string StripJsonFences(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return content;
            string s = content.Trim();
            if (s.StartsWith("```"))
            {
                int firstNl = s.IndexOf('\n');
                if (firstNl >= 0) s = s.Substring(firstNl + 1);
                int lastFence = s.LastIndexOf("```", StringComparison.Ordinal);
                if (lastFence >= 0) s = s.Substring(0, lastFence);
            }
            int l = s.IndexOf('{');
            int r = s.LastIndexOf('}');
            if (l >= 0 && r > l) s = s.Substring(l, r - l + 1);
            return s.Trim();
        }

        public static bool TryParseQuestionFromCompletion(string rawResponseJson, string knowledgeId, string domain, out QuizQuestion question)
        {
            question = null;
            string content;
            if (!TryExtractContent(rawResponseJson, out content)) return false;

            try
            {
                var p = JsonUtility.FromJson<LlmQuestionPayload>(StripJsonFences(content));
                if (p == null || string.IsNullOrWhiteSpace(p.stem) || string.IsNullOrWhiteSpace(p.answer))
                    return false;

                QuestionType qt = QuestionType.Choice;
                if (string.Equals(p.type, "Judge", StringComparison.OrdinalIgnoreCase)) qt = QuestionType.Judge;
                else if (string.Equals(p.type, "ShortAnswer", StringComparison.OrdinalIgnoreCase)) qt = QuestionType.ShortAnswer;

                question = new QuizQuestion
                {
                    questionId = Guid.NewGuid().ToString("N").Substring(0, 8),
                    knowledgeId = knowledgeId,
                    domain = domain,
                    type = qt,
                    stem = p.stem,
                    options = p.options ?? new List<string>(),
                    standardAnswer = p.answer,
                    keyPoints = p.keyPoints ?? new List<string>(),
                    explanation = p.explanation ?? string.Empty,
                    sourceMode = "OnlineLLM"
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryParseScoreFromCompletion(string rawResponseJson, out QuizScoreResult result)
        {
            result = null;
            string content;
            if (!TryExtractContent(rawResponseJson, out content)) return false;

            try
            {
                var p = JsonUtility.FromJson<LlmScorePayload>(StripJsonFences(content));
                if (p == null) return false;

                result = new QuizScoreResult
                {
                    score = Mathf.Clamp(p.score, 0, 100),
                    grade = string.IsNullOrWhiteSpace(p.grade) ? (p.score >= 60 ? "及格" : "需加强") : p.grade,
                    confidence = Mathf.Clamp01(p.confidence <= 0f ? 0.85f : p.confidence),
                    isCorrect = p.score >= 60,
                    feedback = p.feedback ?? string.Empty,
                    mistakeAnalysis = p.mistakeAnalysis ?? string.Empty,
                    suggestion = p.suggestion ?? string.Empty,
                    modeUsed = "在线大模型"
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static IEnumerator PostChatCompletionCoroutine(LlmSettings settings, string systemPrompt,
            string userPrompt, float timeoutSeconds, Action<bool, string, string> onDone)
        {
            if (!CanUseOnline(settings))
            {
                if (onDone != null) onDone(false, null, "未配置在线接口或 ApiKey");
                yield break;
            }

            string url = settings.baseUrl.TrimEnd('/') + "/chat/completions";
            string bodyJson = BuildChatRequestJson(settings.model, systemPrompt, userPrompt);
            byte[] bodyRaw = Encoding.UTF8.GetBytes(bodyJson);

            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + ResolveApiKey(settings));
                req.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (onDone != null) onDone(false, null, BuildHttpError(req));
                    yield break;
                }

                string respText = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                if (string.IsNullOrWhiteSpace(respText))
                {
                    if (onDone != null) onDone(false, null, "响应内容为空");
                    yield break;
                }

                if (onDone != null) onDone(true, respText, null);
            }
        }

        [Serializable]
        private class ModelEntry
        {
            public string id;
        }

        [Serializable]
        private class ModelsResponse
        {
            public List<ModelEntry> data = new List<ModelEntry>();
        }

        public static IEnumerator GetModelsCoroutine(LlmSettings settings, float timeoutSeconds,
            Action<bool, List<string>, string> onDone)
        {
            if (settings == null || string.IsNullOrWhiteSpace(settings.baseUrl) || string.IsNullOrWhiteSpace(ResolveApiKey(settings)))
            {
                if (onDone != null) onDone(false, null, "请先填写 BaseUrl 与 ApiKey");
                yield break;
            }

            string url = settings.baseUrl.TrimEnd('/') + "/models";
            using (var req = UnityWebRequest.Get(url))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Authorization", "Bearer " + ResolveApiKey(settings));
                req.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (onDone != null) onDone(false, null, BuildHttpError(req));
                    yield break;
                }

                string respText = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                var ids = new List<string>();
                try
                {
                    var parsed = JsonUtility.FromJson<ModelsResponse>(respText);
                    if (parsed != null && parsed.data != null)
                    {
                        for (int i = 0; i < parsed.data.Count && ids.Count < 8; i++)
                        {
                            if (!string.IsNullOrWhiteSpace(parsed.data[i].id))
                                ids.Add(parsed.data[i].id.Trim());
                        }
                    }
                }
                catch
                {
                    // ignore parse error, handled below
                }

                if (ids.Count == 0)
                {
                    if (onDone != null) onDone(false, null, "未解析到可用模型列表");
                    yield break;
                }

                if (onDone != null) onDone(true, ids, null);
            }
        }

        private static string BuildHttpError(UnityWebRequest req)
        {
            long code = req.responseCode;
            string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            if (!string.IsNullOrWhiteSpace(body))
            {
                body = body.Replace("\r", " ").Replace("\n", " ").Trim();
                if (body.Length > 140) body = body.Substring(0, 140) + "...";
                return code > 0 ? string.Format("HTTP {0}: {1}", code, body) : body;
            }
            return code > 0 ? string.Format("HTTP {0}: {1}", code, req.error ?? "请求失败") : (req.error ?? "网络请求失败");
        }
    }
}
