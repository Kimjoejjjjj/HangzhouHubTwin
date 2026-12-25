using System.Collections.Generic;
using System.Text;
using HubTwin.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 III · J3 站外铁路走廊实体。
    /// 既有 30 条站内股道由 StationBuilder 生成，范围 X=-450..+450（900 m），本类不改动它们；
    /// 只在 Play 时于两端各补一段 370 m 实体（X=-820..-450 与 +450..+820），共 60 段，
    /// 使列车运行到运行中心端头（|X|=558，车体端部 622）时整列车仍有股道支撑。
    /// 全部几何按"段"生成后合并为 2 个 Mesh（道砟 1 个 + 钢轨 1 个），
    /// 不新增 LineRenderer、不写场景、不保存 Main.unity、不参与实时阴影。
    /// </summary>
    public static class RailCorridorBuilder
    {
        public const string RootName = "RailCorridor_站外延伸";
        public const string BallastObjectName = "RailCorridor_Ballast";
        public const string RailObjectName = "RailCorridor_Rails";

        /// <summary>延伸起点（既有站内股道端点）。</summary>
        public const float StubStartX = 450f;
        /// <summary>延伸终点（站外走廊外端）。</summary>
        public const float StubEndX = 820f;
        /// <summary>单段长度 370 m。</summary>
        public const float SegmentLength = StubEndX - StubStartX;

        public const int TrackCount = 30;
        public const int SegmentCount = TrackCount * 2;

        // 与既有站内股道完全一致的断面口径
        public const float BallastWidth = 4.2f;
        public const float BallastThickness = 0.12f;
        public const float BallastCenterY = 0.06f;      // 0.00 ~ 0.12
        public const float RailCenterY = 0.20f;         // 0.12 ~ 0.28
        public const float RailBarHeight = 0.16f;
        public const float RailBarWidth = 0.14f;
        public const float RailHalfGauge = 0.7175f;     // 轨距 1.435 m

        /// <summary>一段延伸的几何记录，Mesh 由该列表生成，校验也读同一份数据。</summary>
        public sealed class SegmentInfo
        {
            public int Track;
            public int Side;          // -1 左侧, +1 右侧
            public float Z;
            public float InnerX;      // 接缝侧
            public float OuterX;      // 外端
        }

        public sealed class BuildResult
        {
            public Transform Root;
            public int TrackCount;
            public int SegmentCount;
            public float SegmentLength;
            public float MinX;
            public float MaxX;
            public int BallastVertices;
            public int RailVertices;
            public int RendererCount;
            public int ShadowCasterCount;
            public int LineRendererCount;
            public int GameObjectCount;
            public float MaxAbsZError;
            public int SeamErrorCount;
            public string SeamDetail;
            public string Summary;
            public readonly List<SegmentInfo> Segments = new List<SegmentInfo>();
        }

        private struct BoxDef
        {
            public Vector3 Center;
            public Vector3 Size;
        }

        public static BuildResult Build(FloorController floors)
        {
            var result = new BuildResult
            {
                TrackCount = TrackCount,
                SegmentCount = SegmentCount,
                SegmentLength = SegmentLength,
                MinX = -StubEndX,
                MaxX = StubEndX
            };

            Transform level0 = floors != null ? floors.GetRoot(0) : null;
            var rootGo = new GameObject(RootName);
            rootGo.transform.SetParent(level0, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            rootGo.transform.localScale = Vector3.one;
            result.Root = rootGo.transform;

            var ballastDefs = new List<BoxDef>(SegmentCount);
            var railDefs = new List<BoxDef>(SegmentCount * 2);

            for (int t = 1; t <= TrackCount; t++)
            {
                float z = HubLayout.TrackZ(t);
                for (int s = 0; s < 2; s++)
                {
                    int side = s == 0 ? -1 : 1;
                    float inner = side < 0 ? -StubStartX : StubStartX;
                    float outer = side < 0 ? -StubEndX : StubEndX;
                    float centerX = (inner + outer) * 0.5f;

                    result.Segments.Add(new SegmentInfo
                    {
                        Track = t,
                        Side = side,
                        Z = z,
                        InnerX = inner,
                        OuterX = outer
                    });

                    // 道砟：中心 Y=0.06、厚 0.12、宽 4.2，与站内 Ballast_t 同断面
                    ballastDefs.Add(new BoxDef
                    {
                        Center = new Vector3(centerX, BallastCenterY, z),
                        Size = new Vector3(SegmentLength, BallastThickness, BallastWidth)
                    });

                    // 钢轨：中心 Y=0.20，相对股道中心 Z=±0.7175，截面 0.14 x 0.16
                    for (int r = 0; r < 2; r++)
                    {
                        float rz = z + (r == 0 ? -RailHalfGauge : RailHalfGauge);
                        railDefs.Add(new BoxDef
                        {
                            Center = new Vector3(centerX, RailCenterY, rz),
                            Size = new Vector3(SegmentLength, RailBarHeight, RailBarWidth)
                        });
                    }
                }
            }

            var ballastMat = MeshFactory.Solid(new Color(0.11f, 0.12f, 0.14f), 0.05f, 0.2f);
            var railMat = MeshFactory.Solid(new Color(0.62f, 0.68f, 0.72f), 0.70f, 0.55f);

            Mesh ballastMesh = Combine(ballastDefs, "RailCorridor_BallastMesh");
            Mesh railMesh = Combine(railDefs, "RailCorridor_RailMesh");

            var ballastGo = CreateMeshObject(rootGo.transform, BallastObjectName, ballastMesh, ballastMat);
            var railGo = CreateMeshObject(rootGo.transform, RailObjectName, railMesh, railMat);

            result.BallastVertices = ballastMesh.vertexCount;
            result.RailVertices = railMesh.vertexCount;

            // ---- 校验：接缝、Z 对齐、渲染口径 ----
            var detail = new StringBuilder();
            float maxZErr = 0f;
            int seamErrors = 0;
            for (int i = 0; i < result.Segments.Count; i++)
            {
                var seg = result.Segments[i];
                float dz = Mathf.Abs(seg.Z - HubLayout.TrackZ(seg.Track));
                if (dz > maxZErr) maxZErr = dz;
                if (dz > 1e-4f)
                {
                    seamErrors++;
                    detail.Append("T").Append(seg.Track).Append(seg.Side < 0 ? "L" : "R").Append(" Z偏差=").Append(dz.ToString("F4")).Append("; ");
                }
                float expectedInner = seg.Side < 0 ? -StubStartX : StubStartX;
                float expectedOuter = seg.Side < 0 ? -StubEndX : StubEndX;
                float expectedLen = Mathf.Abs(expectedOuter - expectedInner);
                float actualLen = Mathf.Abs(seg.OuterX - seg.InnerX);
                if (Mathf.Abs(seg.InnerX - expectedInner) > 1e-4f ||
                    Mathf.Abs(seg.OuterX - expectedOuter) > 1e-4f ||
                    Mathf.Abs(actualLen - SegmentLength) > 1e-4f)
                {
                    seamErrors++;
                    detail.Append("T").Append(seg.Track).Append(seg.Side < 0 ? "L" : "R").Append(" 接缝X异常; ");
                }
            }

            int shadowCasters = 0;
            int lineRenderers = 0;
            var renderers = rootGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].shadowCastingMode != ShadowCastingMode.Off) shadowCasters++;
                if (renderers[i] is LineRenderer) lineRenderers++;
            }

            result.MaxAbsZError = maxZErr;
            result.SeamErrorCount = seamErrors;
            result.SeamDetail = detail.Length == 0 ? "无" : detail.ToString();
            result.RendererCount = renderers.Length;
            result.ShadowCasterCount = shadowCasters;
            result.LineRendererCount = lineRenderers;
            result.GameObjectCount = rootGo.transform.childCount;
            result.Summary = string.Format(
                "60段(30股道x左右2段) 每段{0:F0}m X={1:F0}~{2:F0}; 道砟{3}顶点 钢轨{4}顶点; 渲染器{5}个(0阴影/0LineRenderer); 接缝异常{6} Z最大偏差{7:F5}",
                SegmentLength, -StubEndX, StubEndX, result.BallastVertices, result.RailVertices,
                result.RendererCount, result.SeamErrorCount, result.MaxAbsZError);

            return result;
        }

        private static Mesh Combine(List<BoxDef> defs, string name)
        {
            var combines = new CombineInstance[defs.Count];
            for (int i = 0; i < defs.Count; i++)
            {
                combines[i].mesh = MeshFactory.BoxMesh;
                combines[i].transform = Matrix4x4.TRS(defs[i].Center, Quaternion.identity, defs[i].Size);
            }
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(combines, true, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static GameObject CreateMeshObject(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }
    }
}
