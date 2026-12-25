using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 几何与材质的公共工厂：全部程序化生成，项目不依赖任何外部美术资源。
    /// </summary>
    public static class MeshFactory
    {
        private static Mesh _box;
        private static Mesh _person;
        private static Font _font;
        private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();

        public static Mesh BoxMesh
        {
            get
            {
                if (_box == null)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    _box = go.GetComponent<MeshFilter>().sharedMesh;
                    DestroyTemp(go);
                }
                return _box;
            }
        }

        /// <summary>六棱柱低模，用于实例化人流（约 24 三角面，万人规模也不会拖垮帧率）。</summary>
        public static Mesh PersonMesh
        {
            get
            {
                if (_person != null) return _person;
                const int sides = 6;
                var verts = new List<Vector3>();
                var tris = new List<int>();
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f));
                }
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, 1f, Mathf.Sin(a) * 0.5f));
                }
                for (int i = 0; i < sides; i++)
                {
                    int n = (i + 1) % sides;
                    tris.Add(i); tris.Add(i + sides); tris.Add(n);
                    tris.Add(n); tris.Add(i + sides); tris.Add(n + sides);
                }
                for (int i = 1; i < sides - 1; i++) tris.AddRange(new[] { sides, sides + i, sides + i + 1 });
                _person = new Mesh { name = "PersonLowPoly" };
                _person.SetVertices(verts);
                _person.SetTriangles(tris, 0);
                _person.RecalculateNormals();
                _person.RecalculateBounds();
                return _person;
            }
        }

        /// <summary>系统中文字体，运行时动态加载，无需导入字体资源（Windows 目标平台）。</summary>
        public static Font Font
        {
            get
            {
                if (_font == null)
                {
                    _font = Font.CreateDynamicFontFromOSFont(
                        new[] { "Microsoft YaHei", "SimHei", "SimSun", "Noto Sans CJK SC" }, 24);
                    if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return _font;
            }
        }

        public static Material Solid(Color color, float metallic = 0.15f, float smoothness = 0.45f, float emission = 0f)
        {
            string key = string.Format("S{0}_{1}_{2}_{3}", color, metallic, smoothness, emission);
            Material m;
            if (MaterialCache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(Shader.Find("Standard")) { enableInstancing = true };
            m.color = color;
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smoothness);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            MaterialCache[key] = m;
            return m;
        }

        public static Material Glass(Color color)
        {
            string key = "G" + color;
            Material m;
            if (MaterialCache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(Shader.Find("Standard")) { enableInstancing = true };
            m.SetFloat("_Mode", 3f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
            m.color = color;
            m.SetFloat("_Metallic", 0.4f);
            m.SetFloat("_Glossiness", 0.85f);
            MaterialCache[key] = m;
            return m;
        }

        public static Material Unlit(Color color)
        {
            string key = "U" + color;
            Material m;
            if (MaterialCache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(Resources.Load<Shader>("Shaders/UnlitColor")) { color = color, enableInstancing = true };
            MaterialCache[key] = m;
            return m;
        }

        public static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public static LineRenderer Line(Transform parent, string name, Vector3[] points, Color color, float width, bool loop = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = points.Length;
            for (int i = 0; i < points.Length; i++) lr.SetPosition(i, points[i]);
            lr.loop = loop;
            lr.startWidth = lr.endWidth = width;
            lr.numCornerVertices = 2;
            lr.sharedMaterial = Unlit(color);
            lr.startColor = lr.endColor = color;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        /// <summary>size 语义为目标字高（米），由 WorldText 统一换算并套用世界文字材质。</summary>
        public static TextMesh Label(Transform parent, string text, Vector3 pos, float size, Color color,
            float maxWidthMeters = 0f)
        {
            var go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);   // 面向俯视相机
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = Font;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            WorldText.Apply(tm, size, maxWidthMeters);
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return tm;
        }

        private static void DestroyTemp(Object go)
        {
            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
