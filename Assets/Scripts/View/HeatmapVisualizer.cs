using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 客流热力图：将各区域饱和度以高斯斑形式写入 96×96 纹理，
    /// 叠加在对应楼层地面上，0.5 秒更新一次。
    /// </summary>
    public class HeatmapVisualizer : MonoBehaviour
    {
        public bool Enabled;

        private const int TexSize = 96;
        private const float RangeX = 300f;   // 纹理覆盖 X ±300
        private const float RangeZ = 380f;   // 纹理覆盖 Z ±380，包含东西广场

        private class Layer
        {
            public int Level;
            public GameObject Plane;
            public Texture2D Texture;
            public Color32[] Pixels;
        }

        private SimulationRunner _sim;
        private FloorController _floors;
        private readonly List<Layer> _layers = new List<Layer>();
        private HubSnapshot _snap;
        private float _timer;

        public void Bind(SimulationRunner sim, FloorController floors)
        {
            _sim = sim;
            _floors = floors;
            CreateLayer(0);
            CreateLayer(1);
            CreateLayer(2);
            CreateLayer(3);
            CreateLayer(4);
            _sim.SnapshotUpdated += delegate(HubSnapshot s) { _snap = s; };
        }

        private void CreateLayer(int level)
        {
            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[TexSize * TexSize];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, 0);
            tex.SetPixels32(pixels);
            tex.Apply();

            var mat = new Material(Resources.Load<Shader>("Shaders/UnlitTransparent"));
            mat.mainTexture = tex;
            var plane = MeshFactory.Box(transform, "Heatmap_L" + level,
                new Vector3(0f, HubLayout.FloorY(level) + 0.45f, 0f),
                new Vector3(RangeX * 2f, 0.05f, RangeZ * 2f), mat);
            _layers.Add(new Layer { Level = level, Plane = plane, Texture = tex, Pixels = pixels });
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _layers.Count; i++)
            {
                var l = _layers[i];
                bool visible = Enabled && (_floors == null || _floors.IsVisible(l.Level));
                if (l.Plane.activeSelf != visible) l.Plane.SetActive(visible);
                var p = l.Plane.transform.position;
                l.Plane.transform.position = new Vector3(p.x,
                    HubLayout.FloorY(l.Level) + 0.45f + (_floors != null ? _floors.OffsetOf(l.Level) : 0f), p.z);
            }

            if (!Enabled || _snap == null) return;
            _timer += Time.deltaTime;
            if (_timer < 0.5f) return;
            _timer = 0f;
            for (int i = 0; i < _layers.Count; i++) Redraw(_layers[i]);
        }

        private void Redraw(Layer layer)
        {
            for (int i = 0; i < layer.Pixels.Length; i++) layer.Pixels[i] = new Color32(0, 0, 0, 0);

            for (int z = 0; z < _snap.zones.Count; z++)
            {
                var zone = _snap.zones[z];
                if (zone.level != layer.Level) continue;
                var def = HubLayout.GetZone(zone.zoneId);
                if (def == null) continue;

                float u = (def.Center.x + RangeX) / (RangeX * 2f);
                float v = (def.Center.z + RangeZ) / (RangeZ * 2f);
                int cx = Mathf.RoundToInt(u * (TexSize - 1));
                int cy = Mathf.RoundToInt(v * (TexSize - 1));
                int radius = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(def.RadiusX, def.RadiusZ) / (RangeX * 2f) * TexSize), 4, 40);
                Color color = Palette.Density(zone.density);
                float strength = Mathf.Clamp01(0.25f + zone.density);

                for (int y = Mathf.Max(0, cy - radius); y <= Mathf.Min(TexSize - 1, cy + radius); y++)
                {
                    for (int x = Mathf.Max(0, cx - radius); x <= Mathf.Min(TexSize - 1, cx + radius); x++)
                    {
                        float dx = (x - cx) / (float)radius;
                        float dy = (y - cy) / (float)radius;
                        float d2 = dx * dx + dy * dy;
                        if (d2 > 1f) continue;
                        float w = Mathf.Exp(-d2 * 3.5f) * strength;
                        int idx = y * TexSize + x;
                        byte alpha = (byte)Mathf.Clamp(layer.Pixels[idx].a + (byte)(w * 170f), 0, 210);
                        layer.Pixels[idx] = new Color32(
                            (byte)(color.r * 255), (byte)(color.g * 255), (byte)(color.b * 255), alpha);
                    }
                }
            }
            layer.Texture.SetPixels32(layer.Pixels);
            layer.Texture.Apply(false);
        }
    }
}
