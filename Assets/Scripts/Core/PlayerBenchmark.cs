using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HubTwin.View;
using UnityEngine;
using UnityEngine.Profiling;

namespace HubTwin.Core
{
    /// <summary>
    /// 独立 Windows 性能验收器。仅在 HUBTWIN_PERF_RUN=1 时启用。
    /// 与编辑器采样分开输出，UnityStats 不可用时明确标记为 NA。
    /// </summary>
    public sealed class PlayerBenchmark : MonoBehaviour
    {
        private sealed class Scenario
        {
            public string id, label;
            public Vector3 target;
            public float distance, pitch, yaw, speed, explode, sample;
            public bool shell;
            public Scenario(string id, string label, Vector3 target, float distance, float pitch, float yaw,
                float speed, bool shell, float explode, float sample = 30f)
            {
                this.id = id; this.label = label; this.target = target; this.distance = distance;
                this.pitch = pitch; this.yaw = yaw; this.speed = speed; this.shell = shell;
                this.explode = explode; this.sample = sample;
            }
        }

        private readonly List<Scenario> _all = new List<Scenario>();
        private readonly List<Scenario> _scenarios = new List<Scenario>();
        private string _outDir;
        private int _rounds = 3;
        private bool _quit;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            if (Environment.GetEnvironmentVariable("HUBTWIN_PERF_RUN") != "1") return;
            var go = new GameObject("PlayerBenchmark");
            go.AddComponent<PlayerBenchmark>();
        }

        private void Start()
        {
            _all.Add(new Scenario("V01", "车站全景", new Vector3(0, 18, 0), 900, 48, 28, 60, true, 0));
            _all.Add(new Scenario("V02", "候车大厅近景", new Vector3(-150, 21, -42), 68, 4, 155, 60, false, 0));
            _all.Add(new Scenario("V03", "检票单元序列", new Vector3(0, 20, -45), 270, 24, 155, 60, false, 0));
            _all.Add(new Scenario("V04", "安检设备近景", new Vector3(-9, 20.2f, -129), 16, 8, 180, 60, false, 0));
            _all.Add(new Scenario("V05", "五层展开", new Vector3(0, 85, 0), 850, 35, 25, 60, false, 1));
            _all.Add(new Scenario("V06", "高倍速压力", new Vector3(0, 20, -45), 270, 24, 155, 300, false, 0));
            _all.Add(new Scenario("V07", "稳定性浸泡", new Vector3(0, 20, -45), 270, 24, 155, 60, false, 0, 600));

            string ids = Environment.GetEnvironmentVariable("HUBTWIN_PERF_SCENARIOS") ?? "V01,V02,V03,V04,V05";
            var wanted = new HashSet<string>(ids.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries));
            for (int i = 0; i < _all.Count; i++) if (wanted.Contains(_all[i].id)) _scenarios.Add(_all[i]);
            if (_scenarios.Count == 0) _scenarios.Add(_all[0]);

            int rounds;
            if (int.TryParse(Environment.GetEnvironmentVariable("HUBTWIN_PERF_ROUNDS"), out rounds) && rounds > 0) _rounds = rounds;
            float sample;
            if (float.TryParse(Environment.GetEnvironmentVariable("HUBTWIN_PERF_SAMPLE"), NumberStyles.Float, Inv, out sample) && sample > 0)
                for (int i = 0; i < _scenarios.Count; i++) _scenarios[i].sample = sample;
            _quit = Environment.GetEnvironmentVariable("HUBTWIN_PERF_QUIT") == "1";
            string custom = Environment.GetEnvironmentVariable("HUBTWIN_PERF_OUTDIR");
            _outDir = !string.IsNullOrEmpty(custom) ? custom : Path.Combine(Directory.GetCurrentDirectory(), "Artifacts/Performance");
            _outDir = Path.Combine(_outDir, "player_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv));
            StartCoroutine(RunAll());
        }

