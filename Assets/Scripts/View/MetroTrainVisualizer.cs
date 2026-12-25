using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J2：八列常驻地铁列车（每线 2 列、双向各 1 列）。
    /// 初始化时一次性建好车体，运行期只移动 transform，不做任何 Instantiate/Destroy；
    /// 沿本线路折点路径运行，折点处按线段方向旋转；遵守既有暂停与倍速（SimulationRunner.Clock）；
    /// 不进入 G/D/C 的 300 列次、铁路 KPI 与 MockDataSource，也不开实时阴影。
    /// </summary>
    public class MetroTrainVisualizer : MonoBehaviour
    {
        public class Train
        {
            public string Id;
            public string LineKey;
            public MetroNetworkBuilder.Track Track;
            public float BaseY;
            public float S;
            public Transform Root;

            public Vector3 WorldPosition { get { return Root != null ? Root.position : Vector3.zero; } }
        }

        public bool Enabled = true;
        public float Speed = 16.5f;          // m/s，示意运行速度（约 60 km/h）

        public int SpawnCount { get; private set; }
        public int RuntimeSpawnCount { get; private set; }
        public int FrameUpdates { get; private set; }

        private SimulationRunner _sim;
        private MetroNetworkBuilder.BuildResult _data;
        private Transform _root;
        private Transform _level4;
        private readonly List<Train> _trains = new List<Train>();

        public IList<Train> Trains { get { return _trains; } }
        public int TrainCount { get { return _trains.Count; } }

        public void Bind(SimulationRunner sim, MetroNetworkBuilder.BuildResult data)
        {
            _sim = sim;
            _data = data;
            _level4 = data.Level4;

            var go = new GameObject("MetroTrains");
            go.transform.SetParent(data.Level4, false);
            _root = go.transform;

            // 初始位置：各线双向各一列，起步就在本线走廊内（不在原点聚集）
            float[] startS = { 480f, 700f, 350f, 520f, 640f, 780f, 980f, 1080f };
            for (int i = 0; i < data.Tracks.Count; i++)
            {
                float s = i < startS.Length ? startS[i] : 0f;
                Spawn(data.Tracks[i], s);
            }
        }

        private void Spawn(MetroNetworkBuilder.Track track, float s)
        {
            var root = new GameObject("MetroTrain_" + track.Name);
            root.transform.SetParent(_root, false);

            Color lineColor = track.Color;
            var bodyMat = MeshFactory.Solid(Color.Lerp(new Color(0.13f, 0.15f, 0.19f), lineColor, 0.70f), 0.25f, 0.5f);
            var bandMat = MeshFactory.Solid(lineColor, 0.2f, 0.65f, 0.85f);
            var glassMat = MeshFactory.Solid(new Color(0.06f, 0.10f, 0.15f), 0.55f, 0.85f);

            for (int c = 0; c < 3; c++)
            {
                float z = (c - 1) * 19f;
                MeshFactory.Box(root.transform, "Car", new Vector3(0f, 1.35f, z), new Vector3(2.9f, 2.4f, 17f), bodyMat);
                MeshFactory.Box(root.transform, "Band", new Vector3(0f, 1.75f, z), new Vector3(2.96f, 0.55f, 17.05f), bandMat);
                MeshFactory.Box(root.transform, "Window", new Vector3(0f, 2.12f, z), new Vector3(2.98f, 0.45f, 14f), glassMat);
                // 车顶线路色带：俯视取景时列车仍能按线路色辨认
                MeshFactory.Box(root.transform, "RoofBand", new Vector3(0f, 2.60f, z), new Vector3(3.3f, 0.22f, 17.1f), bandMat);
            }
            float baseY = track.Points[0].y;
            root.transform.localPosition = new Vector3(0f, baseY + 0.15f, 0f);

            var tr = new Train
            {
                Id = "M" + (SpawnCount + 1).ToString("00"),
                LineKey = track.LineKey,
                Track = track,
                BaseY = baseY,
                S = s,
                Root = root.transform
            };
            _trains.Add(tr);
            SpawnCount++;
        }

        private float SpeedFactor()
        {
            if (_sim == null || _sim.Clock == null) return 1f;
            if (_sim.Clock.Paused) return 0f;
            return Mathf.Clamp(_sim.Clock.TimeScale / 60f, 0.02f, 10f);
        }

        private void Update()
        {
            if (_root == null) return;
            FrameUpdates++;

            bool visible = Enabled;
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
            if (!visible) return;

            float factor = SpeedFactor();
            if (factor <= 0f) return;

            float dt = Time.deltaTime * factor;
            for (int i = 0; i < _trains.Count; i++)
            {
                var tr = _trains[i];
                if (tr.Root == null || tr.Track == null) continue;
                tr.S += tr.Track.Direction * Speed * dt;
                if (tr.S > tr.Track.Length || tr.S < 0f) tr.S = Mathf.Repeat(tr.S, tr.Track.Length);

                Vector3 forward;
                Vector3 pos = tr.Track.Sample(tr.S, out forward);
                tr.Root.localPosition = new Vector3(pos.x, tr.BaseY + 0.15f, pos.z);

                Vector3 dir = forward * tr.Track.Direction;
                if (dir.sqrMagnitude > 0.0001f)
                    tr.Root.localRotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z).normalized, Vector3.up);
            }
        }

        // ---------------- 校验接口 ----------------
        public int TrainsOfLine(string lineKey)
        {
            int n = 0;
            for (int i = 0; i < _trains.Count; i++) if (_trains[i].LineKey == lineKey) n++;
            return n;
        }

        public int DirectionsOfLine(string lineKey)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < _trains.Count; i++)
            {
                if (_trains[i].LineKey != lineKey) continue;
                if (_trains[i].Track.Direction > 0) pos = true; else neg = true;
            }
            return (pos ? 1 : 0) + (neg ? 1 : 0);
        }

        /// <summary>列车与本线轨道折线的最大横向偏离（折算到 Level4 局部坐标，应为 0）。</summary>
        public float MaxTrackDeviation()
        {
            if (_level4 == null) return -1f;
            float worst = 0f;
            for (int i = 0; i < _trains.Count; i++)
            {
                var tr = _trains[i];
                if (tr.Root == null || tr.Track == null) continue;
                Vector3 local = _level4.InverseTransformPoint(tr.Root.position);
                float d = tr.Track.DistanceTo(local);
                if (d > worst) worst = d;
            }
            return worst;
        }

        public bool AllFinite()
        {
            for (int i = 0; i < _trains.Count; i++)
            {
                var p = _trains[i].WorldPosition;
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)) return false;
                if (float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z)) return false;
            }
            return true;
        }

        public float MinWorldY()
        {
            float min = float.MaxValue;
            for (int i = 0; i < _trains.Count; i++)
            {
                if (_trains[i].Root == null) continue;
                float y = _trains[i].WorldPosition.y;
                if (y < min) min = y;
            }
            return min;
        }

        public float MaxWorldY()
        {
            float max = float.MinValue;
            for (int i = 0; i < _trains.Count; i++)
            {
                if (_trains[i].Root == null) continue;
                float y = _trains[i].WorldPosition.y;
                if (y > max) max = y;
            }
            return max;
        }

        /// <summary>距离给定位点最近的列车距离（用于"八列双向列车"取景时等待列车靠近枢纽）。</summary>
        public int CountNear(Vector3 worldXZ, float radius)
        {
            int n = 0;
            for (int i = 0; i < _trains.Count; i++)
            {
                var p = _trains[i].WorldPosition;
                float dx = p.x - worldXZ.x;
                float dz = p.z - worldXZ.z;
                if (Mathf.Sqrt(dx * dx + dz * dz) <= radius) n++;
            }
            return n;
        }

        public string Snapshot()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < _trains.Count; i++)
            {
                var tr = _trains[i];
                var p = tr.WorldPosition;
                sb.AppendLine("  " + tr.Id + " 线=" + tr.LineKey + " 轨道=" + tr.Track.Name
                              + " 方向=" + (tr.Track.Direction > 0 ? "+" : "-")
                              + " S=" + tr.S.ToString("F0")
                              + " 位置=(" + p.x.ToString("F1") + "," + p.y.ToString("F1") + "," + p.z.ToString("F1") + ")");
            }
            return sb.ToString();
        }
    }
}
