using UnityEngine;

namespace HubTwin.View
{
    /// <summary>仅在相机位于指定立面一侧时显示文字，避免透过玻璃看到背面的镜像站名。</summary>
    [RequireComponent(typeof(Renderer))]
    public class FacingLabel : MonoBehaviour
    {
        [Tooltip("1 = 仅相机在 +Z 侧时显示；-1 = 仅相机在 -Z 侧时显示")]
        public float Side = 1f;

        Renderer _renderer;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
        }

        void LateUpdate()
        {
            if (_renderer == null || Camera.main == null) return;
            float cameraZ = Camera.main.transform.position.z;
            // 外侧站名只在立面之外且距离较远时显示，避免近景检查时遮挡入口和设备。
            bool outside = cameraZ * Side > HubTwin.Core.StationDimensions.MainRoofHalfDepth + 3f;
            float distance = Vector3.Distance(Camera.main.transform.position, transform.position);
            _renderer.enabled = outside && distance > 70f;
        }
    }
}
