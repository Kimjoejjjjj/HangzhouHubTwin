using HubTwin.Core;
using HubTwin.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J1 收尾版：静态联运总图构建器。
    /// 只读 IntermodalLayout 的坐标与文字；世界层只保留几何、站名、线路名、方向名，
    /// 标题/图例/声明改为 HUD Canvas 下的 Screen Space 信息层（BuildInfoLayer）。
    /// 不参与既有仿真与 KPI，不投射实时阴影，不含任何每帧组件。
    /// </summary>
    public static class IntermodalNetworkBuilder
    {
        public const string RootName = "IntermodalProjection";
        public const string InfoLayerName = "IntermodalInfoLayer";

        private sealed class MeshBuf
        {
            public readonly System.Collections.Generic.List<Vector3> V = new System.Collections.Generic.List<Vector3>(8192);
            public readonly System.Collections.Generic.List<int> T = new System.Collections.Generic.List<int>(16384);

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                T.Add(i); T.Add(i + 2); T.Add(i + 1);
                T.Add(i); T.Add(i + 3); T.Add(i + 2);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c);
                T.Add(i); T.Add(i + 2); T.Add(i + 1);
            }

            public void Box(Vector3 center, Vector3 size)
            {
                float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
                Vector3 p000 = center + new Vector3(-hx, -hy, -hz);
                Vector3 p100 = center + new Vector3(hx, -hy, -hz);
                Vector3 p110 = center + new Vector3(hx, hy, -hz);
                Vector3 p010 = center + new Vector3(-hx, hy, -hz);
                Vector3 p001 = center + new Vector3(-hx, -hy, hz);
                Vector3 p101 = center + new Vector3(hx, -hy, hz);
                Vector3 p111 = center + new Vector3(hx, hy, hz);
                Vector3 p011 = center + new Vector3(-hx, hy, hz);
                Quad(p010, p110, p111, p011); // +Y
                Quad(p001, p101, p100, p000); // -Y
                Quad(p000, p100, p110, p010); // -Z
                Quad(p001, p011, p111, p101); // +Z
                Quad(p000, p010, p011, p001); // -X
                Quad(p100, p101, p111, p110); // +X
            }

            /// <summary>紧凑描边：沿 XZ 画四根细条围住节点。</summary>
            public void Frame(float cx, float cz, float sx, float sz, float y, float bar, float height)
            {
                float hx = sx * 0.5f, hz = sz * 0.5f;
                Box(new Vector3(cx, y, cz + hz), new Vector3(sx + bar * 2f, height, bar));
                Box(new Vector3(cx, y, cz - hz), new Vector3(sx + bar * 2f, height, bar));
                Box(new Vector3(cx - hx, y, cz), new Vector3(bar, height, sz));
                Box(new Vector3(cx + hx, y, cz), new Vector3(bar, height, sz));
            }

            public void Ribbon(Vector3 p0, Vector3 p1, float width, bool dash, float dashLen, float gapLen)
            {
                float len = Vector3.Distance(p0, p1);
                if (len < 0.01f) return;
                if (!dash)
                {
                    Segment(p0, p1, width);
                    return;
                }
                float s = 0f;
                while (s < len)
                {
                    float e = Mathf.Min(s + dashLen, len);
                    Segment(Vector3.Lerp(p0, p1, s / len), Vector3.Lerp(p0, p1, e / len), width);
                    s += dashLen + gapLen;
                }
            }

            private void Segment(Vector3 p0, Vector3 p1, float width)
            {
                Vector3 dir = p1 - p0; dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) return;
                dir.Normalize();
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * (width * 0.5f);
                Quad(p0 - perp, p0 + perp, p1 + perp, p1 - perp);
            }

            public GameObject Commit(Transform parent, string name, Material mat)
            {
                if (V.Count == 0) return null;
                var mesh = new Mesh { name = "Mesh_" + name };
                mesh.SetVertices(V);
                mesh.SetTriangles(T, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                return go;
            }
        }

        public static Transform Build(Transform parent)
        {
            var root = new GameObject(RootName).transform;
            root.SetParent(parent, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
            root.gameObject.SetActive(false);   // 仅 F5 显示

            BuildMetroLines(root);
            BuildStations(root);
            BuildTransfer(root);
            BuildRail(root);
            BuildExpressways(root);
            BuildConnectors(root);

            return root;
        }

        // ---------------- 地铁四条线路 ----------------
        private static void BuildMetroLines(Transform root)
        {
            for (int i = 0; i < IntermodalLayout.Lines.Length; i++)
            {
                var def = IntermodalLayout.Lines[i];
                var buf = new MeshBuf();
                for (int s = 0; s < def.Points.Length - 1; s++)
                {
                    Vector3 p0 = new Vector3(def.Points[s].x, IntermodalLayout.LineY, def.Points[s].y);
                    Vector3 p1 = new Vector3(def.Points[s + 1].x, IntermodalLayout.LineY, def.Points[s + 1].y);
                    if (!def.DashInStation)
                    {
                        buf.Ribbon(p0, p1, IntermodalLayout.LineWidth, false, 0f, 0f);
                        continue;
                    }
                    // 穿越站房段改虚线：保证屋面和扶梯洞口不被完全遮挡
                    float z0 = p0.z, z1 = p1.z;
                    float dz = z1 - z0;
                    if (Mathf.Abs(dz) < 0.01f) { buf.Ribbon(p0, p1, IntermodalLayout.LineWidth, false, 0f, 0f); continue; }
                    float tA = Mathf.Clamp01((IntermodalLayout.StationCrossZMin - z0) / dz);
                    float tB = Mathf.Clamp01((IntermodalLayout.StationCrossZMax - z0) / dz);
                    float tLo = Mathf.Min(tA, tB), tHi = Mathf.Max(tA, tB);
                    if (tLo > 0.001f) buf.Ribbon(Vector3.Lerp(p0, p1, 0f), Vector3.Lerp(p0, p1, tLo), IntermodalLayout.LineWidth, false, 0f, 0f);
                    if (tHi - tLo > 0.001f) buf.Ribbon(Vector3.Lerp(p0, p1, tLo), Vector3.Lerp(p0, p1, tHi), IntermodalLayout.LineWidth, true, 14f, 10f);
                    if (tHi < 0.999f) buf.Ribbon(Vector3.Lerp(p0, p1, tHi), Vector3.Lerp(p0, p1, 1f), IntermodalLayout.LineWidth, false, 0f, 0f);
                }
                buf.Commit(root, "MetroLine_" + def.Key, MeshFactory.Unlit(def.Color));

                var tm = MeshFactory.Label(root, def.Name, new Vector3(def.LabelX, IntermodalLayout.LineLabelY, def.LabelZ),
                    22f, def.TextColor, 160f);
                tm.name = "MetroLineLabel_" + def.Key;
            }
        }

        // ---------------- 9 个站节点：深色小盘 + 紧凑描边（合批 2 个 Mesh） ----------------
        private static void BuildStations(Transform root)
        {
            var plates = new MeshBuf();
            var edges = new MeshBuf();
            for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
            {
                var st = IntermodalLayout.Stations[i];
                plates.Box(new Vector3(st.Center.x, IntermodalLayout.NodeY, st.Center.y),
                    new Vector3(st.Size.x, IntermodalLayout.NodeThickness, st.Size.y));
                edges.Frame(st.Center.x, st.Center.y, st.Size.x, st.Size.y,
                    IntermodalLayout.NodeEdgeY, IntermodalLayout.NodeEdgeBar, IntermodalLayout.NodeEdgeHeight);
            }
            plates.Commit(root, "MetroStationNodes", MeshFactory.Unlit(IntermodalLayout.ColorNode));
            edges.Commit(root, "MetroStationNodeEdges", MeshFactory.Unlit(IntermodalLayout.ColorNodeEdge));

            for (int i = 0; i < IntermodalLayout.Stations.Length; i++)
            {
                var st = IntermodalLayout.Stations[i];
                var color = st.Hub ? IntermodalLayout.ColorHubText : IntermodalLayout.ColorStationText;
                var tm = MeshFactory.Label(root, st.Name, st.LabelPos, st.LabelSize, color, 420f);
                tm.name = "StationLabel_" + st.Key;
            }

            // 换乘口径文字（不使用时间/里程）
            var a = MeshFactory.Label(root, IntermodalLayout.SameStationText,
                new Vector3(-150f, IntermodalLayout.TransferLabelY + 1.2f, 170f), 20f, IntermodalLayout.ColorHubText, 320f);
            a.name = "Note_SameStationPlatform";

            var b = MeshFactory.Label(root, IntermodalLayout.EastSquareText,
                new Vector3(135f, IntermodalLayout.TransferLabelY + 1.2f, 420f), 18f, IntermodalLayout.ColorHubText, 220f);
            b.name = "Note_EastSquareSameStation";
        }

        // ---------------- 出站换乘通道（1 条） ----------------
        private static void BuildTransfer(Transform root)
        {
            var buf = new MeshBuf();
            buf.Ribbon(IntermodalLayout.TransferStart, IntermodalLayout.TransferEnd,
                IntermodalLayout.TransferWidth, true, 10f, 8f);
            buf.Box(IntermodalLayout.TransferStart + new Vector3(0f, 0f, 2f), new Vector3(10f, 2f, 6f));
            buf.Box(IntermodalLayout.TransferEnd - new Vector3(0f, 0f, 2f), new Vector3(10f, 2f, 6f));
            buf.Commit(root, "TransferCorridor", MeshFactory.Unlit(IntermodalLayout.ColorTransfer));

            var tm = MeshFactory.Label(root, IntermodalLayout.TransferText, IntermodalLayout.TransferLabelPos,
                18f, IntermodalLayout.ColorTransfer, 340f);
            tm.name = "TransferLabel";
        }

        // ---------------- 铁路六个外部方向（静态走廊 + 大箭头） ----------------
        private static void BuildRail(Transform root)
        {
            var buf = new MeshBuf();
            for (int i = 0; i < IntermodalLayout.RailDirections.Length; i++)
            {
                var d = IntermodalLayout.RailDirections[i];
                float sign = Mathf.Sign(d.EndX);
                Vector3 inner = new Vector3(sign * IntermodalLayout.RailStubStartX, IntermodalLayout.RailY, d.Z);
                Vector3 outer = new Vector3(d.EndX, IntermodalLayout.RailY, d.Z);
                buf.Ribbon(inner, outer, IntermodalLayout.RailWidth, false, 0f, 0f);
                // 外端箭头，指示外部联系方向
                Vector3 tip = new Vector3(d.EndX + sign * IntermodalLayout.RailArrowLength, IntermodalLayout.RailY, d.Z);
                Vector3 baseIn = new Vector3(d.EndX, IntermodalLayout.RailY, d.Z);
                Vector3 w = new Vector3(0f, 0f, IntermodalLayout.RailArrowHalfWidth);
                buf.Tri(baseIn - w, baseIn + w, tip);
            }
            buf.Commit(root, "RailCorridors", MeshFactory.Unlit(IntermodalLayout.ColorRail));

            for (int i = 0; i < IntermodalLayout.RailDirections.Length; i++)
            {
                var d = IntermodalLayout.RailDirections[i];
                var tm = MeshFactory.Label(root, d.Label, d.LabelPos, 24f, IntermodalLayout.ColorRailText, 300f);
                tm.name = "RailLabel_" + i;
            }
        }

        // ---------------- 快速路围合（新增 3 条 + 4 角节点；德胜沿用既有路面） ----------------
        private static void BuildExpressways(Transform root)
        {
            var buf = new MeshBuf();
            for (int i = 0; i < IntermodalLayout.Expressways.Length; i++)
            {
                var e = IntermodalLayout.Expressways[i];
                if (e.Existing) continue; // 既有路面已存在，不重复建面
                buf.Ribbon(e.Start, e.End, e.Width, false, 0f, 0f);
            }
            for (int i = 0; i < IntermodalLayout.ExpresswayCorners.Length; i++)
            {
                var c = IntermodalLayout.ExpresswayCorners[i];
                buf.Box(new Vector3(c.x, 12f, c.y), new Vector3(32f, 2f, 32f));
            }
            buf.Commit(root, "ExpresswayEnclosure", MeshFactory.Unlit(IntermodalLayout.ColorExpressway));

            for (int i = 0; i < IntermodalLayout.Expressways.Length; i++)
            {
                var e = IntermodalLayout.Expressways[i];
                var roadColor = e.OnBand ? IntermodalLayout.ColorRoadText : IntermodalLayout.ColorRoadGroundText;
                var tm = MeshFactory.Label(root, e.Name, e.LabelPos, 26f, roadColor, 340f);
                tm.name = "RoadLabel_" + i;
            }
        }

        // ---------------- 6 条地面接驳路径 ----------------
        private static void BuildConnectors(Transform root)
        {
            var buf = new MeshBuf();
            for (int i = 0; i < IntermodalLayout.Connectors.Length; i++)
            {
                var c = IntermodalLayout.Connectors[i];
                for (int s = 0; s < c.Points.Length - 1; s++)
                {
                    Vector3 p0 = new Vector3(c.Points[s].x, IntermodalLayout.ConnectorY, c.Points[s].y);
                    Vector3 p1 = new Vector3(c.Points[s + 1].x, IntermodalLayout.ConnectorY, c.Points[s + 1].y);
                    buf.Ribbon(p0, p1, IntermodalLayout.ConnectorWidth, true, 20f, 12f);
                }
            }
            buf.Commit(root, "GroundConnectors", MeshFactory.Unlit(IntermodalLayout.ColorConnector));
        }

        // ---------------- F5 总图信息层（Screen Space，挂在 HUD Canvas 下，仅 F5 显示） ----------------
        /// <summary>
        /// 标题、图例、三条示意声明改为 UI 层，避免世界文字被顶栏压住、字号过小。
        /// 全部文案与颜色取自 IntermodalLayout，不在 HUD 侧另写一套线路数据。
        /// </summary>
        public static GameObject BuildInfoLayer(RectTransform canvasRoot)
        {
            var layerRt = UiKit.Rect(canvasRoot, InfoLayerName, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layer = layerRt.gameObject;

            // 标题：顶部栏下方，左对齐
            var titlePanel = UiKit.Panel(layerRt, "TitlePanel", new Vector2(0f, 1f), new Vector2(16f, -76f),
                new Vector2(660f, 46f), new Color(0.03f, 0.07f, 0.12f, 0.90f));
            UiKit.AddBorder(titlePanel, new Color(0.16f, 0.62f, 0.86f, 0.6f));
            var accent = UiKit.Panel(titlePanel.rectTransform, "Accent", new Vector2(0f, 0.5f), Vector2.zero,
                new Vector2(5f, 46f), Palette.Cyan);
            accent.raycastTarget = false;
            var title = UiKit.Label(titlePanel.rectTransform, "Title", IntermodalLayout.Title, 26,
                IntermodalLayout.ColorTitleText, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(614f, 36f));
            title.alignment = TextAnchor.MiddleLeft;

            // 图例：左侧，18 号字，色块 + 文字
            var legendPanel = UiKit.Panel(layerRt, "LegendPanel", new Vector2(0f, 1f), new Vector2(16f, -130f),
                new Vector2(240f, 396f), new Color(0.03f, 0.07f, 0.12f, 0.88f));
            UiKit.AddBorder(legendPanel, new Color(0.16f, 0.62f, 0.86f, 0.45f));
            UiKit.Label(legendPanel.rectTransform, "LegendHeader", IntermodalLayout.LegendTitle, 14, Palette.Cyan,
                new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(210f, 22f));

            for (int i = 0; i < IntermodalLayout.Legend.Length; i++)
            {
                var item = IntermodalLayout.Legend[i];
                float y = -42f - i * 34f;
                if (item.Dashed)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        var bar = UiKit.Panel(legendPanel.rectTransform, "LegendChip" + i + "_" + k,
                            new Vector2(0f, 1f), new Vector2(14f + k * 9f, y - 6f), new Vector2(6f, 14f), item.Color);
                        bar.raycastTarget = false;
                    }
                }
                else
                {
                    var chip = UiKit.Panel(legendPanel.rectTransform, "LegendChip" + i,
                        new Vector2(0f, 1f), new Vector2(14f, y - 6f), new Vector2(26f, 14f), item.Color);
                    chip.raycastTarget = false;
                }
                var txt = UiKit.Label(legendPanel.rectTransform, "LegendText" + i, item.Text, 18,
                    IntermodalLayout.ColorLegendText, new Vector2(0f, 1f), new Vector2(54f, y - 12f), new Vector2(176f, 26f));
                txt.alignment = TextAnchor.MiddleLeft;
            }

            // 三条示意声明：左下，位于底部控制栏上方
            var notePanel = UiKit.Panel(layerRt, "NotePanel", Vector2.zero, new Vector2(16f, 132f),
                new Vector2(320f, 104f), new Color(0.03f, 0.07f, 0.12f, 0.84f));
            UiKit.AddBorder(notePanel, new Color(0.16f, 0.62f, 0.86f, 0.35f));
            string[] notes = { IntermodalLayout.NoteProjection, IntermodalLayout.NoteTopology, IntermodalLayout.NoteRail };
            for (int i = 0; i < notes.Length; i++)
            {
                var t = UiKit.Label(notePanel.rectTransform, "MapNote" + i, notes[i], 15,
                    IntermodalLayout.ColorNoteText, new Vector2(0f, 1f), new Vector2(12f, -12f - i * 30f), new Vector2(296f, 26f));
                t.alignment = TextAnchor.MiddleLeft;
            }

            layer.SetActive(false);
            return layer;
        }
    }
}
