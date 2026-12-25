using UnityEngine;

namespace HubTwin.Core
{
    /// <summary>
    /// 杭州东站公开资料近似还原的尺寸配置。
    /// 来源见 docs/杭州东站建模依据.md。未公开的尺寸只作比例拟合，不能用于工程施工。
    /// 坐标约定：X 沿股道，Z 横跨站场，Y 向上；单位为米。
    /// </summary>
    public static class StationDimensions
    {
        public const float RoofLengthX = 580.60f;       // 总平面标注约 580.60 m
        public const float RoofWidthZ = 463.30f;        // 总平面标注约 463.30 m
        public const float MainRoofLengthX = 483.60f;   // 高架层主站房标注约 483.60 m
        public const float MainRoofHalfDepth = 140f;    // 主站房横跨股道部分，按剖面比例拟合

        public const float PlatformLength = 450f;
        public const float PlatformHeight = 1.25f;
        public const float TrackLength = 900f;          // 向站外延伸，避免股道在屋顶边缘截断
        public const float TrackCenterOffset = 3f;      // 站台边缘至股道中心，按 6 m 关系拟合
        public const float PlatformPitch = 31f;
        public const float YardGap = 4f;                // 三个车场之间的分隔

        public const float ConcourseY = 18.30f;         // 公开工程资料：二层候车厅楼面
        public const float ArrivalY = -11.20f;          // 公开工程资料：地下一层地面
        public const float MetroConcourseY = -14.80f;   // 按剖面比例近似，非公开施工值
        public const float MetroPlatformY = -18.30f;    // 按剖面标注近似

        public const float RoofLowY = 22.05f;
        public const float RoofHighY = 39.90f;

        // 外侧基本站台较宽，中间站台以 15.5 / 16 m 为主。
        static readonly float[] PlatformWidths =
        {
            21.30f, 15.50f, 15.50f, 16.00f, 16.00f, 15.50f, 15.50f,
            16.00f, 16.00f, 15.50f, 15.50f, 16.00f, 16.00f, 15.50f, 21.30f
        };

        public static float PlatformWidth(int platform)
        {
            int i = Mathf.Clamp(platform - 1, 0, PlatformWidths.Length - 1);
            return PlatformWidths[i];
        }

        /// <summary>三个车场：1–7 宁杭甬场，8–13 沪杭长场，14–15 普速场。</summary>
        public static string YardName(int platform)
        {
            if (platform <= 7) return "宁杭甬场";
            if (platform <= 13) return "沪杭长场";
            return "普速场";
        }

        /// <summary>
        /// 主站房曲面屋顶高度。横跨股道方向形成主拱，沿股道方向略带起拱。
        /// 中央最高 39.90 m，檐口约 22.05 m。
        /// </summary>
        public static float MainRoofY(float x, float z)
        {
            float nz = Mathf.Clamp01(Mathf.Abs(z) / MainRoofHalfDepth);
            float nx = Mathf.Clamp01(Mathf.Abs(x) / (MainRoofLengthX * 0.5f));
            float archZ = 1f - nz * nz;
            float archX = 0.92f + 0.08f * (1f - nx * nx);
            return RoofLowY + (RoofHighY - RoofLowY) * archZ * archX;
        }

        /// <summary>两侧站台雨棚的平缓曲面。</summary>
        public static float CanopyY(float x, float z)
        {
            float nx = Mathf.Clamp01(Mathf.Abs(x) / (RoofLengthX * 0.5f));
            float outer = Mathf.Clamp01((Mathf.Abs(z) - MainRoofHalfDepth) /
                                        (RoofWidthZ * 0.5f - MainRoofHalfDepth));
            return 12.5f + 4.5f * (1f - outer) + 1.2f * (1f - nx * nx);
        }
    }
}
