using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 高架候车层细化样板：A14 布局 + A01/A02/A06 大厅 + A03/A04/A05 的 1A 检票单元。
    /// 批量版本：A/B 两列各 28 个检票单元，扶梯间隔布置并在地板上同步留洞。
    /// </summary>
    public static class ConcourseDetailBuilder
    {
        const int GateCount = 28;
        // 28 组居中：GateX(1) = -216，GateX(28) = +216，单元体 12 m ⇒ x ∈ [-222, +222]，
        // 全部落在楼板 ±224 内；末位扶梯再向内收 8 m，洞口也不会越界。
        const float GateStartX = -216f;
        const float GateSpacing = 16f;

        static Material _white, _steel, _darkSteel, _glass, _blueSeat, _signBlue, _screen, _yellow, _floor;
        static readonly List<Rect> EscalatorOpenings = new List<Rect>();

        public static float GateX(int number)
        {
            return GateStartX + (number - 1) * GateSpacing;
        }

        static bool HasEscalator(int number)
        {
            return number == 1 || number % 4 == 0;
        }

        /// <summary>
        /// 扶梯相对检票单元中心的世界 X 偏移（米）。开洞矩形与扶梯实体共用这一个返回值，不另外换算。
        /// 中段保留 A/B 原本的镜像侧（A 世界 +8 / B 世界 -8）；
        /// 首组两列都取 +8：1B 若仍取 -8 会到 -224，3.2 m 洞口越界；
        /// 末组两列都取 -8：28A 若仍取 +8 会到 +224，同样越界。
        /// 净效果：只翻转真正需要内收的 1B 与 28A，B 列中段保持原来的世界 -X 侧。
        /// </summary>
        static float EscalatorOffsetX(int number, float yaw)
        {
            if (number == 1) return 8f;
            if (number == GateCount) return -8f;
            return Mathf.Approximately(yaw, 180f) ? -8f : 8f;
        }

        /// <summary>
        /// 世界 X 偏移换算成单元体局部 x。B 列整体 yaw = 180，局部 +x 在世界里是 -x，
        /// 这个符号只在这里处理一次，避免开洞与实体各写一套符号导致错位。
        /// </summary>
        static float LocalXFromWorldOffset(float worldOffset, float yaw)
        {
            return Mathf.Approximately(yaw, 180f) ? -worldOffset : worldOffset;
        }

        public static void Build(Transform parent)
        {
            CreateMaterials();
            float y = HubLayout.ConcourseY;
            BuildEscalatorOpeningList();

            BuildHallFloor(parent, y);
            BuildSideGalleries(parent, y);
            BuildCeilingSample(parent, y);
            BuildColumns(parent, y);
            BuildSeatingSample(parent, y);
            BuildServiceDesk(parent, y);
            BuildInteriorLights(parent, y);
            BuildGateSequence(parent, y);
            SecurityAreaBuilder.Build(parent);
            BuildHallLabels(parent, y);
        }

        static void BuildEscalatorOpeningList()
        {
            EscalatorOpenings.Clear();
            // H3 复用 H2 最终样板：每组一个 3.2×14 m 共用矩形井道，1A/1B 的坐标与尺寸保持原值。
            const float width = 3.2f;
            const float length = 14f;
            for (int n = 1; n <= GateCount; n++)
            {
                if (!HasEscalator(n)) continue;
                for (int side = 0; side < 2; side++)
                {
                    bool isA = side == 0;
                    float yaw = isA ? 0f : 180f;
                    float x = GateX(n) + EscalatorOffsetX(n, yaw);
                    float z = isA ? -104f : 86.75f;
                    EscalatorOpenings.Add(new Rect(x - width * 0.5f, z, width, length));
                    Debug.Log("[H3] 启用洞口 " + n + (isA ? "A" : "B") + " Rect=" + EscalatorOpenings[EscalatorOpenings.Count - 1]);
                }
            }
        }

        static void BuildGateSequence(Transform parent, float y)
        {
            for (int n = 1; n <= GateCount; n++)
            {
                BuildGatePrototype(parent, new Vector3(GateX(n), y, -104f), n, "A", HasEscalator(n), 0f);
                BuildGatePrototype(parent, new Vector3(GateX(n), y, 104f), n, "B", HasEscalator(n), 180f);
            }
        }

        static void CreateMaterials()
        {
            _white = MeshFactory.Solid(new Color(0.76f, 0.79f, 0.8f), 0.18f, 0.52f);
            _steel = MeshFactory.Solid(new Color(0.5f, 0.56f, 0.59f), 0.65f, 0.68f);
            _darkSteel = MeshFactory.Solid(new Color(0.08f, 0.12f, 0.15f), 0.45f, 0.6f);
            _glass = MeshFactory.Glass(new Color(0.38f, 0.65f, 0.72f, 0.28f));
            _blueSeat = MeshFactory.Solid(new Color(0.035f, 0.22f, 0.58f), 0.15f, 0.45f);
            _signBlue = MeshFactory.Solid(new Color(0.015f, 0.08f, 0.22f), 0.25f, 0.55f, 0.25f);
            _screen = MeshFactory.Solid(new Color(0.015f, 0.09f, 0.2f), 0.1f, 0.6f, 0.8f);
            _yellow = MeshFactory.Solid(new Color(1f, 0.75f, 0.16f), 0.1f, 0.5f, 0.65f);
            // 普通哑光地坪：metallic 0 / smoothness 0.25，避免掠射角形成镜面式大面积高光。
            _floor = MeshFactory.Solid(new Color(0.5f, 0.54f, 0.56f), 0f, 0.25f);
        }

        static void BuildHallFloor(Transform parent, float y)
        {
            BuildFloorMeshWithOpenings(parent, y);
            for (int side = -1; side <= 1; side += 2)
            {
                MeshFactory.Box(parent, "A14_侧向进站广厅", new Vector3(side * 207f, y - 0.25f, 0f),
                    new Vector3(58f, 0.5f, 120f), _floor);
                MeshFactory.Box(parent, "A14_服务用房", new Vector3(side * 190f, y + 2.2f, 72f),
                    new Vector3(34f, 4.4f, 58f), _white);
            }

            // 只在样板段绘制地砖分缝，避免整张大厅铺满高成本低对比线条。
            var grout = new Color(0.42f, 0.45f, 0.46f);
            for (int x = -220; x <= -60; x += 5)
                MeshFactory.Line(parent, "地砖纵向分缝", new[]
                {
                    new Vector3(x, y + 0.02f, -114f), new Vector3(x, y + 0.02f, 48f)
                }, grout, 0.035f);
            for (int z = -110; z <= 45; z += 5)
                MeshFactory.Line(parent, "地砖横向分缝", new[]
                {
                    new Vector3(-220f, y + 0.02f, z), new Vector3(-60f, y + 0.02f, z)
                }, grout, 0.035f);

            MeshFactory.Box(parent, "中央盲道", new Vector3(-140f, y + 0.04f, -18f),
                new Vector3(160f, 0.06f, 0.65f), _yellow);
        }

        static void BuildFloorMeshWithOpenings(Transform parent, float y)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var xs = new List<float> { -224f, 224f };
            var zs = new List<float> { -116f, 116f };
            for (int i = 0; i < EscalatorOpenings.Count; i++)
            {
                Rect r = EscalatorOpenings[i];
                xs.Add(r.xMin);
                xs.Add(r.xMax);
                zs.Add(r.yMin);
                zs.Add(r.yMax);
            }
            xs.Sort();
            zs.Sort();
            RemoveDuplicateBoundaries(xs);
            RemoveDuplicateBoundaries(zs);

            double floorArea = 0d;
            for (int ix = 0; ix < xs.Count - 1; ix++)
            {
                float x0 = xs[ix];
                float x1 = xs[ix + 1];
                for (int iz = 0; iz < zs.Count - 1; iz++)
                {
                    float z0 = zs[iz];
                    float z1 = zs[iz + 1];
                    float cx = (x0 + x1) * 0.5f;
                    float cz = (z0 + z1) * 0.5f;
                    bool opening = false;
                    for (int i = 0; i < EscalatorOpenings.Count; i++)
                    {
                        if (EscalatorOpenings[i].Contains(new Vector2(cx, cz)))
                        {
                            opening = true;
                            break;
                        }
                    }
                    if (opening) continue;
                    int a = verts.Count;
                    verts.Add(new Vector3(x0, y, z0));
                    verts.Add(new Vector3(x1, y, z0));
                    verts.Add(new Vector3(x1, y, z1));
                    verts.Add(new Vector3(x0, y, z1));
                    tris.Add(a); tris.Add(a + 3); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(a + 3); tris.Add(a + 2);
                    floorArea += (x1 - x0) * (z1 - z0);
                }
            }
            var go = new GameObject("A14_候车大厅地板_含扶梯开口");
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "ConcourseFloor" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _floor;
            Debug.Log(string.Format("[H2] 非均匀地板：X边界={0}，Z边界={1}，顶点={2}，三角={3}，面积={4:F3} m²",
                xs.Count, zs.Count, verts.Count, tris.Count / 3, floorArea));
        }

        static void RemoveDuplicateBoundaries(List<float> values)
        {
            for (int i = values.Count - 1; i > 0; i--)
                if (Mathf.Abs(values[i] - values[i - 1]) < 0.0001f) values.RemoveAt(i);
        }

        static void BuildSideGalleries(Transform parent, float y)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * 123f;
                // 楼板改用大厅地坪材质：原来是 _white（0.76/0.79/0.8、0.18/0.52），俯视时顶面被灯打爆成整条白带
                MeshFactory.Box(parent, "二层服务廊", new Vector3(-45f, y + 6.2f, z),
                    new Vector3(350f, 0.4f, 18f), _floor);
                MeshFactory.Box(parent, "服务廊玻璃栏板", new Vector3(-45f, y + 7.1f, z - side * 8.5f),
                    new Vector3(350f, 1.35f, 0.12f), _glass);
                MeshFactory.Box(parent, "服务廊扶手", new Vector3(-45f, y + 7.85f, z - side * 8.5f),
                    new Vector3(350f, 0.12f, 0.18f), _steel);

                for (int x = -210; x <= 120; x += 15)
                {
                    MeshFactory.Box(parent, "服务商铺立面", new Vector3(x, y + 8.5f, z + side * 3f),
                        new Vector3(12f, 4f, 0.5f), _glass);
                    CreateCylinder(parent, "服务廊圆形风口", new Vector3(x, y + 5.65f, z - side * 8.8f),
                        0.18f, 0.12f, _darkSteel, Quaternion.Euler(90f, 0f, 0f));
                }
            }
        }

        static void BuildCeilingSample(Transform parent, float y)
        {
            // A01：沿大厅长向的条形金属吊顶，仅生成样板段。
            for (int z = -118; z <= 45; z += 3)
            {
                float roofY = StationDimensions.MainRoofY(-140f, z) - 1.6f;
                MeshFactory.Box(parent, "大厅条形吊顶", new Vector3(-145f, roofY, z),
                    new Vector3(165f, 0.16f, 0.38f), _steel);
            }

            for (int x = -205; x <= -85; x += 40)
            {
                float z = -35f;
                float roofY = StationDimensions.MainRoofY(x, z) - 2.1f;
                CreateEllipse(parent, "连续椭圆灯具", new Vector3(x, roofY, z), 17f, 6f,
                    new Color(0.85f, 0.95f, 1f), 0.22f);
            }
        }

        static void BuildColumns(Transform parent, float y)
        {
            for (int x = -205; x <= -85; x += 60)
            {
                float z = 52f;
                float top = StationDimensions.MainRoofY(x, z) - 1.5f;
                CreateCylinder(parent, "候车大厅白色圆柱", new Vector3(x, (y + top) * 0.5f, z),
                    1.35f, top - y, _white, Quaternion.identity);
                CreateCylinder(parent, "柱顶收口", new Vector3(x, top - 0.3f, z),
                    2.1f, 0.6f, _white, Quaternion.identity);
            }
        }

        static void BuildSeatingSample(Transform parent, float y)
        {
            for (int row = 0; row < 2; row++)
            {
                float z = row == 0 ? -62f : -38f;
                for (int i = 0; i < 5; i++)
                {
                    float x = -202f + i * 27f;
                    BuildBench5(parent, new Vector3(x, y + 0.03f, z));
                    if (i < 4) BuildBench5(parent, new Vector3(x, y + 0.03f, z + 7f));
                }
            }
        }

        static void BuildBench5(Transform parent, Vector3 pos)
        {
            var root = NewChild(parent, "五人蓝色金属排椅");
            root.localPosition = pos;
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2) * 0.72f;
                MeshFactory.Box(root, "独立座面", new Vector3(x, 0.48f, 0f),
                    new Vector3(0.62f, 0.12f, 0.62f), _blueSeat);
                var back = MeshFactory.Box(root, "独立靠背", new Vector3(x, 0.92f, -0.28f),
                    new Vector3(0.62f, 0.72f, 0.1f), _blueSeat);
                back.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
                MeshFactory.Box(root, "座椅扶手", new Vector3(x - 0.35f, 0.68f, 0f),
                    new Vector3(0.06f, 0.08f, 0.62f), _steel);
            }
            MeshFactory.Box(root, "座椅公共横梁", new Vector3(0f, 0.28f, 0f),
                new Vector3(3.7f, 0.12f, 0.12f), _steel);
            for (int side = -1; side <= 1; side += 2)
                MeshFactory.Box(root, "座椅支腿", new Vector3(side * 1.35f, 0.18f, 0f),
                    new Vector3(0.12f, 0.36f, 0.5f), _steel);
        }

        static void BuildServiceDesk(Transform parent, float y)
        {
            Vector3 center = new Vector3(-95f, y + 0.05f, 25f);
            CreateCylinder(parent, "中央圆形服务台", center + new Vector3(0f, 0.7f, 0f),
                4.2f, 1.4f, _white, Quaternion.identity);
            CreateEllipse(parent, "服务台暖色灯带", center + new Vector3(0f, 0.35f, 0f), 4.25f, 4.25f,
                new Color(1f, 0.72f, 0.35f), 0.18f);
            MeshFactory.Box(parent, "服务台信息柱", center + new Vector3(0f, 3.5f, 0f),
                new Vector3(2.2f, 4.8f, 2.2f), _darkSteel);
            for (int side = -1; side <= 1; side += 2)
            {
                MeshFactory.Box(parent, "中央全彩信息屏", center + new Vector3(0f, 4.6f, side * 1.13f),
                    new Vector3(2.0f, 2.2f, 0.12f), _screen);
                var text = CreateText(parent, "车次  终到站  开点  状态\nG7551  上海虹桥  12:30  正点\nD3102  南京南    12:36  检票",
                    center + new Vector3(0f, 4.6f, side * 1.21f), 0.12f, Palette.Cyan, 1.9f);
                text.transform.localRotation = side > 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            }
        }

        static void BuildInteriorLights(Transform parent, float y)
        {
            for (int i = 0; i < 9; i++)
            {
                var go = new GameObject("候车大厅室内补光");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(-200f + i * 50f, y + 9f, 0f);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 30f;
                light.intensity = 1.8f;
                light.color = new Color(0.86f, 0.93f, 1f);
                light.shadows = LightShadows.None;
            }
            var gateLightGo = new GameObject("检票口补光");
            gateLightGo.transform.SetParent(parent, false);
            gateLightGo.transform.localPosition = new Vector3(-165f, y + 6f, -94f);
            var gateLight = gateLightGo.AddComponent<Light>();
            gateLight.type = LightType.Point;
            gateLight.range = 22f;
            gateLight.intensity = 1.4f;
            gateLight.color = new Color(1f, 0.93f, 0.82f);
            gateLight.shadows = LightShadows.None;
        }

        static void BuildGatePrototype(Transform parent, Vector3 position, int number, string series, bool includeEscalator, float yaw)
        {
            string gateId = number + series;
            var root = NewChild(parent, gateId + "检票口_A03_A04_A05");
            root.localPosition = position;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);

            // A03 斜面白色外壳。
            MeshFactory.Box(root, "检票单元背墙", new Vector3(0f, 2.5f, -3f),
                new Vector3(12f, 5f, 0.5f), _white);
            MeshFactory.Box(root, "检票单元顶板", new Vector3(0f, 5.4f, -1f),
                new Vector3(12f, 0.35f, 4.4f), _white);
            MeshFactory.Box(root, "圆形风口白色楣板", new Vector3(0f, 4.75f, 0.55f),
                new Vector3(12f, 1.15f, 0.65f), _white);
            CreateQuad(root, "左侧斜面外壳", new[]
            {
                new Vector3(-6f, 0f, -3f), new Vector3(-6f, 0f, 0.8f),
                new Vector3(-5.2f, 5.4f, 0.8f), new Vector3(-5.6f, 5.4f, -3f)
            }, _white);
            CreateQuad(root, "右侧斜面外壳", new[]
            {
                new Vector3(6f, 0f, 0.8f), new Vector3(6f, 0f, -3f),
                new Vector3(5.6f, 5.4f, -3f), new Vector3(5.2f, 5.4f, 0.8f)
            }, _white);

            for (int i = 0; i < 9; i++)
            {
                float x = -5.2f + i * 1.3f;
                CreateCylinder(root, "风口金属外圈", new Vector3(x, 4.78f, 0.93f),
                    0.22f, 0.1f, _steel, Quaternion.Euler(90f, 0f, 0f));
                CreateCylinder(root, "风口深色内芯", new Vector3(x, 4.78f, 1.0f),
                    0.14f, 0.08f, _darkSteel, Quaternion.Euler(90f, 0f, 0f));
            }

            // 玻璃入口和门机。
            for (int side = -1; side <= 1; side += 2)
            {
                MeshFactory.Box(root, "玻璃入口", new Vector3(side * 1.55f, 1.9f, 0.72f),
                    new Vector3(2.9f, 3.8f, 0.12f), _glass);
                MeshFactory.Box(root, "入口门框", new Vector3(side * 3.1f, 1.9f, 0.8f),
                    new Vector3(0.12f, 3.8f, 0.16f), _steel);
                MeshFactory.Box(root, "固定玻璃侧窗", new Vector3(side * 4.3f, 1.9f, 0.7f),
                    new Vector3(1.7f, 3.8f, 0.12f), _glass);
            }
            MeshFactory.Box(root, "入口门机", new Vector3(0f, 3.9f, 0.8f),
                new Vector3(6.4f, 0.18f, 0.25f), _steel);

            // A04 深蓝黄字编号盒及吊挂。
            MeshFactory.Box(root, "1A编号盒", new Vector3(0f, 6.25f, 0.55f),
                new Vector3(3.8f, 1.15f, 0.65f), _signBlue);
            for (int side = -1; side <= 1; side += 2)
                MeshFactory.Box(root, "编号盒吊杆", new Vector3(side * 1.25f, 7.05f, 0.55f),
                    new Vector3(0.12f, 1.1f, 0.12f), _steel);

            // 钢制顶板：顶面正好 y=7.6，与原两根 1.1 m 装饰段（6.5→7.6）相交、由它承托；
            // 四角细杆立在这块板的四角上，杆底不再悬空。
            MeshFactory.Box(root, "编号盒顶板", new Vector3(0f, 7.54f, 0.55f),
                new Vector3(3.4f, 0.12f, 1.0f), _steel);

            // 四角细吊杆：自顶板顶面 7.6 一路吊到吊顶下弦。
            // 下弦 = MainRoofY - 1.6：统一取 StationDimensions.MainRoofY(0, z) - 1.6，后续吊顶铺满时必须沿用同一函数，
            // 不要再各自取高度。杆件与编号盒共用 _signBlue 材质与 BoxMesh，走合批/实例化。
            const float capTopY = 7.6f;
            float boxWorldZ = position.z + (Mathf.Approximately(yaw, 180f) ? -0.55f : 0.55f);
            float soffitLocalY = StationDimensions.MainRoofY(0f, boxWorldZ) - 1.6f - position.y;
            float hangerHeight = Mathf.Max(0.2f, soffitLocalY - capTopY);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    MeshFactory.Box(root, "编号盒四角吊杆",
                        new Vector3(sx * 1.6f, capTopY + hangerHeight * 0.5f, 0.55f + sz * 0.4f),
                        new Vector3(0.06f, hangerHeight, 0.06f), _signBlue);
            // 编号与"检票口 Check in"同处编号盒下部与上部，组成一块完整的牌子（字面在盒面前方 4.5 cm，不进实体）。
            var gateText = CreateText(root, gateId, new Vector3(0f, 6.55f, 0.92f), 0.25f, _yellow.color, 3.6f);
            gateText.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var caption = CreateText(root, "检票口  Check in", new Vector3(0f, 5.95f, 0.92f), 0.10f, Color.white, 3.6f);
            caption.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // A05 全彩信息屏。
            MeshFactory.Box(root, "检票单元全彩屏", new Vector3(0f, 3.95f, 0.92f),
                new Vector3(4.9f, 1.2f, 0.16f), _screen);
            var screenText = CreateText(root, "G7551  上海虹桥  12:30\n" + gateId + "  正在检票  前3分钟停止",
                new Vector3(0f, 3.95f, 1.02f), 0.12f, Palette.Cyan, 4.7f);
            screenText.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            for (int lane = 0; lane < 4; lane++) BuildTurnstile(root, -3.9f + lane * 2.0f, 2.7f, lane == 3);
            BuildQueueRails(root);
            if (includeEscalator)
            {
                float centerX = LocalXFromWorldOffset(EscalatorOffsetX(number, yaw), yaw);
                BuildFoldbackEscalator(root, centerX, gateId, series == "A" ? 5 : 11);
            }
        }

        static void BuildTurnstile(Transform parent, float x, float z, bool wide)
        {
            float halfWidth = wide ? 0.9f : 0.58f;
            for (int side = -1; side <= 1; side += 2)
            {
                float cx = x + side * halfWidth;
                MeshFactory.Box(parent, "银灰闸机箱体", new Vector3(cx, 0.58f, z),
                    new Vector3(0.38f, 1.16f, 1.65f), _steel);
                var reader = MeshFactory.Box(parent, "黑色倾斜识别面", new Vector3(cx, 1.19f, z + 0.35f),
                    new Vector3(0.34f, 0.08f, 0.55f), _darkSteel);
                reader.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
                MeshFactory.Box(parent, "闸机状态屏", new Vector3(cx, 1.24f, z + 0.05f),
                    new Vector3(0.24f, 0.04f, 0.25f), _screen);
            }
            MeshFactory.Box(parent, "透明检票挡板", new Vector3(x, 0.68f, z - 0.25f),
                new Vector3(halfWidth * 1.6f, 0.85f, 0.08f), _glass);
            if (wide)
            {
                var text = CreateText(parent, "人工通道", new Vector3(x, 1.65f, z + 0.75f), 0.12f, Palette.Green, 1.7f);
                text.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
        }

        static void BuildQueueRails(Transform parent)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 5.2f;
                for (int z = 3; z <= 8; z += 2)
                {
                    MeshFactory.Box(parent, "排队栏杆立柱", new Vector3(x, 0.65f, z),
                        new Vector3(0.08f, 1.3f, 0.08f), _steel);
                    MeshFactory.Box(parent, "排队玻璃栏板", new Vector3(x, 0.72f, z + 0.8f),
                        new Vector3(0.08f, 0.9f, 1.5f), _glass);
                    MeshFactory.Box(parent, "排队栏杆扶手", new Vector3(x, 1.25f, z + 0.8f),
                        new Vector3(0.1f, 0.08f, 1.6f), _steel);
                }
            }
        }

        static void BuildEscalator(Transform parent, float centerX)
        {
            const int steps = 16;
            for (int i = 0; i < steps; i++)
            {
                float z = -1.5f - i * 0.43f;
                float y = -i * 0.12f;
                MeshFactory.Box(parent, "扶梯梯级", new Vector3(centerX, y, z),
                    new Vector3(2.1f, 0.12f, 0.4f), _darkSteel);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.25f;
                CreateQuad(parent, "扶梯玻璃侧板", new[]
                {
                    new Vector3(x, 0f, -1.2f), new Vector3(x, -1.8f, -8.3f),
                    new Vector3(x, -0.8f, -8.3f), new Vector3(x, 1f, -1.2f)
                }, _glass);
                Beam(parent, "扶梯黑色扶手", new Vector3(x, 1.05f, -1.2f),
                    new Vector3(x, -0.75f, -8.3f), 0.14f, _darkSteel);
            }
        }

        static void BuildFoldbackEscalator(Transform parent, float centerX, string gateId, int platformNumber)
        {
            const float top = 0f;
            float mid = (HubLayout.PlatformHeight - HubLayout.ConcourseY) * 0.5f;
            float bottom = HubLayout.PlatformHeight - HubLayout.ConcourseY;
            bool isA = platformNumber == 5;
            float topZ = isA ? 0f : 3.25f;
            float midZ = isA ? 14f : 17.25f;
            var root = NewChild(parent, "H2_" + gateId + "_两段折返扶梯");

            MeshFactory.Box(root, gateId + "_顶部完成面衔接平台", new Vector3(centerX, top - 0.1f, topZ + 0.5f),
                new Vector3(2.8f, 0.2f, 1f), _floor);
            if (!isA) BuildTopConnector(root, gateId, centerX, topZ);

            BuildMergedFlight(root, gateId + "_第一段", centerX, topZ, midZ, top, mid);
            BuildFlightBalustrades(root, gateId + "_第一段", centerX, topZ, midZ, top, mid);

            MeshFactory.Box(root, gateId + "_中段平台", new Vector3(centerX, mid - 0.1f, midZ),
                new Vector3(2.8f, 0.2f, 2f), _floor);
            BuildMidLandingGuards(root, gateId, centerX, mid, midZ);

            BuildMergedFlight(root, gateId + "_第二段", centerX, midZ, topZ, mid, bottom);
            BuildFlightBalustrades(root, gateId + "_第二段", centerX, midZ, topZ, mid, bottom);
            BuildWellProtection(root, gateId, centerX, topZ, midZ);
            BuildPlatformCorridor(root, parent, gateId, centerX, platformNumber, bottom, topZ);

            Debug.Log(string.Format("[H2Fix] {0} 世界z：顶={1:F2}，中={2:F2}，底={3:F2}；标高={4:F3}/{5:F3}/{6:F3}",
                gateId,
                parent.TransformPoint(new Vector3(centerX, top, topZ)).z,
                parent.TransformPoint(new Vector3(centerX, mid, midZ)).z,
                parent.TransformPoint(new Vector3(centerX, bottom, topZ)).z,
                HubLayout.ConcourseY + top, HubLayout.ConcourseY + mid, HubLayout.ConcourseY + bottom));
        }

        static void BuildTopConnector(Transform root, string gateId, float centerX, float topZ)
        {
            // z=104→100.75 的行走面直接利用既有 18.30 m 地板，避免同面叠板；这里只补高位侧栏。
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.5f;
                MeshFactory.Box(root, gateId + "_顶部18.30m衔接段_侧栏", new Vector3(x, 0.55f, topZ * 0.5f),
                    new Vector3(0.08f, 1.1f, topZ), _glass);
                MeshFactory.Box(root, gateId + "_顶部18.30m衔接段_扶手", new Vector3(x, 1.12f, topZ * 0.5f),
                    new Vector3(0.12f, 0.12f, topZ), _steel);
            }
        }

        static void BuildMergedFlight(Transform parent, string flightName, float centerX,
            float startZ, float endZ, float startY, float endY)
        {
            const int steps = 40;
            const float treadWidth = 2.1f;
            const float treadDepth = 0.3f;
            const float treadThickness = 0.16f;
            var verts = new List<Vector3>(steps * 8);
            var tris = new List<int>(steps * 36);
            for (int i = 0; i < steps; i++)
            {
                float t = (i + 1f) / steps;
                float centerT = (i + 0.5f) / steps;
                float z = Mathf.Lerp(startZ, endZ, centerT);
                float topY = Mathf.Lerp(startY, endY, t);
                AddBoxGeometry(verts, tris, new Vector3(centerX, topY - treadThickness * 0.5f, z),
                    new Vector3(treadWidth, treadThickness, treadDepth));
            }
            string name = flightName + "_40级合并梯级";
            CreateMeshObject(parent, name, name, verts, tris, _darkSteel);
        }

        static void BuildFlightBalustrades(Transform parent, string flightName, float centerX,
            float startZ, float endZ, float startY, float endY)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.25f;
                CreateQuad(parent, flightName + "_玻璃侧板", new[]
                {
                    new Vector3(x, startY + 0.95f, startZ), new Vector3(x, endY + 0.95f, endZ),
                    new Vector3(x, endY - 0.15f, endZ), new Vector3(x, startY - 0.15f, startZ)
                }, _glass);
                float length = Mathf.Abs(endZ - startZ);
                float inset = length > 0.16f ? 0.08f / length : 0f;
                Vector3 handrailStart = new Vector3(x,
                    Mathf.Lerp(startY, endY, inset) + 1.05f, Mathf.Lerp(startZ, endZ, inset));
                Vector3 handrailEnd = new Vector3(x,
                    Mathf.Lerp(startY, endY, 1f - inset) + 1.05f, Mathf.Lerp(startZ, endZ, 1f - inset));
                Beam(parent, flightName + "_黑色扶手", handrailStart, handrailEnd, 0.14f, _darkSteel);
            }
        }

        static void BuildMidLandingGuards(Transform parent, string gateId, float centerX, float mid, float midZ)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.25f;
                CreateQuad(parent, gateId + "_中段平台玻璃侧板", new[]
                {
                    new Vector3(x, mid + 0.95f, midZ - 1f), new Vector3(x, mid + 0.95f, midZ + 1f),
                    new Vector3(x, mid - 0.05f, midZ + 1f), new Vector3(x, mid - 0.05f, midZ - 1f)
                }, _glass);
                Beam(parent, gateId + "_中段平台黑色扶手",
                    new Vector3(x, mid + 1.05f, midZ - 0.92f),
                    new Vector3(x, mid + 1.05f, midZ + 0.92f), 0.14f, _darkSteel);
            }
        }

        static void BuildWellProtection(Transform parent, string gateId, float centerX, float topZ, float midZ)
        {
            float centerZ = (topZ + midZ) * 0.5f;
            float length = Mathf.Abs(midZ - topZ);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.5f;
                MeshFactory.Box(parent, gateId + "_井道侧向玻璃防护", new Vector3(x, 0.55f, centerZ),
                    new Vector3(0.08f, 1.1f, length), _glass);
                MeshFactory.Box(parent, gateId + "_井道侧向扶手", new Vector3(x, 1.12f, centerZ),
                    new Vector3(0.12f, 0.12f, length), _steel);
            }
            MeshFactory.Box(parent, gateId + "_井道端部玻璃防护", new Vector3(centerX, 0.55f, midZ),
                new Vector3(3f, 1.1f, 0.08f), _glass);
            MeshFactory.Box(parent, gateId + "_井道端部扶手", new Vector3(centerX, 1.12f, midZ),
                new Vector3(3f, 0.12f, 0.12f), _steel);
        }

        static void BuildPlatformCorridor(Transform root, Transform gateRoot, string gateId,
            float centerX, int platformNumber, float bottom, float startLocalZ)
        {
            float platformZ = HubLayout.GroupZ(platformNumber);
            float endLocalZ = gateRoot.InverseTransformPoint(new Vector3(0f, HubLayout.PlatformHeight, platformZ)).z;
            float length = endLocalZ - startLocalZ;
            if (length <= 0.001f) throw new System.InvalidOperationException(gateId + " 站台内连廊方向或长度异常");

            // 全程利用既有站台面，不生成任何跨股道低桥板或叠板。
            // 线端内收 0.08 m，使线宽外扩后仍完整落在站台投影内。
            float lineStart = Mathf.MoveTowards(startLocalZ, endLocalZ, 0.08f);
            float lineEnd = Mathf.MoveTowards(endLocalZ, startLocalZ, 0.08f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.05f;
                MeshFactory.Line(root, gateId + "_站台内连廊边缘", new[]
                {
                    new Vector3(x, bottom + 0.04f, lineStart), new Vector3(x, bottom + 0.04f, lineEnd)
                }, _yellow.color, 0.10f);
            }
            MeshFactory.Line(root, gateId + "_站台接入引导线", new[]
            {
                new Vector3(centerX, bottom + 0.03f, lineStart), new Vector3(centerX, bottom + 0.03f, lineEnd)
            }, _yellow.color, 0.12f);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = centerX + side * 1.3f;
                float z = (startLocalZ + endLocalZ) * 0.5f;
                MeshFactory.Box(root, gateId + "_站台内连廊低玻璃栏板", new Vector3(x, bottom + 0.325f, z),
                    new Vector3(0.08f, 0.65f, length), _glass);
                MeshFactory.Box(root, gateId + "_站台内连廊低扶手", new Vector3(x, bottom + 0.70f, z),
                    new Vector3(0.10f, 0.10f, length), _steel);
            }
            Debug.Log(string.Format("[H2Fix] {0} 站台内连廊：局部z={1:F2}→{2:F2}，全长={2:F2}-{1:F2}={3:F2} m，无跨线低桥板",
                gateId, startLocalZ, endLocalZ, length));
        }

        static void AddBoxGeometry(List<Vector3> verts, List<int> tris, Vector3 center, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            int a = verts.Count;
            verts.Add(center + new Vector3(-h.x, -h.y, -h.z));
            verts.Add(center + new Vector3(h.x, -h.y, -h.z));
            verts.Add(center + new Vector3(h.x, h.y, -h.z));
            verts.Add(center + new Vector3(-h.x, h.y, -h.z));
            verts.Add(center + new Vector3(-h.x, -h.y, h.z));
            verts.Add(center + new Vector3(h.x, -h.y, h.z));
            verts.Add(center + new Vector3(h.x, h.y, h.z));
            verts.Add(center + new Vector3(-h.x, h.y, h.z));
            tris.AddRange(new[]
            {
                a, a + 2, a + 1, a, a + 3, a + 2,
                a + 4, a + 5, a + 6, a + 4, a + 6, a + 7,
                a, a + 4, a + 7, a, a + 7, a + 3,
                a + 1, a + 2, a + 6, a + 1, a + 6, a + 5,
                a, a + 1, a + 5, a, a + 5, a + 4,
                a + 3, a + 7, a + 6, a + 3, a + 6, a + 2
            });
        }

        static GameObject CreateMeshObject(Transform parent, string objectName, string meshName,
            List<Vector3> verts, List<int> tris, Material mat)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        static void BuildHallLabels(Transform parent, float y)
        {
            var label = CreateText(parent, "高架候车层 · 1A样板段", new Vector3(-150f, y + 0.35f, 12f),
                3.0f, Palette.Cyan);
            label.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
        }

        static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /// <summary>targetHeight 为目标字高（米）；maxWidth 为牌面可用宽度（米），超出时自动缩字。</summary>
        static TextMesh CreateText(Transform parent, string content, Vector3 pos, float targetHeight,
            Color color, float maxWidth = 0f)
        {
            var go = new GameObject("Text_" + content.Substring(0, Mathf.Min(8, content.Length)));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = content;
            tm.font = MeshFactory.Font;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            WorldText.Apply(tm, targetHeight, maxWidth);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return tm;
        }

        static void CreateCylinder(Transform parent, string name, Vector3 center, float radius,
            float height, Material mat, Quaternion rotation)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }
        }

        static void CreateEllipse(Transform parent, string name, Vector3 center, float radiusX,
            float radiusZ, Color color, float width)
        {
            var points = new Vector3[64];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI * 2f / points.Length;
                points[i] = center + new Vector3(Mathf.Cos(a) * radiusX, 0f, Mathf.Sin(a) * radiusZ);
            }
            MeshFactory.Line(parent, name, points, color, width, true);
        }

        static void CreateQuad(Transform parent, string name, Vector3[] points, Material mat)
        {
            var verts = new List<Vector3>(points);
            var tris = new List<int> { 0, 1, 2, 0, 2, 3 };
            // 背面使用独立顶点，避免正反三角形的法线互相抵消而发黑。
            verts.AddRange(points);
            tris.AddRange(new[] { 6, 5, 4, 7, 6, 4 });
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void Beam(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat)
        {
            Vector3 dir = b - a;
            var go = MeshFactory.Box(parent, name, (a + b) * 0.5f,
                new Vector3(thickness, dir.magnitude, thickness), mat);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
        }
    }
}
