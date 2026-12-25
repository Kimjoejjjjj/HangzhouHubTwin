using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.UI
{
    /// <summary>
    /// 轻量折线图组件（纹理栅格绘制，无第三方依赖，高对比度且不受 Canvas 顶点裁剪影响）。
    /// </summary>
    public class LineChart : RawImage
    {
        public Color LineColor = new Color(0.15f, 0.88f, 1f, 1f);
        public Color GridColor = new Color(0.18f, 0.40f, 0.56f, 0.55f);
        public float Thickness = 2.8f;
        public bool FillArea = true;

        public float AxisMin { get; private set; }
        public float AxisMax { get; private set; }

        private const int TexW = 312;
        private const int TexH = 120;
        private readonly List<float> _values = new List<float>();
        private Texture2D _tex;
        private Color32[] _pixels;

        protected override void Awake()
        {
            base.Awake();
            EnsureTexture();
            Redraw();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_tex != null)
            {
                if (Application.isPlaying) Destroy(_tex);
                else DestroyImmediate(_tex);
                _tex = null;
            }
        }

        public void SetValues(List<float> values)
        {
            _values.Clear();
            if (values != null) _values.AddRange(values);
            if (_values.Count > 0)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < _values.Count; i++)
                {
                    min = Mathf.Min(min, _values[i]);
                    max = Mathf.Max(max, _values[i]);
                }
                if (max - min < 10f)
                {
                    float mid = (max + min) * 0.5f;
                    min = Mathf.Max(0f, mid - 50f);
                    max = mid + 50f;
                }
                float pad = (max - min) * 0.15f;
                AxisMin = Mathf.Max(0f, min - pad);
                AxisMax = max + pad;
            }
            Redraw();
        }

        private void EnsureTexture()
        {
            if (_tex != null) return;
            _tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false)
            {
                name = "LineChartTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            _pixels = new Color32[TexW * TexH];
            texture = _tex;
        }

        private void Redraw()
        {
            EnsureTexture();
            Color32 bg = new Color(0.04f, 0.09f, 0.16f, 0.92f);
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = bg;

            Color32 border = new Color(0.16f, 0.62f, 0.86f, 0.45f);
            for (int x = 0; x < TexW; x++)
            {
                _pixels[x] = border;
                _pixels[(TexH - 1) * TexW + x] = border;
            }
            for (int y = 0; y < TexH; y++)
            {
                _pixels[y * TexW] = border;
                _pixels[y * TexW + (TexW - 1)] = border;
            }

            Color32 gridH = GridColor;
            Color32 gridV = new Color(GridColor.r, GridColor.g, GridColor.b, GridColor.a * 0.55f);
            for (int i = 1; i < 4; i++)
            {
                int gy = Mathf.RoundToInt((TexH - 1) * i / 4f);
                for (int x = 1; x < TexW - 1; x++) BlendPixel(x, gy, gridH);
                int gx = Mathf.RoundToInt((TexW - 1) * i / 4f);
                for (int y = 1; y < TexH - 1; y++) BlendPixel(gx, y, gridV);
            }

            if (_values.Count >= 2)
            {
                float min = AxisMin;
                float max = AxisMax;
                if (max - min < 0.0001f) max = min + 1f;

                int padX = 6;
                int padY = 8;
                int plotW = TexW - padX * 2;
                int plotH = TexH - padY * 2;

                var pts = new Vector2[_values.Count];
                for (int i = 0; i < _values.Count; i++)
                {
                    float px = padX + plotW * i / (_values.Count - 1f);
                    float py = padY + plotH * Mathf.InverseLerp(min, max, _values[i]);
                    pts[i] = new Vector2(px, py);
                }

                if (FillArea)
                {
                    Color fillTop = new Color(LineColor.r, LineColor.g, LineColor.b, 0.24f);
                    for (int i = 0; i < pts.Length - 1; i++)
                    {
                        int xStart = Mathf.Clamp(Mathf.RoundToInt(pts[i].x), padX, TexW - padX);
                        int xEnd = Mathf.Clamp(Mathf.RoundToInt(pts[i + 1].x), padX, TexW - padX);
                        for (int x = xStart; x <= xEnd; x++)
                        {
                            float t = xEnd > xStart ? (float)(x - xStart) / (xEnd - xStart) : 0f;
                            int yTop = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(pts[i].y, pts[i + 1].y, t)), padY, TexH - padY);
                            for (int y = padY; y < yTop; y++) BlendPixel(x, y, fillTop);
                        }
                    }
                }

                Color32 lineCol = LineColor;
                float radius = Mathf.Max(1.0f, Thickness * 0.5f);
                for (int i = 0; i < pts.Length - 1; i++)
                    DrawThickSegment(pts[i], pts[i + 1], radius, lineCol);

                Vector2 last = pts[pts.Length - 1];
                DrawDot(Mathf.RoundToInt(last.x), Mathf.RoundToInt(last.y), 3, Color.white);
            }

            _tex.SetPixels32(_pixels);
            _tex.Apply(false, false);
        }

        private void BlendPixel(int x, int y, Color32 src)
        {
            if (x < 0 || x >= TexW || y < 0 || y >= TexH) return;
            int idx = y * TexW + x;
            Color32 dst = _pixels[idx];
            float a = src.a / 255f;
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(dst.r * (1f - a) + src.r * a), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(dst.g * (1f - a) + src.g * a), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(dst.b * (1f - a) + src.b * a), 0, 255);
            byte na = (byte)Mathf.Max(dst.a, src.a);
            _pixels[idx] = new Color32(r, g, b, na);
        }

        private void DrawThickSegment(Vector2 a, Vector2 b, float radius, Color32 col)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist * 1.5f));
            int ir = Mathf.CeilToInt(radius);
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, (float)s / steps);
                int cx = Mathf.RoundToInt(p.x);
                int cy = Mathf.RoundToInt(p.y);
                for (int dy = -ir; dy <= ir; dy++)
                {
                    for (int dx = -ir; dx <= ir; dx++)
                    {
                        if (dx * dx + dy * dy <= radius * radius + 0.35f)
                        {
                            int x = cx + dx, y = cy + dy;
                            if (x >= 1 && x < TexW - 1 && y >= 1 && y < TexH - 1)
                                _pixels[y * TexW + x] = col;
                        }
                    }
                }
            }
        }

        private void DrawDot(int cx, int cy, int r, Color32 col)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy <= r * r)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x >= 1 && x < TexW - 1 && y >= 1 && y < TexH - 1)
                            _pixels[y * TexW + x] = col;
                    }
                }
            }
        }
    }
}
