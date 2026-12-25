using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 杭州东站站房外壳的自定义网格：曲面主屋顶、光伏带、椭圆天窗、立面与分叉支撑。
    /// 外形依据公开照片和剖面近似拟合，不表示真实结构节点。
    /// </summary>
    public static class StationArchitecture
    {
        static readonly Vector2[] SkylightCenters =
        {
            new Vector2(-92f, -76f), new Vector2(92f, -76f),
            new Vector2(-92f, 76f), new Vector2(92f, 76f)
        };

        public static Transform BuildShell(Transform parent)
        {
            var shell = NewChild(parent, "Shell_杭州东站高还原外壳");
            var white = MeshFactory.Solid(new Color(0.66f, 0.72f, 0.75f), 0.28f, 0.56f);
            var steel = MeshFactory.Solid(new Color(0.5f, 0.58f, 0.62f), 0.5f, 0.65f);
            var glass = MeshFactory.Glass(new Color(0.22f, 0.48f, 0.62f, 0.36f));
            var skylight = MeshFactory.Glass(new Color(0.55f, 0.82f, 0.92f, 0.5f));
            var solar = MeshFactory.Solid(new Color(0.07f, 0.15f, 0.22f), 0.45f, 0.68f);
            var warm = MeshFactory.Solid(new Color(1f, 0.75f, 0.4f), 0.1f, 0.5f, 0.85f);

            BuildMainRoof(shell, white);
            BuildSolarPanels(shell, solar);
            BuildSkylights(shell, skylight, steel);
            BuildCanopies(shell, white, solar);
            BuildFacades(shell, glass, steel);
            BuildRoofTrusses(shell, steel);
            BuildSupports(shell, white);
            BuildEntrancesAndLabels(shell, steel, warm);
            return shell;
        }

        static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void BuildMainRoof(Transform parent, Material mat)
        {
            const int nx = 144;
            const int nz = 72;
            var verts = new List<Vector3>((nx + 1) * (nz + 1));
            var tris = new List<int>();
            float halfX = StationDimensions.MainRoofLengthX * 0.5f;

            for (int iz = 0; iz <= nz; iz++)
            {
                float v = (float)iz / nz;
                for (int ix = 0; ix <= nx; ix++)
                {
                    float u = (float)ix / nx;
                    float x = Mathf.Lerp(-halfX, halfX, u);
                    // 主立面位于固定 Z 边界，屋顶边界与立面对齐；曲面由高度函数表达。
                    float depth = StationDimensions.MainRoofHalfDepth;
                    float z = Mathf.Lerp(-depth, depth, v);
                    verts.Add(new Vector3(x, StationDimensions.MainRoofY(x, z), z));
                }
            }

            for (int iz = 0; iz < nz; iz++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    Vector3 center = (verts[iz * (nx + 1) + ix] + verts[(iz + 1) * (nx + 1) + ix + 1]) * 0.5f;
                    if (IsInsideSkylight(center.x, center.z, 1.08f)) continue;
                    int a = iz * (nx + 1) + ix;
                    int b = a + 1;
                    int d = a + nx + 1;
                    int c = d + 1;
                    AddUpQuad(tris, a, b, c, d);
                }
            }
            CreateMesh(parent, "钱塘潮曲面主屋顶", verts, tris, mat, true);
        }

        static void BuildSolarPanels(Transform parent, Material mat)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float[] bands = { -54f, -42f, -30f, 30f, 42f, 54f };
            for (int b = 0; b < bands.Length; b++)
            {
                for (int x = -196; x <= 196; x += 14)
                {
                    float z = bands[b];
                    if (IsInsideSkylight(x, z, 1.3f)) continue;
                    AddRoofQuad(verts, tris, x - 6.3f, x + 6.3f, z - 3f, z + 3f, 0.12f);
                }
            }
            CreateMesh(parent, "屋顶光伏板带", verts, tris, mat, false);
        }

        static void BuildSkylights(Transform parent, Material glass, Material rim)
        {
            const int segments = 64;
            var grid = MeshFactory.Unlit(new Color(0.72f, 0.82f, 0.86f));
            for (int i = 0; i < SkylightCenters.Length; i++)
            {
                Vector2 center = SkylightCenters[i];
                var verts = new List<Vector3>();
                var tris = new List<int>();
                verts.Add(new Vector3(center.x, StationDimensions.MainRoofY(center.x, center.y) - 0.35f, center.y));
                var ring = new Vector3[segments];
                for (int s = 0; s < segments; s++)
                {
                    float a = s * Mathf.PI * 2f / segments;
                    float x = center.x + Mathf.Cos(a) * 20f;
                    float z = center.y + Mathf.Sin(a) * 31f;
                    float y = StationDimensions.MainRoofY(x, z) - 0.35f;
                    verts.Add(new Vector3(x, y, z));
                    ring[s] = new Vector3(x, StationDimensions.MainRoofY(x, z) + 0.16f, z);
                }
                for (int s = 0; s < segments; s++)
                {
                    tris.Add(0);
                    tris.Add(1 + (s + 1) % segments);
                    tris.Add(1 + s);
                }
                CreateMesh(parent, "椭圆采光天窗_" + (i + 1), verts, tris, glass, true);
                BuildSkylightCurb(parent, center, rim);
                MeshFactory.Line(parent, "天窗金属环", ring, new Color(0.85f, 0.9f, 0.92f), 1.1f, true);
                BuildSkylightGrid(parent, center, i + 1, grid);
            }
        }

        /// <summary>
        /// 天窗平行分格：沿 Z 的 8 条 + 沿 X 的 4 条，各自等间距；端点按椭圆裁剪（含线宽），一律不伸出金属环；
        /// 不再从中心点拉任何辐条。线宽 0.9 m，整窗 12 条合并为一个 Mesh（双面，从大厅内侧仰视也可见）。
        /// </summary>
        static void BuildSkylightGrid(Transform parent, Vector2 center, int index, Material mat)
        {
            const float rx = 20f;
            const float rz = 31f;
            const int countAlongZ = 8;
            const int countAlongX = 4;
            const float halfWidth = 0.45f;

            var verts = new List<Vector3>();
            var tris = new List<int>();

            // 平行长轴 Z：沿 X 等分 9 格
            for (int k = 1; k <= countAlongZ; k++)
            {
                float offset = -rx + 2f * rx * k / (countAlongZ + 1);
                AddSkylightGridLine(verts, tris, center, offset, halfWidth, true, rx, rz);
            }
            // 平行短轴 X：沿 Z 等分 5 格
            for (int k = 1; k <= countAlongX; k++)
            {
                float offset = -rz + 2f * rz * k / (countAlongX + 1);
                AddSkylightGridLine(verts, tris, center, offset, halfWidth, false, rx, rz);
            }
            CreateMesh(parent, "天窗平行分格_" + index, verts, tris, mat, true);
        }

        /// <summary>单条分格带：等宽 2×halfWidth，沿曲面按 y = MainRoofY(x, z) + 0.16 采样。</summary>
        static void AddSkylightGridLine(List<Vector3> verts, List<int> tris, Vector2 center,
            float offset, float halfWidth, bool alongZ, float rx, float rz)
        {
            const float step = 1.2f;
            float acrossR = alongZ ? rx : rz;
            float alongR = alongZ ? rz : rx;
            // 用「偏移 + 半宽」求半长：带宽两侧都不会越过椭圆边界。
            float reach = Mathf.Abs(offset) + halfWidth;
            if (reach >= acrossR) return;
            float halfLen = alongR * Mathf.Sqrt(1f - (reach / acrossR) * (reach / acrossR));
            int segs = Mathf.Max(2, Mathf.CeilToInt(halfLen * 2f / step));
            for (int s = 0; s < segs; s++)
            {
                float t0 = Mathf.Lerp(-halfLen, halfLen, (float)s / segs);
                float t1 = Mathf.Lerp(-halfLen, halfLen, (float)(s + 1) / segs);
                int a = verts.Count;
                verts.Add(SkylightGridPoint(center, offset - halfWidth, t0, alongZ));
                verts.Add(SkylightGridPoint(center, offset + halfWidth, t0, alongZ));
                verts.Add(SkylightGridPoint(center, offset + halfWidth, t1, alongZ));
                verts.Add(SkylightGridPoint(center, offset - halfWidth, t1, alongZ));
                AddUpQuad(tris, a, a + 1, a + 2, a + 3);
            }
        }

        static Vector3 SkylightGridPoint(Vector2 center, float across, float along, bool alongZ)
        {
            float x = alongZ ? center.x + across : center.x + along;
            float z = alongZ ? center.y + along : center.y + across;
            return new Vector3(x, StationDimensions.MainRoofY(x, z) + 0.16f, z);
        }

        /// <summary>
        /// 连续天窗框：内椭圆到外包矩形的曲面环带，覆盖主屋顶裁剪后的锯齿边界；
        /// 内侧立面连接下沉玻璃，消除玻璃与墙体之间的大缝。
        /// </summary>
        static void BuildSkylightCurb(Transform parent, Vector2 center, Material mat)
        {
            const int segments = 96;
            const float innerRx = 20f;
            const float innerRz = 31f;
            const float outerRx = 29f;
            const float outerRz = 40f;
            var ringVerts = new List<Vector3>();
            var ringTris = new List<int>();
            var wallVerts = new List<Vector3>();
            var wallTris = new List<int>();

            for (int s = 0; s < segments; s++)
            {
                float a0 = s * Mathf.PI * 2f / segments;
                float a1 = (s + 1) * Mathf.PI * 2f / segments;
                Vector3 outer0 = SkylightOuterPoint(center, a0, outerRx, outerRz);
                Vector3 outer1 = SkylightOuterPoint(center, a1, outerRx, outerRz);
                Vector3 inner0 = SkylightInnerPoint(center, a0, innerRx, innerRz);
                Vector3 inner1 = SkylightInnerPoint(center, a1, innerRx, innerRz);

                int r = ringVerts.Count;
                ringVerts.Add(outer0);
                ringVerts.Add(outer1);
                ringVerts.Add(inner1);
                ringVerts.Add(inner0);
                AddUpQuad(ringTris, r, r + 1, r + 2, r + 3);

                int w = wallVerts.Count;
                wallVerts.Add(inner0);
                wallVerts.Add(inner1);
                wallVerts.Add(new Vector3(inner1.x, inner1.y - 0.55f, inner1.z));
                wallVerts.Add(new Vector3(inner0.x, inner0.y - 0.55f, inner0.z));
                AddUpQuad(wallTris, w, w + 1, w + 2, w + 3);
            }
            CreateMesh(parent, "天窗连续曲面窗框", ringVerts, ringTris, mat, true);
            CreateMesh(parent, "天窗内侧立面与玻璃槽", wallVerts, wallTris, mat, true);
        }

        static Vector3 SkylightInnerPoint(Vector2 center, float angle, float rx, float rz)
        {
            float x = center.x + Mathf.Cos(angle) * rx;
            float z = center.y + Mathf.Sin(angle) * rz;
            return new Vector3(x, StationDimensions.MainRoofY(x, z) + 0.16f, z);
        }

        static Vector3 SkylightOuterPoint(Vector2 center, float angle, float halfX, float halfZ)
        {
            float c = Mathf.Cos(angle);
            float s = Mathf.Sin(angle);
            float tx = halfX / Mathf.Max(0.0001f, Mathf.Abs(c));
            float tz = halfZ / Mathf.Max(0.0001f, Mathf.Abs(s));
            float t = Mathf.Min(tx, tz);
            float x = center.x + c * t;
            float z = center.y + s * t;
            return new Vector3(x, StationDimensions.MainRoofY(x, z) + 0.16f, z);
        }

        static void BuildCanopies(Transform parent, Material white, Material solar)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                const int nx = 48;
                const int nz = 12;
                var verts = new List<Vector3>();
                var tris = new List<int>();
                for (int iz = 0; iz <= nz; iz++)
                {
                    float v = (float)iz / nz;
                    float zAbs = Mathf.Lerp(StationDimensions.MainRoofHalfDepth,
                        StationDimensions.RoofWidthZ * 0.5f, v);
                    for (int ix = 0; ix <= nx; ix++)
                    {
                        float x = Mathf.Lerp(-StationDimensions.RoofLengthX * 0.5f,
                            StationDimensions.RoofLengthX * 0.5f, (float)ix / nx);
                        float z = side * zAbs;
                        verts.Add(new Vector3(x, StationDimensions.CanopyY(x, z), z));
                    }
                }
                for (int iz = 0; iz < nz; iz++)
                {
                    for (int ix = 0; ix < nx; ix++)
                    {
                        int a = iz * (nx + 1) + ix;
                        if (side > 0) AddUpQuad(tris, a, a + 1, a + nx + 2, a + nx + 1);
                        else AddUpQuad(tris, a + 1, a, a + nx + 1, a + nx + 2);
                    }
                }
                CreateMesh(parent, side > 0 ? "东侧连续站台雨棚" : "西侧连续站台雨棚", verts, tris, white, true);

                var pv = new List<Vector3>();
                var pt = new List<int>();
                for (int x = -260; x <= 260; x += 20)
                {
                    float z = side * 184f;
                    AddCanopyQuad(pv, pt, x - 8f, x + 8f, z - 6f, z + 6f);
                }
                CreateMesh(parent, "雨棚光伏条带", pv, pt, solar, false);
            }
        }

        static void BuildFacades(Transform parent, Material glass, Material steel)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * StationDimensions.MainRoofHalfDepth;
                var verts = new List<Vector3>();
                var tris = new List<int>();
                const int segments = 36;
                for (int i = 0; i < segments; i++)
                {
                    float x0 = Mathf.Lerp(-225f, 225f, (float)i / segments);
                    float x1 = Mathf.Lerp(-225f, 225f, (float)(i + 1) / segments);
                    int a = verts.Count;
                    verts.Add(new Vector3(x0, 3.5f, z));
                    verts.Add(new Vector3(x1, 3.5f, z));
                    verts.Add(new Vector3(x1, 21.3f, z));
                    verts.Add(new Vector3(x0, 21.3f, z));
                    if (side > 0) AddUpQuad(tris, a, a + 1, a + 2, a + 3);
                    else AddUpQuad(tris, a + 1, a, a + 3, a + 2);
                }
                CreateMesh(parent, side > 0 ? "东侧弧形玻璃立面" : "西侧弧形玻璃立面", verts, tris, glass, true);

                for (int x = -225; x <= 225; x += 15)
                    Beam(parent, "立面竖梃", new Vector3(x, 3.5f, z), new Vector3(x, 21.3f, z), 0.32f, steel);
                for (int y = 5; y <= 19; y += 4)
                    Beam(parent, "立面横梁", new Vector3(-225f, y, z), new Vector3(225f, y, z), 0.3f, steel);
                // 立面上沿收边：y=21.3 连续收边梁，顶到屋顶白色檐口梁底（檐口中心 22.05、厚 1.5 → 底面 21.3），
                // 封住原先 19.5~21.3 的 1.8 m 黑色通缝。仅南、北立面，端部幕墙不动。
                Beam(parent, "立面上沿收边梁", new Vector3(-225f, 21.3f, z), new Vector3(225f, 21.3f, z), 0.3f, steel);

                for (int x = -225; x < 225; x += 15)
                {
                    float y0 = StationDimensions.MainRoofY(x, z);
                    float y1 = StationDimensions.MainRoofY(x + 15, z);
                    Beam(parent, "屋顶白色檐口", new Vector3(x, y0, z), new Vector3(x + 15f, y1, z), 1.5f, steel);
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * StationDimensions.MainRoofLengthX * 0.5f;
                MeshFactory.Box(parent, "端部玻璃立面", new Vector3(x, 11.5f, 0f),
                    new Vector3(0.5f, 16f, 250f), glass);
                for (int z = -120; z <= 120; z += 15)
                    Beam(parent, "端部竖梃", new Vector3(x, 3.5f, z), new Vector3(x, 19.5f, z), 0.32f, steel);
            }
        }

        static void BuildRoofTrusses(Transform parent, Material steel)
        {
            for (int x = -220; x <= 220; x += 40)
            {
                var points = new Vector3[25];
                for (int i = 0; i < points.Length; i++)
                {
                    float z = Mathf.Lerp(-136f, 136f, (float)i / (points.Length - 1));
                    points[i] = new Vector3(x, StationDimensions.MainRoofY(x, z) - 1.3f, z);
                }
                MeshFactory.Line(parent, "主屋顶横向空间桁架", points, new Color(0.42f, 0.5f, 0.55f), 0.75f);
            }
            for (int z = -120; z <= 120; z += 30)
            {
                var points = new Vector3[33];
                for (int i = 0; i < points.Length; i++)
                {
                    float x = Mathf.Lerp(-232f, 232f, (float)i / (points.Length - 1));
                    points[i] = new Vector3(x, StationDimensions.MainRoofY(x, z) - 1.3f, z);
                }
                MeshFactory.Line(parent, "主屋顶纵向空间桁架", points, new Color(0.42f, 0.5f, 0.55f), 0.6f);
            }
        }

        static void BuildSupports(Transform parent, Material white)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * 128f;
                for (int x = -180; x <= 180; x += 90)
                {
                    Vector3 bottom = new Vector3(x, 0.2f, z);
                    Vector3 fork = new Vector3(x * 0.98f, 11.5f, z * 0.96f);
                    Beam(parent, "主站房树干柱", bottom, fork, 3.4f, white);
                    for (int branch = -1; branch <= 1; branch += 2)
                    {
                        float bx = x + branch * 14f;
                        float bz = z + side * 8f;
                        Vector3 top = new Vector3(bx, StationDimensions.MainRoofY(bx, bz) - 1.2f, bz);
                        Beam(parent, "主站房分叉柱", fork, top, 1.9f, white);
                    }
                }
            }

            int[] outerPlatforms = { 1, 2, 3, 13, 14, 15 };
            for (int i = 0; i < outerPlatforms.Length; i++)
            {
                float z = HubLayout.GroupZ(outerPlatforms[i]);
                for (int x = -180; x <= 180; x += 90)
                {
                    Vector3 bottom = new Vector3(x, 1.25f, z);
                    Vector3 fork = new Vector3(x, 7.2f, z);
                    Beam(parent, "雨棚立柱", bottom, fork, 1.1f, white);
                    for (int branch = -1; branch <= 1; branch += 2)
                    {
                        float bx = x + branch * 7f;
                        Vector3 top = new Vector3(bx, StationDimensions.CanopyY(bx, z) - 0.6f, z + branch * 3f);
                        Beam(parent, "雨棚Y形分叉", fork, top, 0.7f, white);
                    }
                }
            }
        }

        static void BuildEntrancesAndLabels(Transform parent, Material steel, Material warm)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * 140.6f;
                MeshFactory.Box(parent, "主入口门厅", new Vector3(0f, 5f, z), new Vector3(52f, 7f, 2f), steel);
                MeshFactory.Box(parent, "入口灯带", new Vector3(0f, 17.8f, z + side * 0.4f),
                    new Vector3(210f, 0.25f, 0.3f), warm);
                // 站名贴在玻璃立面上沿（y≈19.7）：再低会被外侧站台雨棚檐口挡住，从站外看不到。
                var label = MeshFactory.Label(parent, "杭州东站", new Vector3(0f, 19.7f, z + side * 0.9f),
                    3.0f, new Color(0.9f, 0.08f, 0.07f));
                label.transform.localRotation = side > 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                label.gameObject.AddComponent<FacingLabel>().Side = side;
            }
        }

        static bool IsInsideSkylight(float x, float z, float scale)
        {
            for (int i = 0; i < SkylightCenters.Length; i++)
            {
                float dx = (x - SkylightCenters[i].x) / (20f * scale);
                float dz = (z - SkylightCenters[i].y) / (31f * scale);
                if (dx * dx + dz * dz < 1f) return true;
            }
            return false;
        }

        static void AddRoofQuad(List<Vector3> verts, List<int> tris,
            float x0, float x1, float z0, float z1, float lift)
        {
            int a = verts.Count;
            verts.Add(new Vector3(x0, StationDimensions.MainRoofY(x0, z0) + lift, z0));
            verts.Add(new Vector3(x1, StationDimensions.MainRoofY(x1, z0) + lift, z0));
            verts.Add(new Vector3(x1, StationDimensions.MainRoofY(x1, z1) + lift, z1));
            verts.Add(new Vector3(x0, StationDimensions.MainRoofY(x0, z1) + lift, z1));
            AddUpQuad(tris, a, a + 1, a + 2, a + 3);
        }

        static void AddCanopyQuad(List<Vector3> verts, List<int> tris,
            float x0, float x1, float z0, float z1)
        {
            int a = verts.Count;
            verts.Add(new Vector3(x0, StationDimensions.CanopyY(x0, z0) + 0.12f, z0));
            verts.Add(new Vector3(x1, StationDimensions.CanopyY(x1, z0) + 0.12f, z0));
            verts.Add(new Vector3(x1, StationDimensions.CanopyY(x1, z1) + 0.12f, z1));
            verts.Add(new Vector3(x0, StationDimensions.CanopyY(x0, z1) + 0.12f, z1));
            AddUpQuad(tris, a, a + 1, a + 2, a + 3);
        }

        static void AddUpQuad(List<int> tris, int a, int b, int c, int d)
        {
            tris.Add(a); tris.Add(d); tris.Add(b);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }

        static GameObject CreateMesh(Transform parent, string name, List<Vector3> verts,
            List<int> tris, Material mat, bool doubleSided)
        {
            if (doubleSided)
            {
                int originalVerts = verts.Count;
                int originalTris = tris.Count;
                verts.AddRange(verts.ToArray());
                for (int i = 0; i < originalTris; i += 3)
                {
                    tris.Add(tris[i + 2] + originalVerts);
                    tris.Add(tris[i + 1] + originalVerts);
                    tris.Add(tris[i] + originalVerts);
                }
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        static void Beam(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat)
        {
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 0.001f) return;
            var go = MeshFactory.Box(parent, name, (a + b) * 0.5f,
                new Vector3(thickness, dir.magnitude, thickness), mat);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.On;
        }
    }
}
