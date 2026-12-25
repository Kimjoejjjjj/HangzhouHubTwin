using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J2：地下地铁实体（1/4 号线火车东站双岛四线、6/19 号线火车东站（东广场）、
    /// 7 个相邻站简化节点、两组车站之间唯一一条实体换乘通道）。
    /// 线路走向与站点位置共用 IntermodalLayout（与 F5 投影同源），Y 取 HubLayout 的地下标高；
    /// 只在 Play 时生成，不写场景、不保存 Main.unity；旧地铁占位在运行时逐个隐藏，不删除场景对象。
    /// 标高为演示示意，非施工值。
    /// </summary>
    public static class MetroNetworkBuilder
    {
        public const string RootName = "MetroUnderground";

        // 地下标高（收拢态）。展开偏移一律交给 FloorController，这里绝不叠加 OffsetOf。
        public const float PlatformY = HubLayout.MetroY;         // -18.30 地铁站台层
        public const float HallY = HubLayout.MetroConcourseY;    // -14.80 地铁站厅层
        public const float CorridorY = HubLayout.ArrivalY;       // -11.20 地下到达层（换乘通道）

        public const float PlatformTop = 1.25f;                  // 站台面高出轨面
        public const float PlatformThickness = 0.8f;
        public const float TrackHalfGauge = 1.35f;               // 轨距 1.435m 的简化
        public const float BedWidth = 7.6f;
        public const float StationSpreadNear = 4f;               // 站心 ±4：4 号线内侧两线
        public const float StationSpreadFar = 22f;               // 站心 ±22：1 号线外侧两线
        public const float IslandHalf = 4f;                      // 岛式站台半宽（8m 宽）

        // 6/19 号线组整体相对 1/4 号线组上抬 6m：仅为避免示意模型中 1/4 号线轨面与东广场站台穿插，
        // 不代表任何真实上下层关系；两层仍分别挂在 Level3 / Level4 根下，展开偏移完全一致。
        public const float EastLift = 6f;

        // ---------------- 轨道折线 ----------------
        public class Track
        {
            public string LineKey;
            public string Name;
            public Color Color;
            public Vector3[] Points;
            public int Direction;          // +1 沿 Points 顺序运行，-1 反向运行
            private float[] _cum;
            private float _length;

            public float Length { get { return _length; } }

            public void Prepare()
            {
                _cum = new float[Points.Length];
                float sum = 0f;
                _cum[0] = 0f;
                for (int i = 1; i < Points.Length; i++)
                {
                    sum += Vector3.Distance(Points[i - 1], Points[i]);
                    _cum[i] = sum;
                }
                _length = sum;
            }

            public Vector3 Sample(float s, out Vector3 forward)
            {
                if (Points.Length < 2 || _length <= 0.001f)
                {
                    forward = Vector3.forward;
                    return Points.Length > 0 ? Points[0] : Vector3.zero;
                }
                s = Mathf.Repeat(s, _length);
                for (int i = 1; i < Points.Length; i++)
                {
                    if (s > _cum[i]) continue;
                    float seg = _cum[i] - _cum[i - 1];
                    float t = seg <= 0.0001f ? 0f : (s - _cum[i - 1]) / seg;
                    Vector3 d = Points[i] - Points[i - 1];
                    forward = d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
                    return Vector3.Lerp(Points[i - 1], Points[i], t);
                }
                Vector3 last = Points[Points.Length - 1] - Points[Points.Length - 2];
                forward = last.sqrMagnitude > 0.0001f ? last.normalized : Vector3.forward;
                return Points[Points.Length - 1];
            }

            /// <summary>点到本轨道折线的最短距离（XZ 平面，用于"列车未偏离所属线路"校验）。</summary>
            public float DistanceTo(Vector3 p)
            {
                float best = float.MaxValue;
                for (int i = 1; i < Points.Length; i++)
                {
                    Vector3 a = Points[i - 1];
                    Vector2 ab = new Vector2(Points[i].x - a.x, Points[i].z - a.z);
                    Vector2 ap = new Vector2(p.x - a.x, p.z - a.z);
                    float len2 = ab.sqrMagnitude;
                    float t = len2 <= 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(ap, ab) / len2);
                    float d = (ap - ab * t).magnitude;
                    if (d < best) best = d;
                }
                return best;
            }
        }

        // ---------------- 构建结果 ----------------
        public class BuildResult
        {
            public Transform Root;
            public Transform Level2;
            public Transform Level3;
            public Transform Level4;
            public readonly List<Track> Tracks = new List<Track>();
            public readonly List<string> HiddenLegacy = new List<string>();
            public int PlatformCount;
            public int HallCount;
            public int TransferCount;
            public int LegacyMetroPlatform;
            public int LegacyMetroTrack;
            public int LegacyMetroConcourse;
            public int LegacyLabel;
            public string Summary;
        }

        // 旧地铁占位（StationBuilder.BuildUnderground 内创建）：只在运行时隐藏，不删除场景对象
        private static readonly string[] LegacyNames =
        {
            "MetroConcourse",
            "地铁安检与闸机",
            "Label_地铁站厅层 · 近似标高",
            "MetroPlatform",
            "MetroTrack",
            "Label_地铁 1/4 号线站台"
        };

        public static BuildResult Build(FloorController floors)
        {
            var res = new BuildResult();
            var root = new GameObject(RootName);
            root.transform.SetParent(floors.transform, false);
            res.Root = root.transform;

            res.Level2 = NewChild(root.transform, "Metro_Level2_换乘通道");
            res.Level3 = NewChild(root.transform, "Metro_Level3_站厅");
            res.Level4 = NewChild(root.transform, "Metro_Level4_站台与轨道");
            floors.Register(2, res.Level2);
            floors.Register(3, res.Level3);
            floors.Register(4, res.Level4);

            HideLegacy(floors.transform, res);
            BuildTracks(res);
            BuildPlatforms(res);
            BuildHalls(res);
            BuildTransfer(res);
            BuildLabels(res, root.AddComponent<UndergroundLabelDeclutter>());

            res.Summary = Describe(res);
            return res;
        }

        // ---------------- 旧占位隐藏 ----------------
        private static void HideLegacy(Transform sceneRoot, BuildResult res)
        {
            var all = sceneRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                bool hit = false;
                for (int k = 0; k < LegacyNames.Length; k++)
                {
                    if (t.name != LegacyNames[k]) continue;
                    hit = true;
                    break;
                }
                if (!hit) continue;

                if (t.gameObject.activeSelf) t.gameObject.SetActive(false);
                res.HiddenLegacy.Add(PathOf(t));

                if (t.name == "MetroPlatform") res.LegacyMetroPlatform++;
                else if (t.name == "MetroTrack") res.LegacyMetroTrack++;
                else if (t.name == "MetroConcourse") res.LegacyMetroConcourse++;
                else if (t.name.StartsWith("Label_")) res.LegacyLabel++;
            }
        }

        private static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            var p = t.parent;
            while (p != null)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }
            return sb.ToString();
        }

        // ---------------- 四线八轨 ----------------
        private static void BuildTracks(BuildResult res)
        {
            var l1 = LineDef("L1");
            var l4 = LineDef("L4");
            var l6 = LineDef("L6");
            var l19 = LineDef("L19");
            var hub = StationDef("HangzhouEast").Center;

            // 1 号线：外侧两线（站心 ±22）
            AddTrack(res, "L1", "1号线-外侧西线", l1.Color, 1,
                TrackXZ(hub.x - StationSpreadFar, l1.Points[0].y, l1.Points[l1.Points.Length - 1].y));
            AddTrack(res, "L1", "1号线-外侧东线", l1.Color, -1,
                TrackXZ(hub.x + StationSpreadFar, l1.Points[0].y, l1.Points[l1.Points.Length - 1].y));

            // 4 号线：内侧两线（站心 ±4）
            AddTrack(res, "L4", "4号线-内侧西线", l4.Color, 1,
                TrackXZ(hub.x - StationSpreadNear, l4.Points[0].y, l4.Points[l4.Points.Length - 1].y));
            AddTrack(res, "L4", "4号线-内侧东线", l4.Color, -1,
                TrackXZ(hub.x + StationSpreadNear, l4.Points[0].y, l4.Points[l4.Points.Length - 1].y));

            // 6 号线：东西向双线，19 号线同理（沿折点法向偏移）。整组按 EastLift 上抬，避免与 1/4 号线轨面穿插
            AddTrack(res, "L6", "6号线-南线", l6.Color, 1,
                new[] { new Vector3(l6.Points[0].x, PlatformY + EastLift, 441f), new Vector3(l6.Points[1].x, PlatformY + EastLift, 441f) });
            AddTrack(res, "L6", "6号线-北线", l6.Color, -1,
                new[] { new Vector3(l6.Points[0].x, PlatformY + EastLift, 449f), new Vector3(l6.Points[1].x, PlatformY + EastLift, 449f) });

            AddTrack(res, "L19", "19号线-南线", l19.Color, 1, OffsetLine(l19.Points, -4f, PlatformY + EastLift));
            AddTrack(res, "L19", "19号线-北线", l19.Color, -1, OffsetLine(l19.Points, 4f, PlatformY + EastLift));

            for (int i = 0; i < res.Tracks.Count; i++) BuildTrackMesh(res.Level4, res.Tracks[i]);
        }

        private static Vector3[] TrackXZ(float x, float z0, float z1)
        {
            return new[] { new Vector3(x, PlatformY, z0), new Vector3(x, PlatformY, z1) };
        }

        private static void AddTrack(BuildResult res, string key, string name, Color color, int dir, Vector3[] pts)
        {
            var tr = new Track { LineKey = key, Name = name, Color = color, Direction = dir, Points = pts };
            tr.Prepare();
            res.Tracks.Add(tr);
        }

        /// <summary>沿折线法向偏移（折点取前后法向的角平分方向），用于 19 号线上下行。</summary>
        private static Vector3[] OffsetLine(Vector2[] pts, float offset, float y)
        {
            var normals = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 prev = i > 0 ? (pts[i] - pts[i - 1]).normalized : Vector2.zero;
                Vector2 next = i < pts.Length - 1 ? (pts[i + 1] - pts[i]).normalized : Vector2.zero;
                Vector2 dir = (prev + next).normalized;
                if (dir.sqrMagnitude < 0.0001f) dir = next.sqrMagnitude > 0.0001f ? next : prev;
                var n = new Vector3(dir.y, 0f, -dir.x);
                normals[i] = n.sqrMagnitude > 0.0001f ? n.normalized : Vector3.right;
            }
            var outPts = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++)
                outPts[i] = new Vector3(pts[i].x + normals[i].x * offset, y, pts[i].y + normals[i].z * offset);
            return outPts;
        }

        private static void BuildTrackMesh(Transform parent, Track tr)
        {
            var bedMat = MeshFactory.Solid(new Color(0.34f, 0.38f, 0.44f), 0.1f, 0.25f);
            var railMat = MeshFactory.Solid(new Color(0.72f, 0.77f, 0.83f), 0.7f, 0.65f);
            var bandMat = MeshFactory.Solid(tr.Color, 0.2f, 0.6f, 0.55f);

            var root = NewChild(parent, "Track_" + tr.Name);
            for (int i = 1; i < tr.Points.Length; i++)
            {
                Vector3 a = tr.Points[i - 1];
                Vector3 b = tr.Points[i];
                float len = Vector3.Distance(a, b);
                if (len <= 0.001f) continue;
                Vector3 dir = (b - a).normalized;
                Vector3 right = new Vector3(dir.z, 0f, -dir.x);
                Vector3 mid = (a + b) * 0.5f;

                AddBar(root, "Bed", mid + Vector3.down * 0.18f, len, BedWidth, 0.3f, dir, bedMat);
                AddBar(root, "ColorBand", mid + Vector3.up * 0.03f, len, 2.2f, 0.1f, dir, bandMat);
                AddBar(root, "RailW", mid + right * TrackHalfGauge + Vector3.up * 0.12f, len, 0.5f, 0.18f, dir, railMat);
                AddBar(root, "RailE", mid - right * TrackHalfGauge + Vector3.up * 0.12f, len, 0.5f, 0.18f, dir, railMat);
            }
        }

        private static void AddBar(Transform parent, string name, Vector3 center, float length,
            float width, float height, Vector3 dir, Material mat)
        {
            var go = MeshFactory.Box(parent, name, center, new Vector3(width, height, length), mat);
            var flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude > 0.0001f)
                go.transform.localRotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
        }

        // ---------------- 站台 ----------------
        private static void BuildPlatforms(BuildResult res)
        {
            var slabMat = MeshFactory.Solid(new Color(0.66f, 0.69f, 0.74f), 0.05f, 0.18f, 0.16f);
            var edgeMat = MeshFactory.Solid(new Color(0.99f, 0.78f, 0.22f), 0.2f, 0.5f, 0.6f);

            var hub = StationDef("HangzhouEast").Center;
            var east = StationDef("EastSquare").Center;
            float y1 = PlatformY;                 // 1/4 号线组
            float y2 = PlatformY + EastLift;      // 6/19 号线组

            // 1/4 号线火车东站：双岛四线（两座岛式站台夹四条轨）
            AddPlatform(res, "站台_火车东站_岛A", hub.x - 13f, hub.y, 8f, 260f, 0f, y1, slabMat, edgeMat);
            AddPlatform(res, "站台_火车东站_岛B", hub.x + 13f, hub.y, 8f, 260f, 0f, y1, slabMat, edgeMat);

            // 6/19 号线火车东站（东广场）：两线平行，各一条侧式站台
            AddPlatform(res, "站台_东广场_6号线", east.x, 433f, 190f, 9f, 0f, y2, slabMat, edgeMat);
            AddPlatform(res, "站台_东广场_19号线", east.x, 407f, 190f, 9f, 0f, y2, slabMat, edgeMat);

            // 七个相邻站简化节点（站名完整、无错别字）
            AddPlatform(res, "站台_闸弄口", -31f, -470f, 9f, 50f, 0f, y1, slabMat, edgeMat);
            AddPlatform(res, "站台_新风", 10f, -280f, 9f, 50f, 0f, y1, slabMat, edgeMat);
            AddPlatform(res, "站台_彭埠", hub.x - 13f, 620f, 8f, 50f, 0f, y1, slabMat, edgeMat);
            AddPlatform(res, "站台_枸桔弄", -700f, 433f, 50f, 9f, 0f, y2, slabMat, edgeMat);
            AddPlatform(res, "站台_元宝塘", 700f, 433f, 50f, 9f, 0f, y2, slabMat, edgeMat);
            AddPlatform(res, "站台_驿城路", -549.2f, -141.8f, 9f, 50f, 9.55f, y2, slabMat, edgeMat);
            AddPlatform(res, "站台_御道", 700f, 383f, 50f, 9f, 0f, y2, slabMat, edgeMat);
        }

        private static void AddPlatform(BuildResult res, string name, float cx, float cz,
            float sx, float sz, float yaw, float baseY, Material slab, Material edge)
        {
            var root = NewChild(res.Level4, name);
            root.localPosition = new Vector3(cx, 0f, cz);
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);

            MeshFactory.Box(root, "Slab", new Vector3(0f, baseY + PlatformTop - PlatformThickness * 0.5f, 0f),
                new Vector3(sx, PlatformThickness, sz), slab);

            if (sz >= sx)
            {
                float ex = sx * 0.5f - 0.3f;
                MeshFactory.Box(root, "EdgeW", new Vector3(-ex, baseY + PlatformTop + 0.03f, 0f), new Vector3(0.5f, 0.06f, sz), edge);
                MeshFactory.Box(root, "EdgeE", new Vector3(ex, baseY + PlatformTop + 0.03f, 0f), new Vector3(0.5f, 0.06f, sz), edge);
            }
            else
            {
                float ez = sz * 0.5f - 0.3f;
                MeshFactory.Box(root, "EdgeS", new Vector3(0f, baseY + PlatformTop + 0.03f, -ez), new Vector3(sx, 0.06f, 0.5f), edge);
                MeshFactory.Box(root, "EdgeN", new Vector3(0f, baseY + PlatformTop + 0.03f, ez), new Vector3(sx, 0.06f, 0.5f), edge);
            }
            res.PlatformCount++;
        }

        // ---------------- 两组站厅 ----------------
        private static void BuildHalls(BuildResult res)
        {
            // 站厅地板用近乎透明的玻璃片 + 实体边梁：既能指明站厅范围，又不遮挡其下的站台与列车
            var floorMat = MeshFactory.Glass(new Color(0.30f, 0.74f, 0.82f, 0.13f));
            var edgeMat = MeshFactory.Solid(new Color(0.26f, 0.66f, 0.74f), 0.2f, 0.5f);
            var fareMat = MeshFactory.Solid(new Color(0.24f, 0.32f, 0.38f));

            AddHall(res, "站厅_火车东站1和4号线", 0f, 40f, 130f, 300f, HallY, floorMat, edgeMat, fareMat,
                new[] { -15f, 11f }, 100f);
            AddHall(res, "站厅_东广场6和19号线", 0f, 420f, 210f, 110f, HallY + EastLift, floorMat, edgeMat, fareMat,
                new[] { 0f }, 420f);
        }

        private static void AddHall(BuildResult res, string name, float cx, float cz, float sx, float sz, float y,
            Material floor, Material edge, Material fare, float[] fareX, float fareZ)
        {
            var root = NewChild(res.Level3, name);
            MeshFactory.Box(root, "HallFloor", new Vector3(cx, y, cz), new Vector3(sx, 0.3f, sz), floor);

            // 站厅轮廓边梁，避免透明地板在画面上"消失"
            float hx = sx * 0.5f, hz = sz * 0.5f;
            MeshFactory.Box(root, "HallEdgeS", new Vector3(cx, y + 0.35f, cz - hz), new Vector3(sx, 0.7f, 0.8f), edge);
            MeshFactory.Box(root, "HallEdgeN", new Vector3(cx, y + 0.35f, cz + hz), new Vector3(sx, 0.7f, 0.8f), edge);
            MeshFactory.Box(root, "HallEdgeW", new Vector3(cx - hx, y + 0.35f, cz), new Vector3(0.8f, 0.7f, sz), edge);
            MeshFactory.Box(root, "HallEdgeE", new Vector3(cx + hx, y + 0.35f, cz), new Vector3(0.8f, 0.7f, sz), edge);

            for (int i = 0; i < fareX.Length; i++)
            {
                MeshFactory.Box(root, "FareGate" + i,
                    new Vector3(fareX[i], y + 1.1f, fareZ), new Vector3(20f, 2.2f, 4f), fare);
            }
            res.HallCount++;
        }

        // ---------------- 唯一一条实体换乘通道 ----------------
        private static void BuildTransfer(BuildResult res)
        {
            var floorMat = MeshFactory.Solid(new Color(0.96f, 0.78f, 0.34f), 0.1f, 0.5f, 0.3f);
            var wallMat = MeshFactory.Solid(new Color(0.58f, 0.45f, 0.18f), 0.15f, 0.4f);
            var shaftMat = MeshFactory.Solid(new Color(0.34f, 0.54f, 0.62f), 0.2f, 0.45f);

            var root = NewChild(res.Level2, "换乘通道_出站换乘");
            const float z0 = 190f, z1 = 365f;
            float zc = (z0 + z1) * 0.5f;
            float len = z1 - z0;

            MeshFactory.Box(root, "CorridorFloor", new Vector3(0f, CorridorY, zc), new Vector3(8f, 0.4f, len), floorMat);
            MeshFactory.Box(root, "WallW", new Vector3(-4.2f, CorridorY + 0.95f, zc), new Vector3(0.4f, 1.9f, len), wallMat);
            MeshFactory.Box(root, "WallE", new Vector3(4.2f, CorridorY + 0.95f, zc), new Vector3(0.4f, 1.9f, len), wallMat);

            // 两端简化竖向连接核：把通道接到两组站厅（不做换乘人流）。
            // 南端接 1/4 号线站厅（-14.80），北端接 6/19 号线站厅（-8.80），两段高度不同。
            MeshFactory.Box(root, "ShaftSouth", new Vector3(0f, (HallY + CorridorY) * 0.5f, z0 + 2f),
                new Vector3(11f, Mathf.Abs(CorridorY - HallY), 9f), shaftMat);
            MeshFactory.Box(root, "ShaftNorth", new Vector3(0f, (HallY + EastLift + CorridorY) * 0.5f, z1 - 2f),
                new Vector3(11f, Mathf.Abs(CorridorY - HallY - EastLift), 9f), shaftMat);

            res.TransferCount = 1;
        }

        // ---------------- 文字标注 ----------------
        private static void BuildLabels(BuildResult res, UndergroundLabelDeclutter declutter)
        {
            var lv4 = res.Level4;
            Color nameColor = new Color(0.96f, 0.98f, 1.00f);
            Color hubColor = new Color(1.00f, 0.74f, 0.16f);
            Color noteColor = new Color(0.90f, 0.96f, 1.00f);
            float y1 = PlatformY + 7.5f;               // 1/4 号线组标注高度
            float y2 = PlatformY + EastLift + 7.5f;    // 6/19 号线组标注高度

            // 两组枢纽站：两个独立车站，不共用站台/站厅，不做上下层关系断言
            declutter.Add(MeshFactory.Label(lv4, IntermodalLayout.Stations[2].Name, new Vector3(-58f, y1, 6f), 16f, hubColor), 5.0f, false);
            declutter.Add(MeshFactory.Label(lv4, IntermodalLayout.SameStationText, new Vector3(-58f, y1, 40f), 9f, noteColor), 3.0f, true);
            declutter.Add(MeshFactory.Label(lv4, IntermodalLayout.Stations[5].Name, new Vector3(0f, y2, 498f), 16f, hubColor), 5.0f, false);
            declutter.Add(MeshFactory.Label(lv4, IntermodalLayout.EastSquareText, new Vector3(0f, y2, 522f), 9f, noteColor), 3.0f, true);

            // 七个相邻站站名
            declutter.Add(AddName(lv4, "闸弄口", -31f, -436f, 11f, nameColor, y1), 0f, false);
            declutter.Add(AddName(lv4, "新风", 10f, -246f, 11f, nameColor, y1), 0f, false);
            declutter.Add(AddName(lv4, "彭埠", -15f, 652f, 11f, nameColor, y1), 0f, false);
            declutter.Add(AddName(lv4, "枸桔弄", -700f, 462f, 11f, nameColor, y2), 0f, false);
            declutter.Add(AddName(lv4, "元宝塘", 700f, 462f, 11f, nameColor, y2), 0f, false);
            declutter.Add(AddName(lv4, "驿城路", -546f, -104f, 11f, nameColor, y2), 0f, false);
            declutter.Add(AddName(lv4, "御道", 700f, 352f, 11f, nameColor, y2), 0f, false);

            // 线路名（19 号线继续注明为近似色）
            declutter.Add(MeshFactory.Label(lv4, "1号线", new Vector3(-24f, y1, 700f), 10f, new Color(1.00f, 0.42f, 0.42f)), 0f, false);
            declutter.Add(MeshFactory.Label(lv4, "4号线", new Vector3(2f, y1, -395f), 10f, new Color(0.30f, 0.92f, 0.62f)), 0f, false);
            declutter.Add(MeshFactory.Label(lv4, "6号线", new Vector3(-730f, y2, 470f), 10f, new Color(0.42f, 0.74f, 1.00f)), 0f, false);
            declutter.Add(MeshFactory.Label(lv4, "19号线（近似青绿）", new Vector3(700f, y2, 425f), 10f, new Color(0.42f, 0.96f, 0.94f)), 0f, false);

            // 站厅与换乘通道说明
            declutter.Add(MeshFactory.Label(res.Level3, "地铁站厅层 · 1/4号线", new Vector3(0f, HallY + 5f, 40f), 10f, Palette.Green), 4.0f, true);
            declutter.Add(MeshFactory.Label(res.Level3, "地铁站厅层 · 6/19号线", new Vector3(0f, HallY + EastLift + 5f, 420f), 10f, Palette.Green), 4.0f, true);
            declutter.Add(MeshFactory.Label(res.Level2, IntermodalLayout.TransferText, new Vector3(0f, CorridorY + 6f, 277f), 14f, IntermodalLayout.ColorTransfer), 4.5f, true);
        }

        private static TextMesh AddName(Transform parent, string text, float x, float z, float size, Color color, float y)
        {
            return MeshFactory.Label(parent, text, new Vector3(x, y, z), size, color);
        }

        private sealed class UndergroundLabelDeclutter : MonoBehaviour
        {
            private struct Entry
            {
                public TextMesh Label;
                public Vector3 BasePos;
                public Vector3 BaseScale;
                public float GuidanceLiftY;
                public bool HideOnGuidance;
            }

            private readonly List<Entry> _entries = new List<Entry>();
            private FloorController _floors;

            public void Add(TextMesh tm, float guidanceLiftY, bool hideOnGuidance)
            {
                if (tm == null) return;
                _entries.Add(new Entry
                {
                    Label = tm,
                    BasePos = tm.transform.localPosition,
                    BaseScale = tm.transform.localScale,
                    GuidanceLiftY = guidanceLiftY,
                    HideOnGuidance = hideOnGuidance
                });
            }

            private void LateUpdate()
            {
                if (_floors == null) _floors = FindObjectOfType<FloorController>();
                bool guidanceOn = HubTwin.Guidance.GuidanceVisualizer.AnyOverlayActive;
                bool exploded = _floors != null && _floors.CurrentExplode > 0.2f;
                float scaleMul = guidanceOn ? 0.38f : (exploded ? 0.65f : 1f);

                for (int i = 0; i < _entries.Count; i++)
                {
                    var e = _entries[i];
                    if (e.Label == null) continue;
                    bool wantActive = !(guidanceOn && e.HideOnGuidance);
                    if (e.Label.gameObject.activeSelf != wantActive)
                        e.Label.gameObject.SetActive(wantActive);
                    if (!wantActive) continue;
                    e.Label.transform.localScale = e.BaseScale * scaleMul;
                    e.Label.transform.localPosition = guidanceOn
                        ? e.BasePos + Vector3.up * e.GuidanceLiftY
                        : e.BasePos;
                }
            }
        }

        // ---------------- 统计 ----------------
        private static string Describe(BuildResult res)
        {
            var sb = new StringBuilder();
            sb.AppendLine("地铁实体根=" + RootName + "（Level2/3/4 各注册一个子根，展开偏移由 FloorController 负责）");
            sb.AppendLine("轨道折线=" + res.Tracks.Count + "（4 线 × 2 方向）");
            sb.AppendLine("站台=" + res.PlatformCount);
            sb.AppendLine("站厅=" + res.HallCount);
            sb.AppendLine("换乘通道=" + res.TransferCount);
            sb.AppendLine("旧占位隐藏=" + res.HiddenLegacy.Count
                          + "（MetroPlatform " + res.LegacyMetroPlatform
                          + " / MetroTrack " + res.LegacyMetroTrack
                          + " / MetroConcourse " + res.LegacyMetroConcourse
                          + " / 旧文字 " + res.LegacyLabel + "）");
            for (int i = 0; i < res.HiddenLegacy.Count; i++) sb.AppendLine("  隐藏 " + res.HiddenLegacy[i]);
            sb.AppendLine("标高=" + PlatformY + " / " + HallY + " / " + CorridorY + "（演示示意，非施工值）");
            sb.AppendLine("6/19 号线组局部上抬=" + EastLift + "m（仅为本示意模型避让 1/4 号线轨面，不代表真实上下层关系）");
            return sb.ToString();
        }

        // ---------------- 工具 ----------------
        private static IntermodalLayout.MetroLineDef LineDef(string key)
        {
            for (int i = 0; i < IntermodalLayout.Lines.Length; i++)
                if (IntermodalLayout.Lines[i].Key == key) return IntermodalLayout.Lines[i];
            return IntermodalLayout.Lines[0];
        }

        private static IntermodalLayout.MetroStationDef StationDef(string key)
        {
            for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
                if (IntermodalLayout.Stations[i].Key == key) return IntermodalLayout.Stations[i];
            return IntermodalLayout.Stations[0];
        }

        private static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
