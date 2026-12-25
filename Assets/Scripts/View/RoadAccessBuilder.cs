using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J4：快速路实体与进出站接驳（只在 Play 时生成，不写入场景、不保存 Main.unity）。
    ///
    /// 1) 铁路走廊净空：把 J3 遗留的 4 栋占压走廊的城市楼块（含屋顶）成对平移到 |X|=880 的安全区；
    /// 2) 快速路实体：秋石 / 空港 / 钱塘三条高架，桥面顶 Y=11.80（F5 投影仍在 Y=12，避免共面）；
    /// 3) 德胜过渡：德胜既有路面顶面 Y=9.125（中心 9.00 + 厚 0.25）与秋石/空港 X=±600 之间各补 80 m 爬坡；
    /// 4) 四角节点：四个 26×26 节点板补齐转角；
    /// 5) C1 / C2 实体接驳路径（宽 8 m，地面 0.6 m；桥面边缘 X=±587 起坡，桥面上 587~600 为水平平接段）；
    /// 6) 桥墩避让：不落在股道、站台、C1/C2、城市楼块、站房与广场通行面、既有道路上。
    /// 静态几何优先合批，不开启实时阴影。
    /// </summary>
    public static class RoadAccessBuilder
    {
        public const float DeckTopY = 11.80f;
        public const float DeckThickness = 2.00f;
        public const float DeckWidth = 26f;
        public const float DeckInnerX = 587f;      // 桥面朝站房一侧边缘（坡道起点）
        public const float DeckOuterX = 613f;      // 桥面外侧边缘
        public const float AccessWidth = 8f;
        public const float AccessThickness = 0.35f;
        public const float GroundAccessY = 0.60f;
        public const float SafeBlockX = 880f;
        public const float DeshengCenterY = 9.00f;    // 既有德胜路面中心
        public const float DeshengThickness = 0.25f;  // 既有路面板块厚
        public const float DeshengTopY = 9.125f;      // 既有德胜实际顶面 = 9.00 + 0.25


        public class PathInfo
        {
            public string Id;
            public Vector3[] Points;
            public float Length;
            public float MaxSlope;
            public float MaxStep;
            public bool Continuous;
            public int GeometryFrom;      // 实体坡道起始折点索引（桥面段不重复铺装）
            public int GeometryTo;        // 实体坡道结束折点索引
            public float RampLength;      // 实体坡道（不含桥面水平平接段）长度
            public float JointSegmentLength; // 桥面水平平接段长度
        }

        public class MovedBlock
        {
            public string Name;
            public Vector3 Before;
            public Vector3 After;
            public Vector3 Size;
            public string Reason = "";
        }

        public class PierInfo
        {
            public Vector3 Pos;
            public bool Built;
            public string SkipReason = "";
        }

        public class BuildResult
        {
            public Transform Root;
            public string RootName = "";

            public int ExpresswayCount;          // 新增实体快速路 3
            public int ExistingExpresswayCount;  // 既有德胜 1
            public int CornerNodeCount;          // 四个角节点
            public int TransitionCount;          // 德胜两侧过渡段 2
            public float TransitionStartY;       // 过渡段起点顶面（=德胜实际顶面）

            public List<MovedBlock> Blocks = new List<MovedBlock>();
            public List<MovedBlock> ExtraBlocks = new List<MovedBlock>();
            public int DeckBlockConflicts;
            public int BlockPartCount;           // 城市楼块活动部件总数（块 + 顶）
            public int CorridorBlockConflicts;   // 走廊与楼块 AABB 冲突数
            public int BlockPairOverlaps;        // 移动后与其他楼块的重叠数

            public List<PierInfo> Piers = new List<PierInfo>();
            public int PierCount, PierSkipped;
            public int PierTrackConflict, PierPlatformConflict, PierAccessConflict, PierBlockConflict, PierRoadConflict;

            public int RoadRendererCount, PierRendererCount;
            public int RoadVertices, PierVertices;
            public int ShadowCasterCount, LineRendererCount;

            public PathInfo C1, C2;
            public int AccessStationConflicts, AccessTrackConflicts, AccessBlockConflicts;

            public string Summary = "";
        }

        // ---------------- 合批用的极简网格构建器 ----------------
        private class MeshBuilder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<int> T = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 wantNormal)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, wantNormal) < 0f)
                {
                    var tmp = b; b = d; d = tmp;
                }
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                T.Add(i); T.Add(i + 1); T.Add(i + 2);
                T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }

            public void Box(Vector3 min, Vector3 max)
            {
                var p000 = new Vector3(min.x, min.y, min.z);
                var p001 = new Vector3(min.x, min.y, max.z);
                var p010 = new Vector3(min.x, max.y, min.z);
                var p011 = new Vector3(min.x, max.y, max.z);
                var p100 = new Vector3(max.x, min.y, min.z);
                var p101 = new Vector3(max.x, min.y, max.z);
                var p110 = new Vector3(max.x, max.y, min.z);
                var p111 = new Vector3(max.x, max.y, max.z);
                Quad(p001, p101, p111, p011, Vector3.up);
                Quad(p000, p010, p110, p100, Vector3.down);
                Quad(p000, p001, p011, p010, Vector3.left);
                Quad(p100, p110, p111, p101, Vector3.right);
                Quad(p000, p100, p101, p001, Vector3.back);
                Quad(p010, p011, p111, p110, Vector3.forward);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (V.Count > 65000)
                {
                    m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                }
                m.SetVertices(V);
                m.SetTriangles(T, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }

        // ---------------- 主入口 ----------------
        public static BuildResult Build(FloorController floors)
        {
            var result = new BuildResult();
            var parent = floors != null ? floors.GetRoot(0) : null;
            if (parent == null)
            {
                result.Summary = "缺少 Level0 根节点，未生成";
                return result;
            }

            // 1) 铁路走廊净空
            MoveCorridorBlocks(parent, result);

            // 2) 快速路实体 + 3) 过渡段 + 4) 四角节点 + 5) C1/C2
            var rootGo = new GameObject("RoadAccess_快速路与接驳");
            var root = rootGo.transform;
            root.SetParent(parent, false);
            result.Root = root;
            result.RootName = rootGo.name;

            var roadMat = MeshFactory.Solid(new Color(0.34f, 0.36f, 0.46f), 0.20f, 0.45f, 0.03f);
            var pierMat = MeshFactory.Solid(new Color(0.28f, 0.30f, 0.38f), 0.15f, 0.35f);

            var deck = new MeshBuilder();
            var piers = new MeshBuilder();

            // 三条新增实体快速路（德胜为既有路面，不重复生成）
            AddRibbon(deck, new[]
            {
                new Vector3(-600f, DeckTopY, -455f), new Vector3(-600f, DeckTopY, 545f)
            }, DeckWidth, DeckThickness);                                    // 秋石快速路
            AddRibbon(deck, new[]
            {
                new Vector3(600f, DeckTopY, -455f), new Vector3(600f, DeckTopY, 545f)
            }, DeckWidth, DeckThickness);                                     // 空港高架路
            AddRibbon(deck, new[]
            {
                new Vector3(-600f, DeckTopY, 545f), new Vector3(600f, DeckTopY, 545f)
            }, DeckWidth, DeckThickness);                                     // 钱塘快速路
            result.ExpresswayCount = 3;
            result.ExistingExpresswayCount = 1;

            // 四角节点：26×26 节点板补齐转角
            var corners = IntermodalLayout.ExpresswayCorners;
            for (int i = 0; i < corners.Length; i++)
            {
                var c = corners[i];
                AddRibbon(deck, new[]
                {
                    new Vector3(c.x, DeckTopY, c.y - 13f), new Vector3(c.x, DeckTopY, c.y + 13f)
                }, DeckWidth, DeckThickness);
                AddRibbon(deck, new[]
                {
                    new Vector3(c.x - 13f, DeckTopY, c.y), new Vector3(c.x + 13f, DeckTopY, c.y)
                }, DeckWidth, DeckThickness);
            }
            result.CornerNodeCount = corners.Length;

            // 德胜过渡段：起点顶面 = 既有德胜实际顶面 9.125（中心 9.00 + 板厚 0.25），80 m 爬升至 11.80
            AddRibbon(deck, new[]
            {
                new Vector3(-520f, DeshengTopY, -455f), new Vector3(-600f, DeckTopY, -455f)
            }, 20f, DeckThickness);
            AddRibbon(deck, new[]
            {
                new Vector3(520f, DeshengTopY, -455f), new Vector3(600f, DeckTopY, -455f)
            }, 20f, DeckThickness);
            result.TransitionCount = 2;
            result.TransitionStartY = DeshengTopY;

            // C1 / C2：桥面内 587~600 为水平平接段（复用桥面顶面，不重复铺装），587 起为实体坡道
            result.C1 = BuildAccess(deck, "C1", new[]
            {
                new Vector3(600f, DeckTopY, 390f),        // 道路中心平接段
                new Vector3(DeckInnerX, DeckTopY, 390f),  // 朝站房一侧的桥面边缘
                new Vector3(350f, GroundAccessY, 390f),   // 坡道落地端
                new Vector3(0f, GroundAccessY, 390f),
                new Vector3(0f, GroundAccessY, 367f)
            }, 1, 4);
            result.C2 = BuildAccess(deck, "C2", new[]
            {
                new Vector3(0f, GroundAccessY, -367f),
                new Vector3(0f, GroundAccessY, -390f),
                new Vector3(-350f, GroundAccessY, -390f),
                new Vector3(-DeckInnerX, DeckTopY, -390f),  // 朝站房一侧的桥面边缘
                new Vector3(-600f, DeckTopY, -390f)         // 道路中心平接段
            }, 0, 3);

            // 桥墩：避让股道/站台/接驳路径/楼块/既有道路/站房广场
            BuildPiers(piers, result);

            // 合批输出（道桥 1 个 Mesh、桥墩 1 个 Mesh）
            var roadGo = new GameObject("RoadAccess_桥面");
            roadGo.transform.SetParent(root, false);
            var roadMf = roadGo.AddComponent<MeshFilter>();
            roadMf.sharedMesh = deck.ToMesh("RoadAccess_Deck");
            var roadMr = roadGo.AddComponent<MeshRenderer>();
            roadMr.sharedMaterial = roadMat;
            roadMr.shadowCastingMode = ShadowCastingMode.Off;
            roadMr.receiveShadows = false;
            result.RoadRendererCount = 1;
            result.RoadVertices = deck.V.Count;

            var pierGo = new GameObject("RoadAccess_桥墩");
            pierGo.transform.SetParent(root, false);
            var pierMf = pierGo.AddComponent<MeshFilter>();
            pierMf.sharedMesh = piers.ToMesh("RoadAccess_Piers");
            var pierMr = pierGo.AddComponent<MeshRenderer>();
            pierMr.sharedMaterial = pierMat;
            pierMr.shadowCastingMode = ShadowCastingMode.Off;
            pierMr.receiveShadows = false;
            result.PierRendererCount = 1;
            result.PierVertices = piers.V.Count;

            // 近景标签（简洁两块，不新增 UI 面板）
            MeshFactory.Label(root, "进站接驳", new Vector3(300f, 4.6f, 402f), 7.0f, new Color(0.72f, 0.92f, 1.00f));
            MeshFactory.Label(root, "离站接驳", new Vector3(-300f, 4.6f, -402f), 7.0f, new Color(1.00f, 0.86f, 0.62f));

            result.ShadowCasterCount = CountShadowCasters(root);
            result.LineRendererCount = root.GetComponentsInChildren<LineRenderer>(true).Length;

            result.Summary = "快速路实体=" + result.ExpresswayCount
                             + "（另既有德胜 " + result.ExistingExpresswayCount + " 条）"
                             + " 四角节点=" + result.CornerNodeCount
                             + " 过渡段=" + result.TransitionCount
                             + " 桥墩=" + result.PierCount + "/跳过 " + result.PierSkipped
                             + " 桥面顶点=" + result.RoadVertices + " 桥墩顶点=" + result.PierVertices
                             + " 渲染器=" + (result.RoadRendererCount + result.PierRendererCount)
                             + " 阴影=" + result.ShadowCasterCount
                             + " C1=" + result.C1.Length.ToString("F1") + "m C2=" + result.C2.Length.ToString("F1") + "m";
            return result;
        }

        // ---------------- 楼块净空 ----------------
        private static readonly float[][] TargetBlocks =
        {
            new[] { -719f, -111f },
            new[] { -635f, -67f },
            new[] { -630f, -250f },
            new[] { 609f, -77f }
        };

        private static void MoveCorridorBlocks(Transform parent, BuildResult result)
        {
            // 城市楼块由 StationBuilder.BuildEnvironment 生成在独立的 Environment 根下，不在 Level0 根内。
            var env = GameObject.Find("Environment");
            var searchRoot = env != null ? env.transform : parent;
            var all = searchRoot.GetComponentsInChildren<Transform>(true);
            var blocks = new List<Transform>();
            var tops = new List<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t.name == "CityBlock") blocks.Add(t);
                else if (t.name == "CityBlockTop") tops.Add(t);
            }
            result.BlockPartCount = blocks.Count + tops.Count;

            var movedBlocks = new List<Transform>();
            var movedTops = new List<Transform>();

            for (int b = 0; b < TargetBlocks.Length; b++)
            {
                float tx = TargetBlocks[b][0];
                float tz = TargetBlocks[b][1];
                var block = Nearest(blocks, tx, tz);
                var top = Nearest(tops, tx, tz);
                if (block == null || top == null) continue;

                var before = block.position;
                var topBefore = top.position;
                float side = Mathf.Sign(before.x);
                float baseX = side * SafeBlockX;

                // 候选位：|X| 860~910（规格上限），Z 小幅错开；取第一个与所有其他楼块不重叠的位置
                float[] dxs = { 0f, 0f, 0f, side * 20f, side * 20f, side * -20f, side * -20f, side * 40f };
                float[] dzs = { 0f, 60f, -60f, 0f, 60f, 0f, 60f, 0f };
                float bestX = baseX, bestZ = before.z;
                bool found = false;
                string reason = "";
                for (int c = 0; c < dxs.Length && !found; c++)
                {
                    float cx = baseX + dxs[c];
                    float cz = before.z + dzs[c];
                    if (Mathf.Abs(cx) > 910f) continue;
                    if (OverlapsAnyBlock(blocks, block, cx, cz) || OverlapsAnyBlock(tops, top, cx, cz)) continue;
                    bestX = cx; bestZ = cz; found = true;
                    if (c > 0) reason = "错开避让：X" + (dxs[c] >= 0 ? "+" : "") + dxs[c].ToString("F0")
                                        + " Z" + (dzs[c] >= 0 ? "+" : "") + dzs[c].ToString("F0");
                }
                if (!found) reason = "无空闲候选位，保持基准位";

                block.position = new Vector3(bestX, before.y, bestZ);
                top.position = new Vector3(bestX, topBefore.y, bestZ);
                movedBlocks.Add(block);
                movedTops.Add(top);

                var size = BlockSize(block);
                result.Blocks.Add(new MovedBlock
                {
                    Name = block.name + "@(" + before.x.ToString("F0") + "," + before.z.ToString("F0") + ")",
                    Before = before, After = block.position, Size = size, Reason = reason
                });
            }

            // 追加净空：既有城市楼块若压占新增桥面 / 四角节点 / C1·C2，同样平移到外侧（不删不隐藏）
            ClearDeckBlocks(blocks, tops, movedBlocks, movedTops, result);

            // 复检：走廊 AABB 冲突
            int conflict = 0;            for (int i = 0; i < blocks.Count; i++)
            {
                if (CorridorOverlap(BlockBounds(blocks[i]))) conflict++;
            }
            for (int i = 0; i < tops.Count; i++)
            {
                if (CorridorOverlap(BlockBounds(tops[i]))) conflict++;
            }
            result.CorridorBlockConflicts = conflict;

            // 复检：楼块与新增桥面/接驳路径的平面冲突
            int deckHit = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (IntersectsDeck(BlockBounds(blocks[i]))) deckHit++;
            }
            for (int i = 0; i < tops.Count; i++)
            {
                if (IntersectsDeck(BlockBounds(tops[i]))) deckHit++;
            }
            result.DeckBlockConflicts = deckHit;

            // 复检：仅统计“被搬移楼块”与其他楼块的重叠
            int pair = 0;
            for (int i = 0; i < movedBlocks.Count; i++)
            {
                var mb = BlockBounds(movedBlocks[i]);
                for (int j = 0; j < blocks.Count; j++)
                {
                    if (blocks[j] == movedBlocks[i]) continue;
                    if (BoundsOverlap(mb, BlockBounds(blocks[j]))) pair++;
                }
            }
            result.BlockPairOverlaps = pair;
        }

        /// <summary>新增桥面、四角节点与 C1/C2 的平面占位（XZ 矩形，min/max）。</summary>
        private static readonly float[][] DeckFootprints =
        {
            new[] { -613f, -587f, -455f, 545f },   // 秋石
            new[] { 587f, 613f, -455f, 545f },     // 空港
            new[] { -613f, 613f, 532f, 558f },     // 钱塘
            new[] { -600f, 600f, -468f, -442f },   // 德胜过渡带
            new[] { 0f, 617f, 382f, 398f },        // C1
            new[] { -617f, 0f, -398f, -382f }      // C2
        };

        private static void ClearDeckBlocks(List<Transform> blocks, List<Transform> tops,
            List<Transform> movedBlocks, List<Transform> movedTops, BuildResult result)
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (movedBlocks.Contains(block)) continue;
                var b = BlockBounds(block);
                if (!IntersectsDeck(b)) continue;

                var top = NearestTop(tops, block.position);
                var before = block.position;
                var topBefore = top != null ? top.position : before;
                float side = Mathf.Sign(before.x);

                float[] dxs = { side * SafeBlockX - before.x, side * 900f - before.x };
                float[] dzs = { 0f, 60f, -60f, 120f, -120f };
                float bestX = before.x, bestZ = before.z;
                bool found = false;
                for (int c = 0; c < dxs.Length && !found; c++)
                {
                    for (int d = 0; d < dzs.Length && !found; d++)
                    {
                        float cx = before.x + dxs[c];
                        float cz = before.z + dzs[d];
                        if (Mathf.Abs(cx) > 910f || Mathf.Abs(cz) > 660f) continue;
                        var cb = new Bounds(new Vector3(cx, b.center.y, cz), b.size);
                        if (IntersectsDeck(cb)) continue;
                        if (OverlapsAnyBlock(blocks, block, cx, cz)) continue;
                        if (top != null && OverlapsAnyBlock(tops, top, cx, cz)) continue;
                        bestX = cx; bestZ = cz; found = true;
                    }
                }
                if (!found) continue;

                block.position = new Vector3(bestX, before.y, bestZ);
                if (top != null) top.position = new Vector3(bestX, topBefore.y, bestZ);
                movedBlocks.Add(block);
                if (top != null) movedTops.Add(top);
                result.ExtraBlocks.Add(new MovedBlock
                {
                    Name = block.name + "@(" + before.x.ToString("F0") + "," + before.z.ToString("F0") + ")",
                    Before = before, After = block.position, Size = b.size,
                    Reason = "压占新增桥面/接驳路径，外移净空"
                });
            }
        }

        private static Transform NearestTop(List<Transform> tops, Vector3 p)
        {
            Transform best = null;
            float bestD = 1e9f;
            for (int i = 0; i < tops.Count; i++)
            {
                float d = (tops[i].position.x - p.x) * (tops[i].position.x - p.x)
                          + (tops[i].position.z - p.z) * (tops[i].position.z - p.z);
                if (d < bestD) { bestD = d; best = tops[i]; }
            }
            return bestD < 4f ? best : null;
        }

        private static bool IntersectsDeck(Bounds b)
        {
            for (int i = 0; i < DeckFootprints.Length; i++)
            {
                var r = DeckFootprints[i];
                if (b.max.x > r[0] && b.min.x < r[1] && b.max.z > r[2] && b.min.z < r[3]) return true;
            }
            return false;
        }

        private static bool OverlapsAnyBlock(List<Transform> list, Transform self, float x, float z)        {
            var size = BlockSize(self);
            var b = new Bounds(new Vector3(x, self.position.y, z), size);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == self) continue;
                if (BoundsOverlap(b, BlockBounds(list[i]))) return true;
            }
            return false;
        }

        private static Transform Nearest(List<Transform> list, float x, float z)
        {
            Transform best = null;
            float bestD = 1e9f;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i].position;
                float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                if (d < bestD) { bestD = d; best = list[i]; }
            }
            return bestD < 400f ? best : null;
        }

        private static bool OverlapsOtherBlock(List<Transform> list, Transform self, float x, float z, int skipIndex)
        {
            var size = BlockSize(self);
            var b = new Bounds(new Vector3(x, self.position.y, z), size);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == self) continue;
                if (BoundsOverlap(b, BlockBounds(list[i]))) return true;
            }
            return false;
        }

        private static Vector3 BlockSize(Transform t)
        {
            var r = t.GetComponent<Renderer>();
            if (r != null) return r.bounds.size;
            return t.localScale;
        }

        private static Bounds BlockBounds(Transform t)
        {
            var r = t.GetComponent<Renderer>();
            if (r != null) return r.bounds;
            return new Bounds(t.position, t.localScale);
        }

        private static bool CorridorOverlap(Bounds b)
        {
            // 铁路走廊：|X| 450~820，|Z| <= 260
            float minX = b.center.x - b.extents.x, maxX = b.center.x + b.extents.x;
            float minZ = b.center.z - b.extents.z, maxZ = b.center.z + b.extents.z;
            bool xHit = maxX > 450f && minX < 820f || (minX < -450f && maxX > -820f);
            bool zHit = minZ < 260f && maxZ > -260f;
            return xHit && zHit;
        }

        private static bool BoundsOverlap(Bounds a, Bounds b)
        {
            return a.min.x < b.max.x && a.max.x > b.min.x
                   && a.min.z < b.max.z && a.max.z > b.min.z;
        }

        // ---------------- 路径与桥墩 ----------------
        /// <summary>
        /// 生成接驳路径。Length / MaxSlope 按完整折线（含桥面水平平接段）计算；
        /// 实体坡道只铺 geometryFrom~geometryTo 折点，桥面平接段复用快速路桥面顶面，不重复铺装（避免共面 z-fighting）。
        /// </summary>
        private static PathInfo BuildAccess(MeshBuilder deck, string id, Vector3[] pts, int geometryFrom, int geometryTo)
        {
            var info = new PathInfo
            {
                Id = id,
                Points = pts,
                GeometryFrom = geometryFrom,
                GeometryTo = geometryTo
            };
            float len = 0f, maxSlope = 0f, maxStep = 0f, rampLen = 0f;
            for (int i = 1; i < pts.Length; i++)
            {
                var d = pts[i] - pts[i - 1];
                float h = new Vector2(d.x, d.z).magnitude;
                float seg = d.magnitude;
                len += seg;
                if (h > 0.001f) maxSlope = Mathf.Max(maxSlope, Mathf.Abs(d.y) / h);
                maxStep = Mathf.Max(maxStep, seg);
                // 桥面平接段（被排除在实体坡道外的折线部分）不计入坡道长度：
                // 折线段 i 连接 pts[i-1]→pts[i]，只有两端都在 [geometryFrom, geometryTo] 内才算坡道几何
                if (i > geometryFrom && i <= geometryTo) rampLen += seg;
            }
            info.Length = len;
            info.MaxSlope = maxSlope;
            info.MaxStep = maxStep;
            info.Continuous = true;
            info.RampLength = rampLen;
            info.JointSegmentLength = len - rampLen;

            var geom = new Vector3[geometryTo - geometryFrom + 1];
            System.Array.Copy(pts, geometryFrom, geom, 0, geom.Length);
            AddRibbon(deck, geom, AccessWidth, AccessThickness);
            return info;
        }

        /// <summary>按弧长在折线上采样（用于防穿插校验）。distance 超界时自动夹取。</summary>
        public static Vector3 SamplePath(PathInfo info, float distance)
        {
            var pts = info.Points;
            if (pts == null || pts.Length == 0) return Vector3.zero;
            if (distance <= 0f) return pts[0];
            float acc = 0f;
            for (int i = 1; i < pts.Length; i++)
            {
                float seg = Vector3.Distance(pts[i - 1], pts[i]);
                if (acc + seg >= distance)
                    return Vector3.Lerp(pts[i - 1], pts[i], seg <= 0.0001f ? 0f : (distance - acc) / seg);
                acc += seg;
            }
            return pts[pts.Length - 1];
        }

        /// <summary>沿中心线生成带厚度的路面棱柱（顶面 Y = 点 Y）。</summary>
        private static void AddRibbon(MeshBuilder mb, Vector3[] pts, float width, float thickness)
        {
            float hw = width * 0.5f;
            for (int i = 1; i < pts.Length; i++)
            {
                Vector3 p0 = pts[i - 1], p1 = pts[i];
                Vector3 dir = p1 - p0;
                Vector3 flat = new Vector3(dir.x, 0f, dir.z);
                if (flat.sqrMagnitude < 0.0001f) continue;
                flat.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, flat).normalized * hw;

                Vector3 a0 = p0 + side, b0 = p0 - side;
                Vector3 a1 = p1 + side, b1 = p1 - side;
                Vector3 a0b = a0 - Vector3.up * thickness, b0b = b0 - Vector3.up * thickness;
                Vector3 a1b = a1 - Vector3.up * thickness, b1b = b1 - Vector3.up * thickness;

                mb.Quad(a0, b0, b1, a1, Vector3.up);
                mb.Quad(a0b, a1b, b1b, b0b, Vector3.down);
                mb.Quad(a0, a1, a1b, a0b, side.normalized);
                mb.Quad(b0, b0b, b1b, b1, -side.normalized);

                if (i == 1)
                {
                    var n = -flat;
                    mb.Quad(a0, a0b, b0b, b0, n);
                }
                if (i == pts.Length - 1)
                {
                    mb.Quad(a1, b1, b1b, a1b, flat);
                }
            }
        }

        private static void BuildPiers(MeshBuilder mb, BuildResult result)
        {
            // 秋石 / 空港：紧贴铁路走廊外缘（|Z|=265）开始，向外每 60 m 一组；
            // 走廊内（|Z|<260）一律不设墩，保证场区净空。
            float[] zs = { 265f, 325f, 385f, 445f, 505f, -265f, -325f, -385f, -445f, -505f };
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -600f : 600f;
                for (int i = 0; i < zs.Length; i++) TryPier(mb, result, new Vector3(x, 0f, zs[i]), "秋石/空港");
            }
            // 钱塘：沿 X 每 70 m 一组，避开两端转角
            for (float x = -520f; x <= 520f; x += 70f)
            {
                TryPier(mb, result, new Vector3(x, 0f, 545f), "钱塘");
            }
        }

        private static void TryPier(MeshBuilder mb, BuildResult result, Vector3 ground, string road)
        {
            var info = new PierInfo { Pos = ground };
            result.Piers.Add(info);

            const float halfShaft = 1.1f, capHalf = 2.6f;
            // 与股道/站台 AABB 冲突
            if (Mathf.Abs(ground.x) <= 450f + halfShaft && Mathf.Abs(ground.z) <= 240f + halfShaft)
            {
                info.SkipReason = "股道/站台";
                result.PierTrackConflict++;
                result.PierSkipped++;
                return;
            }
            // 与铁路走廊冲突
            if (Mathf.Abs(ground.x) > 450f - halfShaft && Mathf.Abs(ground.x) < 820f + halfShaft
                && Mathf.Abs(ground.z) < 260f + halfShaft)
            {
                info.SkipReason = "铁路走廊";
                result.PierTrackConflict++;
                result.PierSkipped++;
                return;
            }
            // 与 C1/C2 冲突
            if (Mathf.Abs(ground.z - 390f) < 4f + capHalf && ground.x > -620f && ground.x < 620f)
            {
                info.SkipReason = "C1接驳路径";
                result.PierAccessConflict++;
                result.PierSkipped++;
                return;
            }
            if (Mathf.Abs(ground.z + 390f) < 4f + capHalf && ground.x > -620f && ground.x < 620f)
            {
                info.SkipReason = "C2接驳路径";
                result.PierAccessConflict++;
                result.PierSkipped++;
                return;
            }
            // 与站房、广场主通行面冲突
            if (Mathf.Abs(ground.x) < 210f && Mathf.Abs(ground.z) < 370f)
            {
                info.SkipReason = "站房/广场";
                result.PierAccessConflict++;
                result.PierSkipped++;
                return;
            }
            // 与既有 6 条道路冲突
            var roads = HubLayout.Roads;
            for (int i = 0; i < roads.Count; i++)
            {
                var rd = roads[i];
                var a = new Vector2(rd.Start.x, rd.Start.z);
                var b2 = new Vector2(rd.End.x, rd.End.z);
                float d = DistanceToSegment(new Vector2(ground.x, ground.z), a, b2);
                if (d < rd.Width * 0.5f + capHalf)
                {
                    info.SkipReason = "既有道路:" + rd.Name;
                    result.PierRoadConflict++;
                    result.PierSkipped++;
                    return;
                }
            }
            // 与城市楼块冲突
            var blocks = Object.FindObjectsOfType<Transform>();
            for (int i = 0; i < blocks.Length; i++)
            {
                if (!blocks[i].name.StartsWith("CityBlock")) continue;
                var bb = BlockBounds(blocks[i]);
                if (ground.x > bb.min.x - capHalf && ground.x < bb.max.x + capHalf
                    && ground.z > bb.min.z - capHalf && ground.z < bb.max.z + capHalf)
                {
                    info.SkipReason = "城市楼块";
                    result.PierBlockConflict++;
                    result.PierSkipped++;
                    return;
                }
            }

            info.Built = true;
            result.PierCount++;
            // 墩身 + 盖梁
            mb.Box(new Vector3(ground.x - halfShaft, 0f, ground.z - halfShaft),
                   new Vector3(ground.x + halfShaft, 9.4f, ground.z + halfShaft));
            mb.Box(new Vector3(ground.x - capHalf, 9.4f, ground.z - capHalf),
                   new Vector3(ground.x + capHalf, DeckTopY - DeckThickness, ground.z + capHalf));
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 0.0001f) return (p - a).magnitude;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return (p - (a + ab * t)).magnitude;
        }

        private static int CountShadowCasters(Transform root)
        {
            int n = 0;
            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
                if (rs[i].shadowCastingMode != ShadowCastingMode.Off) n++;
            return n;
        }

        /// <summary>神经网络不可用时的兜底说明用摘要。</summary>
        public static string Describe(BuildResult r)
        {
            if (r == null) return "未构建";
            var sb = new StringBuilder();
            sb.AppendLine(r.Summary);
            return sb.ToString();
        }
    }
}
