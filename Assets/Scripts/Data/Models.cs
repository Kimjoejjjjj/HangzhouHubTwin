using System;
using System.Collections.Generic;

namespace HubTwin.Data
{
    // 所有模型都是纯字段 POCO，可直接用 JsonUtility 序列化/反序列化。
    // 枚举在 JSON 中以 int 传输，避免不同后端枚举命名不一致导致解析失败。
    // 不使用 Dictionary，因为 JsonUtility 不支持字典。

    public enum TrainStatus
    {
        Approaching = 0,  // 进站中
        Dwelling = 1,     // 停靠
        Departing = 2,    // 出站中
        Finished = 3      // 已离站
    }

    public enum DeviceStatus
    {
        Online = 0,
        Fault = 1,
        Maintenance = 2,
        Offline = 3
    }

    public enum AlarmLevel
    {
        Info = 0,
        Warning = 1,
        Critical = 2
    }

    [Serializable]
    public class TrainState
    {
        public string trainNo;
        public string trainType;      // G / D / C
        public string origin;
        public string destination;
        public int platform;          // 1..15
        public int track;             // 1..30
        public int direction;         // 1 = 由西向东，-1 = 由东向西
        public string arriveTime;     // HH:mm
        public string departTime;     // HH:mm
        public int delayMinutes;
        public int status;            // TrainStatus
        public float progress;        // 0..1，沿股道位置，0.5 为停靠点
        public int passengerCount;    // 本车下车人数
        public int boardingCount;     // 本车上车人数
    }

    [Serializable]
    public class ZoneFlow
    {
        public string zoneId;
        public string name;
        public int level;             // 0 站台层 1 候车层 2 到达层 3 地铁层
        public int currentCount;
        public int capacity;
        public float inflowPerMin;
        public float outflowPerMin;
        public float density;         // currentCount / capacity
    }

    [Serializable]
    public class RoadState
    {
        public string roadId;
        public string name;
        public float speedKmh;
        public float flowPerHour;
        public float congestion;      // 0..1
    }

    [Serializable]
    public class DeviceState
    {
        public string deviceId;
        public string name;
        public string kind;
        public string zoneId;
        public int status;            // DeviceStatus
        public float health;          // 0..1
    }

    [Serializable]
    public class AlarmEvent
    {
        public string alarmId;
        public string time;           // HH:mm:ss
        public int level;             // AlarmLevel
        public string title;
        public string detail;
        public string deviceId;       // 可为空
        public string zoneId;         // 可为空
    }

    [Serializable]
    public class HubKpi
    {
        public string simTime;
        public int inStationPassengers;
        public int todayArrivals;
        public int todayDepartures;
        public int todayPassengersIn;
        public int todayPassengersOut;
        public float punctuality;     // 0..1
        public float trafficIndex;    // 0..10
        public float deviceOnlineRate;// 0..1
        public int activeAlarms;
    }

    /// <summary>一次全量快照。可视化层只依赖它，不关心数据来自仿真还是真实接口。</summary>
    [Serializable]
    public class HubSnapshot
    {
        public HubKpi kpi = new HubKpi();
        public List<TrainState> trains = new List<TrainState>();
        public List<ZoneFlow> zones = new List<ZoneFlow>();
        public List<RoadState> roads = new List<RoadState>();
        public List<DeviceState> devices = new List<DeviceState>();
        public List<AlarmEvent> alarms = new List<AlarmEvent>();
    }
}
