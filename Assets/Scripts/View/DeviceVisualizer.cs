using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 设备可视化：124 个机电设备点位，状态对应颜色，故障红色呼吸闪烁，支持点击查询与告警定位。
    /// </summary>
    public class DeviceVisualizer : MonoBehaviour
    {
        public bool Enabled = true;

        private class DeviceView
        {
            public DeviceDef Def;
            public GameObject Go;
            public Material Mat;
            public int Status = (int)DeviceStatus.Online;
        }

        private SimulationRunner _sim;
        private FloorController _floors;
        private readonly List<DeviceView> _views = new List<DeviceView>();

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;
            for (int i = 0; i < HubLayout.Devices.Count; i++)
            {
                var def = HubLayout.Devices[i];
                // 进站核验设备由 SecurityAreaBuilder 的完整动线统一绘制，避免与旧通用方块重叠。
                if (def.Id.StartsWith("GATE_IN_")) continue;
                Vector3 size;
                Color tint;
                switch (def.Kind)
                {
                    case "Gate": size = new Vector3(0.9f, 1.6f, 2.2f); tint = Palette.Cyan; break;
                    case "Escalator": size = new Vector3(2.2f, 1.4f, 7f); tint = new Color(0.6f, 0.8f, 1f); break;
                    case "Elevator": size = new Vector3(2.6f, 3.2f, 2.6f); tint = new Color(0.6f, 0.8f, 1f); break;
                    case "HVAC": size = new Vector3(3.2f, 1.8f, 2.2f); tint = new Color(0.5f, 0.9f, 0.8f); break;
                    case "Lighting": size = new Vector3(1.4f, 0.4f, 4f); tint = Palette.Yellow; break;
                    case "Camera": size = new Vector3(0.7f, 0.7f, 1.4f); tint = new Color(0.8f, 0.8f, 0.9f); break;
                    default: size = new Vector3(0.7f, 1f, 0.7f); tint = new Color(1f, 0.6f, 0.4f); break;
                }
                var mat = new Material(Shader.Find("Standard"));
                mat.EnableKeyword("_EMISSION");
                var go = MeshFactory.Box(transform, def.Name, def.Position + Vector3.up * (size.y * 0.5f + 0.3f), size, mat);
                var col = go.AddComponent<BoxCollider>();
                col.size = Vector3.one;
                var sel = go.AddComponent<Selectable>();
                sel.Kind = SelectableKind.Device;
                sel.Id = def.Id;
                sel.DisplayName = def.Name;
                sel.Level = def.Level;
                _views.Add(new DeviceView { Def = def, Go = go, Mat = mat });
            }
            _sim.SnapshotUpdated += OnSnapshot;
        }

        private void OnDestroy()
        {
            if (_sim != null) _sim.SnapshotUpdated -= OnSnapshot;
        }

        private void OnSnapshot(HubSnapshot snap)
        {
            for (int i = 0; i < _views.Count; i++) _views[i].Status = (int)DeviceStatus.Online;
            for (int i = 0; i < snap.devices.Count; i++)
            {
                var ds = snap.devices[i];
                for (int j = 0; j < _views.Count; j++)
                {
                    if (_views[j].Def.Id == ds.deviceId)
                    {
                        _views[j].Status = ds.status;
                        break;
                    }
                }
            }
        }

        private void LateUpdate()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
            for (int i = 0; i < _views.Count; i++)
            {
                var v = _views[i];
                bool visible = Enabled && (_floors == null || _floors.IsVisible(v.Def.Level));
                if (v.Go.activeSelf != visible) v.Go.SetActive(visible);
                if (!visible) continue;

                Vector3 pos = v.Def.Position;
                if (_floors != null) pos.y += _floors.OffsetOf(v.Def.Level);
                pos.y += v.Go.transform.localScale.y * 0.5f + 0.3f;
                v.Go.transform.position = pos;

                Color c;
                float emission;
                switch ((DeviceStatus)v.Status)
                {
                    case DeviceStatus.Fault:
                        c = Palette.Red;
                        emission = 0.6f + pulse * 1.6f;
                        break;
                    case DeviceStatus.Maintenance:
                        c = Palette.Yellow;
                        emission = 0.5f;
                        break;
                    case DeviceStatus.Offline:
                        c = new Color(0.45f, 0.45f, 0.5f);
                        emission = 0.05f;
                        break;
                    default:
                        c = new Color(0.35f, 0.75f, 0.9f);
                        emission = 0.35f;
                        break;
                }
                v.Mat.color = c;
                v.Mat.SetColor("_EmissionColor", c * emission);
            }
        }
    }
}
