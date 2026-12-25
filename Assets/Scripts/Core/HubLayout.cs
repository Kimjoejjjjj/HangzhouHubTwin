using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.Core
{
    public class ZoneDef
    {
        public string Id;
        public string Name;
        public int Level;          // 0 站台 1 候车 2 到达 3 地铁站厅 4 地铁站台
        public int Capacity;
        public Vector3 Center;     // 未展开时的世界坐标
        public float RadiusX = 30f;
        public float RadiusZ = 20f;
    }

    public class RoadDef
    {
        public string Id;
        public string Name;
        public Vector3 Start;
        public Vector3 End;
        public float Width = 18f;
        public float MaxSpeed = 60f;
        public float Capacity = 1800f;
        public bool Elevated;
    }

    public class DeviceDef
    {
        public string Id;
        public string Name;
        public string Kind;        // Gate / Escalator / Elevator / HVAC / Lighting / Camera / Fire
        public string ZoneId;
        public int Level;
        public Vector3 Position;
    }

    /// <summary>
    /// 杭州东站场景布局的唯一事实来源：仿真器、三维建模、可视化、UI 共用坐标。
    /// 当前版本依据公开总平面、剖面和实景照片近似还原，非施工级 BIM。
    /// </summary>
    public static class HubLayout
    {
        public const int PlatformCount = 15;
        public const int TrackCount = 30;
        public const float TrackLength = StationDimensions.TrackLength;
        public const float PlatformLength = StationDimensions.PlatformLength;
        public const float PlatformHeight = StationDimensions.PlatformHeight;
        public const float ConcourseY = StationDimensions.ConcourseY;
        public const float ArrivalY = StationDimensions.ArrivalY;
        public const float MetroY = StationDimensions.MetroPlatformY; // 兼容旧引用
        public const float MetroConcourseY = StationDimensions.MetroConcourseY;

        public static readonly string[] LevelNames =
            { "站台层", "高架候车层", "地下到达层", "地铁站厅层", "地铁站台层" };

        /// <summary>站台中心 Z 坐标。三个车场之间留 4 m 分隔，整体关于原点对称。</summary>
        public static float GroupZ(int platform)
        {
            platform = Mathf.Clamp(platform, 1, PlatformCount);
            float z = (platform - 8) * StationDimensions.PlatformPitch;
            if (platform >= 8) z += StationDimensions.YardGap;
            if (platform >= 14) z += StationDimensions.YardGap;
            return z - StationDimensions.YardGap;
        }

        public static float PlatformWidthAt(int platform)
        {
            return StationDimensions.PlatformWidth(platform);
        }

        /// <summary>股道中心 Z 坐标；奇数股道在站台南侧，偶数在北侧。</summary>
        public static float TrackZ(int track)
        {
            track = Mathf.Clamp(track, 1, TrackCount);
            int platform = (track + 1) / 2;
            float side = (track % 2 == 1) ? -1f : 1f;
            return GroupZ(platform) + side *
                (PlatformWidthAt(platform) * 0.5f + StationDimensions.TrackCenterOffset);
        }

        public static string YardName(int platform)
        {
            return StationDimensions.YardName(platform);
        }

        public static float FloorY(int level)
        {
            switch (level)
            {
                case 1: return ConcourseY;
                case 2: return ArrivalY;
                case 3: return MetroConcourseY;
                case 4: return MetroY;
                default: return 0f;
            }
        }

        /// <summary>分层展开时该层向上偏移的距离。</summary>
        public static float FloorExplodeOffset(int level)
        {
            switch (level)
            {
                case 1: return 48f;
                case 2: return 100f;
                case 3: return 145f;
                case 4: return 190f;
                default: return 0f;
            }
        }

        public static readonly List<ZoneDef> Zones = BuildZones();
        public static readonly List<RoadDef> Roads = BuildRoads();
        public static readonly List<DeviceDef> Devices = BuildDevices();

        public static ZoneDef GetZone(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Zones.Count; i++)
                if (Zones[i].Id == id) return Zones[i];
            return null;
        }

        public static DeviceDef GetDevice(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Devices.Count; i++)
                if (Devices[i].Id == id) return Devices[i];
            return null;
        }

        public static bool TryGetPosition(string deviceId, string zoneId, out Vector3 pos, out int level)
        {
            var d = GetDevice(deviceId);
            if (d != null)
            {
                pos = d.Position;
                level = d.Level;
                return true;
            }
            var z = GetZone(zoneId);
            if (z != null)
            {
                pos = z.Center;
                level = z.Level;
                return true;
            }
            pos = Vector3.zero;
            level = 0;
            return false;
        }

        static List<ZoneDef> BuildZones()
        {
            return new List<ZoneDef>
            {
                new ZoneDef { Id = "Z_WAIT_A", Name = "候车厅A区", Level = 1, Capacity = 6000,
                    Center = new Vector3(0f, ConcourseY, 65f), RadiusX = 180f, RadiusZ = 38f },
                new ZoneDef { Id = "Z_WAIT_B", Name = "候车厅B区", Level = 1, Capacity = 6000,
                    Center = new Vector3(0f, ConcourseY, -65f), RadiusX = 180f, RadiusZ = 38f },
                new ZoneDef { Id = "Z_CHECK", Name = "进站安检区", Level = 1, Capacity = 2200,
                    Center = new Vector3(0f, ConcourseY, -137f), RadiusX = 66f, RadiusZ = 18f },
                new ZoneDef { Id = "Z_PLAT_W", Name = "站台西段", Level = 0, Capacity = 4200,
                    Center = new Vector3(-130f, 0f, 0f), RadiusX = 80f, RadiusZ = 205f },
                new ZoneDef { Id = "Z_PLAT_E", Name = "站台东段", Level = 0, Capacity = 4200,
                    Center = new Vector3(130f, 0f, 0f), RadiusX = 80f, RadiusZ = 205f },
                new ZoneDef { Id = "Z_ARRIVE", Name = "出站到达大厅", Level = 2, Capacity = 3500,
                    Center = new Vector3(0f, ArrivalY, 170f), RadiusX = 95f, RadiusZ = 24f },
                new ZoneDef { Id = "Z_SQUARE_E", Name = "东广场", Level = 0, Capacity = 3000,
                    Center = new Vector3(0f, 0f, 300f), RadiusX = 180f, RadiusZ = 52f },
                new ZoneDef { Id = "Z_SQUARE_W", Name = "西广场", Level = 0, Capacity = 3000,
                    Center = new Vector3(0f, 0f, -300f), RadiusX = 180f, RadiusZ = 52f },
                new ZoneDef { Id = "Z_METRO", Name = "地铁换乘站厅", Level = 3, Capacity = 5000,
                    Center = new Vector3(0f, MetroConcourseY, 60f), RadiusX = 95f, RadiusZ = 48f },
                new ZoneDef { Id = "Z_TAXI", Name = "出租车上客区", Level = 2, Capacity = 1200,
                    Center = new Vector3(150f, ArrivalY, 170f), RadiusX = 55f, RadiusZ = 28f },
                new ZoneDef { Id = "Z_BUS", Name = "公交枢纽", Level = 2, Capacity = 1500,
                    Center = new Vector3(-160f, ArrivalY, 170f), RadiusX = 60f, RadiusZ = 28f },
                new ZoneDef { Id = "Z_PARK", Name = "社会停车场P1", Level = 2, Capacity = 2000,
                    Center = new Vector3(0f, ArrivalY, -170f), RadiusX = 110f, RadiusZ = 48f },
                new ZoneDef { Id = "Z_METRO_PLAT", Name = "地铁站台", Level = 4, Capacity = 3000,
                    Center = new Vector3(0f, MetroY, 40f), RadiusX = 110f, RadiusZ = 18f },
                new ZoneDef { Id = "Z_COACH", Name = "东广场长途大巴站", Level = 0, Capacity = 1800,
                    Center = new Vector3(95f, 0f, 295f), RadiusX = 48f, RadiusZ = 38f },
                new ZoneDef { Id = "Z_PARK_P2", Name = "地下网约车区P2", Level = 2, Capacity = 1400,
                    Center = new Vector3(95f, ArrivalY, -170f), RadiusX = 55f, RadiusZ = 42f },
            };
        }

        static List<RoadDef> BuildRoads()
        {
            return new List<RoadDef>
            {
                new RoadDef { Id = "R_TIANCHENG", Name = "天城路", MaxSpeed = 50f, Capacity = 1600f,
                    Start = new Vector3(-460f, 0.1f, -390f), End = new Vector3(460f, 0.1f, -390f) },
                new RoadDef { Id = "R_XINFENG", Name = "新风路", MaxSpeed = 50f, Capacity = 1600f,
                    Start = new Vector3(-460f, 0.1f, 390f), End = new Vector3(460f, 0.1f, 390f) },
                new RoadDef { Id = "R_EAST", Name = "环站东路", MaxSpeed = 60f, Capacity = 1800f,
                    Start = new Vector3(350f, 0.1f, -390f), End = new Vector3(350f, 0.1f, 390f) },
                new RoadDef { Id = "R_WEST", Name = "环站西路", MaxSpeed = 60f, Capacity = 1800f,
                    Start = new Vector3(-350f, 0.1f, -390f), End = new Vector3(-350f, 0.1f, 390f) },
                new RoadDef { Id = "R_DONGNING", Name = "东宁路", MaxSpeed = 50f, Capacity = 1400f,
                    Start = new Vector3(420f, 0.1f, -430f), End = new Vector3(420f, 0.1f, 430f) },
                new RoadDef { Id = "R_DESHENG", Name = "德胜快速路", MaxSpeed = 80f, Capacity = 2400f, Elevated = true,
                    Start = new Vector3(-520f, 9f, -455f), End = new Vector3(520f, 9f, -455f) },
            };
        }

        static List<DeviceDef> BuildDevices()
        {
            var list = new List<DeviceDef>();

            for (int i = 0; i < 16; i++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("GATE_IN_{0:00}", i + 1),
                    Name = string.Format("进站闸机{0:00}", i + 1),
                    Kind = "Gate", ZoneId = "Z_CHECK", Level = 1,
                    Position = new Vector3(-60f + i * 8f, ConcourseY, -137f)
                });
            }
            for (int i = 0; i < 12; i++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("GATE_OUT_{0:00}", i + 1),
                    Name = string.Format("出站闸机{0:00}", i + 1),
                    Kind = "Gate", ZoneId = "Z_ARRIVE", Level = 2,
                    Position = new Vector3(-44f + i * 8f, ArrivalY, 170f)
                });
            }
            for (int p = 1; p <= PlatformCount; p++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("ESC_P{0:00}", p),
                    Name = string.Format("{0}站台扶梯", p),
                    Kind = "Escalator", ZoneId = p <= 7 ? "Z_PLAT_W" : "Z_PLAT_E", Level = 0,
                    Position = new Vector3(-100f, 0f, GroupZ(p))
                });
                if (p <= 12)
                {
                    list.Add(new DeviceDef
                    {
                        Id = string.Format("ELE_P{0:00}", p),
                        Name = string.Format("{0}站台垂直电梯", p),
                        Kind = "Elevator", ZoneId = p <= 7 ? "Z_PLAT_W" : "Z_PLAT_E", Level = 0,
                        Position = new Vector3(100f, 0f, GroupZ(p))
                    });
                }
            }
            for (int i = 0; i < 9; i++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("ESC_C{0:00}", i + 1),
                    Name = string.Format("候车层扶梯{0:00}", i + 1),
                    Kind = "Escalator", ZoneId = i < 5 ? "Z_WAIT_A" : "Z_WAIT_B", Level = 1,
                    Position = new Vector3(-120f + i * 30f, ConcourseY, i % 2 == 0 ? -65f : 65f)
                });
            }
            for (int i = 0; i < 16; i++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("HVAC_{0:00}", i + 1),
                    Name = string.Format("空调机组{0:00}", i + 1),
                    Kind = "HVAC", ZoneId = i < 8 ? "Z_WAIT_A" : "Z_WAIT_B", Level = 1,
                    Position = new Vector3(-150f + (i % 8) * 42f, ConcourseY, i < 8 ? 112f : -112f)
                });
            }
            for (int i = 0; i < 20; i++)
            {
                list.Add(new DeviceDef
                {
                    Id = string.Format("LIGHT_{0:00}", i + 1),
                    Name = string.Format("照明回路{0:00}", i + 1),
                    Kind = "Lighting", ZoneId = i < 10 ? "Z_PLAT_W" : "Z_PLAT_E", Level = 0,
                    Position = new Vector3(-200f + (i % 10) * 44f, 0f, i < 10 ? -215f : 215f)
                });
            }
            for (int i = 0; i < 24; i++)
            {
                int level = i % 5;
                string zone = level == 0 ? "Z_PLAT_E" : level == 1 ? "Z_WAIT_A" :
                    level == 2 ? "Z_ARRIVE" : level == 3 ? "Z_METRO" : "Z_METRO_PLAT";
                list.Add(new DeviceDef
                {
                    Id = string.Format("CAM_{0:00}", i + 1),
                    Name = string.Format("摄像机{0:00}", i + 1),
                    Kind = "Camera", ZoneId = zone, Level = level,
                    Position = new Vector3(-180f + (i % 8) * 50f, FloorY(level),
                        level == 3 ? 60f : level == 4 ? 40f : (i < 12 ? -165f : 165f))
                });
            }
            for (int i = 0; i < 12; i++)
            {
                int level = i < 6 ? 1 : 2;
                list.Add(new DeviceDef
                {
                    Id = string.Format("FIRE_{0:00}", i + 1),
                    Name = string.Format("消防报警点{0:00}", i + 1),
                    Kind = "Fire", ZoneId = level == 1 ? "Z_WAIT_B" : "Z_PARK", Level = level,
                    Position = new Vector3(-140f + (i % 6) * 55f, FloorY(level), level == 1 ? -40f : -170f)
                });
            }
            return list;
        }
    }

    /// <summary>跨环境可写导出目录解析器（兼容 Unity 编辑器工作区与已安装独立 EXE 环境）。</summary>
    public static class HubPaths
    {
        public static string ResolveExportDirectory(string subDir, string testOverride = null)
        {
            if (!string.IsNullOrEmpty(testOverride))
            {
                System.IO.Directory.CreateDirectory(testOverride);
                return testOverride;
            }

            try
            {
                string parentDir = System.IO.Directory.GetParent(Application.dataPath).FullName;
                bool inProjectRoot = Application.isEditor ||
                    System.IO.Directory.Exists(System.IO.Path.Combine(parentDir, "Assets"));
                if (inProjectRoot)
                {
                    string projDir = System.IO.Path.GetFullPath(
                        System.IO.Path.Combine(Application.dataPath, "..", "Artifacts", "StageIV", subDir));
                    if (TryEnsureWritable(projDir)) return projDir;
                }
            }
            catch
            {
            }

            try
            {
                string docs = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                if (!string.IsNullOrEmpty(docs))
                {
                    string docDir = System.IO.Path.Combine(docs, "HangzhouHubTwin_Exports", subDir);
                    if (TryEnsureWritable(docDir)) return docDir;
                }
            }
            catch
            {
            }

            string fallback = System.IO.Path.Combine(Application.persistentDataPath, "Exports", subDir);
            System.IO.Directory.CreateDirectory(fallback);
            return fallback;
        }

        private static bool TryEnsureWritable(string dir)
        {
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                string probe = System.IO.Path.Combine(dir, ".write_test_" + System.Guid.NewGuid().ToString("N"));
                System.IO.File.WriteAllText(probe, string.Empty);
                System.IO.File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>全系统统一配色（深色科技风）。</summary>
    public static class Palette
    {
        public static readonly Color Background = new Color(0.024f, 0.035f, 0.062f);
        public static readonly Color Panel = new Color(0.05f, 0.09f, 0.15f, 0.86f);
        public static readonly Color PanelLine = new Color(0.16f, 0.62f, 0.86f, 0.85f);
        public static readonly Color TextMain = new Color(0.87f, 0.95f, 1f);
        public static readonly Color TextDim = new Color(0.52f, 0.68f, 0.8f);
        public static readonly Color Cyan = new Color(0.15f, 0.85f, 1f);
        public static readonly Color Green = new Color(0.22f, 0.9f, 0.5f);
        public static readonly Color Yellow = new Color(1f, 0.78f, 0.25f);
        public static readonly Color Red = new Color(1f, 0.32f, 0.3f);
        public static readonly Color Building = new Color(0.16f, 0.24f, 0.34f);
        public static readonly Color Glass = new Color(0.2f, 0.6f, 0.85f, 0.13f);

        public static Color Density(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.5f) return Color.Lerp(Green, Yellow, t * 2f);
            return Color.Lerp(Yellow, Red, (t - 0.5f) * 2f);
        }
    }
}
