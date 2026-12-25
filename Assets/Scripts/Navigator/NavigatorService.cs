using System;
using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.Guidance;
using HubTwin.Learning;
using UnityEngine;

namespace HubTwin.Navigator
{
    /// <summary>
    /// AI 智能导航员核心服务：
    /// 结合全站导乘拓扑图（含大巴站、地下车库 P1/P2）+ 实时 ZoneFlow 客流密度 + 即将进站列车 TrainState，
    /// 生成专属语音风格导引词 + 3 套差异化方案（最短快捷 / 无障碍大件行李 / 错峰避堵舒适）。
    /// 支持 OpenAI 兼容在线接口（默认 15s 超时）与本地多策略引擎无缝兜底。
    /// </summary>
    public class NavigatorService
    {
        private const string PrefBaseUrl = "HubTwin.Nav.BaseUrl";
        private const string PrefModel = "HubTwin.Nav.Model";
        private const string PrefApiKey = "HubTwin.Nav.ApiKey";
        private const string PrefUseOnline = "HubTwin.Nav.UseOnline";
        private const string PrefTimeout = "HubTwin.Nav.Timeout";

        private static readonly HashSet<string> ValidNodeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Z_METRO_6_19", "Z_METRO", "Z_COACH", "Z_BUS", "Z_TAXI",
            "Z_PARK_P2", "Z_PARK", "Z_ARRIVE", "Z_CHECK", "Z_WAIT_A",
            "Z_WAIT_B", "Z_PLAT_W", "Z_PLAT_E", "Z_SQUARE_E", "Z_SQUARE_W"
        };

        [Serializable]
        private class LlmNavPlanDto
        {
            public string title;
            public string tag;
            public string startNodeId;
            public string endNodeId;
            public string routeMode;
            public string advice;
        }

        [Serializable]
        private class LlmNavResponseDto
        {
            public string greeting;
            public List<LlmNavPlanDto> plans = new List<LlmNavPlanDto>();
        }

        private SimulationRunner _sim;
        private GuidanceService _guidance;

        public LlmSettings Settings { get; private set; } = new LlmSettings();
        public NavigatorResponse LastResponse { get; private set; }
        public int SelectedPlanIndex { get; private set; }

        public event Action StateChanged;

        public void Initialize(SimulationRunner sim, GuidanceService guidance)
        {
            _sim = sim;
            _guidance = guidance;
            LoadSettings();
        }

        public void LoadSettings()
        {
            Settings.baseUrl = PlayerPrefs.GetString(PrefBaseUrl, "https://api.openai.com/v1");
            Settings.model = PlayerPrefs.GetString(PrefModel, "gpt-4o-mini");
            Settings.apiKey = PlayerPrefs.GetString(PrefApiKey, "");
            Settings.useOnlineLlm = PlayerPrefs.GetInt(PrefUseOnline, 0) == 1;
            Settings.timeoutSeconds = PlayerPrefs.GetFloat(PrefTimeout, 15f);
        }

        public void SaveSettings(string baseUrl, string model, string apiKey, bool useOnline, float timeoutSec = 15f)
        {
            Settings.baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.Trim();
            Settings.model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model.Trim();
            Settings.apiKey = apiKey == null ? "" : apiKey.Trim();
            Settings.useOnlineLlm = useOnline;
            Settings.timeoutSeconds = Mathf.Clamp(timeoutSec, 3f, 60f);

            PlayerPrefs.SetString(PrefBaseUrl, Settings.baseUrl);
            PlayerPrefs.SetString(PrefModel, Settings.model);
            PlayerPrefs.SetString(PrefApiKey, Settings.apiKey);
            PlayerPrefs.SetInt(PrefUseOnline, Settings.useOnlineLlm ? 1 : 0);
            PlayerPrefs.SetFloat(PrefTimeout, Settings.timeoutSeconds);
            PlayerPrefs.Save();
            NotifyChanged();
        }

