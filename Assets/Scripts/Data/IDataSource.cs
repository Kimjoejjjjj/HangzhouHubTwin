using HubTwin.Core;
using UnityEngine;

namespace HubTwin.Data
{
    /// <summary>
    /// 数据源抽象。可视化层只消费 HubSnapshot，因此接入真实数据时
    /// 只需新增一个实现类（HTTP / WebSocket / MQTT / 数据库），无需改动任何三维与 UI 代码。
    /// </summary>
    public interface IDataSource
    {
        string SourceName { get; }

        /// <summary>最近一次错误信息，无错误为 null。</summary>
        string LastError { get; }

        void Initialize(SimClock clock, MonoBehaviour host);

        /// <summary>每次刷新调用。realDeltaSeconds 为真实流逝时间，供轮询类数据源计时。</summary>
        void Advance(float realDeltaSeconds);

        HubSnapshot GetSnapshot();
    }
}
