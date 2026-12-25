using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    public enum CameraMode
    {
        Orbit = 0,
        FirstPerson = 1
    }

    /// <summary>
    /// 轨道相机与第一人称旅客漫游相机：
    /// Orbit 模式支持右键旋转、中键/Shift+左键平移、滚轮缩放；
    /// FirstPerson 模式支持 WASD/方向键水平漫游、Shift 加速、右键环视。
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public CameraMode Mode { get; private set; } = CameraMode.Orbit;
        public int FirstPersonFloor { get; private set; } = 1;
        private FloorController _floors;
        private Vector3 _fpPos;
        private float _fpYaw;
        private float _fpPitch = 4f;
        public Vector3 Target = new Vector3(0f, 10f, 0f);
        public float Distance = 780f;
        public float Pitch = 52f;
        public float Yaw = 35f;

        public float MinDistance = 2f;
        public float MaxDistance = 1800f;

        [Header("缩放速度")]
        [Tooltip("普通滚轮缩放速率，越大越快。默认 1.0，可在 Inspector 微调。")]
        public float ZoomRate = 1f;
        [Tooltip("按住左 Ctrl 时的缩放速率")]
        public float FastZoomRate = 4f;
        [Tooltip("PageUp/PageDown 每次缩放的输入步长")]
        public float KeyboardZoomStep = 0.08f;

        private Vector3 _desiredTarget;
        private float _desiredDistance;
        private float _desiredPitch;
        private float _desiredYaw;
        private Camera _cam;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _desiredTarget = Target;
            _desiredDistance = Distance;
            _desiredPitch = Pitch;
            _desiredYaw = Yaw;
            ApplyImmediate();
        }

        public void BindFloors(FloorController floors)
        {
            _floors = floors;
        }

        public void SetFirstPerson(bool enable, int floorLevel = 1)
        {
            if (!enable)
            {
                Mode = CameraMode.Orbit;
                return;
            }
            Mode = CameraMode.FirstPerson;
            FirstPersonFloor = Mathf.Clamp(floorLevel, 0, 4);
            float eyeY = ResolveEyeHeight(FirstPersonFloor);
            _fpPos = new Vector3(0f, eyeY, FirstPersonFloor == 1 ? 20f : 0f);
            _fpYaw = 0f;
            _fpPitch = 4f;
            if (_floors != null) _floors.ToggleLevel(FirstPersonFloor, true);
            ApplyFirstPersonImmediate();
        }

        private float ResolveEyeHeight(int level)
        {
            float baseH = HubLayout.FloorY(level) + (_floors != null ? _floors.OffsetOf(level) : 0f) + 1.70f;
            if (level == 0) baseH += HubLayout.PlatformHeight;
            return baseH;
        }

        public void SetHome(Vector3 target, float distance, float pitch, float yaw, bool immediate = false)
        {
            Mode = CameraMode.Orbit;
            _desiredTarget = target;
            _desiredDistance = distance;
            _desiredPitch = pitch;
            _desiredYaw = yaw;
            if (immediate)
            {
                Target = target;
                Distance = distance;
                Pitch = pitch;
                Yaw = yaw;
                ApplyImmediate();
            }
        }

        /// <summary>告警/选中对象定位：飞到目标上方并适当拉近。</summary>
        public void FocusOn(Vector3 worldPos, float distance = 160f)
        {
            SetHome(worldPos, distance, 55f, _desiredYaw);
        }

        private void Update()
        {
            if (Mode == CameraMode.FirstPerson)
            {
                UpdateFirstPerson();
                return;
            }

            bool pointerOverUi = UnityEngine.EventSystems.EventSystem.current != null &&
                                 UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();

            if (Input.GetMouseButton(1))
            {
                _desiredYaw += Input.GetAxis("Mouse X") * 3.5f;
                _desiredPitch = Mathf.Clamp(_desiredPitch - Input.GetAxis("Mouse Y") * 3f, 2f, 88f);
            }

            if (Input.GetMouseButton(2) || (Input.GetMouseButton(0) && !pointerOverUi && Input.GetKey(KeyCode.LeftShift)))
            {
                float scale = Mathf.Max(_desiredDistance * 0.0016f, 0.03f);
                Vector3 right = Quaternion.Euler(0f, _desiredYaw, 0f) * Vector3.right;
                Vector3 forward = Quaternion.Euler(0f, _desiredYaw, 0f) * Vector3.forward;
                _desiredTarget -= right * Input.GetAxis("Mouse X") * scale * 10f;
                _desiredTarget -= forward * Input.GetAxis("Mouse Y") * scale * 10f;
                _desiredTarget.y = Mathf.Clamp(_desiredTarget.y, -30f, 250f);
            }

            if (!pointerOverUi)
            {
                // 使用系统滚动增量；指数变焦避免全景到近景需要几十格滚轮。
                float zoomInput = Input.mouseScrollDelta.y;
                if (Input.GetKeyDown(KeyCode.PageUp)) zoomInput += KeyboardZoomStep;
                if (Input.GetKeyDown(KeyCode.PageDown)) zoomInput -= KeyboardZoomStep;
                if (Mathf.Abs(zoomInput) > 0.001f)
                {
                    float zoomRate = Input.GetKey(KeyCode.LeftControl) ? FastZoomRate : ZoomRate;
                    _desiredDistance = Mathf.Clamp(
                        _desiredDistance * Mathf.Exp(-zoomInput * zoomRate), MinDistance, MaxDistance);
                }
            }

            float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
            Target = Vector3.Lerp(Target, _desiredTarget, k);
            Distance = Mathf.Lerp(Distance, _desiredDistance, k);
            Pitch = Mathf.Lerp(Pitch, _desiredPitch, k);
            Yaw = Mathf.Lerp(Yaw, _desiredYaw, k);
            ApplyImmediate();
        }

        private void UpdateFirstPerson()
        {
            if (Input.GetMouseButton(1))
            {
                _fpYaw += Input.GetAxis("Mouse X") * 3.0f;
                _fpPitch = Mathf.Clamp(_fpPitch - Input.GetAxis("Mouse Y") * 2.5f, -60f, 60f);
            }

            float h = 0f;
            float v = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;

            float speed = Input.GetKey(KeyCode.LeftShift) ? 45f : 18f;
            Vector3 fwd = Quaternion.Euler(0f, _fpYaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, _fpYaw, 0f) * Vector3.right;
            _fpPos += (fwd * v + right * h).normalized * (speed * Time.deltaTime);
            _fpPos.x = Mathf.Clamp(_fpPos.x, -260f, 260f);
            _fpPos.z = Mathf.Clamp(_fpPos.z, -240f, 240f);
            _fpPos.y = ResolveEyeHeight(FirstPersonFloor);
            ApplyFirstPersonImmediate();
        }

        private void ApplyFirstPersonImmediate()
        {
            transform.position = _fpPos;
            transform.rotation = Quaternion.Euler(_fpPitch, _fpYaw, 0f);
        }

        private void ApplyImmediate()
        {
            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            transform.position = Target - rot * Vector3.forward * Distance;
            transform.rotation = rot;
            if (_cam == null) _cam = GetComponent<Camera>();
        }
    }
}
