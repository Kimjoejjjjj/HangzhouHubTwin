using System;
using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.Data
{
    /// <summary>
    /// 内置仿真数据源：以杭州东站运行规律为模板生成全量快照。
    /// 包含 列车到发时刻表、早晚高峰客流、路网拥堵、设备故障状态机、告警事件流。
    /// 所有随机数使用固定种子，保证每次运行可复现（答辩演示可重复）。
    /// </summary>
    public class MockDataSource : IDataSource
    {
        private class TrainEntry
        {
            public TrainState State;
            public double Arrive;
            public double Depart;
            public bool CountedArrive;
            public bool CountedDepart;
            public bool DelayAlarmed;
        }

        private const int TrainCountPerDay = 300;
        private const double ServiceStart = 360;     // 06:00
        private const double ServiceEnd = 1410;      // 23:30

        private static readonly string[] Cities =
        {
            "上海虹桥", "南京南", "北京南", "宁波", "温州南", "合肥南", "长沙南",
            "南昌西", "福州", "厦门北", "深圳北", "武汉", "郑州东", "西安北",
            "成都东", "重庆北", "贵阳北", "昆明南", "黄山北", "千岛湖"
        };

        private SimClock _clock;
        private readonly HubSnapshot _snap = new HubSnapshot();
        private readonly List<TrainEntry> _schedule = new List<TrainEntry>();
        private readonly Dictionary<string, double> _deviceNextChange = new Dictionary<string, double>();
        private readonly Dictionary<string, DeviceState> _deviceStates = new Dictionary<string, DeviceState>();
        private readonly HashSet<string> _activeAlarms = new HashSet<string>();
        private readonly Dictionary<string, float> _zonePrevCount = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _zoneFlow = new Dictionary<string, float>();
        private System.Random _rng = new System.Random(20261112);
        private double _lastTime = -1;
        private int _alarmSeq;
        private int _arrivedDelayed;
        private int _todayArrivals;
        private int _todayDepartures;
        private int _todayIn;
        private int _todayOut;
        private float _arrivalPulseRatio;
        private double _arrivalPulseStart = -1;
        private double _arrivalPulseEnd = -1;

        public string SourceName { get { return "内置仿真 MockDataSource"; } }
        public string LastError { get { return null; } }

        public void Initialize(SimClock clock, MonoBehaviour host)
        {
            _clock = clock;
            BuildSchedule();
            for (int i = 0; i < HubLayout.Devices.Count; i++)
            {
                var def = HubLayout.Devices[i];
                _deviceNextChange[def.Id] = clock.TimeMinutes + Range(5, 120);
                _deviceStates[def.Id] = new DeviceState
                {
                    deviceId = def.Id, name = def.Name, kind = def.Kind,
                    zoneId = def.ZoneId, status = (int)DeviceStatus.Online, health = 0.95f
                };
            }
            Advance(0f);
        }

        private void BuildSchedule()
        {
            _schedule.Clear();
            double step = (ServiceEnd - ServiceStart) / TrainCountPerDay;
            for (int i = 0; i < TrainCountPerDay; i++)
            {
                double arrive = ServiceStart + i * step + Range(-1.2, 1.2);
                int track = 1 + (i * 7) % HubLayout.TrackCount;
                string type = i % 10 < 7 ? "G" : (i % 10 < 9 ? "D" : "C");
                int delay = _rng.NextDouble() < 0.15 ? _rng.Next(1, 16) : 0;
                arrive += delay;
                double dwell = Range(2, 6);
                string origin = Cities[_rng.Next(Cities.Length)];
                string dest = Cities[_rng.Next(Cities.Length)];
                if (dest == origin) dest = Cities[(Cities.Length + Array.IndexOf(Cities, origin) + 3) % Cities.Length];

                var state = new TrainState
                {
                    trainNo = type + _rng.Next(100, 9899),
                    trainType = type,
                    origin = origin,
                    destination = dest,
                    platform = (track + 1) / 2,
                    track = track,
                    direction = i % 2 == 0 ? 1 : -1,
                    delayMinutes = delay,
                    passengerCount = _rng.Next(300, 1200),
                    boardingCount = _rng.Next(300, 1200),
                    status = (int)TrainStatus.Approaching
                };
                _schedule.Add(new TrainEntry
                {
                    State = state,
                    Arrive = arrive,
                    Depart = arrive + dwell
                });
                state.arriveTime = SimClock.MinutesToText(arrive);
                state.departTime = SimClock.MinutesToText(arrive + dwell);
            }
        }

        public void Advance(float realDeltaSeconds)
        {
            double t = _clock.TimeMinutes;
            if (_lastTime >= 0 && t < _lastTime - 1) ResetDay();
            double dtMinutes = _lastTime < 0 ? 1 : Math.Max(0.0001, t - _lastTime);
            _lastTime = t;

            UpdateTrains(t);
            float arrivingFlow = RecentArrivingFlow(t);
            float departingFlow = UpcomingDepartingFlow(t);
            UpdateZones(t, arrivingFlow, departingFlow, dtMinutes);
            UpdateRoads(t);
            UpdateDevices(t);
            UpdateKpi(t);
        }

        private void ResetDay()
        {
            _todayArrivals = _todayDepartures = _todayIn = _todayOut = _arrivedDelayed = 0;
            _activeAlarms.Clear();
            for (int i = 0; i < _schedule.Count; i++)
            {
                _schedule[i].CountedArrive = false;
                _schedule[i].CountedDepart = false;
                _schedule[i].DelayAlarmed = false;
            }
        }

        private void UpdateTrains(double t)
        {
            _snap.trains.Clear();
            for (int i = 0; i < _schedule.Count; i++)
            {
                var e = _schedule[i];
                var s = e.State;
                if (!e.CountedArrive && t >= e.Arrive)
                {
                    e.CountedArrive = true;
                    _todayArrivals++;
                    _todayIn += s.passengerCount;
                    if (s.delayMinutes >= 5) _arrivedDelayed++;
                }
                if (!e.CountedDepart && t >= e.Depart)
                {
                    e.CountedDepart = true;
                    _todayDepartures++;
                    _todayOut += s.boardingCount;
                }

                if (t < e.Arrive - 4 || t > e.Depart + 4) continue;   // 只保留站场附近的列车

                if (t < e.Arrive)
                {
                    s.status = (int)TrainStatus.Approaching;
                    s.progress = Mathf.Clamp01(0.5f * (1f - (float)(e.Arrive - t) / 4f));
                }
                else if (t <= e.Depart)
                {
                    s.status = (int)TrainStatus.Dwelling;
                    s.progress = 0.5f;
                }
                else
                {
                    s.status = (int)TrainStatus.Departing;
                    s.progress = Mathf.Clamp01(0.5f + 0.5f * (float)(t - e.Depart) / 4f);
                }

                if (s.delayMinutes >= 10 && !e.DelayAlarmed)
                {
                    e.DelayAlarmed = true;
                    AddAlarm(AlarmLevel.Warning, "列车晚点",
                        string.Format("{0} 次（{1}→{2}）晚点 {3} 分钟，{4} 站台", s.trainNo, s.origin, s.destination, s.delayMinutes, s.platform),
                        null, null, "TRAIN_" + s.trainNo);
                }
                _snap.trains.Add(s);
            }
        }

        /// <summary>注入一次到达高峰脉冲，用于出行导乘“到达分流演示”触发真实客流联动变化。</summary>
        public void InjectArrivalPulse(int passengers = 650)
        {
            if (_clock == null) return;
            _arrivalPulseStart = _clock.TimeMinutes;
            _arrivalPulseEnd = _arrivalPulseStart + 6.0;
            _arrivalPulseRatio = Mathf.Clamp(passengers / 650f, 0.5f, 2.5f);
            Advance(0f);
        }

        /// <summary>近 10 分钟到达列车的下车客流（人/分钟）。</summary>
        private float RecentArrivingFlow(double t)
        {
            float sum = 0;
            for (int i = 0; i < _schedule.Count; i++)
            {
                var e = _schedule[i];
                if (t >= e.Arrive && t <= e.Arrive + 10) sum += e.State.passengerCount;
            }
            float pulseFlow = 0f;
            if (_arrivalPulseEnd > _arrivalPulseStart && t >= _arrivalPulseStart && t <= _arrivalPulseEnd)
            {
                float progress = (float)((t - _arrivalPulseStart) / (_arrivalPulseEnd - _arrivalPulseStart));
                pulseFlow = 120f * _arrivalPulseRatio * Mathf.Clamp01(1f - progress * 0.6f);
            }
            return sum / 10f + pulseFlow;
        }

        /// <summary>未来 30 分钟发车列车的上车客流（人/分钟）。</summary>
        private float UpcomingDepartingFlow(double t)
        {
            float sum = 0;
            for (int i = 0; i < _schedule.Count; i++)
            {
                var e = _schedule[i];
                if (t >= e.Depart - 30 && t <= e.Depart) sum += e.State.boardingCount;
            }
            return sum / 30f;
        }

        private void UpdateZones(double t, float arriving, float departing, double dtMinutes)
        {
            float dwellTrains = 0;
            for (int i = 0; i < _snap.trains.Count; i++)
                if (_snap.trains[i].status == (int)TrainStatus.Dwelling) dwellTrains++;

            float demand = DemandFactor(t);
            _snap.zones.Clear();
            for (int i = 0; i < HubLayout.Zones.Count; i++)
            {
                var def = HubLayout.Zones[i];
                float target;
                switch (def.Id)
                {
                    case "Z_WAIT_A":
                    case "Z_WAIT_B":
                        target = departing * 14f * 0.5f;        // 平均提前约 14 分钟进站候车
                        break;
                    case "Z_CHECK": target = departing * 3.5f; break;
                    case "Z_PLAT_W":
                    case "Z_PLAT_E":
                        target = (dwellTrains * 320f + arriving * 2.5f + departing * 2f) * 0.5f;
                        break;
                    case "Z_ARRIVE": target = arriving * 5f; break;
                    case "Z_SQUARE_E":
                    case "Z_SQUARE_W":
                        target = (arriving * 5f + departing * 4f) * 0.5f;
                        break;
                    case "Z_METRO": target = arriving * 0.45f * 8f; break;
                    case "Z_METRO_PLAT": target = arriving * 0.45f * 3f; break;
                    case "Z_TAXI": target = arriving * 0.12f * 9f; break;
                    case "Z_BUS": target = arriving * 0.15f * 11f; break;
                    case "Z_PARK": target = arriving * 0.08f * 20f; break;
                    default: target = 200f * demand; break;
                }

                // 非列车驱动的区域叠加日内系数，避免夜间仍有大量候车人群
                if (def.Id == "Z_PARK" || def.Id == "Z_SQUARE_E" || def.Id == "Z_SQUARE_W")
                    target = target * 0.6f + def.Capacity * 0.12f * demand;

                float noise = 0.85f + 0.3f * Mathf.PerlinNoise((float)t * 0.05f, i * 13.7f);
                float count = Mathf.Clamp(target * noise, 0f, def.Capacity * 1.25f);

                float prev;
                if (!_zonePrevCount.TryGetValue(def.Id, out prev)) prev = count;
                float instant = (float)((count - prev) / dtMinutes);
                float smoothed;
                _zoneFlow.TryGetValue(def.Id, out smoothed);
                smoothed = Mathf.Lerp(smoothed, instant, 0.15f);
                _zoneFlow[def.Id] = smoothed;
                _zonePrevCount[def.Id] = count;

                var zf = new ZoneFlow
                {
                    zoneId = def.Id,
                    name = def.Name,
                    level = def.Level,
                    capacity = def.Capacity,
                    currentCount = Mathf.RoundToInt(count),
                    inflowPerMin = Mathf.Max(0f, smoothed),
                    outflowPerMin = Mathf.Max(0f, -smoothed),
                    density = count / def.Capacity
                };
                _snap.zones.Add(zf);

                string key = "DENSITY_" + def.Id;
                if (zf.density > 0.9f && !_activeAlarms.Contains(key))
                {
                    AddAlarm(AlarmLevel.Critical, "区域客流密度过高",
                        string.Format("{0} 当前 {1} 人，饱和度 {2:P0}，建议启动限流与引导", def.Name, zf.currentCount, zf.density),
                        null, def.Id, key);
                }
                else if (zf.density < 0.7f && _activeAlarms.Contains(key))
                {
                    _activeAlarms.Remove(key);
                }
            }
        }

        private void UpdateRoads(double t)
        {
            float demand = DemandFactor(t);
            _snap.roads.Clear();
            for (int i = 0; i < HubLayout.Roads.Count; i++)
            {
                var def = HubLayout.Roads[i];
                float noise = 0.7f + 0.6f * Mathf.PerlinNoise((float)t * 0.03f, i * 31.3f);
                float congestion = Mathf.Clamp01((0.12f + 0.85f * demand) * noise);
                _snap.roads.Add(new RoadState
                {
                    roadId = def.Id,
                    name = def.Name,
                    congestion = congestion,
                    speedKmh = Mathf.Max(5f, def.MaxSpeed * (1f - 0.78f * congestion)),
                    flowPerHour = def.Capacity * (0.3f + 0.9f * congestion) * (1f - 0.3f * congestion)
                });
            }
        }

        private void UpdateDevices(double t)
        {
            _snap.devices.Clear();
            int online = 0;
            for (int i = 0; i < HubLayout.Devices.Count; i++)
            {
                var def = HubLayout.Devices[i];
                var st = _deviceStates[def.Id];
                if (t >= _deviceNextChange[def.Id])
                {
                    double roll = _rng.NextDouble();
                    string key = "DEVICE_" + def.Id;
                    if (roll < 0.06)
                    {
                        st.status = (int)DeviceStatus.Fault;
                        st.health = (float)Range(0.15, 0.45);
                        _deviceNextChange[def.Id] = t + Range(10, 40);
                        AddAlarm(AlarmLevel.Critical, "设备故障",
                            string.Format("{0}（{1}）报故障，健康度 {2:P0}", def.Name, def.Id, st.health),
                            def.Id, def.ZoneId, key);
                    }
                    else if (roll < 0.09)
                    {
                        st.status = (int)DeviceStatus.Maintenance;
                        st.health = (float)Range(0.5, 0.7);
                        _deviceNextChange[def.Id] = t + Range(20, 60);
                        AddAlarm(AlarmLevel.Info, "计划维保",
                            def.Name + " 进入计划维保状态", def.Id, def.ZoneId, key);
                    }
                    else if (roll < 0.10)
                    {
                        st.status = (int)DeviceStatus.Offline;
                        st.health = 0.1f;
                        _deviceNextChange[def.Id] = t + Range(5, 20);
                        AddAlarm(AlarmLevel.Warning, "设备离线",
                            def.Name + " 通讯中断", def.Id, def.ZoneId, key);
                    }
                    else
                    {
                        st.status = (int)DeviceStatus.Online;
                        st.health = (float)Range(0.85, 1.0);
                        _deviceNextChange[def.Id] = t + NextOnlineDuration();
                        _activeAlarms.Remove(key);
                    }
                }
                if (st.status == (int)DeviceStatus.Online) online++;
                _snap.devices.Add(st);
            }
            _snap.kpi.deviceOnlineRate = HubLayout.Devices.Count == 0 ? 1f : (float)online / HubLayout.Devices.Count;
        }

        private void UpdateKpi(double t)
        {
            int total = 0;
            for (int i = 0; i < _snap.zones.Count; i++) total += _snap.zones[i].currentCount;
            float traffic = 0;
            for (int i = 0; i < _snap.roads.Count; i++) traffic += _snap.roads[i].congestion;
            if (_snap.roads.Count > 0) traffic = traffic / _snap.roads.Count * 10f;

            var kpi = _snap.kpi;
            kpi.simTime = _clock.TimeText;
            kpi.inStationPassengers = total;
            kpi.todayArrivals = _todayArrivals;
            kpi.todayDepartures = _todayDepartures;
            kpi.todayPassengersIn = _todayIn;
            kpi.todayPassengersOut = _todayOut;
            kpi.punctuality = _todayArrivals == 0 ? 1f : Mathf.Clamp01(1f - (float)_arrivedDelayed / _todayArrivals);
            kpi.trafficIndex = traffic;
            kpi.activeAlarms = _activeAlarms.Count;
        }

        private void AddAlarm(AlarmLevel level, string title, string detail, string deviceId, string zoneId, string activeKey)
        {
            _alarmSeq++;
            _snap.alarms.Insert(0, new AlarmEvent
            {
                alarmId = string.Format("A{0:0000}", _alarmSeq),
                time = _clock.TimeText,
                level = (int)level,
                title = title,
                detail = detail,
                deviceId = deviceId,
                zoneId = zoneId
            });
            if (!string.IsNullOrEmpty(activeKey)) _activeAlarms.Add(activeKey);
            if (_snap.alarms.Count > 60) _snap.alarms.RemoveAt(_snap.alarms.Count - 1);
        }

        /// <summary>日内需求曲线：早高峰 08:00、晚高峰 18:00，午间小高峰 13:00。</summary>
        public static float DemandFactor(double t)
        {
            float h = (float)(t / 60.0);
            float morning = Mathf.Exp(-Mathf.Pow((h - 8f) / 1.6f, 2f));
            float evening = Mathf.Exp(-Mathf.Pow((h - 18f) / 1.8f, 2f));
            float noon = Mathf.Exp(-Mathf.Pow((h - 13f) / 2.2f, 2f));
            float night = h < 5.5f || h > 23.5f ? 0.05f : 0.18f;
            return Mathf.Clamp01(night + 0.75f * morning + 0.8f * evening + 0.25f * noon);
        }

        private double Range(double min, double max)
        {
            return min + _rng.NextDouble() * (max - min);
        }

        private double NextOnlineDuration()
        {
            return Range(30, 120);
        }

        public HubSnapshot GetSnapshot()
        {
            return _snap;
        }
    }
}
