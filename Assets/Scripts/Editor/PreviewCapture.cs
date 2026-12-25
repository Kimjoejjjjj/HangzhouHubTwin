using System.IO;
using HubTwin.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>启动 Play 并自动截取四个验收视角（含站台层人流），图片写入系统临时目录 HubTwinPreviews。</summary>
    public static class PreviewCapture
    {
        const string ActiveKey = "HubTwin.PreviewCapture.Active";

        static int _stage;
        static double _stageTime;
        static string _directory;

        [InitializeOnLoadMethod]
        static void ResumeAfterDomainReload()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            _directory = Path.Combine(Path.GetTempPath(), "HubTwinPreviews");
            Directory.CreateDirectory(_directory);
            _stage = 0;
            _stageTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += UpdateCapture;
        }

        [MenuItem("HubTwin/5. 运行并截取验收视角")]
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
            bool frameDone = false;
            try
            {
                Step();
                frameDone = true;
            }
            finally
            {
                // 截图流程中途抛异常时兜底恢复 HUD，避免 Canvas 一直停在关闭状态
                if (!frameDone)
                {
                    SetUiVisible(true);
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    Debug.LogWarning("[HubTwin] 截图流程中断，已恢复 HUD。");
                }
            }
        }

        static void Step()
        {
            double elapsed = EditorApplication.timeSinceStartup - _stageTime;
            switch (_stage)
            {
                case 0:
                    if (elapsed < 8d) return;
                    // 与菜单 6 同口径：截图期间关闭 HUD 叠层。只 disable Canvas 的渲染开关，不改 HUD 逻辑
                    SetUiVisible(false);
                    Capture("01_Overview.png");
                    Next(1, 1d);
                    break;
                case 1:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(0f, 12f, -105f), 360f, 4f, 0f);
                    Next(2, 4d);
                    break;
                case 2:
                    if (elapsed < 4d) return;
                    Capture("02_Facade.png");
                    Next(3, 1d);
                    break;
                case 3:
                    if (elapsed < 1d) return;
                    var floors = Object.FindObjectOfType<FloorController>();
                    if (floors != null) floors.SetExplode(1f);
                    SetCamera(new Vector3(0f, 85f, 0f), 850f, 35f, 25f);
                    Next(4, 5d);
                    break;
                case 4:
                    if (elapsed < 5d) return;
                    Capture("03_Exploded.png");
                    Next(5, 1d);
                    break;
                case 5:
                    if (elapsed < 1d) return;
                    var controller = Object.FindObjectOfType<FloorController>();
                    if (controller != null) controller.SetExplode(0f);
                    // 站台层视角：target 取 1 号站台西段（Z_PLAT_W 客流所在），pitch/yaw 固定，供后续批次复用
                    SetCamera(new Vector3(-130f, 2.2f, -221f), 60f, 10f, 0f);
                    Next(6, 3d);
                    break;
                case 6:
                    if (elapsed < 3d) return;
                    Capture("12_PlatformCrowd.png");
                    // 截图在帧末取景：机位复位必须留到下一阶段，否则本帧拍到的是复位后的机位
                    Next(7, 1d);
                    break;
                case 7:
                    if (elapsed < 1d) return;
                    // 中央服务台信息屏近景：校验 2.0 m 屏宽下屏上文字不溢出
                    SetCamera(new Vector3(-95f, 22.9f, 23.9f), 9f, 3f, 0f);
                    Next(8, 3d);
                    break;
                case 8:
                    if (elapsed < 3d) return;
                    Capture("13_ServiceDesk.png");
                    // 截图在帧末取景：机位复位必须留到下一阶段
                    Next(9, 1d);
                    break;
                case 9:
                    if (elapsed < 1d) return;
                    // 立面近景：校验站名"杭州东站"字形完整、位于立面上、未被雨棚或檐口遮挡
                    SetCamera(new Vector3(0f, 20f, -141.5f), 45f, 5f, 0f);
                    Next(10, 3d);
                    break;
                case 10:
                    if (elapsed < 3d) return;
                    Capture("14_StationName.png");
                    Next(11, 1d);
                    break;
                case 11:
                    if (elapsed < 1d) return;
                    // 诊断：站名在 FacingLabel 里限 distance > 70 才显示，45 m 机位必然看不到，改用 90 m 核验字形
                    SetCamera(new Vector3(0f, 20f, -141.5f), 90f, 5f, 0f);
                    Next(12, 3d);
                    break;
                case 12:
                    if (elapsed < 3d) return;
                    Capture("_diag_station90.png");
                    Next(13, 1d);
                    break;
                case 13:
                    if (elapsed < 1d) return;
                    // 诊断：沿 11 号图的视线拉近，核验入口大牌文字正反
                    SetCamera(new Vector3(0f, 22.45f, -140.27f), 14f, 8f, 0f);
                    Next(14, 3d);
                    break;
                case 14:
                    if (elapsed < 3d) return;
                    Capture("_diag_entrance.png");
                    Next(15, 1d);
                    break;
                case 15:
                    if (elapsed < 1d) return;
                    SetCamera(new Vector3(0f, 18f, 0f), 900f, 48f, 28f);
                    SetUiVisible(true);
                    EditorApplication.update -= UpdateCapture;
                    SessionState.SetBool(ActiveKey, false);
                    Debug.Log("[HubTwin] 六个验收视角已保存到 " + _directory);
                    break;
            }
        }

        static void Next(int stage, double duration)
        {
            _stage = stage;
            _stageTime = EditorApplication.timeSinceStartup;
        }

        static void SetCamera(Vector3 target, float distance, float pitch, float yaw)
        {
            var rig = Object.FindObjectOfType<CameraRig>();
            if (rig != null) rig.SetHome(target, distance, pitch, yaw);
        }

        /// <summary>与菜单 6 同口径：只切换 Canvas 的渲染开关，HUD 自身逻辑一行未改。</summary>
        static void SetUiVisible(bool visible)
        {
            var canvases = Object.FindObjectsOfType<Canvas>();
            for (int i = 0; i < canvases.Length; i++) canvases[i].enabled = visible;
        }

        static void Capture(string filename)
        {
            string path = Path.Combine(_directory, filename);
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[HubTwin] 捕获预览：" + path);
        }
    }
}
