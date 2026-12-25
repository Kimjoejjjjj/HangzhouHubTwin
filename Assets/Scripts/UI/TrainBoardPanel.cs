using System;
using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using HubTwin.View;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.UI
{
    /// <summary>
    /// 阶段 VII · 实时列车进出站播报大屏：
    /// 1) 顶部常驻实时滚动播报条（Ticker）；
    /// 2) 可开关的 HUD LED 风格到发大屏面板（含“定位看进站”与“导航去此处”双联动按钮）。
    /// </summary>
    public class TrainBoardPanel : MonoBehaviour
    {
        private SimulationRunner _sim;
        private CameraRig _rig;
        private FloorController _floors;
        private Button _entryButton;
        private Action _onOpenNotify;
        private Action<string, string, string> _onNavigateToTrain;

        private Text _tickerText;
        private GameObject _panelRoot;
        private readonly List<TrainState> _rowsData = new List<TrainState>();
        private readonly List<Text> _rowLabels = new List<Text>();
        private readonly List<GameObject> _rowObjs = new List<GameObject>();
        private const int MaxRows = 7;
        private float _tickerTimer;
        private int _tickerIdx;

        public bool IsOpen { get { return _panelRoot != null && _panelRoot.activeSelf; } }
        public string CurrentTickerText { get { return _tickerText != null ? _tickerText.text : ""; } }

        public void Bind(RectTransform canvasRoot, SimulationRunner sim, CameraRig rig, FloorController floors,
            Button entryButton, Action onOpenNotify = null, Action<string, string, string> onNavigateToTrain = null)
        {
            _sim = sim;
            _rig = rig;
            _floors = floors;
            _entryButton = entryButton;
            _onOpenNotify = onOpenNotify;
            _onNavigateToTrain = onNavigateToTrain;

            BuildTicker(canvasRoot);
            BuildPanel(canvasRoot);

            if (_sim != null) _sim.SnapshotUpdated += OnSnapshot;
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        public void ToggleOpen() { SetOpen(!IsOpen); }

        public void SetOpen(bool open)
        {
            if (open && _onOpenNotify != null) _onOpenNotify();
            if (_panelRoot != null && _panelRoot.activeSelf != open)
                _panelRoot.SetActive(open);
            if (_entryButton != null)
                UiKit.SetButtonActive(_entryButton, open);
            if (open && _sim != null && _sim.Current != null)
                RefreshRows(_sim.Current);
        }

        private void BuildTicker(RectTransform root)
        {
            var bar = UiKit.Panel(root, "TrainTickerBar", new Vector2(0.5f, 1f),
                new Vector2(0f, -66f), new Vector2(820f, 26f), new Color(0.04f, 0.10f, 0.18f, 0.92f));
            bar.rectTransform.pivot = new Vector2(0.5f, 1f);
            UiKit.AddBorder(bar, new Color(0.16f, 0.62f, 0.86f, 0.45f));
            _tickerText = UiKit.Label(bar.rectTransform, "TickerText", "实时进站播报：正在同步列车动态...",
                12, Palette.Yellow, new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(796f, 22f));
        }

        private void BuildPanel(RectTransform root)
        {
            const float width = 620f;
            const float height = 470f;
            var panel = UiKit.Panel(root, "TrainBoardPanel", new Vector2(0.5f, 0.5f),
                new Vector2(-265f, 0f), new Vector2(width, height), Palette.Panel);
            panel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            UiKit.AddBorder(panel, new Color(0.16f, 0.62f, 0.86f, 0.65f));
            _panelRoot = panel.gameObject;

            var rt = panel.rectTransform;
            UiKit.Label(rt, "TbHeader", "杭州东站 · 实时列车进出站播报大屏", 16, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(460f, 24f));
            UiKit.Button(rt, "TbClose", "×", new Vector2(1f, 1f), new Vector2(-12f, -10f),
                new Vector2(28f, 26f), delegate { SetOpen(false); }, 16);

            UiKit.Label(rt, "TbColHeader", "车次   |   区间(始发→终到)   |   到/开点   |   站台/股道   |   检票口   |   状态",
                12, Palette.TextDim, new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(592f, 20f));

            for (int i = 0; i < MaxRows; i++)
            {
                int idx = i;
                var row = UiKit.Panel(rt, "TbRow" + i, new Vector2(0f, 1f),
                    new Vector2(14f, -70f - i * 52f), new Vector2(592f, 46f), new Color(0.06f, 0.13f, 0.21f, 0.92f));
                var rrt = row.rectTransform;
                var lbl = UiKit.Label(rrt, "RowTxt", "-", 12, Palette.TextMain,
                    new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(396f, 38f));

                UiKit.Button(rrt, "FocusTrainBtn" + i, "定位看进站", new Vector2(1f, 0.5f),
                    new Vector2(-98f, 0f), new Vector2(84f, 28f), delegate { FocusTrainRow(idx); }, 11);
                UiKit.Button(rrt, "NavTrainBtn" + i, "导航去此处", new Vector2(1f, 0.5f),
                    new Vector2(-8f, 0f), new Vector2(84f, 28f), delegate { NavigateTrainRow(idx); }, 11);

                _rowObjs.Add(row.gameObject);
                _rowLabels.Add(lbl);
            }
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            if (snap == null || snap.trains == null) return;
            UpdateTicker(snap);
            if (IsOpen) RefreshRows(snap);
        }

        private void UpdateTicker(HubSnapshot snap)
        {
            var active = new List<TrainState>();
            for (int i = 0; i < snap.trains.Count; i++)
            {
                var t = snap.trains[i];
                if (t.status == (int)TrainStatus.Approaching || t.status == (int)TrainStatus.Dwelling)
                    active.Add(t);
            }
            if (active.Count == 0 && snap.trains.Count > 0) active.Add(snap.trains[0]);
            if (active.Count == 0) return;

            var cur = active[_tickerIdx % active.Count];
            string gate = cur.platform + (cur.track % 2 == 1 ? "A" : "B");
            _tickerText.text = string.Format(
                "实时进站播报：{0} 次（{1} → {2}）即将进站停靠 {3} 站台（检票口 {4}），预计到点 {5}，本车到达客流 {6} 人",
                cur.trainNo, cur.origin, cur.destination, cur.platform, gate, cur.arriveTime, cur.passengerCount);
        }

        private void Update()
        {
            _tickerTimer += Time.unscaledDeltaTime;
            if (_tickerTimer >= 4f)
            {
                _tickerTimer = 0f;
                _tickerIdx++;
                if (_sim != null && _sim.Current != null) UpdateTicker(_sim.Current);
            }
        }

        private void RefreshRows(HubSnapshot snap)
        {
            _rowsData.Clear();
            for (int i = 0; i < snap.trains.Count && _rowsData.Count < MaxRows; i++)
                _rowsData.Add(snap.trains[i]);

            for (int i = 0; i < MaxRows; i++)
            {
                bool has = i < _rowsData.Count;
                _rowObjs[i].SetActive(has);
                if (!has) continue;
                var t = _rowsData[i];
                string gate = t.platform + (t.track % 2 == 1 ? "A" : "B");
                string st = t.status == (int)TrainStatus.Approaching ? "<color=#FFD140>即将进站</color>"
                    : (t.status == (int)TrainStatus.Dwelling ? "<color=#38E680>停靠乘降</color>"
                    : (t.status == (int)TrainStatus.Departing ? "正在出站" : "已离站"));
                if (t.delayMinutes > 0) st += string.Format("·晚{0}分", t.delayMinutes);

                _rowLabels[i].text = string.Format("{0}  {1}→{2}  {3}/{4}  {5}台{6}道  {7}口  {8}",
                    t.trainNo, t.origin, t.destination, t.arriveTime, t.departTime, t.platform, t.track, gate, st);
            }
        }

        public void FocusTrainRow(int idx)
        {
            if (idx < 0 || idx >= _rowsData.Count || _rig == null) return;
            var t = _rowsData[idx];
            if (_floors != null) _floors.ToggleLevel(0, true);
            float z = HubLayout.GroupZ(t.platform);
            _rig.FocusOn(new Vector3(0f, HubLayout.PlatformHeight + 2f, z), 150f);
        }

        public void NavigateTrainRow(int idx)
        {
            if (idx < 0 || idx >= _rowsData.Count) return;
            var t = _rowsData[idx];
            SetOpen(false);
            if (_onNavigateToTrain != null)
            {
                string targetNode = t.platform <= 7 ? "Z_PLAT_W" : "Z_PLAT_E";
                string query = string.Format("我去 {0} 站台乘 {1} 次列车（{2}→{3}）", t.platform, t.trainNo, t.origin, t.destination);
                _onNavigateToTrain(query, "Z_CHECK", targetNode);
            }
        }
    }
}
