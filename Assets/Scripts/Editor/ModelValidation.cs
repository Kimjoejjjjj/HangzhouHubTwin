using System.Collections.Generic;
using HubTwin.Core;
using UnityEditor;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>对公开资料近似还原模型的关键尺寸与数据一致性进行可重复校验。</summary>
    public static class ModelValidation
    {
        [MenuItem("HubTwin/4. 校验模型尺寸与数据")]
        public static void ValidateFromMenu()
        {
            bool ok = ValidateLayout();
            if (ok) Debug.Log("[HubTwin] 模型尺寸与数据校验全部通过。");
            else Debug.LogError("[HubTwin] 模型校验未通过，请查看上方具体错误。");
        }

        public static bool ValidateLayout()
        {
            var errors = new List<string>();
            if (HubLayout.PlatformCount != 15) errors.Add("站台数量不是 15。 ");
            if (HubLayout.TrackCount != 30) errors.Add("股道数量不是 30。 ");
            if (HubLayout.LevelNames.Length != 5) errors.Add("楼层定义不是五层。 ");

            float outerEdge = HubLayout.GroupZ(HubLayout.PlatformCount) +
                              HubLayout.PlatformWidthAt(HubLayout.PlatformCount) * 0.5f;
            float totalWidth = outerEdge * 2f;
            if (Mathf.Abs(totalWidth - StationDimensions.RoofWidthZ) > 0.05f)
                errors.Add(string.Format("站场总宽 {0:F2} m，与目标 {1:F2} m 不一致。",
                    totalWidth, StationDimensions.RoofWidthZ));

            var trackZ = new float[HubLayout.TrackCount];
            for (int i = 0; i < trackZ.Length; i++) trackZ[i] = HubLayout.TrackZ(i + 1);
            float minSpacing = float.MaxValue;
            for (int i = 0; i < trackZ.Length; i++)
            {
                for (int j = i + 1; j < trackZ.Length; j++)
                    minSpacing = Mathf.Min(minSpacing, Mathf.Abs(trackZ[i] - trackZ[j]));
            }
            if (minSpacing < 6f) errors.Add(string.Format("股道最小间距仅 {0:F2} m，存在重叠风险。", minSpacing));

            float roofCenter = StationDimensions.MainRoofY(0f, 0f);
            float roofEdge = StationDimensions.MainRoofY(0f, StationDimensions.MainRoofHalfDepth);
            if (Mathf.Abs(roofCenter - StationDimensions.RoofHighY) > 0.01f)
                errors.Add("主屋顶中心标高不为 39.90 m。 ");
            if (Mathf.Abs(roofEdge - StationDimensions.RoofLowY) > 0.01f)
                errors.Add("主屋顶檐口标高不为 22.05 m。 ");

            for (int i = 0; i < HubLayout.Zones.Count; i++)
            {
                var zone = HubLayout.Zones[i];
                if (zone.Level < 0 || zone.Level >= HubLayout.LevelNames.Length)
                    errors.Add(zone.Id + " 使用了无效楼层 " + zone.Level);
                if (zone.Capacity <= 0) errors.Add(zone.Id + " 容量无效。 ");
            }
            for (int i = 0; i < HubLayout.Devices.Count; i++)
            {
                var device = HubLayout.Devices[i];
                if (HubLayout.GetZone(device.ZoneId) == null)
                    errors.Add(device.Id + " 引用了不存在的区域 " + device.ZoneId);
                if (device.Level < 0 || device.Level >= HubLayout.LevelNames.Length)
                    errors.Add(device.Id + " 使用了无效楼层 " + device.Level);
            }

            for (int i = 0; i < errors.Count; i++) Debug.LogError("[HubTwin] " + errors[i]);
            if (errors.Count == 0)
            {
                Debug.Log(string.Format(
                    "[HubTwin] 校验：15 台 30 线、五层；总宽 {0:F2} m；最小股道间距 {1:F2} m；屋顶 {2:F2}/{3:F2} m。",
                    totalWidth, minSpacing, roofCenter, roofEdge));
                return true;
            }
            return false;
        }
    }
}
