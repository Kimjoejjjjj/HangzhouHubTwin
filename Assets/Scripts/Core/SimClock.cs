using System;
using UnityEngine;

namespace HubTwin.Core
{
    /// <summary>
    /// 仿真时钟。所有数据与动画都以它为唯一时间基准，保证暂停/加速时全系统一致。
    /// TimeScale 含义：1 秒真实时间 = TimeScale 秒仿真时间。
    /// </summary>
    public class SimClock
    {
        public const double MinutesPerDay = 1440.0;

        /// <summary>当天已流逝的仿真分钟数，0 表示 00:00。</summary>
        public double TimeMinutes { get; private set; }

        public int Day { get; private set; } = 1;

        public float TimeScale = 60f;

        public bool Paused;

        /// <summary>跨天时触发，用于重置当日统计。</summary>
        public event Action DayChanged;

        public SimClock(double startMinutes)
        {
            TimeMinutes = startMinutes;
        }

        public void Advance(float realDeltaSeconds)
        {
            if (Paused) return;
            TimeMinutes += realDeltaSeconds * TimeScale / 60.0;
            while (TimeMinutes >= MinutesPerDay)
            {
                TimeMinutes -= MinutesPerDay;
                Day++;
                DayChanged?.Invoke();
            }
        }

        public void SetTime(double minutes)
        {
            TimeMinutes = Mathf.Repeat((float)minutes, (float)MinutesPerDay);
        }

        public string TimeText
        {
            get
            {
                int totalSeconds = (int)(TimeMinutes * 60.0);
                return string.Format("{0:00}:{1:00}:{2:00}",
                    totalSeconds / 3600, totalSeconds / 60 % 60, totalSeconds % 60);
            }
        }

        public string HourMinuteText
        {
            get
            {
                int totalMinutes = (int)TimeMinutes;
                return string.Format("{0:00}:{1:00}", totalMinutes / 60, totalMinutes % 60);
            }
        }

        public static string MinutesToText(double minutes)
        {
            int m = ((int)minutes % 1440 + 1440) % 1440;
            return string.Format("{0:00}:{1:00}", m / 60, m % 60);
        }
    }
}
