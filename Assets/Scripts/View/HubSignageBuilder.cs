using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 2048×2048 程序化导视与标线贴图生成器：
    /// 运行时绘制两张 2048×2048 高清贴图并挂载到轻量代表性导视立牌/标线板上（单设施三角面数远低于 5000）。
    /// </summary>
    public class HubSignageBuilder : MonoBehaviour
    {
        private sealed class SignageItem
        {
            public int Level;
            public Vector3 BasePos;
            public GameObject Obj;
            public GameObject PillarLeft;
            public GameObject PillarRight;
            public Vector3 PillarLeftBase;
            public Vector3 PillarRightBase;
            public TextMesh LabelFront;
            public Vector3 LabelFrontOffset;
            public TextMesh LabelBack;
            public Vector3 LabelBackOffset;
        }

        private FloorController _floors;
        private readonly List<SignageItem> _items = new List<SignageItem>();

        public Texture2D ConcourseSignageTex { get; private set; }
        public Texture2D PlatformMarkingTex { get; private set; }
        public int TextureWidth { get { return ConcourseSignageTex != null ? ConcourseSignageTex.width : 0; } }
        public int TextureHeight { get { return ConcourseSignageTex != null ? ConcourseSignageTex.height : 0; } }
        public int SignageCount { get { return _items.Count; } }
        public int MaxTrianglesPerFacility { get; private set; }

        public void Bind(FloorController floors)
        {
            _floors = floors;
            ConcourseSignageTex = BuildProceduralTexture(2048, 2048,
                new Color(0.05f, 0.14f, 0.25f, 1f), Palette.Cyan, Palette.Yellow, true);
            PlatformMarkingTex = BuildProceduralTexture(2048, 2048,
                new Color(0.10f, 0.16f, 0.22f, 1f), Palette.Green, Palette.Yellow, false);

            var matConcourse = new Material(Shader.Find("Standard")) { mainTexture = ConcourseSignageTex };
            matConcourse.SetFloat("_Glossiness", 0.35f);
            var matPlatform = new Material(Shader.Find("Standard")) { mainTexture = PlatformMarkingTex };
            matPlatform.SetFloat("_Glossiness", 0.25f);

            CreateSignage("Sign_Concourse_A", 1, new Vector3(0f, HubLayout.ConcourseY + 3.2f, 45f), new Vector3(14f, 4.8f, 0.4f), matConcourse,
                "高架候车层 · 1-15 站台检票指引\n↑ 进站安检  |  ↓ 到达层 / 地铁换乘");
            CreateSignage("Sign_Concourse_Check", 1, new Vector3(0f, HubLayout.ConcourseY + 3.2f, -125f), new Vector3(14f, 4.5f, 0.4f), matConcourse,
                "进站安检与实名核验区");
            CreateSignage("Sign_Platform_Mark", 0, new Vector3(-40f, HubLayout.PlatformHeight + 0.08f, HubLayout.GroupZ(5)), new Vector3(16f, 0.12f, 6f), matPlatform,
                null);
        }

        private void CreateSignage(string name, int level, Vector3 pos, Vector3 scale, Material mat, string labelText)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (level == 1) go.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = mat;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                int tris = mf.sharedMesh.triangles.Length / 3;
                if (tris > MaxTrianglesPerFacility) MaxTrianglesPerFacility = tris;
            }

            // 为高架层导视立牌增加落地双立柱底座，消除悬空观感
            GameObject pLeft = null, pRight = null;
            Vector3 pLeftBase = Vector3.zero, pRightBase = Vector3.zero;
            float floorTop = HubLayout.ConcourseY;
            float bottomY = pos.y - scale.y * 0.5f;
            if (level == 1 && bottomY > floorTop + 0.05f)
            {
                float h = (bottomY - floorTop) + 0.12f;
                float cy = floorTop + h * 0.5f;
                float dx = Mathf.Max(1.2f, scale.x * 0.36f);
                var pillarMat = MeshFactory.Solid(new Color(0.18f, 0.24f, 0.32f, 1f), 0.6f, 0.5f);
                pLeftBase = new Vector3(pos.x - dx, cy, pos.z);
                pRightBase = new Vector3(pos.x + dx, cy, pos.z);
                pLeft = MeshFactory.Box(transform, name + "_PillarL", pLeftBase, new Vector3(0.32f, h, 0.32f), pillarMat);
                pRight = MeshFactory.Box(transform, name + "_PillarR", pRightBase, new Vector3(0.32f, h, 0.32f), pillarMat);
            }

            TextMesh lblFront = null;
            TextMesh lblBack = null;
            Vector3 frontOffset = new Vector3(0f, 0.1f, -scale.z * 0.5f - 0.24f);
            Vector3 backOffset = new Vector3(0f, 0.1f, scale.z * 0.5f + 0.24f);
            if (!string.IsNullOrEmpty(labelText))
            {
                lblFront = MeshFactory.Label(transform, labelText, pos + frontOffset, 0.58f, Palette.TextMain, scale.x - 1.6f);
                lblFront.transform.localScale = Vector3.one;
                lblFront.transform.localRotation = Quaternion.identity;

                lblBack = MeshFactory.Label(transform, labelText, pos + backOffset, 0.58f, Palette.TextMain, scale.x - 1.6f);
                lblBack.transform.localScale = Vector3.one;
                lblBack.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            _items.Add(new SignageItem
            {
                Level = level,
                BasePos = pos,
                Obj = go,
                PillarLeft = pLeft,
                PillarRight = pRight,
                PillarLeftBase = pLeftBase,
                PillarRightBase = pRightBase,
                LabelFront = lblFront,
                LabelFrontOffset = frontOffset,
                LabelBack = lblBack,
                LabelBackOffset = backOffset
            });
        }

        private static Texture2D BuildProceduralTexture(int w, int h, Color bg, Color accentA, Color accentB, bool isSignage)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            tex.name = isSignage ? "ConcourseSignage2K" : "PlatformMarking2K";
            var pixels = new Color32[w * h];
            Color32 bg32 = bg;
            Color32 a32 = accentA;
            Color32 b32 = accentB;
            Color32 white32 = new Color32(235, 245, 255, 255);

            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg32;

            // 外边框
            int border = 36;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (x < border || x >= w - border || y < border || y >= h - border)
                        pixels[y * w + x] = a32;
                }
            }

            if (isSignage)
            {
                Color32 stripeDark = new Color32(18, 42, 72, 255);
                Color32 stripeMid = new Color32(24, 56, 94, 255);
                // 顶部导视横幅与分区底板
                FillRect(pixels, w, h, 100, h - 300, w - 100, h - 110, stripeMid);
                FillRect(pixels, w, h, 140, h - 270, 320, h - 140, a32); // 左侧高铁蓝标徽章
                FillRect(pixels, w, h, 175, h - 235, 285, h - 175, white32);

                for (int row = 0; row < 3; row++)
                {
                    int y0 = 240 + row * 430;
                    FillRect(pixels, w, h, 140, y0, w - 140, y0 + 230, (row == 1) ? stripeDark : stripeMid);
                    // 白色横向分割线与右侧方向色带
                    FillRect(pixels, w, h, 140, y0 + 224, w - 140, y0 + 230, white32);
                    FillRect(pixels, w, h, w - 360, y0 + 24, w - 170, y0 + 204, row == 0 ? b32 : a32);
                    // 绘制向上 / 向下指示箭头几何图标
                    bool up = row >= 1;
                    DrawArrowIcon(pixels, w, h, w - 265, y0 + 114, 56, up, bg32);
                }
            }
            else
            {
                // 站台安全黄线与绿色导向带及地标三角箭头
                FillRect(pixels, w, h, 80, 180, w - 80, 320, b32);
                FillRect(pixels, w, h, 80, h - 320, w - 80, h - 180, b32);
                FillRect(pixels, w, h, 160, h / 2 - 110, w - 160, h / 2 + 110, a32);
                DrawArrowIcon(pixels, w, h, 420, h / 2, 78, true, white32);
                DrawArrowIcon(pixels, w, h, w - 420, h / 2, 78, false, white32);
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static void FillRect(Color32[] pixels, int w, int h, int x0, int y0, int x1, int y1, Color32 col)
        {
            int sx = Mathf.Clamp(x0, 0, w), ex = Mathf.Clamp(x1, 0, w);
            int sy = Mathf.Clamp(y0, 0, h), ey = Mathf.Clamp(y1, 0, h);
            for (int y = sy; y < ey; y++)
            {
                int row = y * w;
                for (int x = sx; x < ex; x++) pixels[row + x] = col;
            }
        }

        private static void DrawArrowIcon(Color32[] pixels, int w, int h, int cx, int cy, int halfSize, bool up, Color32 col)
        {
            int shaftW = Mathf.Max(8, halfSize / 3);
            FillRect(pixels, w, h, cx - shaftW, cy - halfSize, cx + shaftW, cy + halfSize / 2, col);
            for (int dy = 0; dy <= halfSize; dy++)
            {
                int span = halfSize - dy;
                int y = up ? (cy + dy) : (cy - dy);
                if (y < 0 || y >= h) continue;
                int sx = Mathf.Max(0, cx - span);
                int ex = Mathf.Min(w, cx + span + 1);
                int row = y * w;
                for (int x = sx; x < ex; x++) pixels[row + x] = col;
            }
        }

        private void LateUpdate()
        {
            if (_floors == null) return;
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.Obj == null) continue;
                bool vis = _floors.IsVisible(it.Level);
                float off = _floors.OffsetOf(it.Level);
                if (it.Obj.activeSelf != vis) it.Obj.SetActive(vis);
                if (vis) it.Obj.transform.position = it.BasePos + Vector3.up * off;

                if (it.PillarLeft != null)
                {
                    if (it.PillarLeft.activeSelf != vis) it.PillarLeft.SetActive(vis);
                    if (vis) it.PillarLeft.transform.position = it.PillarLeftBase + Vector3.up * off;
                }
                if (it.PillarRight != null)
                {
                    if (it.PillarRight.activeSelf != vis) it.PillarRight.SetActive(vis);
                    if (vis) it.PillarRight.transform.position = it.PillarRightBase + Vector3.up * off;
                }
                if (it.LabelFront != null)
                {
                    if (it.LabelFront.gameObject.activeSelf != vis) it.LabelFront.gameObject.SetActive(vis);
                    if (vis) it.LabelFront.transform.position = it.BasePos + it.LabelFrontOffset + Vector3.up * off;
                }
                if (it.LabelBack != null)
                {
                    if (it.LabelBack.gameObject.activeSelf != vis) it.LabelBack.gameObject.SetActive(vis);
                    if (vis) it.LabelBack.transform.position = it.BasePos + it.LabelBackOffset + Vector3.up * off;
                }
            }
        }
    }
}
