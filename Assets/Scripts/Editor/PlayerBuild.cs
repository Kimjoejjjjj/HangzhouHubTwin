using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>构建用于独立性能验收的 Windows 版本，不启用 Development Build 额外开销。</summary>
    public static class PlayerBuild
    {
        [MenuItem("HubTwin/构建 Windows 性能验收版")]
        public static void BuildWindows()
        {
            const string scene = "Assets/Scenes/Main.unity";
            if (!File.Exists(scene))
                DemoSceneMenu.BuildScene();

            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);

            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Builds/Windows");
            Directory.CreateDirectory(dir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.Combine(dir, "HangzhouHubTwin.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
                Debug.Log("[HubTwin] Windows 性能验收版构建成功：" + options.locationPathName);
            else
                throw new System.Exception("Windows 构建失败：" + report.summary.result);
        }
    }
}
