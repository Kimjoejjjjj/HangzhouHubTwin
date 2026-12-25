using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HubTwin.Core;
using HubTwin.UI;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.Learning
{
    /// <summary>
    /// AI 答题互动与培训档案面板（420×580）：
    /// 拆分为 [智能答题] / [学习画像与档案] / [接口设置] 三个紧凑页签。
    /// 默认关闭，与 EvacuationPanel、GuidancePanel 互斥显示。
    /// </summary>
    public class LearningPanel : MonoBehaviour
    {
        private LearningService _service;
        private CameraRig _rig;
        private FloorController _floors;
        private HudController _hud;
        private Button _entryButton;
        private Action _onOpenNotify;
        private Action<KnowledgeNodeDef> _onReview3D;

        private GameObject _panelRoot;
        private Text _errorText;
        private readonly Button[] _tabButtons = new Button[3];
        private readonly GameObject[] _tabRoots = new GameObject[3];
        private int _activeTab;

        // Tab 0: Quiz
        private readonly string[] _domains = { "All", "Overview+Monitor", "Overview", "Monitor", "Evacuation", "Guidance" };
        private int _domainIdx;
        private Text _domainLabel;
        private Text _stemText;
        private readonly Button[] _optionButtons = new Button[4];
        private readonly Text[] _optionLabels = new Text[4];
        private InputField _shortInput;
        private Button _submitShortBtn;
        private Text _feedbackText;
        private Button _review3DBtn;

        // Tab 1: Archive
        private Text _archiveText;
        private Text _exportStatusText;

        // Tab 2: Settings
        private InputField _baseUrlInput;
        private InputField _modelInput;
        private InputField _apiKeyInput;
        private Toggle _onlineToggle;
        private Text _settingsStatusText;

        public bool IsOpen { get { return _panelRoot != null && _panelRoot.activeSelf; } }

        public void Bind(RectTransform canvasRoot, LearningService service, CameraRig rig,
            FloorController floors, HudController hud, Button entryButton,
            Action onOpenNotify = null, Action<KnowledgeNodeDef> onReview3D = null)
        {
            _service = service;
            _rig = rig;
            _floors = floors;
            _hud = hud;
            _entryButton = entryButton;
            _onOpenNotify = onOpenNotify;
            _onReview3D = onReview3D;

            BuildUi(canvasRoot);
            if (_service != null)
                _service.StateChanged += RefreshAll;

            SetTab(0);
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= RefreshAll;
        }

        public void ToggleOpen()
        {
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            if (open && _onOpenNotify != null) _onOpenNotify();
            if (_panelRoot != null && _panelRoot.activeSelf != open)
                _panelRoot.SetActive(open);
            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, open && _activeTab == 1);

            if (open)
            {
                if (_service != null && _service.IsLoaded && _service.CurrentQuestion == null)
                    _service.GenerateNextQuestion(_domains[_domainIdx]);
                RefreshAll();
            }
        }

        public void OpenContextualQuiz(string domainFilter)
        {
            int targetIdx = 0;
            if (!string.IsNullOrEmpty(domainFilter))
            {
                for (int i = 0; i < _domains.Length; i++)
                {
                    if (string.Equals(_domains[i], domainFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIdx = i;
                        break;
                    }
                }
            }
            _domainIdx = targetIdx;
            SetTab(0);
            SetOpen(true);
            RequestNextQuestion();
        }

        public void OpenArchiveTab()
        {
            bool shouldOpen = !IsOpen || _activeTab != 1;
            if (!shouldOpen)
            {
                SetOpen(false);
                return;
            }
            SetTab(1);
            SetOpen(true);
        }

        public void SetTab(int index)
        {
            _activeTab = Mathf.Clamp(index, 0, 2);
            for (int i = 0; i < 3; i++)
            {
                if (_tabRoots[i] != null) _tabRoots[i].SetActive(i == _activeTab);
                if (_tabButtons[i] != null) UiKit.SetButtonActive(_tabButtons[i], i == _activeTab);
            }
            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, IsOpen && _activeTab == 1);
            RefreshAll();
        }

        private void BuildUi(RectTransform canvasRoot)
        {
            const float width = 420f;
            const float height = 620f;

            var panel = UiKit.Panel(canvasRoot, "LearningPanel", new Vector2(1f, 1f),
                new Vector2(-392f, -80f), new Vector2(width, height), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.55f));
            _panelRoot = panel.gameObject;

            UiKit.Label(rt, "LearnHeader", "学习测评与培训档案 / LEARNING", 15, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(340f, 24f));
            UiKit.Button(rt, "LearnClose", "×", new Vector2(1f, 1f), new Vector2(-12f, -10f),
                new Vector2(28f, 26f), delegate { SetOpen(false); }, 16);

            _errorText = UiKit.Label(rt, "LearnLoadError", "", 12, Palette.Red,
                new Vector2(0f, 1f), new Vector2(14f, -42f), new Vector2(392f, 36f), TextAnchor.UpperLeft);
            _errorText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _errorText.gameObject.SetActive(false);

            string[] tabs = { "智能答题", "学习画像与档案", "接口设置" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                _tabButtons[i] = UiKit.Button(rt, "LearnTab" + i, tabs[i], new Vector2(0f, 1f),
                    new Vector2(14f + i * 132f, -42f), new Vector2(126f, 28f),
                    delegate { SetTab(idx); }, 13);
            }

            BuildQuizTab(rt);
            BuildArchiveTab(rt);
            BuildSettingsTab(rt);

            UiKit.Label(rt, "LearnFooter", "双模式：在线 OpenAI 兼容 / 本地知识图谱离线引擎（演示教学数据）", 11, Palette.TextDim,
                new Vector2(0f, 0f), new Vector2(14f, 8f), new Vector2(392f, 18f));
        }

        private void BuildQuizTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "LearnTabQuiz", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[0] = root.gameObject;

            UiKit.Button(root, "LearnDomainPrev", "<", new Vector2(0f, 1f), new Vector2(14f, -78f),
                new Vector2(28f, 26f), delegate { CycleDomain(-1); }, 13);
            _domainLabel = UiKit.Label(root, "LearnDomainLabel", "主题：全部领域", 13, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(46f, -78f), new Vector2(150f, 26f), TextAnchor.MiddleCenter);
            UiKit.Button(root, "LearnDomainNext", ">", new Vector2(0f, 1f), new Vector2(200f, -78f),
                new Vector2(28f, 26f), delegate { CycleDomain(1); }, 13);

            UiKit.Button(root, "LearnNextBtn", "生成下一题", new Vector2(1f, 1f),
                new Vector2(-14f, -78f), new Vector2(130f, 26f), RequestNextQuestion, 13);

            var stemCard = UiKit.Panel(root, "StemCard", new Vector2(0f, 1f),
                new Vector2(14f, -110f), new Vector2(392f, 82f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _stemText = UiKit.Label(stemCard.rectTransform, "LearnStemText", "-", 13, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(372f, 70f), TextAnchor.UpperLeft);
            _stemText.horizontalOverflow = HorizontalWrapMode.Wrap;

            for (int i = 0; i < 4; i++)
            {
                int optIdx = i;
                var btn = UiKit.Button(root, "LearnOpt" + i, "-", new Vector2(0f, 1f),
                    new Vector2(14f, -198f - i * 54f), new Vector2(392f, 50f),
                    delegate { OnOptionClicked(optIdx); }, 11);
                var lbl = btn.GetComponentInChildren<Text>();
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.horizontalOverflow = HorizontalWrapMode.Wrap;
                lbl.verticalOverflow = VerticalWrapMode.Truncate;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 9;
                lbl.resizeTextMaxSize = 12;
                var lrt = lbl.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(10f, 3f);
                lrt.offsetMax = new Vector2(-10f, -3f);
                _optionButtons[i] = btn;
                _optionLabels[i] = lbl;
            }

            _shortInput = CreateInputField(root, "LearnShortInput", "请输入简答题作答要点...",
                new Vector2(14f, -198f), new Vector2(392f, 96f), true);
            _submitShortBtn = UiKit.Button(root, "LearnSubmitBtn", "提交作答", new Vector2(0f, 1f),
                new Vector2(14f, -304f), new Vector2(392f, 32f), OnSubmitShortClicked, 13);

            var fbCard = UiKit.Panel(root, "FeedbackCard", new Vector2(0f, 1f),
                new Vector2(14f, -418f), new Vector2(392f, 128f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _feedbackText = UiKit.Label(fbCard.rectTransform, "LearnFeedbackText", "作答后显示智能判分、错因解析与建议。", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(372f, 116f), TextAnchor.UpperLeft);
            _feedbackText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _review3DBtn = UiKit.Button(root, "LearnReview3DBtn", "回到三维场景复核", new Vector2(0f, 1f),
                new Vector2(14f, -554f), new Vector2(392f, 30f), OnReview3DClicked, 13);
        }

        private void BuildArchiveTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "LearnTabArchive", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[1] = root.gameObject;

            var card = UiKit.Panel(root, "ArchiveCard", new Vector2(0f, 1f),
                new Vector2(14f, -80f), new Vector2(392f, 400f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _archiveText = UiKit.Label(card.rectTransform, "LearnArchiveText", "-", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -10f), new Vector2(372f, 380f), TextAnchor.UpperLeft);
            _archiveText.horizontalOverflow = HorizontalWrapMode.Wrap;

            UiKit.Button(root, "LearnExportBtn", "导出培训档案 (JSON/CSV)", new Vector2(0f, 1f),
                new Vector2(14f, -490f), new Vector2(210f, 32f), OnExportArchiveClicked, 13);
            _exportStatusText = UiKit.Label(root, "LearnExportStatus", "", 11, Palette.Green,
                new Vector2(0f, 1f), new Vector2(232f, -490f), new Vector2(174f, 32f));
            _exportStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildSettingsTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "LearnTabSettings", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[2] = root.gameObject;

            UiKit.Label(root, "SetBaseLbl", "BaseUrl：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -84f), new Vector2(80f, 24f));
            _baseUrlInput = CreateInputField(root, "LearnBaseUrlInput", "https://api.openai.com/v1", new Vector2(98f, -84f), new Vector2(308f, 28f), false);

            UiKit.Label(root, "SetModelLbl", "Model：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -122f), new Vector2(80f, 24f));
            _modelInput = CreateInputField(root, "LearnModelInput", "gpt-4o-mini", new Vector2(98f, -122f), new Vector2(308f, 28f), false);

            UiKit.Label(root, "SetKeyLbl", "ApiKey：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -160f), new Vector2(80f, 24f));
            _apiKeyInput = CreateInputField(root, "LearnApiKeyInput", "留空则使用离线知识图谱引擎", new Vector2(98f, -160f), new Vector2(308f, 28f), false);
            _apiKeyInput.contentType = InputField.ContentType.Password;

            _onlineToggle = UiKit.Toggle(root, "LearnOnlineToggle", "启用在线 OpenAI 兼容接口（默认超时 2.0s 自动降级离线）", false,
                new Vector2(0f, 1f), new Vector2(14f, -200f), new Vector2(392f, 24f), null);

            UiKit.Button(root, "LearnSaveSettingsBtn", "保存接口设置", new Vector2(0f, 1f),
                new Vector2(14f, -236f), new Vector2(392f, 32f), OnSaveSettingsClicked, 13);

            _settingsStatusText = UiKit.Label(root, "LearnSettingsStatus", "", 12, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -280f), new Vector2(392f, 60f), TextAnchor.UpperLeft);
            _settingsStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private static InputField CreateInputField(RectTransform parent, string name, string placeholder,
            Vector2 pos, Vector2 size, bool multiLine)
        {
            var img = UiKit.Panel(parent, name, new Vector2(0f, 1f), pos, size, new Color(0.08f, 0.16f, 0.25f, 1f));
            var input = img.gameObject.AddComponent<InputField>();
            var ph = UiKit.Label(img.rectTransform, "Placeholder", placeholder, 12, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(size.x - 16f, size.y - 8f), TextAnchor.UpperLeft);
            var txt = UiKit.Label(img.rectTransform, "Text", "", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(size.x - 16f, size.y - 8f), TextAnchor.UpperLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            input.placeholder = ph;
            input.textComponent = txt;
            input.lineType = multiLine ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            return input;
        }

        private void CycleDomain(int delta)
        {
            _domainIdx = (_domainIdx + delta + _domains.Length) % _domains.Length;
            if (_service != null) _service.GenerateNextQuestion(_domains[_domainIdx]);
            RefreshAll();
        }

        private void OnOptionClicked(int optIdx)
        {
            if (_service == null || _service.CurrentQuestion == null) return;
            var q = _service.CurrentQuestion;
            if (optIdx < 0 || optIdx >= q.options.Count) return;
            string raw = q.options[optIdx] == null ? string.Empty : q.options[optIdx].Trim();
            string ans = raw;
            if (q.type == QuestionType.Choice && raw.Length >= 2)
            {
                char first = char.ToUpperInvariant(raw[0]);
                char second = raw[1];
                if (first >= 'A' && first <= 'D' && (second == '.' || second == '、' || second == ' ' || second == ')'))
                    ans = first.ToString();
            }
            _service.SubmitAnswer(ans);
        }

        public void RequestNextQuestion()
        {
            if (_service == null) return;
            string dom = _domains[_domainIdx];
            if (!LlmClient.CanUseOnline(_service.Settings))
            {
                _service.GenerateNextQuestion(dom);
                return;
            }

            if (_stemText != null) _stemText.text = "正在调用在线大模型出题...";
            var node = _service.PickCandidateNode(dom);
            var targetType = _service.NextCycledQuestionType();
            string typeName = targetType.ToString();
            string typeLabel = targetType == QuestionType.Judge ? "判断题"
                : (targetType == QuestionType.ShortAnswer ? "简答题" : "单选题");
            string optSpec = targetType == QuestionType.Choice
                ? "\"options\":[\"A....\",\"B....\",\"C....\",\"D....\"],\"answer\":\"A\""
                : (targetType == QuestionType.Judge
                    ? "\"options\":[\"正确\",\"错误\"],\"answer\":\"正确\""
                    : "\"options\":[],\"answer\":\"核心要点综述\"");
            string sys = "你是杭州东站数字孪生枢纽培训出题助手，请严格输出 JSON。";
            string usr = string.Format(
                "围绕知识点“{0}”（{1}）生成1道{2}，JSON格式：{{\"type\":\"{3}\",\"stem\":\"...\",{4},\"keyPoints\":[\"...\"],\"explanation\":\"...\"}}",
                node != null ? node.title : "枢纽运行", node != null ? node.summary : "", typeLabel, typeName, optSpec);
            float timeout = _service.Settings != null && _service.Settings.timeoutSeconds > 0f
                ? _service.Settings.timeoutSeconds : 2.0f;

            StartCoroutine(LlmClient.PostChatCompletionCoroutine(_service.Settings, sys, usr, timeout,
                delegate(bool ok, string resp, string err)
                {
                    if (ok && node != null && LlmClient.TryParseQuestionFromCompletion(resp, node.id, node.domain, out QuizQuestion q))
                    {
                        _service.SetExternalQuestion(q);
                    }
                    else
                    {
                        _service.GenerateNextQuestion(dom);
                        if (_feedbackText != null)
                            _feedbackText.text = "在线出题不可用（" + (err ?? "解析失败") + "），已自动降级为本地知识图谱出题。";
                    }
                }));
        }

        private void OnSubmitShortClicked()
        {
            if (_service == null || _shortInput == null) return;
            string ans = _shortInput.text;
            var q = _service.CurrentQuestion;
            if (q == null || !LlmClient.CanUseOnline(_service.Settings))
            {
                _service.SubmitAnswer(ans);
                return;
            }

            if (_feedbackText != null) _feedbackText.text = "正在调用在线大模型判分...";
            string sys = "你是杭州东站数字孪生枢纽培训阅卷助手，请严格输出 JSON。";
            string usr = string.Format("题目：{0}\n标准要点：{1}\n考生作答：{2}\n请输出JSON：{{\"score\":0-100,\"grade\":\"优秀/良好/及格/需加强\",\"confidence\":0.9,\"feedback\":\"...\",\"mistakeAnalysis\":\"...\",\"suggestion\":\"...\"}}",
                q.stem, q.standardAnswer, ans);
            float timeout = _service.Settings != null && _service.Settings.timeoutSeconds > 0f
                ? _service.Settings.timeoutSeconds : 2.0f;

            StartCoroutine(LlmClient.PostChatCompletionCoroutine(_service.Settings, sys, usr, timeout,
                delegate(bool ok, string resp, string err)
                {
                    if (ok && LlmClient.TryParseScoreFromCompletion(resp, out QuizScoreResult res))
                    {
                        _service.ApplyExternalScore(q, res);
                    }
                    else
                    {
                        var fallback = _service.SubmitAnswer(ans);
                        if (fallback != null && _feedbackText != null)
                            _feedbackText.text += "\n（在线判分不可用：" + (err ?? "解析失败") + "，已自动降级离线判分）";
                    }
                }));
        }

        public void OnReview3DClicked()
        {
            if (_service == null || _service.CurrentQuestion == null) return;
            var node = _service.GetNode(_service.CurrentQuestion.knowledgeId);
            if (node == null) return;

            SetOpen(false);
            if (_onReview3D != null) _onReview3D(node);
            if (_floors != null)
            {
                _floors.SetExplode(node.explodeLevel);
                var z = HubLayout.GetZone(node.zoneId);
                if (z != null) _floors.ToggleLevel(z.Level, true);
            }
            if (_rig != null)
            {
                var z = HubLayout.GetZone(node.zoneId);
                if (z != null)
                {
                    float off = _floors != null ? _floors.OffsetOf(z.Level) : 0f;
                    _rig.FocusOn(z.Center + Vector3.up * (off + 4f), 260f);
                }
            }
        }

        private void OnExportArchiveClicked()
        {
            if (_service == null) return;
            string jsonPath, csvPath, err;
            if (_service.ExportArchive(out jsonPath, out csvPath, out err))
            {
                if (_exportStatusText != null)
                {
                    _exportStatusText.color = Palette.Green;
                    _exportStatusText.text = "已导出：" + Path.GetFileName(jsonPath);
                }
            }
            else if (_exportStatusText != null)
            {
                _exportStatusText.color = Palette.Red;
                _exportStatusText.text = err;
            }
        }

        private void OnSaveSettingsClicked()
        {
            if (_service == null) return;
            _service.SaveSettings(_baseUrlInput.text, _modelInput.text, _apiKeyInput.text, _onlineToggle.isOn);
            if (_settingsStatusText != null)
            {
                bool onlineReady = LlmClient.CanUseOnline(_service.Settings);
                _settingsStatusText.text = onlineReady
                    ? "已保存：在线 OpenAI 兼容模式就绪（超时将自动降级离线）。"
                    : "已保存：当前使用本地知识图谱离线引擎。";
            }
        }

        private void RefreshAll()
        {
            if (_panelRoot == null || _service == null) return;
            if (!_service.IsLoaded)
            {
                _errorText.gameObject.SetActive(true);
                _errorText.text = "知识图谱加载失败：" + (_service.LoadError ?? "未知错误");
                return;
            }
            _errorText.gameObject.SetActive(false);

            if (_domainLabel != null)
                _domainLabel.text = "主题：" + (_domains[_domainIdx] == "All" ? "全部领域" : LearningService.DomainLabel(_domains[_domainIdx]));

            var q = _service.CurrentQuestion;
            if (q != null && _stemText != null)
            {
                _stemText.text = q.stem;
                bool isShort = q.type == QuestionType.ShortAnswer;
                for (int i = 0; i < 4; i++)
                {
                    bool show = !isShort && i < q.options.Count;
                    _optionButtons[i].gameObject.SetActive(show);
                    if (show) _optionLabels[i].text = q.options[i];
                }
                if (_shortInput != null) _shortInput.gameObject.SetActive(isShort);
                if (_submitShortBtn != null) _submitShortBtn.gameObject.SetActive(isShort);
            }

            var s = _service.LastScore;
            if (_feedbackText != null)
            {
                if (s == null)
                {
                    _feedbackText.text = "作答后显示智能判分、错因解析与建议。";
                }
                else
                {
                    _feedbackText.text = string.Format(
                        "得分：{0} 分（{1}） | 置信度：{2:F2} | 模式：{3}\n{4}\n错因分析：{5}\n建议：{6}",
                        s.score, s.grade, s.confidence, s.modeUsed, s.feedback, s.mistakeAnalysis, s.suggestion);
                }
            }

            if (_archiveText != null)
            {
                var a = _service.Archive;
                var sb = new StringBuilder();
                sb.AppendLine(string.Format("<color=#4DD8FF>学习者知识画像</color>（累计作答 {0} 题 · 均分 {1:F1}）", a.totalAttempts, a.averageScore));
                sb.AppendLine("已操作模块：" + (a.visitedModules.Count > 0 ? string.Join("、", a.visitedModules.ToArray()) : "暂无"));
                sb.AppendLine();
                for (int i = 0; i < a.domainMastery.Count; i++)
                {
                    var d = a.domainMastery[i];
                    sb.AppendLine(string.Format("· {0}：掌握度 {1:F0}%（{2}/{3}）",
                        LearningService.DomainLabel(d.domain), d.masteryPercent, d.correctCount, d.totalAnswered));
                }
                sb.AppendLine();
                sb.AppendLine("薄弱知识点：" + (a.weakKnowledgeIds.Count > 0 ? string.Join(", ", a.weakKnowledgeIds.ToArray()) : "暂无"));
                sb.AppendLine("再培训推荐路线：");
                for (int i = 0; i < a.recommendedRoutes.Count; i++)
                    sb.AppendLine("  " + (i + 1) + ". " + a.recommendedRoutes[i]);
                _archiveText.text = sb.ToString();
            }

            if (_baseUrlInput != null && string.IsNullOrEmpty(_baseUrlInput.text))
            {
                _baseUrlInput.text = _service.Settings.baseUrl;
                _modelInput.text = _service.Settings.model;
                _onlineToggle.isOn = _service.Settings.useOnlineLlm;
            }
        }
    }
}