        public string BuildSystemPrompt()
        {
            var sb = new StringBuilder();
            sb.AppendLine("你是杭州东站（Hangzhou East Railway Station）数字孪生平台的 AI 智能导航员，精通站内三维立体换乘与杭州全城及周边跨交通方式接驳。");
            sb.AppendLine("请根据用户自然语言问题，结合以下【站内15个合法三维节点】【实时各区客流密度】【实时列车动态】，规划站外+站内全链路换乘攻略，并严格输出合法 JSON（不要输出任何多余解释或 Markdown 以外的文字）。");
            sb.AppendLine();
            sb.AppendLine("【一、杭州东站 15 个核心三维可达节点 ID 与接驳职能】");
            sb.AppendLine("- Z_METRO_6_19：地铁6/19号线东广场站厅（19号线机场快线直达萧山国际机场、火车西站，2站至沈塘桥可换2号线去良渚；6号线直达奥体/滨江/之江/富阳）");
            sb.AppendLine("- Z_METRO：地铁1/4号线换乘站厅（站内出站免安检直达；1号线去武林广场/西湖龙翔桥/湘湖/下沙；4号线去钱江新城/市民中心/浦沿/池华街）");
            sb.AppendLine("- Z_COACH：东广场长途大巴站（发往乌镇、西塘、安吉、千岛湖、横店等跨市景区客运大巴）");
            sb.AppendLine("- Z_BUS：公交枢纽（市区常规公交与专线）");
            sb.AppendLine("- Z_TAXI：出租车上客区（官方出租车排队点）");
            sb.AppendLine("- Z_PARK_P2：地下网约车区P2（网约车专属上客点，方便走德胜/秋石/留石高架直达全城）");
            sb.AppendLine("- Z_PARK：社会停车场P1（私家车接送停车区）");
            sb.AppendLine("- Z_ARRIVE：出站到达大厅（下高铁出站旅客默认起点）");
            sb.AppendLine("- Z_CHECK：进站安检区");
            sb.AppendLine("- Z_WAIT_A：候车厅A区");
            sb.AppendLine("- Z_WAIT_B：候车厅B区");
            sb.AppendLine("- Z_PLAT_W：站台西段(1-7台)");
            sb.AppendLine("- Z_PLAT_E：站台东段(8-15台)");
            sb.AppendLine("- Z_SQUARE_E：东广场");
            sb.AppendLine("- Z_SQUARE_W：西广场");
            sb.AppendLine();
            sb.AppendLine("【二、当前各区域实时人流量与拥挤度】");
            if (_sim != null && _sim.Current != null && _sim.Current.zones != null && _sim.Current.zones.Count > 0)
            {
                for (int i = 0; i < _sim.Current.zones.Count; i++)
                {
                    var z = _sim.Current.zones[i];
                    sb.AppendFormat("- {0}：当前 {1} 人，拥挤度 {2:P0}\n", z.zoneId, z.currentCount, z.density);
                }
            }
            else
            {
                sb.AppendLine("- 暂无实时客流数据，默认按常规中等客流估算。");
            }
            sb.AppendLine();
            sb.AppendLine("【三、当前即将进站 / 正在检票的实时列车】");
            if (_sim != null && _sim.Current != null && _sim.Current.trains != null && _sim.Current.trains.Count > 0)
            {
                int shown = 0;
                for (int i = 0; i < _sim.Current.trains.Count && shown < 6; i++)
                {
                    var t = _sim.Current.trains[i];
                    if (t.status == (int)TrainStatus.Approaching || t.status == (int)TrainStatus.Dwelling)
                    {
                        sb.AppendFormat("- {0}次（{1}→{2}），停靠 {3} 站台\n",
                            t.trainNo, t.origin, t.destination, t.platform);
                        shown++;
                    }
                }
                if (shown == 0) sb.AppendLine("- 当前暂无即将进站列车。");
            }
            else
            {
                sb.AppendLine("- 暂无实时列车数据。");
            }
            sb.AppendLine();
            sb.AppendLine("【四、严格 JSON 输出格式要求】");
            sb.AppendLine("注意：startNodeId 与 endNodeId 必须填上述英文节点ID，但在 greeting、title、tag、advice 等面向旅客展示的中文文本中，请只使用自然的中文区域名称（如“出站到达大厅”、“候车厅B区”），不要在中文文案里夹带 Z_ARRIVE 等内部英文ID。");
            sb.AppendLine("请返回如下 JSON 结构（plans 必须包含 3 个差异化方案，分别映射到最合适的不同接驳口或路径模式）：");
            sb.AppendLine("{");
            sb.AppendLine("  \"greeting\": \"100~150字的自然亲切导航总建议（讲清推荐换乘思路与当前站内客流/车次提醒）\",");
            sb.AppendLine("  \"plans\": [");
            sb.AppendLine("    {");
            sb.AppendLine("      \"title\": \"方案一标题（如：方案一 · 19号线快线换2号线）\",");
            sb.AppendLine("      \"tag\": \"简短亮点标签（如：最快抵良渚 · 推荐）\",");
            sb.AppendLine("      \"startNodeId\": \"合法站内起点ID（出站去市区未指明位置时默认 Z_ARRIVE）\",");
            sb.AppendLine("      \"endNodeId\": \"合法站内目标节点ID（如 Z_METRO_6_19）\",");
            sb.AppendLine("      \"routeMode\": \"shortest 或 accessible 或 comfort\",");
            sb.AppendLine("      \"advice\": \"具体换乘与行走指引（如：站内步行至东广场6/19号线厅，乘19号线2站至沈塘桥换2号线直达良渚）\"");
            sb.AppendLine("    }");
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public bool TryApplyLlmJson(string rawOrContentJson, string queryText, float elapsedSeconds, out NavigatorResponse resp)
        {
            resp = null;
            if (string.IsNullOrWhiteSpace(rawOrContentJson)) return false;

            string content;
            if (!LlmClient.TryExtractContent(rawOrContentJson, out content))
                content = rawOrContentJson;

            string cleaned = StripJsonFences(content);
            LlmNavResponseDto dto = null;
            try
            {
                dto = JsonUtility.FromJson<LlmNavResponseDto>(cleaned);
            }
            catch
            {
                return false;
            }

            if (dto == null || dto.plans == null || dto.plans.Count == 0)
                return false;

            resp = new NavigatorResponse
            {
                queryText = string.IsNullOrWhiteSpace(queryText) ? "" : queryText.Trim(),
                voiceGreeting = string.IsNullOrWhiteSpace(dto.greeting)
                    ? "您好！我是杭州东站 AI 智能导航员，已为您定制 3 套实时立体换乘方案。"
                    : dto.greeting.Trim(),
                modeUsed = "在线大模型",
                isOnlineSuccess = true,
                elapsedSeconds = elapsedSeconds
            };

            Color[] colors = { Palette.Cyan, Palette.Green, Palette.Yellow };
            string[] defaultIds = { "PLAN_SHORTEST", "PLAN_ACCESSIBLE", "PLAN_COMFORT" };
            var usedEdges = new HashSet<string>();

            int count = Mathf.Min(3, dto.plans.Count);
            for (int i = 0; i < count; i++)
            {
                var pDto = dto.plans[i];
                string startId = SanitizeNodeId(pDto.startNodeId, "Z_ARRIVE");
                string endId = SanitizeNodeId(pDto.endNodeId, i == 0 ? "Z_METRO_6_19" : (i == 1 ? "Z_METRO" : "Z_PARK_P2"));
                if (startId == endId) startId = endId == "Z_ARRIVE" ? "Z_WAIT_A" : "Z_ARRIVE";

                string mode = string.IsNullOrWhiteSpace(pDto.routeMode) ? "shortest" : pDto.routeMode.Trim().ToLowerInvariant();
                GuidanceRouteResult route = ComputeRouteByMode(startId, endId, mode, usedEdges);
                if (route != null && route.Success) CollectEdges(route, usedEdges);

                float dist = route != null && route.Success ? route.TotalDistanceMeters : 0f;
                int mins = route != null && route.Success ? route.EstimatedMinutes : 0;
                float dens = EstimateRouteDensity(route);
                string advice = string.IsNullOrWhiteSpace(pDto.advice) ? "请按三维高亮路径前往对应接驳区。" : pDto.advice.Trim();

                string summaryText = route != null && route.Success
                    ? string.Format("站内步行 {0:F0}m（约 {1} 分钟 · 途经客流密度 {2:P0}）\n{3}", dist, mins, dens, advice)
                    : string.Format("{0}\n{1}", route != null ? route.ErrorMessage : "路径计算中", advice);

                resp.Plans.Add(new NavigatorPlan
                {
                    planId = defaultIds[i],
                    title = string.IsNullOrWhiteSpace(pDto.title) ? ("方案 " + (i + 1)) : pDto.title.Trim(),
                    tag = string.IsNullOrWhiteSpace(pDto.tag) ? "AI 推荐" : pDto.tag.Trim(),
                    startNodeId = startId,
                    endNodeId = endId,
                    routeMode = mode,
                    advice = advice,
                    distanceMeters = dist,
                    estimatedMinutes = mins,
                    avgDensity = dens,
                    themeColor = colors[i],
                    routeResult = route,
                    summary = summaryText
                });
            }

            LastResponse = resp;
            SelectedPlanIndex = 0;
            NotifyChanged();
            return true;
        }

        private GuidanceRouteResult ComputeRouteByMode(string startId, string endId, string mode, HashSet<string> usedEdges)
        {
            if (_guidance == null) return null;
            if (mode == "accessible") return _guidance.ComputeRoute(startId, endId, true);
            if (mode == "comfort") return _guidance.ComputeComfortRoute(startId, endId, GetZoneDensity, usedEdges);
            return _guidance.ComputeRoute(startId, endId, false);
        }

        private static string SanitizeNodeId(string rawId, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(rawId))
            {
                string trimmed = rawId.Trim().ToUpperInvariant();
                if (ValidNodeIds.Contains(trimmed)) return trimmed;
                foreach (var v in ValidNodeIds)
                {
                    if (trimmed.Contains(v) || v.Contains(trimmed)) return v;
                }
            }
            return fallback;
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

        public NavigatorResponse PlanFromQuery(string queryText, string overrideStart = null, string overrideEnd = null)
        {
            string q = string.IsNullOrWhiteSpace(queryText) ? "我在候车厅A区，想去地铁换乘厅" : queryText.Trim();
            string startId = overrideStart;
            string endId = overrideEnd;
            if (string.IsNullOrEmpty(startId) || string.IsNullOrEmpty(endId))
                ParseEndpoints(q, out startId, out endId);

            var resp = new NavigatorResponse
            {
                queryText = q,
                modeUsed = LlmClient.CanUseOnline(Settings) ? "在线大模型（离线兜底就绪）" : "离线智能多路径引擎",
                isOnlineSuccess = false
            };

            string trainHint = BuildTrainHint();
            var startNode = _guidance != null ? _guidance.GetNode(startId) : null;
            var endNode = _guidance != null ? _guidance.GetNode(endId) : null;
            string sName = startNode != null ? startNode.name : startId;
            string eName = endNode != null ? endNode.name : endId;

            if (_guidance != null)
            {
                // 识别杭州高频站外目的地，生成跨交通方式 3 套差异化接驳方案
                if (TryBuildHangzhouOfflinePlans(q, startId, trainHint, resp))
                {
                    LastResponse = resp;
                    SelectedPlanIndex = 0;
                    NotifyChanged();
                    return resp;
                }

                resp.voiceGreeting = string.Format("您好！我是杭州东站 AI 智能导航员。已为您规划从【{0}】前往【{1}】的 3 套实时出行方案。{2}",
                    sName, eName, trainHint);

                // 方案一：最短快捷方案
                var rShort = _guidance.ComputeRoute(startId, endId, false);
                float dShort = EstimateRouteDensity(rShort);
                resp.Plans.Add(new NavigatorPlan
                {
                    planId = "PLAN_SHORTEST",
                    title = "方案一 · 最短快捷方案",
                    tag = "优先扶梯 · 距离最短",
                    startNodeId = startId,
                    endNodeId = endId,
                    routeMode = "shortest",
                    advice = "沿主通道扶梯快速通行。",
                    distanceMeters = rShort.Success ? rShort.TotalDistanceMeters : 0f,
                    estimatedMinutes = rShort.Success ? rShort.EstimatedMinutes : 0,
                    avgDensity = dShort,
                    themeColor = Palette.Cyan,
                    routeResult = rShort,
                    summary = rShort.Success
                        ? string.Format("站内步行 {0:F0}m（约 {1} 分钟 · 途经客流密度 {2:P0}）\n沿主通道扶梯快速前往{3}。", rShort.TotalDistanceMeters, rShort.EstimatedMinutes, dShort, eName)
                        : rShort.ErrorMessage
                });

                // 方案二：无障碍 / 大件行李方案
                var rAcc = _guidance.ComputeRoute(startId, endId, true);
                float dAcc = EstimateRouteDensity(rAcc);
                resp.Plans.Add(new NavigatorPlan
                {
                    planId = "PLAN_ACCESSIBLE",
                    title = "方案二 · 无障碍 / 大件行李方案",
                    tag = "全程垂梯与平坡 · 零台阶",
                    startNodeId = startId,
                    endNodeId = endId,
                    routeMode = "accessible",
                    advice = "全程无障碍垂梯与平坡通道。",
                    distanceMeters = rAcc.Success ? rAcc.TotalDistanceMeters : 0f,
                    estimatedMinutes = rAcc.Success ? rAcc.EstimatedMinutes : 0,
                    avgDensity = dAcc,
                    themeColor = Palette.Green,
                    routeResult = rAcc,
                    summary = rAcc.Success
                        ? string.Format("站内步行 {0:F0}m（约 {1} 分钟 · 途经客流密度 {2:P0}）\n使用无障碍垂梯与平坡直达{3}。", rAcc.TotalDistanceMeters, rAcc.EstimatedMinutes, dAcc, eName)
                        : rAcc.ErrorMessage
                });

                // 方案三：错峰避堵舒适方案（基于实时客流密度加权 + 多样性惩罚绕行）
                var usedEdges = new HashSet<string>();
                CollectEdges(rShort, usedEdges);
                CollectEdges(rAcc, usedEdges);
                var rComfort = _guidance.ComputeComfortRoute(startId, endId, GetZoneDensity, usedEdges);
                float dComf = EstimateRouteDensity(rComfort);
                resp.Plans.Add(new NavigatorPlan
                {
                    planId = "PLAN_COMFORT",
                    title = "方案三 · 错峰避堵舒适方案",
                    tag = "智能绕行低密度接驳区",
                    startNodeId = startId,
                    endNodeId = endId,
                    routeMode = "comfort",
                    advice = "智能绕行高密度拥堵区。",
                    distanceMeters = rComfort.Success ? rComfort.TotalDistanceMeters : 0f,
                    estimatedMinutes = rComfort.Success ? rComfort.EstimatedMinutes : 0,
                    avgDensity = dComf,
                    themeColor = Palette.Yellow,
                    routeResult = rComfort,
                    summary = rComfort.Success
                        ? string.Format("站内步行 {0:F0}m（约 {1} 分钟 · 避堵后密度 {2:P0}）\n绕行低客流通道前往{3}。", rComfort.TotalDistanceMeters, rComfort.EstimatedMinutes, dComf, eName)
                        : rComfort.ErrorMessage
                });
            }

            LastResponse = resp;
            SelectedPlanIndex = 0;
            NotifyChanged();
            return resp;
        }

        private bool TryBuildHangzhouOfflinePlans(string q, string startId, string trainHint, NavigatorResponse resp)
        {
            if (q.Contains("良渚") || q.Contains("火车西站") || q.Contains("西站") || q.Contains("萧山机场") || q.Contains("机场"))
            {
                string dest = q.Contains("良渚") ? "良渚" : (q.Contains("机场") ? "萧山国际机场" : "杭州西站");
                resp.voiceGreeting = string.Format("您好！前往【{0}】推荐优先在东广场乘地铁19号线快线（可直达机场/西站，或2站至沈塘桥换2号线去良渚），也可选择1/4号线换乘或地下P2网约车直达。{1}", dest, trainHint);
                AddOfflinePlan(resp, "PLAN_SHORTEST", "方案一 · 19号线快线换乘", "最快直达 · 推荐", startId, "Z_METRO_6_19", "shortest", Palette.Cyan,
                    dest == "良渚" ? "步行至东广场6/19号线厅，乘19号线2站至沈塘桥换2号线直达良渚。" : "步行至东广场6/19号线厅，乘19号线机场快线直达" + dest + "。");
                AddOfflinePlan(resp, "PLAN_ACCESSIBLE", "方案二 · 1/4号线无障碍换乘", "站内免安检 · 垂梯", startId, "Z_METRO", "accessible", Palette.Green,
                    "经无障碍垂梯至1/4号线换乘厅，乘1号线至凤起路换2号线前往。");
                AddOfflinePlan(resp, "PLAN_COMFORT", "方案三 · 地下P2网约车直达", "门到门 · 舒适避堵", startId, "Z_PARK_P2", "comfort", Palette.Yellow,
                    "步行至地下网约车区P2上车，经留石/德胜高架直达" + dest + "。");
                return true;
            }
            if (q.Contains("西湖") || q.Contains("龙翔桥") || q.Contains("武林") || q.Contains("钱江新城") || q.Contains("市民中心") || q.Contains("滨江"))
            {
                resp.voiceGreeting = string.Format("您好！前往杭州市区核心商圈/景区，地铁1/4号线站内出站免安检直达最为快捷，也可选择6号线或地下P2网约车。{0}", trainHint);
                AddOfflinePlan(resp, "PLAN_SHORTEST", "方案一 · 地铁1/4号线直达", "站内免安检 · 推荐", startId, "Z_METRO", "shortest", Palette.Cyan,
                    "步行至1/4号线换乘厅，1号线直达武林广场/龙翔桥（西湖），4号线直达钱江新城。");
                AddOfflinePlan(resp, "PLAN_ACCESSIBLE", "方案二 · 6/19号线错峰换乘", "无障碍 · 少拥堵", startId, "Z_METRO_6_19", "accessible", Palette.Green,
                    "经垂梯前往东广场6/19号线厅，乘6号线直达奥体/滨江或换乘进城。");
                AddOfflinePlan(resp, "PLAN_COMFORT", "方案三 · 地下P2网约车出行", "高架直达 · 舒适", startId, "Z_PARK_P2", "comfort", Palette.Yellow,
                    "前往地下网约车区P2上车，走秋石/德胜高架快速抵达目的地。");
                return true;
            }
            if (q.Contains("乌镇") || q.Contains("西塘") || q.Contains("安吉") || q.Contains("千岛湖") || q.Contains("横店"))
            {
                resp.voiceGreeting = string.Format("您好！前往周边跨市景区，推荐前往东广场长途大巴站乘坐直达景区专线，或选择地下P2网约车拼车/专车。{0}", trainHint);
                AddOfflinePlan(resp, "PLAN_SHORTEST", "方案一 · 东广场长途大巴专线", "景区直达 · 经济", startId, "Z_COACH", "shortest", Palette.Cyan,
                    "步行至东广场长途大巴站，购票乘坐直达景区客运专线。");
                AddOfflinePlan(resp, "PLAN_ACCESSIBLE", "方案二 · 大巴站无障碍通道", "大件行李 · 零台阶", startId, "Z_COACH", "accessible", Palette.Green,
                    "沿无障碍垂梯与平坡通道前往东广场长途大巴站乘车。");
                AddOfflinePlan(resp, "PLAN_COMFORT", "方案三 · 地下P2网约车专车", "随走随停 · 舒适", startId, "Z_PARK_P2", "comfort", Palette.Yellow,
                    "前往地下网约车区P2预约跨城顺风车或专车直达景区。");
                return true;
            }
            return false;
        }

        private void AddOfflinePlan(NavigatorResponse resp, string planId, string title, string tag,
            string startId, string endId, string mode, Color color, string advice)
        {
            var usedEdges = new HashSet<string>();
            for (int i = 0; i < resp.Plans.Count; i++)
                CollectEdges(resp.Plans[i].routeResult, usedEdges);

            var route = ComputeRouteByMode(startId, endId, mode, usedEdges);
            float dist = route != null && route.Success ? route.TotalDistanceMeters : 0f;
            int mins = route != null && route.Success ? route.EstimatedMinutes : 0;
            float dens = EstimateRouteDensity(route);

            resp.Plans.Add(new NavigatorPlan
            {
                planId = planId,
                title = title,
                tag = tag,
                startNodeId = startId,
                endNodeId = endId,
                routeMode = mode,
                advice = advice,
                distanceMeters = dist,
                estimatedMinutes = mins,
                avgDensity = dens,
                themeColor = color,
                routeResult = route,
                summary = route != null && route.Success
                    ? string.Format("站内步行 {0:F0}m（约 {1} 分钟 · 途经客流密度 {2:P0}）\n{3}", dist, mins, dens, advice)
                    : string.Format("{0}\n{1}", route != null ? route.ErrorMessage : "路径计算中", advice)
            });
        }

        private static void CollectEdges(GuidanceRouteResult r, HashSet<string> set)
        {
            if (r == null || !r.Success || r.Nodes == null) return;
            for (int i = 0; i < r.Nodes.Count - 1; i++)
                set.Add(r.Nodes[i].id + "->" + r.Nodes[i + 1].id);
        }

        private float GetZoneDensity(string zoneId)
        {
            if (_sim == null || _sim.Current == null || _sim.Current.zones == null) return 0.25f;
            for (int i = 0; i < _sim.Current.zones.Count; i++)
                if (_sim.Current.zones[i].zoneId == zoneId) return _sim.Current.zones[i].density;
            return 0.25f;
        }

        public void SelectAndActivatePlan(int index)
        {
            if (LastResponse == null || index < 0 || index >= LastResponse.Plans.Count) return;
            SelectedPlanIndex = index;
            var p = LastResponse.Plans[index];
            if (_guidance != null && p.routeResult != null && p.routeResult.Success)
                _guidance.ActivateRouteResult(p.routeResult);
            NotifyChanged();
        }

        private void ParseEndpoints(string q, out string startId, out string endId)
        {
            bool isOffStation = q.Contains("良渚") || q.Contains("西站") || q.Contains("机场") || q.Contains("西湖")
                || q.Contains("龙翔桥") || q.Contains("武林") || q.Contains("钱江新城") || q.Contains("市民中心")
                || q.Contains("滨江") || q.Contains("乌镇") || q.Contains("西塘") || q.Contains("安吉")
                || q.Contains("千岛湖") || q.Contains("横店");

            startId = isOffStation ? "Z_ARRIVE" : "Z_WAIT_A";
            endId = "Z_METRO";

            if (q.Contains("西广场")) startId = "Z_SQUARE_W";
            else if (q.Contains("东广场") && !q.Contains("去东广场")) startId = "Z_SQUARE_E";
            else if (q.Contains("到达") || q.Contains("刚下") || q.Contains("出站")) startId = "Z_ARRIVE";
            else if (q.Contains("进站")) startId = "Z_SQUARE_W";
            else if (q.Contains("站台")) startId = "Z_PLAT_W";
            else if (q.Contains("安检")) startId = "Z_CHECK";

            if (q.Contains("大巴") || q.Contains("客运")) endId = "Z_COACH";
            else if (q.Contains("网约车") || q.Contains("P2")) endId = "Z_PARK_P2";
            else if (q.Contains("车库") || q.Contains("停车") || q.Contains("P1")) endId = "Z_PARK";
            else if (q.Contains("6号线") || q.Contains("19号线")) endId = "Z_METRO_6_19";
            else if (q.Contains("地铁")) endId = "Z_METRO";
            else if (q.Contains("公交")) endId = "Z_BUS";
            else if (q.Contains("出租")) endId = "Z_TAXI";
            else if (q.Contains("安检")) endId = "Z_CHECK";
            else if (q.Contains("站台")) endId = "Z_PLAT_E";

            if (startId == endId) startId = "Z_WAIT_A";
        }

        private float EstimateRouteDensity(GuidanceRouteResult r)
        {
            if (r == null || !r.Success || _sim == null || _sim.Current == null || _sim.Current.zones == null)
                return 0.25f;
            float sum = 0f;
            int cnt = 0;
            for (int i = 0; i < r.Nodes.Count; i++)
            {
                string zid = r.Nodes[i].zoneId;
                for (int z = 0; z < _sim.Current.zones.Count; z++)
                {
                    if (_sim.Current.zones[z].zoneId == zid)
                    {
                        sum += _sim.Current.zones[z].density;
                        cnt++;
                        break;
                    }
                }
            }
            return cnt > 0 ? sum / cnt : 0.25f;
        }

        private string BuildTrainHint()
        {
            if (_sim == null || _sim.Current == null || _sim.Current.trains == null) return "";
            for (int i = 0; i < _sim.Current.trains.Count; i++)
            {
                var t = _sim.Current.trains[i];
                if (t.status == (int)TrainStatus.Approaching || t.status == (int)TrainStatus.Dwelling)
                    return string.Format("当前 {0} 次（{1}→{2}）正在 {3} 站台作业。", t.trainNo, t.origin, t.destination, t.platform);
            }
            return "";
        }

        private void NotifyChanged()
        {
            if (StateChanged != null) StateChanged();
        }
    }
}
