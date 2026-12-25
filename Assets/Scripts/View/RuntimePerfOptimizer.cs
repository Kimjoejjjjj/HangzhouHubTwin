using System.Collections.Generic;
using HubTwin.Core;
using HubTwin.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 VI 精准性能优化器：
    /// 1) 使用 Mesh.CombineMeshes 按 sharedMaterial 与所属楼层/模块真正合并静态碎件（IndexFormat.UInt32），
    ///    将活跃 MeshRenderer 数量大幅压降，同时保留原 GameObject 与 Collider；
    /// 2) 跳过 Floors.Shell（保留剖切）、Selectable、动态可视化组件与 TextMesh；
    /// 3) 仅主太阳光保持 Auto + Soft Shadows，其余全部点光源/辅光设为 Auto + None Shadows（保留室内照明真实感）；
    /// 4) 移除高耗时远景 TextMesh 开关切换，彻底消除动态字体图集重建导致的 1% Low 卡顿。
    /// </summary>
    public class RuntimePerfOptimizer : MonoBehaviour
    {
        private FloorController _floors;

        public int BeforeRendererCount { get; private set; }
        public int AfterRendererCount { get; private set; }
        public int BatchedObjectCount { get; private set; }
        public int MicroLodCount { get { return 0; } }

        public void Initialize(FloorController floors, CameraRig rig, HudController hud,
            Transform metroRoot, Transform railRoot, Transform accessRoot)
        {
            _floors = floors;

            BeforeRendererCount = CountEnabledMeshRenderers();
            OptimizeLights();
            QualitySettings.antiAliasing = 2;

            BatchStaticHierarchy();
            if (metroRoot != null) CombineGroup(metroRoot.gameObject, true);
            if (railRoot != null) CombineGroup(railRoot.gameObject, true);
            if (accessRoot != null) CombineGroup(accessRoot.gameObject, true);

            var env = GameObject.Find("Environment");
            if (env != null) CombineGroup(env, true);

            AfterRendererCount = CountEnabledMeshRenderers();
            Debug.Log(string.Format("[PerfOpt] Mesh合并完成：活跃 MeshRenderer {0} -> {1}（合并碎件 {2} 个），远景微件 LOD：{3} 个。",
                BeforeRendererCount, AfterRendererCount, BatchedObjectCount, MicroLodCount));
        }

        private static int CountEnabledMeshRenderers()
        {
            var all = FindObjectsOfType<MeshRenderer>(false);
            int c = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].enabled) c++;
            return c;
        }

        private static void OptimizeLights()
        {
            var lights = FindObjectsOfType<Light>(true);
            bool foundSun = false;
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null) continue;
                if (l.type == LightType.Directional && !foundSun)
                {
                    foundSun = true;
                    l.renderMode = LightRenderMode.Auto;
                    l.shadows = LightShadows.Soft;
                }
                else
                {
                    // 保留点光源逐像素光照效果，仅关闭阴影以兼顾性能与室内亮度还原
                    l.renderMode = LightRenderMode.Auto;
                    l.shadows = LightShadows.None;
                }
            }
        }

        private void BatchStaticHierarchy()
        {
            if (_floors == null) return;
            for (int lv = 0; lv < 5; lv++)
            {
                var root = _floors.GetRoot(lv);
                if (root != null) CombineGroup(root.gameObject, lv >= 2);
            }
        }

        private void CombineGroup(GameObject root, bool disableAllShadows)
        {
            if (root == null) return;
            var byMat = new Dictionary<Material, List<MeshFilter>>();
            var mrs = root.GetComponentsInChildren<MeshRenderer>(true);

            for (int i = 0; i < mrs.Length; i++)
            {
                var mr = mrs[i];
                if (mr == null || !mr.enabled) continue;
                if (_floors != null && _floors.Shell != null && mr.transform.IsChildOf(_floors.Shell)) continue;
                if (mr.GetComponentInParent<Selectable>() != null) continue;
                if (mr.GetComponent<TextMesh>() != null) continue;
                if (mr.name.StartsWith("A14_") || mr.name.StartsWith("Ballast_")) continue;

                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;

                var mat = mr.sharedMaterial;
                if (mat == null) continue;

                List<MeshFilter> list;
                if (!byMat.TryGetValue(mat, out list))
                {
                    list = new List<MeshFilter>();
                    byMat[mat] = list;
                }
                list.Add(mf);
            }

            Matrix4x4 rootW2L = root.transform.worldToLocalMatrix;
            int matIdx = 0;
            foreach (var kv in byMat)
            {
                var filters = kv.Value;
                if (filters.Count < 2) continue;

                var combines = new List<CombineInstance>(filters.Count);
                for (int i = 0; i < filters.Count; i++)
                {
                    var mf = filters[i];
                    var mr = mf.GetComponent<MeshRenderer>();
                    combines.Add(new CombineInstance
                    {
                        mesh = mf.sharedMesh,
                        transform = rootW2L * mf.transform.localToWorldMatrix
                    });
                    mr.enabled = false;
                    BatchedObjectCount++;
                }

                var combinedMesh = new Mesh
                {
                    name = root.name + "_Combined_" + (matIdx++),
                    indexFormat = IndexFormat.UInt32
                };
                combinedMesh.CombineMeshes(combines.ToArray(), true, true);

                var go = new GameObject(combinedMesh.name);
                go.transform.SetParent(root.transform, false);
                var newMf = go.AddComponent<MeshFilter>();
                newMf.sharedMesh = combinedMesh;
                var newMr = go.AddComponent<MeshRenderer>();
                newMr.sharedMaterial = kv.Key;
                newMr.shadowCastingMode = disableAllShadows ? ShadowCastingMode.Off : ShadowCastingMode.Off;
                newMr.receiveShadows = !disableAllShadows;
            }
        }
    }
}
