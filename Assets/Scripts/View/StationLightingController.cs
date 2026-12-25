using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 分区色温灯光控制器（低开销，总点光源 <= 6 盏）：
    /// Level 1 候车区布置中性白光 (4000K-5000K)；Level 0/2 站台与地下通道布置暖白光 (3500K-4500K)。
    /// 随对应楼层显隐与展开高度同步更新。
    /// </summary>
    public class StationLightingController : MonoBehaviour
    {
        private sealed class ZoneLight
        {
            public int Level;
            public Vector3 BasePos;
            public Light Light;
        }

        private FloorController _floors;
        private readonly List<ZoneLight> _lights = new List<ZoneLight>();

        public int LightCount { get { return _lights.Count; } }

        public void Bind(FloorController floors)
        {
            _floors = floors;
            Color neutralWhite = new Color(1.0f, 0.96f, 0.92f); // 4000K-5000K
            Color warmWhite = new Color(1.0f, 0.90f, 0.78f);    // 3500K-4500K

            AddLight("Light_WaitA", 1, new Vector3(0f, HubLayout.ConcourseY + 12f, 65f), neutralWhite, 160f, 0.50f);
            AddLight("Light_WaitB", 1, new Vector3(0f, HubLayout.ConcourseY + 12f, -65f), neutralWhite, 160f, 0.50f);
            AddLight("Light_Check", 1, new Vector3(0f, HubLayout.ConcourseY + 9f, -137f), neutralWhite, 110f, 0.45f);

            AddLight("Light_PlatW", 0, new Vector3(-110f, 8f, 0f), warmWhite, 150f, 0.62f);
            AddLight("Light_PlatE", 0, new Vector3(110f, 8f, 0f), warmWhite, 150f, 0.62f);
            AddLight("Light_Arrive", 2, new Vector3(0f, HubLayout.ArrivalY + 8f, 170f), warmWhite, 140f, 0.62f);
        }

        private void AddLight(string name, int level, Vector3 pos, Color color, float range, float intensity)
        {
            if (_lights.Count >= 6) return;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            _lights.Add(new ZoneLight { Level = level, BasePos = pos, Light = l });
        }

        private void LateUpdate()
        {
            if (_floors == null) return;
            for (int i = 0; i < _lights.Count; i++)
            {
                var zl = _lights[i];
                if (zl.Light == null) continue;
                bool vis = _floors.IsVisible(zl.Level);
                if (zl.Light.gameObject.activeSelf != vis)
                    zl.Light.gameObject.SetActive(vis);
                if (vis)
                    zl.Light.transform.position = zl.BasePos + Vector3.up * _floors.OffsetOf(zl.Level);
            }
        }
    }
}
