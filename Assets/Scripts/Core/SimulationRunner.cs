using System;
using HubTwin.Data;
using UnityEngine;

namespace HubTwin.Core
{
    /// <summary>
    /// 仿真调度器：推进时钟 → 驱动数据源 → 广播快照。
    /// 是数据层与表现层之间唯一的桥梁。
    /// </summary>
    public class SimulationRunner : MonoBehaviour
    {
        public enum SourceMode { Mock, Http }

        [Header("数据源")]
        public SourceMode Mode = SourceMode.Mock;
        public string HttpUrl = "http://localhost:8080/api/hub/snapshot";

        [Header("刷新")]
        [Tooltip("快照刷新间隔（真实秒）")]
        public float RefreshInterval = 0.25f;

        [Tooltip("1 秒真实时间对应的仿真秒数")]
        public float InitialTimeScale = 60f;

        [Tooltip("初始仿真时间（分钟），默认 07:30，便于一运行就看到早高峰")]
        public double StartMinutes = 450;

        public SimClock Clock { get; private set; }
        public IDataSource Source { get; private set; }
        public HubSnapshot Current { get; private set; }

        public event Action<HubSnapshot> SnapshotUpdated;

        private float _timer;

        private void Awake()
        {
            Clock = new SimClock(StartMinutes) { TimeScale = InitialTimeScale };
            CreateSource();
        }

        private void CreateSource()
        {
            Source = Mode == SourceMode.Http
                ? (IDataSource)new HttpJsonDataSource(HttpUrl)
                : new MockDataSource();
            Source.Initialize(Clock, this);
            Current = Source.GetSnapshot();
        }

        public void SetMode(SourceMode mode)
        {
            if (Mode == mode && Source != null) return;
            Mode = mode;
            CreateSource();
            if (Current != null && SnapshotUpdated != null) SnapshotUpdated(Current);
        }

        private void Update()
        {
            Clock.Advance(Time.deltaTime);
            if (Mode == SourceMode.Http) Source.Advance(Time.deltaTime);

            _timer += Time.deltaTime;
            if (_timer < RefreshInterval) return;
            float elapsed = _timer;
            _timer = 0f;
            if (Mode == SourceMode.Mock) Source.Advance(elapsed);
            Current = Source.GetSnapshot();
            if (Current != null && SnapshotUpdated != null) SnapshotUpdated(Current);
        }

        public void SetSpeed(float scale)
        {
            Clock.TimeScale = scale;
        }

        public void TogglePause()
        {
            Clock.Paused = !Clock.Paused;
        }

        public void TriggerArrivalPulse(int passengers = 650)
        {
            var mock = Source as MockDataSource;
            if (mock != null)
            {
                mock.InjectArrivalPulse(passengers);
                Current = Source.GetSnapshot();
                if (Current != null && SnapshotUpdated != null) SnapshotUpdated(Current);
            }
        }
    }
}
