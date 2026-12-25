using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 世界空间文字的统一入口：字高按"米"给，材质统一使用 HubTwin/WorldText。
    /// 不再使用 Font.material（内置 GUI/Text Shader 会穿透几何体、背面镜像）。
    /// </summary>
    public static class WorldText
    {
        /// <summary>
        /// characterSize = 1、fontSize = 64 时的实际字高（米），值为 6.7719。
        /// 口径：整行包围盒高度（MeshRenderer.bounds.size.y），实测文本"杭州东站Ag"，
        /// 字体为 Microsoft YaHei 动态字体，identity 旋转、无 Billboard。
        /// 由编辑器菜单 HubTwin/9. 标定世界文字字高 实测得到，不要手工估算。
        /// </summary>
        public const float HeightPerUnit = 6.7719f;

        static Material _material;
        static bool _hooked;
        static bool _refreshing;
        static bool _pendingRetry;

        public static Material SharedMaterial
        {
            get
            {
                EnsureTextureHook();
                if (_material == null)
                {
                    var shader = Shader.Find("HubTwin/WorldText");
                    if (shader == null) shader = Shader.Find("Standard");
                    _material = new Material(shader) { name = "WorldTextShared" };
                }
                if (MeshFactory.Font != null && MeshFactory.Font.material != null &&
                    _material.mainTexture != MeshFactory.Font.material.mainTexture)
                {
                    _material.mainTexture = MeshFactory.Font.material.mainTexture;
                }
                return _material;
            }
        }

        static void EnsureTextureHook()
        {
            if (_hooked) return;
            _hooked = true;
            Font.textureRebuilt += OnFontTextureRebuilt;
        }

        static void OnFontTextureRebuilt(Font rebuiltFont)
        {
            if (rebuiltFont == null || rebuiltFont != MeshFactory.Font) return;
            if (_material != null && rebuiltFont.material != null)
                _material.mainTexture = rebuiltFont.material.mainTexture;
            if (_refreshing)
            {
                _pendingRetry = true;
                return;
            }
            _refreshing = true;
            try
            {
                int pass = 0;
                do
                {
                    _pendingRetry = false;
                    var meshes = UnityEngine.Object.FindObjectsOfType<TextMesh>(true);
                    for (int i = 0; i < meshes.Length; i++)
                    {
                        var tm = meshes[i];
                        if (tm == null || tm.font != rebuiltFont) continue;
                        var mr = tm.GetComponent<MeshRenderer>();
                        if (mr != null && mr.sharedMaterial != null &&
                            mr.sharedMaterial.shader != null &&
                            mr.sharedMaterial.shader.name == "HubTwin/WorldText")
                        {
                            mr.sharedMaterial = SharedMaterial;
                        }
                        if (tm.gameObject.activeInHierarchy && !string.IsNullOrEmpty(tm.text))
                        {
                            string cached = tm.text;
                            tm.text = string.Empty;
                            tm.text = cached;
                        }
                    }
                }
                while (_pendingRetry && ++pass < 3);
            }
            finally
            {
                _refreshing = false;
            }
        }

        public static void RebindAllInScene(Transform root)
        {
            var mat = SharedMaterial;
            if (mat == null) return;
            if (MeshFactory.Font != null && MeshFactory.Font.material != null)
                mat.mainTexture = MeshFactory.Font.material.mainTexture;

            TextMesh[] meshes = root != null
                ? root.GetComponentsInChildren<TextMesh>(true)
                : UnityEngine.Object.FindObjectsOfType<TextMesh>(true);

            for (int i = 0; i < meshes.Length; i++)
            {
                var tm = meshes[i];
                if (tm == null) continue;
                var mr = tm.GetComponent<MeshRenderer>();
                bool usesCustomShader = mr != null && mr.sharedMaterial != null &&
                                        mr.sharedMaterial.shader != null &&
                                        mr.sharedMaterial.shader.name == "HubTwin/WorldText";
                if (tm.font == MeshFactory.Font || usesCustomShader)
                {
                    if (tm.font == null) tm.font = MeshFactory.Font;
                    if (mr != null) mr.sharedMaterial = mat;
                    if (!string.IsNullOrEmpty(tm.text))
                    {
                        string cached = tm.text;
                        tm.text = string.Empty;
                        tm.text = cached;
                    }
                }
            }
        }

        /// <summary>
        /// 按目标字高（米）设置 TextMesh，并套用世界文字材质。
        /// maxWidthMeters &gt; 0 时，若整行按目标字高会超出牌面宽度，则自动缩小字高以落回牌内。
        /// </summary>
        public static void Apply(TextMesh tm, float targetHeightMeters, float maxWidthMeters = 0f)
        {
            float height = Mathf.Max(0.02f, targetHeightMeters);
            if (maxWidthMeters > 0f)
            {
                float em = EstimateEmWidth(tm.text);
                if (em > 0.01f) height = Mathf.Min(height, maxWidthMeters / em);
            }

            tm.characterSize = height / HeightPerUnit;

            var renderer = tm.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            // 颜色只由 TextMesh 顶点色提供（tm.color → 网格 COLOR 属性），材质保持共享、可合批。
            // 不用 MaterialPropertyBlock：PropertyBlock 不参与场景序列化，Play 时会退回材质默认色。
        }

        /// <summary>粗估整行宽度（以字高为单位）：中日韩全角按 1 em，其余按 0.55 em，取最长一行。</summary>
        static float EstimateEmWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float max = 0f;
            float line = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n')
                {
                    if (line > max) max = line;
                    line = 0f;
                    continue;
                }
                line += c >= 0x2E80 ? 1f : 0.55f;
            }
            if (line > max) max = line;
            return max;
        }
    }
}
