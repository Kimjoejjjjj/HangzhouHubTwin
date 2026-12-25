using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 建筑纵向剖切控制器：
    /// 非破坏性替换站房外壳材质为 SectionCutStandard，按 X 轴 (-260m..+260m) 实时裁剪外壳并绘制青色剖面指示线。
    /// 关闭时 100% 恢复原材质。
    /// </summary>
    public class SectionCutController : MonoBehaviour
    {
        private FloorController _floors;
        private Shader _cutShader;
        private readonly List<Renderer> _shellRenderers = new List<Renderer>();
        private readonly List<Material[]> _originalMaterials = new List<Material[]>();
        private readonly List<Material[]> _cachedCutMaterials = new List<Material[]>();
        private readonly List<Material> _ownedCutMaterials = new List<Material>();
        private LineRenderer _cutLine;
        private bool _recorded;

        public bool IsEnabled { get; private set; }
        public float CutX { get; private set; } = 0f;

        public void Bind(FloorController floors)
        {
            _floors = floors;
            _cutShader = Shader.Find("HubTwin/SectionCutStandard");

            _cutLine = MeshFactory.Line(transform, "SectionCutLine", new[]
            {
                new Vector3(0f, -20f, -240f),
                new Vector3(0f, 45f, -240f),
                new Vector3(0f, 45f, 240f),
                new Vector3(0f, -20f, 240f)
            }, Palette.Cyan, 1.5f, true);
            _cutLine.useWorldSpace = true;
            _cutLine.gameObject.SetActive(false);
        }

        private void RecordShellMaterials()
        {
            if (_recorded || _floors == null || _floors.Shell == null) return;
            _recorded = true;
            _shellRenderers.Clear();
            _originalMaterials.Clear();
            _cachedCutMaterials.Clear();
            _ownedCutMaterials.Clear();

            var renderers = _floors.Shell.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                _shellRenderers.Add(r);
                _originalMaterials.Add(r.sharedMaterials);

                var orig = r.sharedMaterials;
                var cutMats = new Material[orig.Length];
                for (int m = 0; m < orig.Length; m++)
                {
                    Color col = orig[m] != null && orig[m].HasProperty("_Color") ? orig[m].color : Palette.Building;
                    var cm = new Material(_cutShader != null ? _cutShader : Shader.Find("Standard"));
                    cm.color = col;
                    if (cm.HasProperty("_SectionX")) cm.SetFloat("_SectionX", CutX);
                    cutMats[m] = cm;
                    _ownedCutMaterials.Add(cm);
                }
                _cachedCutMaterials.Add(cutMats);
            }
        }

        public void SetEnabled(bool enable)
        {
            IsEnabled = enable;
            RecordShellMaterials();

            for (int i = 0; i < _shellRenderers.Count; i++)
            {
                var r = _shellRenderers[i];
                if (r == null) continue;
                r.sharedMaterials = enable ? _cachedCutMaterials[i] : _originalMaterials[i];
            }

            if (_cutLine != null) _cutLine.gameObject.SetActive(enable);
            UpdateCutPosition();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _shellRenderers.Count; i++)
            {
                if (_shellRenderers[i] != null && i < _originalMaterials.Count && _originalMaterials[i] != null)
                    _shellRenderers[i].sharedMaterials = _originalMaterials[i];
            }
            for (int i = 0; i < _ownedCutMaterials.Count; i++)
            {
                if (_ownedCutMaterials[i] != null) Destroy(_ownedCutMaterials[i]);
            }
            _ownedCutMaterials.Clear();
            _cachedCutMaterials.Clear();
        }

        public void SetCutX(float x)
        {
            CutX = Mathf.Clamp(x, -260f, 260f);
            UpdateCutPosition();
        }

        private void UpdateCutPosition()
        {
            if (!IsEnabled) return;
            for (int i = 0; i < _shellRenderers.Count; i++)
            {
                var r = _shellRenderers[i];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].HasProperty("_SectionX"))
                        mats[m].SetFloat("_SectionX", CutX);
                }
            }
            if (_cutLine != null)
            {
                _cutLine.SetPosition(0, new Vector3(CutX, -20f, -240f));
                _cutLine.SetPosition(1, new Vector3(CutX, 45f, -240f));
                _cutLine.SetPosition(2, new Vector3(CutX, 45f, 240f));
                _cutLine.SetPosition(3, new Vector3(CutX, -20f, 240f));
            }
        }
    }
}
