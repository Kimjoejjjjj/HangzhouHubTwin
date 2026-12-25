using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HubTwin.View
{
    /// <summary>
    /// 鼠标拾取：点击站台 / 列车 / 设备，显示详情并绘制选中框。
    /// </summary>
    public class PickingController : MonoBehaviour
    {
        public event Action<Selectable> Selected;

        public Selectable Current { get; private set; }

        private Camera _cam;
        private LineRenderer _box;

        public void Bind(Camera cam)
        {
            _cam = cam;
            _box = MeshFactory.Line(transform, "SelectionBox", new[]
            {
                Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero
            }, Core.Palette.Cyan, 0.6f, true);
            _box.useWorldSpace = true;
            _box.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Input.GetMouseButtonDown(0) &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit, 6000f))
                {
                    var sel = hit.collider.GetComponentInParent<Selectable>();
                    Select(sel);
                }
                else Select(null);
            }
            UpdateBox();
        }

        public void Select(Selectable sel)
        {
            Current = sel;
            if (Selected != null) Selected(sel);
            _box.gameObject.SetActive(sel != null);
        }

        private void UpdateBox()
        {
            if (Current == null) return;
            var col = Current.GetComponentInChildren<Collider>();
            if (col == null)
            {
                _box.gameObject.SetActive(false);
                return;
            }
            Bounds b = col.bounds;
            b.Expand(new Vector3(2f, 0.5f, 2f));
            float y = b.min.y + 0.3f;
            _box.SetPosition(0, new Vector3(b.min.x, y, b.min.z));
            _box.SetPosition(1, new Vector3(b.min.x, y, b.max.z));
            _box.SetPosition(2, new Vector3(b.max.x, y, b.max.z));
            _box.SetPosition(3, new Vector3(b.max.x, y, b.min.z));
        }
    }
}
