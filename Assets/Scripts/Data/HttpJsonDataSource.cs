using System;
using System.Collections;
using HubTwin.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace HubTwin.Data
{
    /// <summary>
    /// HTTP 轮询真实数据源（预留实现，已可用）。
    /// 在 SimulationRunner 上把 Source Mode 改为 Http、填好 Http Url 即可，
    /// 服务端按 docs/架构与数据接口.md 中的 JSON 结构返回全量快照。
    /// 实时性要求高时建议改为 WebSocket 推送：新增一个实现 IDataSource 的类即可。
    /// </summary>
    public class HttpJsonDataSource : IDataSource
    {
        private readonly string _url;
        private readonly float _interval;

        private MonoBehaviour _host;
        private HubSnapshot _snapshot = new HubSnapshot();
        private float _timer;
        private bool _requesting;

        public string SourceName { get { return "HTTP " + _url; } }
        public string LastError { get; private set; }

        public HttpJsonDataSource(string url, float interval = 2f)
        {
            _url = url;
            _interval = Mathf.Max(0.5f, interval);
        }

        public void Initialize(SimClock clock, MonoBehaviour host)
        {
            _host = host;
        }

        public void Advance(float realDeltaSeconds)
        {
            if (_host == null || _requesting) return;
            _timer += realDeltaSeconds;
            if (_timer < _interval) return;
            _timer = 0f;
            _host.StartCoroutine(Poll());
        }

        private IEnumerator Poll()
        {
            _requesting = true;
            using (UnityWebRequest req = UnityWebRequest.Get(_url))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var parsed = JsonUtility.FromJson<HubSnapshot>(req.downloadHandler.text);
                        if (parsed != null && parsed.kpi != null)
                        {
                            _snapshot = parsed;
                            LastError = null;
                        }
                        else
                        {
                            LastError = "JSON 结构不符合 HubSnapshot";
                        }
                    }
                    catch (Exception e)
                    {
                        LastError = "JSON 解析失败: " + e.Message;
                    }
                }
                else
                {
                    LastError = req.error;
                }
            }
            _requesting = false;
        }

        public HubSnapshot GetSnapshot()
        {
            return _snapshot;
        }
    }
}
