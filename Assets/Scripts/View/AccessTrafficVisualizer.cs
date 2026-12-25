using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J4：新增快速路与 C1/C2 接驳路径的示意车流（纯视觉，不写入 MockDataSource、不改道路 KPI）。
    /// 只负责：秋石快速路、空港高架路、钱塘快速路、C1 进站路径、C2 离站路径。
    /// 既有 6 条道路车流仍由 TrafficVisualizer 负责，德胜不重复生成。
    /// 车辆按弧长参数化，速度恒定，靠 Graphics.DrawMeshInstanced 绘制，不每帧 Instantiate/Destroy。
    /// </summary>
    public class AccessTrafficVisualizer : MonoBehaviour
    {
        public bool Enabled = true;

        private class Lane
        {
            public string Id;
            public Vector3[] Pts;
            public float[] Cum;
            public float Length;
            public float SpeedMpm;      // 动画参数：米/仿真分钟
            public int Count;
            public float Lateral;
            public Matrix4x4[] Mats;
            public float[] Phase;
            public float[] PrevS;
            public int LastDrawn;
        }

        private SimulationRunner _sim;
        private readonly List<Lane> _lanes = new List<Lane>();
        private Material _mat;
        private MaterialPropertyBlock _mpb;

        public int LaneCount { get { return _lanes.Count; } }

        /// <summary>车道 id（校验用，顺序 0..7）。</summary>
        public string LaneId(int i) { return i >= 0 && i < _lanes.Count ? _lanes[i].Id : ""; }
        /// <summary>单车道车辆数（校验用）。</summary>
        public int LaneVehicleCount(int i) { return i >= 0 && i < _lanes.Count ? _lanes[i].Count : 0; }
        /// <summary>单车道路径长度（校验用）。</summary>
        public float LanePathLength(int i) { return i >= 0 && i < _lanes.Count ? _lanes[i].Length : 0f; }

        public int VehicleTotal { get; private set; }
        public int DrawnLastFrame { get; private set; }
        public float MaxGroundError { get; private set; }
        public float MaxStepJump { get; private set; }
        public int JumpCount { get; private set; }
        public float LastMinute { get; private set; }

        private const float CarHalfHeight = 0.70f;
        private const float CarLateral = 5.2f;

        public void Bind(SimulationRunner sim, RoadAccessBuilder.BuildResult access)
        {
            _sim = sim;
            _mpb = new MaterialPropertyBlock();
            _mat = new Material(Shader.Find("Standard"))
            {
                enableInstancing = true,
                color = new Color(0.86f, 0.92f, 1.00f)
            };
            _mat.EnableKeyword("_EMISSION");
            _mat.SetColor("_EmissionColor", new Color(0.30f, 0.42f, 0.55f));
            _mat.SetFloat("_Glossiness", 0.55f);

            if (access == null) return;

            // 三条快速路：双向各一条车道
            AddLane("秋石快速路", new[]
            {
                new Vector3(-600f, RoadAccessBuilder.DeckTopY, -455f),
                new Vector3(-600f, RoadAccessBuilder.DeckTopY, 545f)
            }, 1333f, 10, true);
            AddLane("空港高架路", new[]
            {
                new Vector3(600f, RoadAccessBuilder.DeckTopY, -455f),
                new Vector3(600f, RoadAccessBuilder.DeckTopY, 545f)
            }, 1333f, 10, true);
            AddLane("钱塘快速路", new[]
            {
                new Vector3(-600f, RoadAccessBuilder.DeckTopY, 545f),
                new Vector3(600f, RoadAccessBuilder.DeckTopY, 545f)
            }, 1200f, 8, true);

            // C1 进站（单向）、C2 离站（单向）
            // C1 / C2 直接读取 RoadAccessBuilder 的折线（含桥面水平平接段），不在此保留任何硬编码端点
            if (access.C1 != null) AddLane("C1进站", access.C1.Points, 667f, 7, false);
            if (access.C2 != null) AddLane("C2离站", access.C2.Points, 667f, 7, false);
            // 车道顺序：0秋石正 1秋石反 2空港正 3空港反 4钱塘正 5钱塘反 6C1 7C2

            int total = 0;
            for (int i = 0; i < _lanes.Count; i++) total += _lanes[i].Count;
            VehicleTotal = total;
        }

        private void AddLane(string id, Vector3[] pts, float speedMpm, int count, bool bothDirections)
        {
            if (bothDirections)
            {
                AddSingle(id + "-正向", pts, speedMpm, count, -CarLateral);
                AddSingle(id + "-反向", Reverse(pts), speedMpm, count, -CarLateral);
            }
            else
            {
                AddSingle(id, pts, speedMpm, count, 0f);
            }
        }

        private static Vector3[] Reverse(Vector3[] src)
        {
            var dst = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++) dst[i] = src[src.Length - 1 - i];
            return dst;
        }

        private void AddSingle(string id, Vector3[] pts, float speedMpm, int count, float lateral)
        {
            var cum = new float[pts.Length];
            float len = 0f;
            for (int i = 1; i < pts.Length; i++)
            {
                len += (pts[i] - pts[i - 1]).magnitude;
                cum[i] = len;
            }
            var phase = new float[count];
            var prev = new float[count];
            for (int i = 0; i < count; i++) { phase[i] = (float)i / count; prev[i] = -1f; }
            _lanes.Add(new Lane
            {
                Id = id, Pts = pts, Cum = cum, Length = Mathf.Max(len, 0.01f),
                SpeedMpm = speedMpm, Count = count, Lateral = lateral,
                Mats = new Matrix4x4[count], Phase = phase, PrevS = prev
            });
        }

        private Vector3 Sample(Lane lane, float s, out Vector3 tangent)
        {
            s = Mathf.Repeat(s, lane.Length);
            int seg = 0;
            for (int i = 1; i < lane.Cum.Length; i++)
            {
                if (s <= lane.Cum[i]) { seg = i - 1; break; }
                seg = i - 1;
            }
            float segLen = Mathf.Max(lane.Cum[seg + 1] - lane.Cum[seg], 0.0001f);
            float t = Mathf.Clamp01((s - lane.Cum[seg]) / segLen);
            Vector3 pos = Vector3.Lerp(lane.Pts[seg], lane.Pts[seg + 1], t);
            Vector3 a = SampleCenter(lane, s - 2.5f);
            Vector3 b = SampleCenter(lane, s + 2.5f);
            tangent = (b - a).normalized;
            if (tangent.sqrMagnitude < 0.5f) tangent = (lane.Pts[seg + 1] - lane.Pts[seg]).normalized;
            return pos;
        }

        private Vector3 SampleCenter(Lane lane, float s)
        {
            s = Mathf.Repeat(s, lane.Length);
            for (int i = 1; i < lane.Cum.Length; i++)
            {
                if (s <= lane.Cum[i])
                {
                    float segLen = Mathf.Max(lane.Cum[i] - lane.Cum[i - 1], 0.0001f);
                    float t = (s - lane.Cum[i - 1]) / segLen;
                    return Vector3.Lerp(lane.Pts[i - 1], lane.Pts[i], t);
                }
            }
            return lane.Pts[lane.Pts.Length - 1];
        }

        private void LateUpdate()
        {
            if (!Enabled)
            {
                DrawnLastFrame = 0;
                return;
            }
            double t = _sim != null && _sim.Clock != null ? _sim.Clock.TimeMinutes : 0d;
            LastMinute = (float)t;
            var scale = new Vector3(1.9f, 1.4f, 4.2f);
            int drawn = 0;

            for (int li = 0; li < _lanes.Count; li++)
            {
                var lane = _lanes[li];
                for (int i = 0; i < lane.Count; i++)
                {
                    float s = Mathf.Repeat((float)(t * lane.SpeedMpm) + lane.Phase[i] * lane.Length, lane.Length);
                    Vector3 tangent;
                    var pos = Sample(lane, s, out tangent);
                    Vector3 side = Vector3.Cross(Vector3.up, tangent).normalized * lane.Lateral;
                    var world = pos + side + Vector3.up * CarHalfHeight;
                    var rot = Quaternion.LookRotation(tangent, Vector3.up);
                    lane.Mats[i] = Matrix4x4.TRS(world, rot, scale);

                    // 贴地误差：车底与路面差值
                    float err = Mathf.Abs((world.y - CarHalfHeight) - pos.y);
                    if (err > MaxGroundError) MaxGroundError = err;

                    // 跳变检测（排除循环回绕）：仅记录单帧最大弧长位移，供校验参考
                    if (lane.PrevS[i] >= 0f)
                    {
                        float step = Mathf.Abs(s - lane.PrevS[i]);
                        if (step > lane.Length * 0.5f) step = lane.Length - step;
                        if (step > MaxStepJump) MaxStepJump = step;
                    }
                    lane.PrevS[i] = s;
                }
                Graphics.DrawMeshInstanced(MeshFactory.BoxMesh, 0, _mat, lane.Mats, lane.Count, _mpb,
                    ShadowCastingMode.Off, false);
                lane.LastDrawn = lane.Count;
                drawn += lane.Count;
            }
            DrawnLastFrame = drawn;
        }

        public Vector3 VehicleWorld(int laneIndex, int index)
        {
            if (laneIndex < 0 || laneIndex >= _lanes.Count) return Vector3.zero;
            var lane = _lanes[laneIndex];
            if (index < 0 || index >= lane.Count) return Vector3.zero;
            return lane.Mats[index].GetColumn(3);
        }

        /// <summary>采样全部车辆位置，用于暂停/倍速验证。</summary>
        public Vector3[] Snapshot()
        {
            var list = new List<Vector3>();
            for (int li = 0; li < _lanes.Count; li++)
                for (int i = 0; i < _lanes[li].Count; i++)
                    list.Add(_lanes[li].Mats[i].GetColumn(3));
            return list.ToArray();
        }

        public string Describe()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _lanes.Count; i++)
            {
                sb.Append(_lanes[i].Id).Append(": 长 ").Append(_lanes[i].Length.ToString("F1"))
                  .Append("m 车 ").Append(_lanes[i].Count).Append(" 辆, ");
            }
            return sb.ToString();
        }
    }
}
