using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 列车到发可视化。按快照中的 progress 计算目标位置，帧间插值保证低速刷新下依然平滑。
    /// 对象池按车次复用，避免频繁实例化。
    /// 阶段 III · J3：G/D/C 三类车体使用互不相同的车体色 + 腰带色，并各挂一处随车移动的服务类型标识
    /// （标识在建池时创建一次，不做每帧文字对象）；调度、位置、股道分配逻辑完全未变。
    /// </summary>
    public class TrainVisualizer : MonoBehaviour
    {
        public const int CarsPerTrain = 5;
        public const float CarSpacing = 26f;
        public const float CarLength = 24f;

        /// <summary>车体半长 64 m（4 个 26 m 间隔 + 1 节 24 m 车长的一半）。</summary>
        public const float HalfLength = (CarsPerTrain - 1) * 0.5f * CarSpacing + CarLength * 0.5f;

        /// <summary>运行中心极限 ±558 m（= TrackLength 900 x 0.62）。</summary>
        public static readonly float RunCenterX = HubLayout.TrackLength * 0.62f;

        /// <summary>车体端部极限 622 m，必须 &lt;= 820 m 延伸端。</summary>
        public static readonly float MaxEndX = RunCenterX + HalfLength;

        private class TrainView
        {
            public GameObject Root;
            public Vector3 TargetPos;
            public bool Seen;
            public string Type;
            public string TrainNo;
        }

        public bool Enabled = true;

        private SimulationRunner _sim;
        private FloorController _floors;
        private Transform _root;
        private readonly Dictionary<string, TrainView> _views = new Dictionary<string, TrainView>();
        private readonly List<string> _toRemove = new List<string>();

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;
            _root = new GameObject("Trains").transform;
            _root.SetParent(transform, false);
            _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            for (int i = 0; i < snap.trains.Count; i++)
            {
                var t = snap.trains[i];
                TrainView view;
                bool created = false;
                if (!_views.TryGetValue(t.trainNo, out view))
                {
                    view = CreateView(t);
                    _views.Add(t.trainNo, view);
                    created = true;
                }
                view.Seen = true;
                float x = Mathf.Lerp(-HubLayout.TrackLength * 0.62f, HubLayout.TrackLength * 0.62f, t.progress);
                if (t.direction < 0) x = -x;
                view.TargetPos = new Vector3(x, 1.6f, HubLayout.TrackZ(t.track));
                view.Root.transform.rotation = Quaternion.Euler(0f, t.direction > 0 ? 90f : -90f, 0f);
                if (created) view.Root.transform.position = view.TargetPos;   // 新车直接落在股道上，不从原点滑入
            }

            _toRemove.Clear();
            foreach (var kv in _views)
            {
                if (!kv.Value.Seen)
                {
                    Destroy(kv.Value.Root);
                    _toRemove.Add(kv.Key);
                }
                kv.Value.Seen = false;
            }
            for (int i = 0; i < _toRemove.Count; i++) _views.Remove(_toRemove[i]);
        }

        private TrainView CreateView(TrainState t)
        {
            var root = new GameObject("Train_" + t.trainNo);
            root.transform.SetParent(_root, false);

            Color bodyColor = BodyColor(t.trainType);
            Color beltColor = BeltColor(t.trainType);
            var body = MeshFactory.Solid(bodyColor, 0.45f, 0.75f);
            var belt = MeshFactory.Solid(beltColor, 0.20f, 0.60f, 0.18f);
            var roofBand = MeshFactory.Solid(beltColor * 0.92f, 0.15f, 0.55f, 0.10f);

            for (int i = 0; i < CarsPerTrain; i++)
            {
                float z = (i - 2) * CarSpacing;
                MeshFactory.Box(root.transform, "Car", new Vector3(0f, 1.7f, z), new Vector3(3.2f, 3.2f, CarLength), body);
                MeshFactory.Box(root.transform, "Stripe", new Vector3(0f, 2.6f, z), new Vector3(3.3f, 0.35f, CarLength), belt);
                // 车顶色带：俯视（F5/总图）时按颜色区分 G/D/C
                MeshFactory.Box(root.transform, "RoofBand", new Vector3(0f, 3.38f, z), new Vector3(3.26f, 0.16f, CarLength - 0.6f), roofBand);
            }

            AddTypeMark(root.transform, t.trainType, beltColor);

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.7f, 0f);
            col.size = new Vector3(3.4f, 3.4f, 128f);
            var sel = root.AddComponent<Selectable>();
            sel.Kind = SelectableKind.Train;
            sel.Id = t.trainNo;
            sel.DisplayName = t.trainNo + " 次";
            sel.Level = 0;

            return new TrainView { Root = root, TargetPos = Vector3.zero, Type = t.trainType, TrainNo = t.trainNo };
        }

        /// <summary>
        /// 服务类型标识：共享 MeshFactory 的动态中文字体与世界文字材质，随车体一起移动。
        /// 车顶一枚单字（俯视可读），左右车侧各一块深色徽标底板 + 白色完整文字（近景可读）。
        /// 所有对象在建池时创建一次，运行期不新建、不销毁。
        /// </summary>
        private static void AddTypeMark(Transform parent, string type, Color beltColor)
        {
            Color badge = Color.Lerp(beltColor, Color.black, 0.35f);   // 深一档的腰带色底板
            string shortText = string.IsNullOrEmpty(type) ? "?" : type.Substring(0, 1);

            // 本项目 WorldText 材质的可读面为 TextMesh 局部 -Z（与 MeshFactory.Label 的 60° 俯视倾角一致）：
            // 车顶取 -Z -> +Y（Rx +90），左侧取 -Z -> -X（Ry +90），右侧取 -Z -> +X（Ry -90）。
            var roof = MeshFactory.Label(parent, shortText, new Vector3(0f, 3.52f, 0f), 2.4f, new Color(0.98f, 0.99f, 1f));
            roof.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 面朝上，随车顶

            var badgeMat = MeshFactory.Solid(badge, 0.10f, 0.40f, 0.05f);
            string fullText = TypeLabel(type);
            for (int s = -1; s <= 1; s += 2)
            {
                MeshFactory.Box(parent, "TypeBadge", new Vector3(s * 1.67f, 1.55f, 0f), new Vector3(0.06f, 1.9f, 7.6f), badgeMat);
                var tm = MeshFactory.Label(parent, fullText, new Vector3(s * 1.76f, 1.55f, 0f), 1.35f, Color.white);
                tm.transform.localRotation = Quaternion.Euler(0f, -s * 90f, 0f);   // 分别面向 ±X 车侧
            }
        }

        public static Color BodyColor(string type)
        {
            if (type == "G") return new Color(0.86f, 0.93f, 1.00f);   // 冷白蓝
            if (type == "D") return new Color(0.76f, 0.95f, 0.86f);   // 浅绿
            return new Color(1.00f, 0.90f, 0.64f);                    // 暖黄
        }

        public static Color BeltColor(string type)
        {
            if (type == "G") return new Color(0.16f, 0.44f, 0.92f);   // 蓝腰带
            if (type == "D") return new Color(0.10f, 0.62f, 0.36f);   // 绿腰带
            return new Color(0.95f, 0.72f, 0.16f);                    // 金腰带
        }

        public static string TypeLabel(string type)
        {
            if (type == "G") return "G 高速动车";
            if (type == "D") return "D 动车";
            return "C 城际";
        }

        private void LateUpdate()
        {
            if (_root == null) return;
            bool visible = Enabled && (_floors == null || _floors.IsVisible(0));
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
            if (!visible) return;
            float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
            foreach (var kv in _views)
                kv.Value.Root.transform.position = Vector3.Lerp(kv.Value.Root.transform.position, kv.Value.TargetPos, k);
        }

        // ---------------- 阶段 III · J3 验证接口（只读，不参与调度） ----------------

        public int ViewCount { get { return _views.Count; } }

        /// <summary>列车对象池根（"Trains"），用于外部只读检查。</summary>
        public Transform Root { get { return _root; } }

        public int TypeCount(string type)
        {
            int n = 0;
            foreach (var kv in _views) if (kv.Value.Type == type) n++;
            return n;
        }

        public float MaxAbsCenterX()
        {
            float m = 0f;
            foreach (var kv in _views) m = Mathf.Max(m, Mathf.Abs(kv.Value.Root.transform.position.x));
            return m;
        }

        public float MaxAbsEndX()
        {
            float m = 0f;
            foreach (var kv in _views) m = Mathf.Max(m, Mathf.Abs(kv.Value.Root.transform.position.x) + HalfLength);
            return m;
        }

        /// <summary>取距离 from 最近的指定车种列车位置，用于近景机位。</summary>
        public bool TryGetNearest(string type, Vector3 from, out Vector3 pos, out string trainNo)
        {
            bool found = false;
            float best = float.MaxValue;
            pos = Vector3.zero;
            trainNo = "";
            foreach (var kv in _views)
            {
                if (kv.Value.Type != type) continue;
                var p = kv.Value.Root.transform.position;
                float d = (p - from).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    pos = p;
                    trainNo = kv.Value.TrainNo;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>取 |X| 不小于 minAbsX（站外开阔区）、且最靠近站中心的指定车种列车位置。</summary>
        public bool TryGetNearestOutside(string type, float minAbsX, out Vector3 pos, out string trainNo)
        {
            bool found = false;
            float best = float.MaxValue;
            pos = Vector3.zero;
            trainNo = "";
            foreach (var kv in _views)
            {
                if (kv.Value.Type != type) continue;
                var p = kv.Value.Root.transform.position;
                if (Mathf.Abs(p.x) < minAbsX) continue;
                float d = p.sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    pos = p;
                    trainNo = kv.Value.TrainNo;
                    found = true;
                }
            }
            return found;
        }

        public string DescribeTypes()
        {
            return string.Format("G{0}/D{1}/C{2} 共{3}列", TypeCount("G"), TypeCount("D"), TypeCount("C"), _views.Count);
        }
    }
}
