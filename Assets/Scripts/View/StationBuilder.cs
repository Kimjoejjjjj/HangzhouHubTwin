using HubTwin.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HubTwin.View
{
    /// <summary>
    /// 杭州东站静态场景的程序化建模。
    /// 当前版本依据公开总平面、剖面和实景照片进行近似还原；站房曲面见 StationArchitecture。
    /// </summary>
    public static class StationBuilder
    {
        public const string RootName = "Station";

        public static FloorController BuildStaticScene()
        {
            var existing = GameObject.Find(RootName);
            if (existing != null)
            {
                var old = existing.GetComponent<FloorController>();
                if (old != null) return old;
            }

            SetupEnvironment();

            var root = new GameObject(RootName);
            var floors = root.AddComponent<FloorController>();

            BuildGroundAndCity(root.transform);
            var level0 = NewChild(root.transform, "Level0_站台层");
            var level1 = NewChild(root.transform, "Level1_高架候车层");
            var level2 = NewChild(root.transform, "Level2_地下到达层");
            var level3 = NewChild(root.transform, "Level3_地铁站厅层");
            var level4 = NewChild(root.transform, "Level4_地铁站台层");
            for (int i = 0; i < 5; i++)
            {
                Transform level = i == 0 ? level0 : i == 1 ? level1 : i == 2 ? level2 : i == 3 ? level3 : level4;
                floors.Register(i, level);
            }

            BuildTracksAndPlatforms(level0);
            BuildSquares(level0);
            BuildConcourse(level1);
            BuildUnderground(level2, level3, level4);
            BuildRoads(root.transform);
            floors.Shell = StationArchitecture.BuildShell(root.transform);
            return floors;
        }

        public static void SetupEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.3f, 0.36f, 0.46f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = Palette.Background;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 650f;
            RenderSettings.fogEndDistance = 2600f;
            QualitySettings.antiAliasing = 4;
            QualitySettings.shadowDistance = 550f;

            if (Object.FindObjectsOfType<Light>().Length == 0)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
                sun.color = new Color(0.88f, 0.93f, 1f);
                sun.intensity = 1.15f;
                sun.shadows = LightShadows.Soft;

                var fill = new GameObject("Fill").AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.transform.rotation = Quaternion.Euler(28f, 145f, 0f);
                fill.color = new Color(0.42f, 0.62f, 0.85f);
                fill.intensity = 0.38f;
                fill.shadows = LightShadows.None;
            }

            if (Camera.main == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Palette.Background;
                cam.fieldOfView = 50f;
                cam.nearClipPlane = 0.5f;
                cam.farClipPlane = 4500f;
                camGo.AddComponent<AudioListener>();
                var rig = camGo.AddComponent<CameraRig>();
                rig.SetHome(new Vector3(0f, 18f, 0f), 900f, 48f, 28f, true);
            }
        }

        private static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void BuildGroundAndCity(Transform parent)
        {
            var env = NewChild(parent, "Environment");
            MeshFactory.Box(env, "Ground", new Vector3(0f, -0.35f, 0f), new Vector3(1900f, 0.6f, 1700f),
                MeshFactory.Solid(new Color(0.05f, 0.075f, 0.11f), 0.1f, 0.3f));

            var gridColor = new Color(0.1f, 0.32f, 0.45f, 1f);
            for (int i = -12; i <= 12; i++)
            {
                MeshFactory.Line(env, "GridX", new[]
                {
                    new Vector3(i * 60f, 0.02f, -780f), new Vector3(i * 60f, 0.02f, 780f)
                }, gridColor, 0.6f);
                MeshFactory.Line(env, "GridZ", new[]
                {
                    new Vector3(-900f, 0.02f, i * 60f), new Vector3(900f, 0.02f, i * 60f)
                }, gridColor, 0.6f);
            }

            var rng = new System.Random(42);
            var cityMat = MeshFactory.Solid(new Color(0.1f, 0.15f, 0.22f), 0.25f, 0.6f);
            var topMat = MeshFactory.Solid(new Color(0.12f, 0.45f, 0.6f), 0.1f, 0.4f, 0.6f);
            for (int i = 0; i < 60; i++)
            {
                float x = (float)(rng.NextDouble() * 1600 - 800);
                float z = (float)(rng.NextDouble() * 1400 - 700);
                if (Mathf.Abs(x) < 520f && Mathf.Abs(z) < 500f) continue;
                float h = (float)(rng.NextDouble() * 70 + 18);
                float w = (float)(rng.NextDouble() * 30 + 22);
                MeshFactory.Box(env, "CityBlock", new Vector3(x, h * 0.5f, z), new Vector3(w, h, w), cityMat);
                MeshFactory.Box(env, "CityBlockTop", new Vector3(x, h + 0.4f, z), new Vector3(w * 0.9f, 0.6f, w * 0.9f), topMat);
            }
        }

        private static void BuildTracksAndPlatforms(Transform parent)
        {
            var ballast = MeshFactory.Solid(new Color(0.11f, 0.12f, 0.14f), 0.05f, 0.2f);
            var platformMat = MeshFactory.Solid(new Color(0.43f, 0.47f, 0.5f), 0.12f, 0.38f);
            var railColor = new Color(0.62f, 0.68f, 0.72f);
            var furnitureMat = MeshFactory.Solid(new Color(0.18f, 0.27f, 0.34f), 0.35f, 0.55f);
            var screenMat = MeshFactory.Solid(Palette.Cyan, 0.1f, 0.5f, 0.8f);

            for (int t = 1; t <= HubLayout.TrackCount; t++)
            {
                float z = HubLayout.TrackZ(t);
                MeshFactory.Box(parent, "Ballast_" + t, new Vector3(0f, 0.06f, z),
                    new Vector3(HubLayout.TrackLength, 0.12f, 4.2f), ballast);
                MeshFactory.Line(parent, "RailL_" + t, new[]
                {
                    new Vector3(-HubLayout.TrackLength * 0.5f, 0.2f, z - 0.7175f),
                    new Vector3(HubLayout.TrackLength * 0.5f, 0.2f, z - 0.7175f)
                }, railColor, 0.14f);
                MeshFactory.Line(parent, "RailR_" + t, new[]
                {
                    new Vector3(-HubLayout.TrackLength * 0.5f, 0.2f, z + 0.7175f),
                    new Vector3(HubLayout.TrackLength * 0.5f, 0.2f, z + 0.7175f)
                }, railColor, 0.14f);
            }

            for (int p = 1; p <= HubLayout.PlatformCount; p++)
            {
                float z = HubLayout.GroupZ(p);
                float width = HubLayout.PlatformWidthAt(p);
                var go = MeshFactory.Box(parent, p + "站台", new Vector3(0f, HubLayout.PlatformHeight * 0.5f, z),
                    new Vector3(HubLayout.PlatformLength, HubLayout.PlatformHeight, width), platformMat);
                go.AddComponent<BoxCollider>().size = Vector3.one;
                var sel = go.AddComponent<Selectable>();
                sel.Kind = SelectableKind.Platform;
                sel.Id = p.ToString();
                sel.DisplayName = p + " 站台（" + HubLayout.YardName(p) + "）";
                sel.Level = 0;

                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = z + side * (width * 0.5f - 0.65f);
                    MeshFactory.Line(parent, "SafeLine", new[]
                    {
                        new Vector3(-HubLayout.PlatformLength * 0.5f, HubLayout.PlatformHeight + 0.03f, edge),
                        new Vector3(HubLayout.PlatformLength * 0.5f, HubLayout.PlatformHeight + 0.03f, edge)
                    }, Palette.Yellow, 0.28f);
                }

                for (int b = -1; b <= 1; b += 2)
                {
                    MeshFactory.Box(parent, "PlatformBench", new Vector3(b * 55f, 1.475f, z),
                        new Vector3(8f, 0.45f, 1.2f), furnitureMat);
                    MeshFactory.Box(parent, "InformationScreen", new Vector3(b * 115f, 4.2f, z),
                        new Vector3(3.2f, 1.25f, 0.25f), screenMat);
                    MeshFactory.Box(parent, "ScreenPole", new Vector3(b * 115f, 2.4f, z),
                        new Vector3(0.25f, 3.6f, 0.25f), furnitureMat);
                }
                MeshFactory.Label(parent, p + "站台", new Vector3(-222f, 3.3f, z), 0.30f, Palette.Cyan);
            }

            for (int yard = 0; yard < 3; yard++)
            {
                int first = yard == 0 ? 1 : yard == 1 ? 8 : 14;
                int last = yard == 0 ? 7 : yard == 1 ? 13 : 15;
                float centerZ = (HubLayout.GroupZ(first) + HubLayout.GroupZ(last)) * 0.5f;
                MeshFactory.Label(parent, HubLayout.YardName(first), new Vector3(222f, 3f, centerZ), 0.90f, Palette.TextDim);
            }
        }

        private static void BuildSquares(Transform parent)
        {
            var mat = MeshFactory.Solid(new Color(0.2f, 0.25f, 0.29f), 0.1f, 0.35f);
            var annex = MeshFactory.Solid(new Color(0.28f, 0.34f, 0.39f), 0.25f, 0.5f);
            var glass = MeshFactory.Glass(new Color(0.3f, 0.55f, 0.7f, 0.35f));
            var lamp = MeshFactory.Solid(new Color(1f, 0.78f, 0.45f), 0.1f, 0.5f, 1.2f);

            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * 300f;
                string name = side > 0 ? "东广场" : "西广场";
                MeshFactory.Box(parent, name, new Vector3(0f, 0.1f, z), new Vector3(410f, 0.2f, 135f), mat);
                MeshFactory.Box(parent, name + "中央步行轴", new Vector3(0f, 0.23f, z),
                    new Vector3(24f, 0.12f, 135f), MeshFactory.Solid(new Color(0.38f, 0.42f, 0.44f)));
                MeshFactory.Label(parent, name, new Vector3(0f, 2f, z + side * 48f), 3.0f, Palette.TextDim);

                for (int wing = -1; wing <= 1; wing += 2)
                {
                    float x = wing * 225f;
                    MeshFactory.Box(parent, name + "附属建筑", new Vector3(x, 6f, z), new Vector3(105f, 12f, 92f), annex);
                    MeshFactory.Box(parent, name + "附属立面", new Vector3(x, 6f, z - side * 46.2f),
                        new Vector3(100f, 9f, 0.5f), glass);
                    MeshFactory.Box(parent, name + "附属屋顶", new Vector3(x, 12.5f, z), new Vector3(112f, 1f, 98f), annex);
                }

                for (int i = -2; i <= 2; i++)
                {
                    float x = i * 70f;
                    MeshFactory.Box(parent, "广场灯柱", new Vector3(x, 3.2f, z + side * 42f),
                        new Vector3(0.35f, 6.4f, 0.35f), annex);
                    MeshFactory.Box(parent, "广场灯", new Vector3(x, 6.5f, z + side * 42f),
                        new Vector3(2.2f, 0.25f, 0.8f), lamp);
                }
            }
        }

        private static void BuildConcourse(Transform parent)
        {
            // A14 布局与 A01–A06 细化样板：当前只完整制作一个 1A 检票单元。
            ConcourseDetailBuilder.Build(parent);
        }

        private static void BuildUnderground(Transform arrival, Transform metroHall, Transform metroPlatform)
        {
            var floorMat = MeshFactory.Glass(new Color(0.3f, 0.7f, 0.7f, 0.25f));
            var solidMat = MeshFactory.Solid(new Color(0.22f, 0.3f, 0.34f));
            float ay = HubLayout.ArrivalY;

            MeshFactory.Box(arrival, "ArrivalFloor", new Vector3(0f, ay, 0f), new Vector3(440f, 0.5f, 390f), floorMat);
            MeshFactory.Box(arrival, "出站大厅", new Vector3(0f, ay + 1.4f, 170f), new Vector3(200f, 2.8f, 52f), solidMat);
            MeshFactory.Box(arrival, "TaxiBay", new Vector3(150f, ay + 0.3f, 170f), new Vector3(110f, 0.6f, 55f), solidMat);
            MeshFactory.Box(arrival, "BusBay", new Vector3(-160f, ay + 0.3f, 170f), new Vector3(120f, 0.6f, 55f), solidMat);
            MeshFactory.Box(arrival, "Parking", new Vector3(0f, ay + 0.3f, -170f), new Vector3(220f, 0.6f, 90f), solidMat);
            MeshFactory.Label(arrival, "地下到达层 · -11.20m", new Vector3(0f, ay + 6f, 0f), 3.0f, Palette.Green);
            MeshFactory.Label(arrival, "出租车", new Vector3(150f, ay + 4f, 170f), 1.5f, Palette.TextMain);
            MeshFactory.Label(arrival, "公交", new Vector3(-160f, ay + 4f, 170f), 1.5f, Palette.TextMain);
            MeshFactory.Label(arrival, "停车场P1", new Vector3(0f, ay + 4f, -170f), 1.5f, Palette.TextMain);

            float cy = HubLayout.MetroConcourseY;
            MeshFactory.Box(metroHall, "MetroConcourse", new Vector3(0f, cy, 60f), new Vector3(280f, 0.5f, 140f), floorMat);
            MeshFactory.Box(metroHall, "地铁安检与闸机", new Vector3(0f, cy + 1.2f, 60f), new Vector3(120f, 2.4f, 35f), solidMat);
            MeshFactory.Label(metroHall, "地铁站厅层 · 近似标高", new Vector3(0f, cy + 6f, 60f), 3.0f, Palette.Green);

            float my = HubLayout.MetroY;
            MeshFactory.Box(metroPlatform, "MetroPlatform", new Vector3(0f, my, 40f), new Vector3(300f, 0.5f, 70f), floorMat);
            MeshFactory.Line(metroPlatform, "MetroTrack", new[]
            {
                new Vector3(-160f, my + 0.3f, 25f), new Vector3(160f, my + 0.3f, 25f)
            }, Palette.Yellow, 1.2f);
            MeshFactory.Line(metroPlatform, "MetroTrack", new[]
            {
                new Vector3(-160f, my + 0.3f, 55f), new Vector3(160f, my + 0.3f, 55f)
            }, Palette.Yellow, 1.2f);
            MeshFactory.Label(metroPlatform, "地铁 1/4 号线站台", new Vector3(0f, my + 6f, 40f), 3.0f, Palette.Yellow);
        }

        private static void BuildRoads(Transform parent)
        {
            var roadRoot = NewChild(parent, "Roads");
            var roadMat = MeshFactory.Solid(new Color(0.11f, 0.13f, 0.16f), 0.1f, 0.55f);
            var pierMat = MeshFactory.Solid(new Color(0.2f, 0.24f, 0.28f));
            for (int i = 0; i < HubLayout.Roads.Count; i++)
            {
                var def = HubLayout.Roads[i];
                Vector3 mid = (def.Start + def.End) * 0.5f;
                Vector3 dir = def.End - def.Start;
                float len = dir.magnitude;
                var go = MeshFactory.Box(roadRoot, def.Name, mid, new Vector3(def.Width, 0.25f, len), roadMat);
                go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                MeshFactory.Line(roadRoot, def.Name + "_Center",
                    new[] { def.Start + Vector3.up * 0.25f, def.End + Vector3.up * 0.25f }, new Color(0.75f, 0.7f, 0.35f), 0.35f);
                MeshFactory.Label(roadRoot, def.Name, mid + Vector3.up * 3f, 3.0f, Palette.TextDim);
                if (def.Elevated)
                {
                    int piers = Mathf.RoundToInt(len / 60f);
                    for (int p = 0; p <= piers; p++)
                    {
                        Vector3 pos = Vector3.Lerp(def.Start, def.End, (float)p / piers);
                        MeshFactory.Box(roadRoot, "Pier", new Vector3(pos.x, pos.y * 0.5f, pos.z),
                            new Vector3(3f, pos.y, 3f), pierMat);
                    }
                }
            }
        }
    }
}
