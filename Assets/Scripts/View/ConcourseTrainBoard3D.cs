using System.Text;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 VII · 3D 候车大厅中央双面 LED 列车实时播报巨幕：
    /// 悬挂于高架候车层 (Level 1, Z=0, Y=ConcourseY+6.8f)，正反两面实时刷新显示最近 5 趟列车动态。
    /// </summary>
    public class ConcourseTrainBoard3D : MonoBehaviour
    {
        private SimulationRunner _sim;
        private FloorController _floors;
        private Transform _root;
        private TextMesh _frontText;
        private TextMesh _backText;
        private Vector3 _basePos;

        public bool IsBuilt { get { return _root != null; } }
        public string LastBoardText { get; private set; }

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;
            _basePos = new Vector3(0f, HubLayout.ConcourseY + 6.8f, 0f);

            _root = new GameObject("ConcourseTrainBoard3D").transform;
            _root.SetParent(transform, false);
            _root.position = _basePos;

            var frameMat = MeshFactory.Solid(new Color(0.05f, 0.09f, 0.16f), 0.2f, 0.6f);
            var rodMat = MeshFactory.Solid(new Color(0.25f, 0.35f, 0.45f), 0.4f, 0.6f);
            var borderMat = MeshFactory.Solid(Palette.Cyan, 0.1f, 0.5f, 0.6f);

            MeshFactory.Box(_root, "LedBody", Vector3.zero, new Vector3(24f, 6.2f, 0.6f), frameMat);
            MeshFactory.Box(_root, "LedTopBar", new Vector3(0f, 3.2f, 0f), new Vector3(24.4f, 0.3f, 0.7f), borderMat);
            MeshFactory.Box(_root, "RodL", new Vector3(-9f, 5.5f, 0f), new Vector3(0.35f, 5f, 0.35f), rodMat);
            MeshFactory.Box(_root, "RodR", new Vector3(9f, 5.5f, 0f), new Vector3(0.35f, 5f, 0.35f), rodMat);

            _frontText = MeshFactory.Label(_root, "实时列车到发大屏\n加载中...", new Vector3(0f, 0f, -0.45f), 0.75f, Palette.Cyan);
            _frontText.transform.localScale = Vector3.one;
            _frontText.transform.localRotation = Quaternion.identity;

            _backText = MeshFactory.Label(_root, "实时列车到发大屏\n加载中...", new Vector3(0f, 0f, 0.45f), 0.75f, Palette.Cyan);
            _backText.transform.localScale = Vector3.one;
            _backText.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            if (_sim != null) _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            if (snap == null || snap.trains == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("杭州东站 · 实时列车进出站播报");
            int shown = 0;
            for (int i = 0; i < snap.trains.Count && shown < 5; i++)
            {
                var t = snap.trains[i];
                if (t.status == (int)TrainStatus.Finished) continue;
                string st = t.status == (int)TrainStatus.Approaching ? "即将进站"
                    : (t.status == (int)TrainStatus.Dwelling ? "正在检票" : "正在出站");
                sb.AppendLine(string.Format("{0}  {1}→{2}  {3}台  {4}  [{5}]",
                    t.trainNo, t.origin, t.destination, t.platform, t.arriveTime, st));
                shown++;
            }
            LastBoardText = sb.ToString();
            if (_frontText != null) _frontText.text = LastBoardText;
            if (_backText != null) _backText.text = LastBoardText;
        }

        private void LateUpdate()
        {
            if (_root == null || _floors == null) return;
            bool vis = _floors.IsVisible(1);
            if (_root.gameObject.activeSelf != vis) _root.gameObject.SetActive(vis);
            if (vis) _root.position = _basePos + Vector3.up * _floors.OffsetOf(1);
        }
    }
}
