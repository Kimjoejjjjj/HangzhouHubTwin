using UnityEngine;

namespace HubTwin.View
{
    /// <summary>让小型设备标识面向当前相机，避免从动线另一侧查看时出现镜像。</summary>
    public class BillboardText : MonoBehaviour
    {
        void LateUpdate()
        {
            if (Camera.main != null) transform.rotation = Camera.main.transform.rotation;
        }
    }
}
