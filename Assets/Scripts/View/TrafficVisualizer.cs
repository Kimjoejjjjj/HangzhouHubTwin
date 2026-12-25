using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 路网交通可视化：路面色带表示拥堵指数，实例化车流沿道路双向行驶，速度随实时车速变化。
    /// </summary>
    public class TrafficVisualizer : MonoBehaviour
    {
        public bool Enabled = true;
        public int MaxVehiclesPerRoad = 36;

        private class RoadView
        {
            public RoadDef Def;
            public MeshRenderer Band;
            public Material BandMat;
            public Material VehicleMat;
            public Matrix4x4[] Matrices;
            public float Congestion;
            public float SpeedKmh;
            public int VehicleCount;
            public Quaternion Rotation;
            public float Length;
        }

        private SimulationRunner _sim;
        private readonly List<RoadView> _roads = new List<RoadView>();
        private MaterialPropertyBlock _mpb;

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < HubLayout.Roads.Count; i++)
            {
                var def = HubLayout.Roads[i];
                Vector3 mid = (def.Start + def.End) * 0.5f;
                Vector3 dir = def.End - def.Start;
                float len = dir.magnitude;
                var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);

                var bandMat = new Material(Shader.Find("Standard")) { enableInstancing = true };
                bandMat.EnableKeyword("_EMISSION");
                var band = MeshFactory.Box(transform, "Flow_" + def.Name, mid + Vector3.up * 0.35f,
                    new Vector3(def.Width * 0.7f, 0.08f, len), bandMat);
                band.transform.rotation = rot;

                var vehicleMat = MeshFactory.Solid(new Color(0.9f, 0.95f, 1f), 0.3f, 0.6f, 0.4f);
                _roads.Add(new RoadView
                {
                    Def = def, BandMat = bandMat, Band = band.GetComponent<MeshRenderer>(),
                    VehicleMat = vehicleMat, Rotation = rot, Length = len,
                    Matrices = new Matrix4x4[MaxVehiclesPerRoad]
                });
            }
            _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                var view = _roads[i];
                for (int j = 0; j < snap.roads.Count; j++)
                {
                    if (snap.roads[j].roadId != view.Def.Id) continue;
                    var rs = snap.roads[j];
                    view.Congestion = rs.congestion;
                    view.SpeedKmh = rs.speedKmh;
                    view.VehicleCount = Mathf.Clamp(Mathf.RoundToInt(rs.flowPerHour / 90f), 4, MaxVehiclesPerRoad);
                    break;
                }
            }
        }

        private void LateUpdate()
        {
            if (!Enabled)
            {
                for (int i = 0; i < _roads.Count; i++) _roads[i].Band.gameObject.SetActive(false);
                return;
            }
            double t = _sim != null && _sim.Clock != null ? _sim.Clock.TimeMinutes : 0;
            var carScale = new Vector3(2f, 1.5f, 4.4f);

            for (int i = 0; i < _roads.Count; i++)
            {
                var view = _roads[i];
                view.Band.gameObject.SetActive(true);
                Color c = Palette.Density(view.Congestion);
                view.BandMat.color = c;
                view.BandMat.SetColor("_EmissionColor", c * 0.7f);

                float metersPerMin = view.SpeedKmh * 1000f / 60f;
                int count = view.VehicleCount;
                for (int j = 0; j < count; j++)
                {
                    bool reverse = j % 2 == 1;
                    float phase = (float)j / count;
                    float travel = (float)(t * metersPerMin / view.Length);
                    float f = Mathf.Repeat(phase + (reverse ? -travel : travel), 1f);
                    Vector3 pos = Vector3.Lerp(view.Def.Start, view.Def.End, f);
                    Vector3 side = view.Rotation * Vector3.right * (reverse ? -1f : 1f) * (view.Def.Width * 0.22f);
                    pos += side + Vector3.up * 0.9f;
                    view.Matrices[j] = Matrix4x4.TRS(pos, reverse ? view.Rotation * Quaternion.Euler(0f, 180f, 0f) : view.Rotation, carScale);
                }
                if (count > 0)
                    Graphics.DrawMeshInstanced(MeshFactory.BoxMesh, 0, view.VehicleMat, view.Matrices, count, _mpb,
                        UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
        }
    }
}