        private IEnumerator RunAll()
        {
            var app = FindObjectOfType<Bootstrap>();
            if (app == null || app.Rig == null || app.Sim == null)
            {
                Debug.LogError("[PlayerBench] Bootstrap 未就绪，终止测试。");
                Finish();
                yield break;
            }
            Directory.CreateDirectory(_outDir);
            Screen.SetResolution(1920, 1080, false);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            WriteEnvironment();
            var summary = new StringBuilder();
            summary.AppendLine("# 独立 Windows exe 性能基准报告\n");
            summary.AppendLine("- 分辨率目标：1920×1080（窗口化）");
            summary.AppendLine("- 实际分辨率：" + Screen.width + "×" + Screen.height);
            summary.AppendLine("- Draw Calls / Batches：独立 Player 不可用，标记为未采集。\n");
            summary.AppendLine("| 场景 | 平均FPS | 1% Low | P95(ms) | 最大帧(ms) | 内存开始→结束(MB) |");
            summary.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: |");

            for (int s = 0; s < _scenarios.Count; s++)
            {
                var scenario = _scenarios[s];
                for (int r = 1; r <= _rounds; r++)
                {
                    Prepare(app, scenario);
                    float warmupEnd = Time.realtimeSinceStartup + 10f;
                    while (Time.realtimeSinceStartup < warmupEnd) yield return null;
                    if (r == 1) yield return CaptureScreenshot(scenario.id + "_" + scenario.label + ".png");
                    yield return Sample(scenario, r);
                    summary.Append("| " + scenario.label + " | " + _result.avgFps.ToString("F1", Inv) + " | "
                        + _result.low1.ToString("F1", Inv) + " | " + _result.p95.ToString("F1", Inv) + " | "
                        + _result.max.ToString("F1", Inv) + " | " + _result.memStart.ToString("F1", Inv)
                        + " → " + _result.memEnd.ToString("F1", Inv) + " |\n");
                }
            }
            File.WriteAllText(Path.Combine(_outDir, "summary.md"), summary.ToString(), new UTF8Encoding(false));
            Debug.Log("[PlayerBench] 基准测试完成：" + _outDir);
            Finish();
        }

        private static void Prepare(Bootstrap app, Scenario s)
        {
            app.Rig.SetHome(s.target, s.distance, s.pitch, s.yaw, true);
            app.Sim.SetSpeed(s.speed);
            if (app.Crowd != null) app.Crowd.Enabled = true;
            if (app.Heatmap != null) app.Heatmap.Enabled = false;
            if (app.Trains != null) app.Trains.Enabled = true;
            if (app.Traffic != null) app.Traffic.Enabled = true;
            if (app.Devices != null) app.Devices.Enabled = true;
            if (app.Floors != null)
            {
                app.Floors.ToggleLevel(0, true);
                app.Floors.ToggleLevel(1, true);
                app.Floors.ToggleLevel(2, false);
                app.Floors.ToggleLevel(3, false);
                app.Floors.ToggleLevel(4, false);
                app.Floors.SetExplode(s.explode);
                app.Floors.ToggleShell(s.shell);
            }
        }

        private sealed class Result
        {
            public float avgFps, low1, p95, max, memStart, memEnd;
        }

