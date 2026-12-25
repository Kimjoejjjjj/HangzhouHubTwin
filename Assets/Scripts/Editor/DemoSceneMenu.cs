using System.IO;
using HubTwin.Core;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 一键生成演示场景：无需手动建模、拖预制体或配置相机。
    /// </summary>
    public static class DemoSceneMenu
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("HubTwin/1. 生成演示场景")]
        public static void BuildScene()
        {
            EnsureInputSettings();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            StationBuilder.BuildStaticScene();
            if (!ModelValidation.ValidateLayout())
                throw new System.InvalidOperationException("模型尺寸或数据校验未通过，场景未保存。");
            var system = new GameObject("System");
            system.AddComponent<Bootstrap>();

            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Selection.activeGameObject = system;
            Debug.Log("[HubTwin] 演示场景已生成并保存到 " + ScenePath + "，直接点击 Play 即可运行。");
        }

        /// <summary>供命令行启动使用：打开演示场景并自动进入 Play。</summary>
        [MenuItem("HubTwin/3. 运行演示")]
        public static void AutoPlay()
        {
            EnsureInputSettings();
            if (!File.Exists(ScenePath)) BuildScene();
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.delayCall += delegate { EditorApplication.isPlaying = true; };
        }

        /// <summary>
        /// 部分模板默认只启用新 Input System，而本项目相机/拾取使用旧版 Input Manager。
        /// 这里把 Active Input Handling 设为 Both（2），避免运行时出现
        /// "InvalidOperationException: You are trying to read Input using the UnityEngine.Input class..."。
        /// </summary>
        [MenuItem("HubTwin/0. 修复输入设置（Active Input Handling = Both）")]
        public static void EnsureInputSettings()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null) return;
            if (prop.intValue == 2) return;
            prop.intValue = 2;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("[HubTwin] 已将 Active Input Handling 设为 Both。若运行仍提示 Input 异常，请重启一次 Unity 编辑器。");
        }

        [MenuItem("HubTwin/2. 重建场景（覆盖现有场景）")]
        public static void RebuildScene()
        {
            var existing = GameObject.Find(StationBuilder.RootName);
            if (existing != null) Object.DestroyImmediate(existing);
            StationBuilder.BuildStaticScene();
            ModelValidation.ValidateLayout();
            if (Object.FindObjectOfType<Bootstrap>() == null)
            {
                var system = new GameObject("System");
                system.AddComponent<Bootstrap>();
            }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("[HubTwin] 场景几何已重建，记得保存场景。");
        }
    }
}
