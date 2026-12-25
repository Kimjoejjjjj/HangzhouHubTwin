using System.IO;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>进入 Play 后截取安检动线、X 光机、测温门复核台与入口队列。</summary>
    public static class SecurityPreviewCapture
    {
        const string ActiveKey = "HubTwin.SecurityPreview.Active";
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

        [MenuItem("HubTwin/7. 查看安检动线样板")]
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
                    SetCamera(new Vector3(0f, 20f, -130f), 50f, 75f, 0f);
                    Next(1);
                    break;
                case 1:
                    if (elapsed < 3d) return;
                    Capture("08_SecurityOverview.png");
                    Next(2);
                    break;
                case 2:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(-9f, 20.2f, -129f), 16f, 8f, 180f);
                    Next(3);
                    break;
                case 3:
                    if (elapsed < 2d) return;
                    Capture("09_XrayDetail.png");
                    Next(4);
                    break;
                case 4:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(7f, 20.2f, -124f), 14f, 7f, 0f);
                    Next(5);
                    break;
                case 5:
                    if (elapsed < 2d) return;
                    Capture("10_SecurityGateReview.png");
                    Next(6);
                    break;
                case 6:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(0f, 21f, -143f), 45f, 10f, 0f);
                    Next(7);
                    break;
                case 7:
                    if (elapsed < 2d) return;
                    Capture("11_SecurityEntrance.png");
                    Next(8);
                    break;
                case 8:
                    if (elapsed < 1d) return;
                    var controller = Object.FindObjectOfType<FloorController>();
                    if (controller != null) controller.ToggleShell(true);
                    SetUiVisible(true);
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    Debug.Log("[HubTwin] 安检动线四个验收视角已保存到 " + _directory);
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
            Debug.Log("[HubTwin] 捕获安检样板：" + path);
        }
    }
}
