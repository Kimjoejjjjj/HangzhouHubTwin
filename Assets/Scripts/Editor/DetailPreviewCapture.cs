using System.IO;
using HubTwin.UI;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>进入 Play 后截取候车大厅、A/B 检票单元及完整编号序列。</summary>
    public static class DetailPreviewCapture
    {
        const string ActiveKey = "HubTwin.DetailPreview.Active";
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

        [MenuItem("HubTwin/6. 查看候车大厅与检票口")]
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
                    SetCamera(new Vector3(-150f, 21f, -42f), 68f, 4f, 155f);
                    Next(1);
                    break;
                case 1:
                    if (elapsed < 4d) return;
                    Capture("04_WaitingHall.png");
                    SetCamera(new Vector3(-208f, 21.4f, -101f), 22f, 3f, 180f);
                    Next(2);
                    break;
                case 2:
                    if (elapsed < 3d) return;
                    Capture("05_GateDetail.png");
                    Next(3);
                    break;
                case 3:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(-32f, 21.4f, 101f), 22f, 3f, 0f);
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 3d) return;
                    Capture("06_GateDetail_12B.png");
                    var floors = Object.FindObjectOfType<FloorController>();
                    if (floors != null) floors.ToggleShell(false);
                    SetCamera(new Vector3(0f, 20f, -45f), 270f, 24f, 155f);
                    Next(5);
                    break;
                case 5:
                    if (elapsed < 4d) return;
                    Capture("07_GateSequence.png");
                    Next(6);
                    break;
                case 6:
                    if (elapsed < 1d) return;
                    var controller = Object.FindObjectOfType<FloorController>();
                    if (controller != null) controller.ToggleShell(true);
                    SetCamera(new Vector3(-208f, 21.4f, -101f), 22f, 3f, 180f);
                    SetUiVisible(true);
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    Debug.Log("[HubTwin] 批量检票口与候车大厅截图已保存到 " + _directory);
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
            if (rig != null) rig.SetHome(target, distance, pitch, yaw);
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
            Debug.Log("[HubTwin] 捕获样板：" + path);
        }
    }
}
