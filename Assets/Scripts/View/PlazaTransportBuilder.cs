using System.Collections.Generic;
using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 阶段 VII · 充实“回字形”路网内外空间：
    /// 1) 东广场长途大巴客运站（Level 0，X∈[42,148], Z∈[252,340]）：雨棚、锯齿月台、7辆长途大巴与动态进出站车流；
    /// 2) 东/西广场公交首末站与地面落客区（Level 0）；
    /// 3) 2处实体下沉汽车坡道入口（带蓝色发光龙门架“P 地下车库入口”）；
    /// 4) 升级 Level 2 地下车库（P1社会车库 + P2网约车专属区）：分区地坪、车位线、42辆多色静态车阵与动态进出库车流。
    /// 静态网格挂在对应楼层 Root 下，由 RuntimePerfOptimizer 自动合批，不增加碎 DrawCall。
    /// </summary>
    public class PlazaTransportBuilder : MonoBehaviour
    {
        private sealed class MovingVehicle
        {
            public Transform Tr;
            public Vector3 Start;
            public Vector3 End;
            public float Speed;
            public float Phase;
        }

        private FloorController _floors;
        private readonly List<MovingVehicle> _movingVehicles = new List<MovingVehicle>();

        public int StaticCarCount { get; private set; }
        public int CoachBusCount { get; private set; }
        public int RampCount { get; private set; }

        public void Bind(FloorController floors)
        {
            _floors = floors;
            Transform level0 = floors != null && floors.GetRoot(0) != null ? floors.GetRoot(0) : transform;
            Transform level2 = floors != null && floors.GetRoot(2) != null ? floors.GetRoot(2) : transform;

            BuildEastCoachStation(level0);
            BuildWestBusAndDropoff(level0);
            BuildGarageRamps(level0);
            BuildUndergroundGarage(level2);
        }

        private void BuildEastCoachStation(Transform parent)
        {
            var root = new GameObject("EastCoachStation").transform;
            root.SetParent(parent, false);

            var canopyMat = MeshFactory.Solid(new Color(0.14f, 0.24f, 0.36f), 0.2f, 0.55f);
            var padMat = MeshFactory.Solid(new Color(0.12f, 0.16f, 0.22f), 0.05f, 0.3f);
            var lineMat = MeshFactory.Solid(Palette.Yellow, 0.05f, 0.4f);

            // 东广场长途大巴站主体地坪与雨棚 (X=95, Z=295，避开 |X|<15 中轴与 |X|>172 附属建筑)
            var pad = MeshFactory.Box(root, "CoachPad", new Vector3(95f, 0.06f, 295f), new Vector3(96f, 0.12f, 76f), padMat);
            var sel = pad.AddComponent<Selectable>();
            sel.Kind = SelectableKind.Zone;
            sel.Id = "Z_COACH";
            sel.DisplayName = "东广场长途大巴站";
            sel.Level = 0;

            MeshFactory.Box(root, "CoachCanopy", new Vector3(95f, 6.2f, 278f), new Vector3(88f, 0.5f, 24f), canopyMat);
            for (int i = 0; i < 4; i++)
                MeshFactory.Box(root, "CoachPillar_" + i, new Vector3(60f + i * 23f, 3.1f, 278f), new Vector3(0.9f, 6.2f, 0.9f), canopyMat);

            // 锯齿形发车月台标线 + 7 辆长途大巴
            var busBlue = MeshFactory.Solid(new Color(0.15f, 0.52f, 0.88f), 0.2f, 0.5f);
            var busOrange = MeshFactory.Solid(new Color(0.92f, 0.52f, 0.18f), 0.2f, 0.5f);
            for (int i = 0; i < 7; i++)
            {
                float bx = 56f + i * 13f;
                MeshFactory.Box(root, "CoachBayLine_" + i, new Vector3(bx, 0.14f, 298f), new Vector3(0.35f, 0.04f, 16f), lineMat);
                CreateBus(root, "CoachBus_" + i, new Vector3(bx + 3.2f, 0.12f, 298f), i % 2 == 0 ? busBlue : busOrange);
                CoachBusCount++;
            }

            // 3D 标识
            MeshFactory.Label(root, "东广场长途大巴站", new Vector3(95f, 8.8f, 278f), 3.6f, Palette.Cyan);

            // 动态进出站大巴车流
            for (int i = 0; i < 2; i++)
            {
                var dynBus = CreateBus(transform, "DynCoachBus_" + i, new Vector3(50f, 0.12f, 326f), i == 0 ? busBlue : busOrange);
                _movingVehicles.Add(new MovingVehicle
                {
                    Tr = dynBus.transform,
                    Start = new Vector3(45f, 0.12f, 324f + i * 6f),
                    End = new Vector3(145f, 0.12f, 324f + i * 6f),
                    Speed = 0.08f + i * 0.02f,
                    Phase = i * 0.45f
                });
            }
        }

        private void BuildWestBusAndDropoff(Transform parent)
        {
            var root = new GameObject("WestPlazaBusHub").transform;
            root.SetParent(parent, false);

            var canopyMat = MeshFactory.Solid(new Color(0.12f, 0.26f, 0.34f), 0.2f, 0.5f);
            var busGreen = MeshFactory.Solid(new Color(0.20f, 0.72f, 0.45f), 0.2f, 0.5f);

            MeshFactory.Box(root, "EastBusCanopy", new Vector3(-95f, 5.5f, 282f), new Vector3(84f, 0.45f, 18f), canopyMat);
            for (int i = 0; i < 4; i++)
            {
                float bx = -125f + i * 20f;
                CreateBus(root, "NewEnergyBus_" + i, new Vector3(bx, 0.12f, 292f), busGreen);
            }
            MeshFactory.Label(root, "东广场城市公交首末站", new Vector3(-95f, 7.8f, 282f), 3.2f, Palette.Green);

            // 西广场对称落客与旅游大巴区
            MeshFactory.Box(root, "WestDropoffCanopy", new Vector3(-95f, 5.5f, -282f), new Vector3(84f, 0.45f, 18f), canopyMat);
            for (int i = 0; i < 3; i++)
                CreateBus(root, "WestTourBus_" + i, new Vector3(-120f + i * 24f, 0.12f, -292f), busGreen);
            MeshFactory.Label(root, "西广场公交/落客区", new Vector3(-95f, 7.8f, -282f), 3.2f, Palette.Green);
        }

        private void BuildGarageRamps(Transform parent)
        {
            var root = new GameObject("GarageRamps").transform;
            root.SetParent(parent, false);
            var rampMat = MeshFactory.Solid(new Color(0.15f, 0.19f, 0.25f), 0.1f, 0.35f);
            var gantryMat = MeshFactory.Solid(Palette.Cyan, 0.1f, 0.6f, 0.6f);

            Vector3[] rampPositions =
            {
                new Vector3(135f, 0f, -265f),
                new Vector3(-135f, 0f, 255f)
            };

            for (int i = 0; i < rampPositions.Length; i++)
            {
                Vector3 rp = rampPositions[i];
                var rGo = MeshFactory.Box(root, "GarageRamp_" + i, rp + new Vector3(0f, -4.5f, 0f), new Vector3(14f, 0.6f, 48f), rampMat);
                rGo.transform.rotation = Quaternion.Euler(14f, 0f, 0f);
                MeshFactory.Box(root, "RampGantryL_" + i, rp + new Vector3(-7f, 2.5f, 18f), new Vector3(0.8f, 5f, 0.8f), gantryMat);
                MeshFactory.Box(root, "RampGantryR_" + i, rp + new Vector3(7f, 2.5f, 18f), new Vector3(0.8f, 5f, 0.8f), gantryMat);
                MeshFactory.Box(root, "RampGantryTop_" + i, rp + new Vector3(0f, 5.2f, 18f), new Vector3(15f, 1.1f, 0.9f), gantryMat);
                MeshFactory.Label(root, "P 地下车库入口", rp + new Vector3(0f, 6.8f, 18f), 2.8f, Palette.Cyan);
                RampCount++;
            }
        }

        private void BuildUndergroundGarage(Transform parent)
        {
            var root = new GameObject("UndergroundGarageL2").transform;
            root.SetParent(parent, false);

            float gy = HubLayout.ArrivalY + 0.62f;
            var p1Mat = MeshFactory.Solid(new Color(0.12f, 0.16f, 0.22f), 0.05f, 0.3f);
            var p2Mat = MeshFactory.Solid(new Color(0.08f, 0.26f, 0.28f), 0.1f, 0.4f);
            var lineWhite = MeshFactory.Solid(new Color(0.85f, 0.90f, 0.96f), 0.05f, 0.3f);
            var arrowYellow = MeshFactory.Solid(Palette.Yellow, 0.05f, 0.4f);

            // P1 社会车库地坪
            var p1 = MeshFactory.Box(root, "GarageP1Floor", new Vector3(-35f, gy + 0.04f, -170f), new Vector3(150f, 0.08f, 84f), p1Mat);
            var sel1 = p1.AddComponent<Selectable>();
            sel1.Kind = SelectableKind.Zone;
            sel1.Id = "Z_PARK";
            sel1.DisplayName = "社会停车场P1";
            sel1.Level = 2;

            // P2 网约车专属上客车库
            var p2 = MeshFactory.Box(root, "GarageP2Floor", new Vector3(95f, gy + 0.05f, -170f), new Vector3(98f, 0.10f, 84f), p2Mat);
            var sel2 = p2.AddComponent<Selectable>();
            sel2.Kind = SelectableKind.Zone;
            sel2.Id = "Z_PARK_P2";
            sel2.DisplayName = "地下网约车区P2";
            sel2.Level = 2;
            MeshFactory.Label(root, "P2 网约车专属上客区", new Vector3(95f, gy + 4.5f, -170f), 3.4f, Palette.Green);

            // 白色车位线（纵横格线）与黄色主干导向箭头
            for (int col = 0; col < 10; col++)
            {
                float x = -95f + col * 20f;
                MeshFactory.Box(root, "ParkLineV_" + col, new Vector3(x, gy + 0.11f, -170f), new Vector3(0.28f, 0.03f, 64f), lineWhite);
            }
            for (int row = 0; row < 4; row++)
            {
                float z = -202f + row * 21.5f;
                MeshFactory.Box(root, "ParkLineH_" + row, new Vector3(15f, gy + 0.11f, z), new Vector3(230f, 0.03f, 0.25f), lineWhite);
            }
            for (int a = 0; a < 4; a++)
                MeshFactory.Box(root, "GarageArrow_" + a, new Vector3(-60f + a * 48f, gy + 0.12f, -138f), new Vector3(8f, 0.04f, 1.2f), arrowYellow);

            // 42 辆多色静态停放小汽车矩阵
            Material[] carMats =
            {
                MeshFactory.Solid(new Color(0.75f, 0.78f, 0.82f), 0.3f, 0.6f),
                MeshFactory.Solid(new Color(0.18f, 0.36f, 0.62f), 0.3f, 0.6f),
                MeshFactory.Solid(new Color(0.22f, 0.24f, 0.28f), 0.3f, 0.6f),
                MeshFactory.Solid(new Color(0.68f, 0.24f, 0.22f), 0.3f, 0.6f)
            };

            int idx = 0;
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 14; col++)
                {
                    float cx = -90f + col * 16.5f;
                    float cz = -194f + row * 22f;
                    CreateCar(root, "ParkedCar_" + idx, new Vector3(cx, gy + 0.10f, cz), carMats[idx % carMats.Length]);
                    StaticCarCount++;
                    idx++;
                }
            }

            // 动态进出地下车库小汽车
            for (int i = 0; i < 3; i++)
            {
                var dynCar = CreateCar(transform, "DynGarageCar_" + i, new Vector3(-80f, gy + 0.10f, -138f), carMats[i % carMats.Length]);
                _movingVehicles.Add(new MovingVehicle
                {
                    Tr = dynCar.transform,
                    Start = new Vector3(-95f, gy + 0.10f, -138f + i * 2f),
                    End = new Vector3(135f, gy + 0.10f, -138f + i * 2f),
                    Speed = 0.11f + i * 0.02f,
                    Phase = i * 0.33f
                });
            }
        }

        private static GameObject CreateBus(Transform parent, string name, Vector3 pos, Material bodyMat)
        {
            var go = MeshFactory.Box(parent, name, pos + Vector3.up * 1.4f, new Vector3(3.0f, 2.8f, 10.5f), bodyMat);
            var glassMat = MeshFactory.Solid(new Color(0.08f, 0.14f, 0.22f), 0.2f, 0.8f);
            var acMat = MeshFactory.Solid(new Color(0.82f, 0.86f, 0.90f), 0.1f, 0.4f);
            MeshFactory.Box(go.transform, "Windows", new Vector3(0f, 0.35f, 0f), new Vector3(3.06f, 0.85f, 9.6f), glassMat);
            MeshFactory.Box(go.transform, "RoofAC", new Vector3(0f, 1.55f, 0.5f), new Vector3(1.8f, 0.35f, 3.2f), acMat);
            return go;
        }

        private static GameObject CreateCar(Transform parent, string name, Vector3 pos, Material bodyMat)
        {
            var go = MeshFactory.Box(parent, name, pos + Vector3.up * 0.55f, new Vector3(2.0f, 0.9f, 4.4f), bodyMat);
            var cabinMat = MeshFactory.Solid(new Color(0.10f, 0.16f, 0.24f), 0.2f, 0.7f);
            MeshFactory.Box(go.transform, "Cabin", new Vector3(0f, 0.65f, -0.2f), new Vector3(1.7f, 0.55f, 2.2f), cabinMat);
            return go;
        }

        private void Update()
        {
            float off0 = _floors != null ? _floors.OffsetOf(0) : 0f;
            float off2 = _floors != null ? _floors.OffsetOf(2) : 0f;
            for (int i = 0; i < _movingVehicles.Count; i++)
            {
                var mv = _movingVehicles[i];
                if (mv.Tr == null) continue;
                bool isUnderground = mv.Start.y < -1f;
                bool vis = _floors == null || _floors.IsVisible(isUnderground ? 2 : 0);
                if (mv.Tr.gameObject.activeSelf != vis) mv.Tr.gameObject.SetActive(vis);
                if (!vis) continue;

                float t = Mathf.Repeat(Time.time * mv.Speed + mv.Phase, 1f);
                Vector3 p = Vector3.Lerp(mv.Start, mv.End, t);
                p.y += (isUnderground ? off2 : off0) + 1.0f;
                mv.Tr.position = p;
            }
        }
    }
}
