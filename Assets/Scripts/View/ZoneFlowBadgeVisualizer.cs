using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 VII 终审版 · 原生 uGUI 屏幕空间投影悬浮胶囊牌：
    /// 挂载于 Hud.CanvasRoot 最底层 (SetAsFirstSibling)，不遮挡任何侧边栏与弹窗；
    /// 抗锯齿原生 uGUI Text 清晰显示区域名 + 实时人数 + 拥挤度状态。
    /// </summary>
    public class ZoneFlowBadgeVisualizer : MonoBehaviour
    {
        private sealed class BadgeItem
        {
            public ZoneDef Def;
            public RectTransform Root;
            public Image StatusBar;
            public Text NameText;
            public Text FlowText;
        }

        private SimulationRunner _sim;
        private FloorController _floors;
        private HudController _hud;
        private RectTransform _canvasRoot;
        private GameObject _layerGo;
        private readonly List<BadgeItem> _badges = new List<BadgeItem>();
        private readonly Dictionary<string, ZoneFlow> _flowMap = new Dictionary<string, ZoneFlow>();

        private bool _enabled = true;
        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                if (_layerGo != null && _layerGo.activeSelf != value)
                    _layerGo.SetActive(value);
            }
        }

        public int BadgeCount { get { return _badges.Count; } }

        public void Bind(SimulationRunner sim, FloorController floors, HudController hud)
        {
            _sim = sim;
            _floors = floors;
            _hud = hud;
            _canvasRoot = hud != null ? hud.CanvasRoot : null;
            if (_canvasRoot == null) return;

            var layerRt = UiKit.Rect(_canvasRoot, "FlowBadgeLayer", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            layerRt.SetAsFirstSibling();
            _layerGo = layerRt.gameObject;

            for (int i = 0; i < HubLayout.Zones.Count; i++)
            {
                var z = HubLayout.Zones[i];
                var card = UiKit.Panel(layerRt, "FlowCapsule_" + z.Id, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(164f, 38f), new Color(0.04f, 0.09f, 0.16f, 0.86f));
                card.raycastTarget = false;
                card.rectTransform.pivot = new Vector2(0.5f, 0.5f);

                var bar = UiKit.Panel(card.rectTransform, "StatusBar", new Vector2(0f, 0.5f),
                    new Vector2(2f, 0f), new Vector2(4f, 34f), Palette.Green);
                bar.rectTransform.pivot = new Vector2(0f, 0.5f);
                bar.raycastTarget = false;

                var nameTxt = UiKit.Label(card.rectTransform, "Name", z.Name, 12, Palette.TextMain,
                    new Vector2(0f, 1f), new Vector2(10f, -3f), new Vector2(148f, 16f));
                var flowTxt = UiKit.Label(card.rectTransform, "Flow", "实时 -- 人 · 畅通", 11, Palette.Green,
                    new Vector2(0f, 0f), new Vector2(10f, 3f), new Vector2(148f, 15f));

                _badges.Add(new BadgeItem
                {
                    Def = z,
                    Root = card.rectTransform,
                    StatusBar = bar,
                    NameText = nameTxt,
                    FlowText = flowTxt
                });
            }

            if (_sim != null) _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            if (snap == null || snap.zones == null) return;
            _flowMap.Clear();
            for (int i = 0; i < snap.zones.Count; i++)
                _flowMap[snap.zones[i].zoneId] = snap.zones[i];

            for (int i = 0; i < _badges.Count; i++)
            {
                var b = _badges[i];
                ZoneFlow f;
                if (_flowMap.TryGetValue(b.Def.Id, out f))
                {
                    string status = f.density >= 0.80f ? "拥挤"
                        : (f.density >= 0.60f ? "繁忙"
                        : (f.density >= 0.35f ? "适中" : "畅通"));
                    Color col = f.density >= 0.80f ? Palette.Red
                        : (f.density >= 0.60f ? new Color(1f, 0.55f, 0.15f)
                        : (f.density >= 0.35f ? Palette.Yellow : Palette.Green));

                    if (b.FlowText != null)
                    {
                        b.FlowText.text = string.Format("实时 {0:N0} 人 · {1}", f.currentCount, status);
                        b.FlowText.color = col;
                    }
                    if (b.StatusBar != null) b.StatusBar.color = col;
                }
            }
        }

        private void LateUpdate()
        {
            if (!_enabled || _layerGo == null || _canvasRoot == null) return;
            var cam = Camera.main;
            bool isF5 = _hud != null && _hud.IntermodalMode;

            for (int i = 0; i < _badges.Count; i++)
            {
                var b = _badges[i];
                bool floorVis = !isF5 && (_floors == null || _floors.IsVisible(b.Def.Level));
                if (!floorVis || cam == null)
                {
                    if (b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
                    continue;
                }

                float off = _floors != null ? _floors.OffsetOf(b.Def.Level) : 0f;
                Vector3 worldPos = b.Def.Center + Vector3.up * (off + 8f);
                Vector3 sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0f || sp.x < 20f || sp.x > Screen.width - 20f || sp.y < 120f || sp.y > Screen.height - 80f)
                {
                    if (b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
                    continue;
                }

                Vector2 localPt;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRoot, sp, null, out localPt))
                {
                    if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
                    b.Root.anchoredPosition = localPt;
                }
            }
        }
    }
}
