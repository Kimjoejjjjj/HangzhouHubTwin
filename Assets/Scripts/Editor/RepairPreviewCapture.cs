using System.IO;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>检查安检地板拼接和曲面天窗窗框修补效果。</summary>
    public static class RepairPreviewCapture
    {
        const string ActiveKey = "HubTwin.RepairPreview.Active";
        static int _stage;
        static double _stageTime;
        static string _directory;

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            _directory = Path.Combine(Path.GetTempPath(), "HubTwinPreviews");
            Directory.CreateDirectory(_directory);
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += UpdateCapture;
        }

        [MenuItem("HubTwin/8. 检查地板与天窗修补")]
        public static void Begin()
        {
            SessionState.SetBool(ActiveKey, true);
            DemoSceneMenu.EnsureInputSettings();
            if (!File.Exists(DemoSceneMenu.ScenePath)) DemoSceneMenu.BuildScene();
            EditorSceneManager.OpenScene(DemoSceneMenu.ScenePath);
            _directory = Path.Combine(Path.GetTempPath(), "HubTwinPreviews");
            Directory.CreateDirectory(_directory);
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += UpdateCapture;
            EditorApplication.delayCall += delegate { EditorApplication.isPlaying = true; };
        }

        static void UpdateCapture()
        {
            if (!EditorApplication.isPlaying) return;
            double elapsed = EditorApplication.timeSinceStartup - _stageTime;
            switch (_stage)
            {
                case 0:
                    if (elapsed < 7d) return;
                    SetUiVisible(false);
                    var floors = Object.FindObjectOfType<FloorController>();
                    if (floors != null) floors.ToggleShell(false);
                    SetCamera(new Vector3(0f, 20f, -130f), 55f, 35f, 155f);
                    Next(1);
                    break;
                case 1:
                    if (elapsed < 3d) return;
                    Capture("14_SecurityFloorContinuous.png");
                    Next(2);
                    break;
                case 2:
                    if (elapsed < 1d) return;
                    var controller = Object.FindObjectOfType<FloorController>();
                    if (controller != null) controller.ToggleShell(true);
                    SetCamera(new Vector3(-92f, 34f, -76f), 52f, 68f, 25f);
                    Next(3);
                    break;
                case 3:
                    if (elapsed < 3d) return;
                    Capture("13_SkylightRepair.png");
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 1d) return;
                    SetUiVisible(true);
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    Debug.Log("[HubTwin] 地板与天窗修补截图已保存到 " + _directory);
                    break;
            }
        }

        static void Next(int stage)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
        }

        static void SetCamera(Vector3 target, float distance, float pitch, float yaw)
        {
            var rig = Object.FindObjectOfType<CameraRig>();
            if (rig != null) rig.SetHome(target, distance, pitch, yaw, true);
        }

        static void SetUiVisible(bool visible)
        {
            var canvases = Object.FindObjectsOfType<Canvas>();
            for (int i = 0; i < canvases.Length; i++) canvases[i].enabled = visible;
        }

        static void Capture(string filename)
        {
            string path = Path.Combine(_directory, filename);
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[HubTwin] 捕获修补验收：" + path);
        }
    }
}