        private IEnumerator Sample(Scenario s, int round)
        {
            double start = Time.realtimeSinceStartupAsDouble;
            double last = start;
            var times = new List<float>(4096);
            var memory = new List<float>(256);
            float memStart = Profiler.GetTotalAllocatedMemoryLong() / 1048576f;
            var counts = CountObjects();
            var csv = new StringBuilder("timestamp,scenario,round,frame,frameMs,fps,allocatedMb\n");
            while (Time.realtimeSinceStartupAsDouble - start < s.sample)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                double dt = now - last;
                last = now;
                if (dt > 0 && dt <= 2)
                {
                    float ms = (float)(dt * 1000);
                    times.Add(ms);
                    if (times.Count % 20 == 1) memory.Add(Profiler.GetTotalAllocatedMemoryLong() / 1048576f);
                    csv.Append((now - start).ToString("F3", Inv)).Append(',').Append(s.id).Append(',')
                        .Append(round).Append(',').Append(times.Count).Append(',')
                        .Append(ms.ToString("F3", Inv)).Append(',')
                        .Append((1000f / ms).ToString("F1", Inv)).Append(',')
                        .Append(memory[memory.Count - 1].ToString("F3", Inv)).Append('\n');
                }
                yield return null;
            }
            float memEnd = Profiler.GetTotalAllocatedMemoryLong() / 1048576f;
            string path = Path.Combine(_outDir, s.id + "_" + s.label + "_round" + round + ".csv");
            File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_outDir, s.id + "_objects_round" + round + ".json"), counts, new UTF8Encoding(false));
            Debug.Log("[PlayerBench] 已写入：" + path + "（" + times.Count + " 帧）");
            times.Sort();
            float sum = 0;
            for (int i = 0; i < times.Count; i++) sum += times[i];
            int lowCount = Math.Max(1, Mathf.CeilToInt(times.Count * 0.01f));
            float lowSum = 0;
            for (int i = times.Count - lowCount; i < times.Count; i++) lowSum += times[i];
            var result = new Result
            {
                avgFps = times.Count > 0 ? 1000f / (sum / times.Count) : 0,
                low1 = times.Count > 0 ? 1000f / (lowSum / lowCount) : 0,
                p95 = times.Count > 0 ? times[Mathf.Clamp(Mathf.CeilToInt(times.Count * 0.95f) - 1, 0, times.Count - 1)] : 0,
                max = times.Count > 0 ? times[times.Count - 1] : 0,
                memStart = memStart,
                memEnd = memEnd
            };
            _result = result;
        }

        private Result _result;

        private string CountObjects()
        {
            var all = FindObjectsOfType<GameObject>(false);
            int mesh = 0, text = 0, lights = 0, point = 0, shadow = 0, gates = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var go = all[i];
                if (go.GetComponent<MeshRenderer>() != null) mesh++;
                if (go.GetComponent<TextMesh>() != null) text++;
                var light = go.GetComponent<Light>();
                if (light != null)
                {
                    lights++;
                    if (light.type == LightType.Point) point++;
                    if (light.shadows != LightShadows.None) shadow++;
                }
                if (go.name.Contains("检票口")) gates++;
            }
            return "{\"gameObjects\":" + all.Length + ",\"meshRenderers\":" + mesh + ",\"textMeshes\":" + text
                + ",\"lights\":" + lights + ",\"pointLights\":" + point + ",\"shadowLights\":" + shadow
                + ",\"activeGates\":" + gates + "}";
        }

        private IEnumerator CaptureScreenshot(string filename)
        {
            yield return new WaitForEndOfFrame();
            var main = Camera.main;
            if (main == null) yield break;
            var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var go = new GameObject("__PlayerShotCam");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
            cam.targetTexture = rt;
            cam.enabled = false;
            RenderTexture.active = rt;
            cam.Render();
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(_outDir, filename), tex.EncodeToPNG());
            Destroy(tex);
            Destroy(go);
            Debug.Log("[PlayerBench] 截图：" + filename);
        }

        private void WriteEnvironment()
        {
            string json = "{\n"
                + "\"mode\":\"Windows Standalone Player\",\n"
                + "\"unityVersion\":\"" + Application.unityVersion + "\",\n"
                + "\"cpu\":\"" + SystemInfo.processorType + "\",\n"
                + "\"gpu\":\"" + SystemInfo.graphicsDeviceName + "\",\n"
                + "\"graphicsApi\":\"" + SystemInfo.graphicsDeviceType + "\",\n"
                + "\"resolutionTarget\":\"1920x1080\",\n"
                + "\"resolutionActual\":\"" + Screen.width + "x" + Screen.height + "\",\n"
                + "\"rounds\":" + _rounds + "\n}";
            File.WriteAllText(Path.Combine(_outDir, "environment.json"), json, new UTF8Encoding(false));
        }

        private void Finish()
        {
            if (_quit) Application.Quit(0);
            else enabled = false;
        }
    }
}
