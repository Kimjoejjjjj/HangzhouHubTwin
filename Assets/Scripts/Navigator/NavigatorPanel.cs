using System;
using System.Text;
using HubTwin.Core;
using HubTwin.Guidance;
using HubTwin.Learning;
using HubTwin.UI;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.Navigator
{
    /// <summary>
    /// AI 智能导航员面板（替代旧学习答题 UI）：
    /// 2 个页签：[智能出行规划] / [API接口设置]。
    /// </summary>
    public class NavigatorPanel : MonoBehaviour
    {
        private NavigatorService _service;
        private GuidanceVisualizer _guidanceVis;
        private CameraRig _rig;
        private FloorController _floors;
        private Button _entryButton;
        private Action _onOpenNotify;

        private GameObject _panelRoot;
        private readonly Button[] _tabButtons = new Button[2];
        private readonly GameObject[] _tabRoots = new GameObject[2];
        private int _activeTab;

        // Tab 0
        private InputField _queryInput;
        private Text _greetingText;
        private readonly Button[] _planSelectBtns = new Button[3];
        private readonly Text[] _planTexts = new Text[3];

        // Tab 1
        private InputField _baseUrlInput;
        private InputField _modelInput;
        private InputField _apiKeyInput;
        private InputField _timeoutInput;
        private Toggle _onlineToggle;
        private Text _apiStatusText;
        private Coroutine _activePlanCoroutine;
        private Coroutine _activeApiTestCoroutine;
        private string _customApiStatus;

        public bool IsOpen { get { return _panelRoot != null && _panelRoot.activeSelf; } }

        public void Bind(RectTransform canvasRoot, NavigatorService service, GuidanceVisualizer guidanceVis,
            CameraRig rig, FloorController floors, Button entryButton, Action onOpenNotify = null)
        {
            _service = service;
            _guidanceVis = guidanceVis;
            _rig = rig;
            _floors = floors;
            _entryButton = entryButton;
            _onOpenNotify = onOpenNotify;

            BuildUi(canvasRoot);
            if (_service != null) _service.StateChanged += RefreshAll;
            SetTab(0);
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_service != null) _service.StateChanged -= RefreshAll;
        }

        public void ToggleOpen() { SetOpen(!IsOpen); }

        public void SetOpen(bool open)
        {
            if (open && _onOpenNotify != null) _onOpenNotify();
            if (_panelRoot != null && _panelRoot.activeSelf != open)
                _panelRoot.SetActive(open);
            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, open);
            if (open)
            {
                if (_service != null && _service.LastResponse == null)
                    _service.PlanFromQuery("我在西广场，带大件行李想去东广场坐长途大巴");
                RefreshAll();
            }
        }

        public void OpenWithQuery(string query, string startId = null, string endId = null)
        {
            SetOpen(true);
            SetTab(0);
            if (_queryInput != null) _queryInput.text = query;
            RequestPlan(query, startId, endId);
        }

        public void SetTab(int idx)
        {
            _activeTab = Mathf.Clamp(idx, 0, 1);
            for (int i = 0; i < 2; i++)
            {
                if (_tabRoots[i] != null) _tabRoots[i].SetActive(i == _activeTab);
                if (_tabButtons[i] != null) UiKit.SetButtonActive(_tabButtons[i], i == _activeTab);
            }
            RefreshAll();
        }

        private void BuildUi(RectTransform canvasRoot)
        {
            const float width = 460f;
            const float height = 680f;

            var panel = UiKit.Panel(canvasRoot, "NavigatorPanel", new Vector2(1f, 1f),
                new Vector2(-392f, -74f), new Vector2(width, height), Palette.Panel);
            var rt = panel.rectTransform;
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.55f));
            _panelRoot = panel.gameObject;

            UiKit.Label(rt, "NavHeader", "AI 智能导航员 / AI NAVIGATOR", 15, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(360f, 24f));
            UiKit.Button(rt, "NavClose", "×", new Vector2(1f, 1f), new Vector2(-12f, -10f),
                new Vector2(28f, 26f), delegate { SetOpen(false); }, 16);

            string[] tabs = { "智能出行规划", "API接口设置" };
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                _tabButtons[i] = UiKit.Button(rt, "NavTab" + i, tabs[i], new Vector2(0f, 1f),
                    new Vector2(14f + i * 219f, -42f), new Vector2(211f, 28f),
                    delegate { SetTab(idx); }, 13);
            }

            BuildPlanTab(rt);
            BuildApiTab(rt);
        }

        private void BuildPlanTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "NavTabPlan", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[0] = root.gameObject;

            _queryInput = CreateInput(root, "NavQueryInput", "输入您的位置与目的地（如：我想去西湖怎么走）",
                new Vector2(14f, -78f), new Vector2(334f, 34f));
            _queryInput.onEndEdit.AddListener(delegate(string text)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    RequestPlan(text);
            });
            UiKit.Button(root, "NavAskBtn", "智能规划", new Vector2(1f, 1f), new Vector2(-14f, -78f),
                new Vector2(90f, 34f), delegate { RequestPlan(_queryInput.text); }, 13);

            string[] quickLabels = { "去西湖怎么走", "换乘长途大巴", "去地下车库/网约车", "无障碍换乘地铁" };
            string[] quickQueries =
            {
                "我想去西湖怎么走",
                "我在西广场，带大件行李想去东广场坐长途大巴",
                "刚下即将进站的高铁，怎么去地下车库坐网约车？",
                "去地铁6号线哪条路无障碍且人少不挤？"
            };
            for (int i = 0; i < 4; i++)
            {
                string qq = quickQueries[i];
                int col = i % 2, row = i / 2;
                UiKit.Button(root, "NavQuick" + i, quickLabels[i], new Vector2(0f, 1f),
                    new Vector2(14f + col * 219f, -120f - row * 32f), new Vector2(213f, 28f),
                    delegate
                    {
                        _queryInput.text = qq;
                        RequestPlan(qq);
                    }, 12);
            }

            var greetCard = UiKit.Panel(root, "NavGreetCard", new Vector2(0f, 1f),
                new Vector2(14f, -188f), new Vector2(432f, 96f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
            _greetingText = UiKit.Label(greetCard.rectTransform, "NavGreetText", "-", 11, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(412f, 84f), TextAnchor.UpperLeft);
            _greetingText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _greetingText.verticalOverflow = VerticalWrapMode.Truncate;

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float y = -292f - i * 126f;
                var card = UiKit.Panel(root, "NavPlanCard" + i, new Vector2(0f, 1f),
                    new Vector2(14f, y), new Vector2(432f, 120f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
                _planTexts[i] = UiKit.Label(card.rectTransform, "PlanText" + i, "-", 11, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(412f, 78f), TextAnchor.UpperLeft);
                _planTexts[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                _planTexts[i].verticalOverflow = VerticalWrapMode.Truncate;
                _planSelectBtns[i] = UiKit.Button(card.rectTransform, "NavSelectPlan" + i, "选择此方案并三维导航",
                    new Vector2(0f, 0f), new Vector2(10f, 6f), new Vector2(412f, 28f),
                    delegate { ActivatePlan(idx); }, 12);
            }
        }

        private void BuildApiTab(RectTransform parent)
        {
            var root = UiKit.Rect(parent, "NavTabApi", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _tabRoots[1] = root.gameObject;

            UiKit.Label(root, "L1", "BaseUrl：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -84f), new Vector2(80f, 24f));
            _baseUrlInput = CreateInput(root, "NavBaseUrl", "https://api.openai.com/v1", new Vector2(98f, -84f), new Vector2(348f, 28f));

            UiKit.Label(root, "L2", "Model：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -120f), new Vector2(80f, 24f));
            _modelInput = CreateInput(root, "NavModel", "gpt-4o-mini", new Vector2(98f, -120f), new Vector2(348f, 28f));

            UiKit.Label(root, "L3", "ApiKey：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -156f), new Vector2(80f, 24f));
            _apiKeyInput = CreateInput(root, "NavApiKey", "留空则使用离线智能多路径引擎", new Vector2(98f, -156f), new Vector2(348f, 28f));
            _apiKeyInput.contentType = InputField.ContentType.Password;

            UiKit.Label(root, "L4", "超时(秒)：", 12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -192f), new Vector2(80f, 24f));
            _timeoutInput = CreateInput(root, "NavTimeout", "15", new Vector2(98f, -192f), new Vector2(100f, 28f));

            _onlineToggle = UiKit.Toggle(root, "NavOnlineToggle", "启用在线大模型（断网/无Key自动降级离线）", false,
                new Vector2(0f, 1f), new Vector2(14f, -230f), new Vector2(432f, 24f), null);

            UiKit.Button(root, "NavSaveApiBtn", "保存接口设置", new Vector2(0f, 1f),
                new Vector2(14f, -266f), new Vector2(432f, 32f), SaveApi, 13);

            UiKit.Button(root, "NavTestApiBtn", "测试API连接", new Vector2(0f, 1f),
                new Vector2(14f, -306f), new Vector2(211f, 30f), TestApiConnection, 12);
            UiKit.Button(root, "NavListModelsBtn", "查询可用模型", new Vector2(0f, 1f),
                new Vector2(235f, -306f), new Vector2(211f, 30f), QueryAvailableModels, 12);

            _apiStatusText = UiKit.Label(root, "NavApiStatus", "", 12, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -346f), new Vector2(432f, 200f), TextAnchor.UpperLeft);
            _apiStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _apiStatusText.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private static InputField CreateInput(RectTransform parent, string name, string placeholder, Vector2 pos, Vector2 size)
        {
            var img = UiKit.Panel(parent, name, new Vector2(0f, 1f), pos, size, new Color(0.08f, 0.16f, 0.25f, 1f));
            var input = img.gameObject.AddComponent<InputField>();
            var ph = UiKit.Label(img.rectTransform, "Placeholder", placeholder, 11, Palette.TextDim,
                new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(size.x - 16f, size.y - 8f), TextAnchor.UpperLeft);
            var txt = UiKit.Label(img.rectTransform, "Text", "", 12, Palette.TextMain,
                new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(size.x - 16f, size.y - 8f), TextAnchor.UpperLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            input.placeholder = ph;
            input.textComponent = txt;
            return input;
        }

        public void RequestPlan(string query, string startId = null, string endId = null)
        {
            if (_service == null) return;
            if (_activePlanCoroutine != null)
            {
                StopCoroutine(_activePlanCoroutine);
                _activePlanCoroutine = null;
            }

            _service.PlanFromQuery(query, startId, endId);
            if (!LlmClient.CanUseOnline(_service.Settings)) return;

            if (_greetingText != null)
                _greetingText.text = string.Format("⏳ 正在请求在线大模型 ({0}) 为您定制方案...", _service.Settings.model);

            string sys = _service.BuildSystemPrompt();
            float startTime = Time.realtimeSinceStartup;
            _activePlanCoroutine = StartCoroutine(LlmClient.PostChatCompletionCoroutine(_service.Settings, sys, query,
                _service.Settings.timeoutSeconds, delegate(bool ok, string resp, string err)
                {
                    _activePlanCoroutine = null;
                    float elapsed = Mathf.Max(0.1f, Time.realtimeSinceStartup - startTime);
                    if (ok && _service.TryApplyLlmJson(resp, query, elapsed, out _))
                    {
                        ActivatePlan(0);
                        RefreshAll();
                    }
                    else
                    {
                        string reason = ok ? "大模型返回格式非合法JSON" : (string.IsNullOrEmpty(err) ? "请求失败" : err);
                        if (_service.LastResponse != null)
                        {
                            _service.LastResponse.isOnlineSuccess = false;
                            _service.LastResponse.errorDetail = reason;
                        }
                        _customApiStatus = string.Format("<color=#FF6B6B>最近一次在线请求失败：{0}</color>", reason);
                        RefreshAll();
                    }
                }));
        }

        private LlmSettings BuildCurrentInputSettings()
        {
            float t = 15f;
            if (_timeoutInput != null) float.TryParse(_timeoutInput.text, out t);
            return new LlmSettings
            {
                baseUrl = _baseUrlInput != null ? _baseUrlInput.text.Trim() : "",
                model = _modelInput != null ? _modelInput.text.Trim() : "",
                apiKey = _apiKeyInput != null ? _apiKeyInput.text.Trim() : "",
                useOnlineLlm = true,
                timeoutSeconds = Mathf.Clamp(t, 3f, 60f)
            };
        }

        private void TestApiConnection()
        {
            if (_activeApiTestCoroutine != null) StopCoroutine(_activeApiTestCoroutine);
            var s = BuildCurrentInputSettings();
            if (_apiStatusText != null)
            {
                _customApiStatus = string.Format("⏳ 正在测试连接 {0} ({1})...", s.baseUrl, s.model);
                _apiStatusText.text = _customApiStatus;
            }
            float t0 = Time.realtimeSinceStartup;
            _activeApiTestCoroutine = StartCoroutine(LlmClient.PostChatCompletionCoroutine(
                s, "Reply with OK.", "ping", s.timeoutSeconds, delegate(bool ok, string resp, string err)
                {
                    _activeApiTestCoroutine = null;
                    int ms = Mathf.RoundToInt((Time.realtimeSinceStartup - t0) * 1000f);
                    if (ok && LlmClient.TryExtractContent(resp, out _))
                        _customApiStatus = string.Format("<color=#4DE08A>✅ 连接成功！模型响应正常（耗时 {0} ms）</color>", ms);
                    else
                        _customApiStatus = string.Format("<color=#FF6B6B>❌ 连接失败：{0}</color>", ok ? "响应解析失败" : err);
                    if (_apiStatusText != null) _apiStatusText.text = _customApiStatus;
                }));
        }

        private void QueryAvailableModels()
        {
            if (_activeApiTestCoroutine != null) StopCoroutine(_activeApiTestCoroutine);
            var s = BuildCurrentInputSettings();
            if (_apiStatusText != null)
            {
                _customApiStatus = "⏳ 正在查询可用模型列表...";
                _apiStatusText.text = _customApiStatus;
            }
            _activeApiTestCoroutine = StartCoroutine(LlmClient.GetModelsCoroutine(
                s, s.timeoutSeconds, delegate(bool ok, System.Collections.Generic.List<string> ids, string err)
                {
                    _activeApiTestCoroutine = null;
                    if (ok && ids != null && ids.Count > 0)
                        _customApiStatus = "<color=#4DE08A>可用模型：</color>\n" + string.Join("  |  ", ids.ToArray());
                    else
                        _customApiStatus = string.Format("<color=#FF6B6B>❌ 查询模型失败：{0}</color>", err);
                    if (_apiStatusText != null) _apiStatusText.text = _customApiStatus;
                }));
        }

        public void ActivatePlan(int idx)
        {
            if (_service == null) return;
            _service.SelectAndActivatePlan(idx);
            if (_guidanceVis != null) _guidanceVis.OverlayEnabled = true;
            if (_floors != null) _floors.SetExplode(1f);
            if (_rig != null && _service.LastResponse != null && idx < _service.LastResponse.Plans.Count)
            {
                var p = _service.LastResponse.Plans[idx];
                if (p.routeResult != null && p.routeResult.Success && p.routeResult.Nodes.Count > 0)
                {
                    var mid = p.routeResult.Nodes[p.routeResult.Nodes.Count / 2];
                    _rig.FocusOn(mid.Position + Vector3.up * (_floors != null ? _floors.OffsetOf(mid.level) : 0f), 320f);
                }
            }
        }

        private void SaveApi()
        {
            if (_service == null) return;
            float t = 15f;
            float.TryParse(_timeoutInput.text, out t);
            _service.SaveSettings(_baseUrlInput.text, _modelInput.text, _apiKeyInput.text, _onlineToggle.isOn, t);
            RefreshAll();
        }

        private void RefreshAll()
        {
            if (_panelRoot == null || _service == null) return;
            var r = _service.LastResponse;
            if (r != null && _greetingText != null)
            {
                if (r.isOnlineSuccess)
                    _greetingText.text = string.Format("<color=#4DE08A>[在线AI实时规划 · 耗时 {0:F1}s]</color> {1}", r.elapsedSeconds, r.voiceGreeting);
                else if (!string.IsNullOrEmpty(r.errorDetail))
                    _greetingText.text = string.Format("<color=#FF6B6B>[在线请求失败已自动降级离线引擎]</color> 原因：{0}\n{1}", r.errorDetail, r.voiceGreeting);
                else
                    _greetingText.text = r.voiceGreeting;

                for (int i = 0; i < 3; i++)
                {
                    bool has = i < r.Plans.Count;
                    if (_planTexts[i] != null && has)
                    {
                        var p = r.Plans[i];
                        string hex = p.themeColor == Palette.Green ? "#4DE08A" : (p.themeColor == Palette.Yellow ? "#FFB84D" : "#4DD8FF");
                        _planTexts[i].text = string.Format("<color={0}>{1}</color>（{2}）\n{3}", hex, p.title, p.tag, p.summary);
                        UiKit.SetButtonActive(_planSelectBtns[i], i == _service.SelectedPlanIndex);
                    }
                }
            }

            if (_baseUrlInput != null && string.IsNullOrEmpty(_baseUrlInput.text))
            {
                _baseUrlInput.text = _service.Settings.baseUrl;
                _modelInput.text = _service.Settings.model;
                if (_apiKeyInput != null) _apiKeyInput.text = _service.Settings.apiKey;
                _timeoutInput.text = _service.Settings.timeoutSeconds.ToString("F0");
                _onlineToggle.isOn = _service.Settings.useOnlineLlm;
            }
            if (_apiStatusText != null)
            {
                if (!string.IsNullOrEmpty(_customApiStatus))
                    _apiStatusText.text = _customApiStatus;
                else
                    _apiStatusText.text = LlmClient.CanUseOnline(_service.Settings)
                        ? string.Format("当前状态：在线大模型已就绪（超时 {0:F0}s，断网自动降级离线）", _service.Settings.timeoutSeconds)
                        : "当前状态：离线智能多路径引擎兜底中";
            }
        }
    }
}
