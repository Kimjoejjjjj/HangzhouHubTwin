using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 客流可视化：GPU 实例化低模人形，数量映射区域实时人数，颜色映射饱和度。
    /// 单个 DrawMeshInstanced 调用绘制一个区域，全场景约十余次 DrawCall。
    /// </summary>
    public class CrowdVisualizer : MonoBehaviour
    {
        public bool Enabled = true;

        [Tooltip("显示人数 = 实际人数 × 该系数")]
        public float PeopleScale = 0.08f;

        [Tooltip("单区域实例上限（DrawMeshInstanced 单批最多 1023）")]
        public int MaxPerZone = 500;

        private class ZoneCrowd
        {
            public ZoneDef Def;
            public Vector3[] Offsets;
            public float[] Phases;
            public Matrix4x4[] Matrices;
            public int Count;
            public Color Color;
            /// <summary>该区域是否在站台层（Id 以 Z_PLAT 开头）。0 层还有广场与道路，不能按 Level 判断。</summary>
            public bool OnPlatform;
        }

        private SimulationRunner _sim;
        private FloorController _floors;
        private readonly List<ZoneCrowd> _crowds = new List<ZoneCrowd>();
        private readonly Dictionary<string, ZoneFlow> _flows = new Dictionary<string, ZoneFlow>();
        private MaterialPropertyBlock _mpb;
        private Material _mat;
        private float _walkTime;

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;
            _mpb = new MaterialPropertyBlock();
            _mat = MeshFactory.Solid(Color.white, 0.05f, 0.35f);

            for (int i = 0; i < HubLayout.Zones.Count; i++)
            {
                var def = HubLayout.Zones[i];
                var rng = new System.Random(1000 + i);
                var crowd = new ZoneCrowd
                {
                    Def = def,
                    OnPlatform = def.Id.StartsWith("Z_PLAT"),
                    Offsets = new Vector3[MaxPerZone],
                    Phases = new float[MaxPerZone],
                    Matrices = new Matrix4x4[MaxPerZone]
                };
                for (int j = 0; j < MaxPerZone; j++)
                {
                    float x = def.Center.x + ((float)rng.NextDouble() * 2f - 1f) * def.RadiusX;
                    float z;
                    if (def.Id.StartsWith("Z_PLAT"))
                    {
                        // 站台客流只出现在站台上，不站在股道里
                        int p = 1 + rng.Next(HubLayout.PlatformCount);
                        z = HubLayout.GroupZ(p) + ((float)rng.NextDouble() * 2f - 1f) * 4f;
                    }
                    else
                    {
                        z = def.Center.z + ((float)rng.NextDouble() * 2f - 1f) * def.RadiusZ;
                    }
                    crowd.Offsets[j] = new Vector3(x, 0f, z);
                    crowd.Phases[j] = (float)rng.NextDouble() * 100f;
                }
                _crowds.Add(crowd);
            }
            _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            _flows.Clear();
            for (int i = 0; i < snap.zones.Count; i++) _flows[snap.zones[i].zoneId] = snap.zones[i];
            for (int i = 0; i < _crowds.Count; i++)
            {
                var c = _crowds[i];
                ZoneFlow f;
                if (_flows.TryGetValue(c.Def.Id, out f))
                {
                    c.Count = Mathf.Clamp(Mathf.RoundToInt(f.currentCount * PeopleScale), 0, MaxPerZone);
                    c.Color = Palette.Density(f.density * 0.85f);
                }
                else c.Count = 0;
            }
        }

        private readonly Matrix4x4[] _staffMatrices = new Matrix4x4[64];
        public int LastStaffCount { get; private set; }

        private void LateUpdate()
        {
            if (!Enabled || _mat == null) return;
            _walkTime += Time.deltaTime;
            var scale = new Vector3(0.55f, 1.7f, 0.55f);
            int staffCount = 0;
            for (int i = 0; i < _crowds.Count; i++)
            {
                var c = _crowds[i];
                if (c.Count == 0) continue;
                if (_floors != null && !_floors.IsVisible(c.Def.Level)) continue;

                // 站台层地面 = 层标高 + 站台面高 1.25 m；广场、道路等 0 层区域不加站台面。
                // 只能按区域 Id 判断（Z_PLAT 前缀），不能按 Level：0 层同时含广场与道路区。
                float ground = c.OnPlatform
                    ? HubLayout.FloorY(c.Def.Level) + HubLayout.PlatformHeight
                    : c.Def.Center.y;
                float y = ground + (_floors != null ? _floors.OffsetOf(c.Def.Level) : 0f) + 0.05f;
                for (int j = 0; j < c.Count; j++)
                {
                    Vector3 o = c.Offsets[j];
                    float phase = c.Phases[j];
                    Vector3 pos = new Vector3(
                        o.x + Mathf.Sin(_walkTime * 0.5f + phase) * 1.4f,
                        y,
                        o.z + Mathf.Cos(_walkTime * 0.43f + phase) * 1.4f);
                    var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, phase * 57f, 0f), scale);
                    c.Matrices[j] = m;
                    if (j % 12 == 0 && staffCount < _staffMatrices.Length &&
                        (c.OnPlatform || c.Def.Id == "Z_WAIT_A" || c.Def.Id == "Z_WAIT_B" || c.Def.Id == "Z_CHECK"))
                    {
                        _staffMatrices[staffCount++] = Matrix4x4.TRS(pos, Quaternion.Euler(0f, phase * 57f, 0f),
                            new Vector3(0.62f, 1.78f, 0.62f));
                    }
                }
                _mpb.SetColor("_Color", c.Color);
                Graphics.DrawMeshInstanced(MeshFactory.PersonMesh, 0, _mat, c.Matrices, c.Count, _mpb,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
            LastStaffCount = staffCount;
            if (staffCount > 0)
            {
                _mpb.SetColor("_Color", new Color(0.15f, 0.78f, 1f));
                Graphics.DrawMeshInstanced(MeshFactory.PersonMesh, 0, _mat, _staffMatrices, staffCount, _mpb,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
        }
    }
}
