using HubTwin.Core;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 安检动线样板：B01–B06 现场外观 + B09/B10 入口队列 + B11 通用设备结构。
    /// 当前只生成一个通道，不推断杭州东站各入口的固定通道数量。
    /// </summary>
    public static class SecurityAreaBuilder
    {
        static Material _white, _steel, _dark, _black, _glass, _blue, _screen, _yellow, _green, _floor;

        public static void Build(Transform parent)
        {
            CreateMaterials();
            float y = HubLayout.ConcourseY;
            var root = new GameObject("安检动线样板_B01_B11");
            root.transform.SetParent(parent, false);

            BuildFloor(root.transform, y);
            BuildEntryFacade(root.transform, y);
            BuildQueue(root.transform, y);
            BuildXrayMachine(root.transform, y);
            BuildSecurityGate(root.transform, y);
            BuildReviewDesk(root.transform, y);
            BuildStorageCabinet(root.transform, y);
            BuildLighting(root.transform, y);
            AttachRuntimePickables(root.transform);
        }

        /// <summary>
        /// 为已烘焙进 Main.unity 或运行时生成的安检/检票设备挂载碰撞体与 Selectable，
        /// 无需重存 Main.unity 即可在三维视图中点击拾取并查看详情。
        /// </summary>
        public static void AttachRuntimePickables(Transform stationRoot)
        {
            if (stationRoot == null) return;
            var transforms = stationRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                var t = transforms[i];
                if (t == null) continue;
                string n = t.name;
                if (n == "X光机浅灰机壳")
                    EnsurePickable(t.gameObject, SelectableKind.Device, "SEC_XRAY_B06", "X光行李安检机（B06）", 1, Vector3.one);
                else if (n == "测温门顶部显示屏")
                    EnsurePickable(t.gameObject, SelectableKind.Device, "SEC_GATE_07", "智能测温安检门（7号通道）", 1, Vector3.one);
                else if (n == "人工复核台柜体")
                    EnsurePickable(t.gameObject, SelectableKind.Device, "SEC_REVIEW_04", "人工复核台（4号安全检查）", 1, Vector3.one);
                else if (n == "安检查危登记一体机")
                    EnsurePickable(t.gameObject, SelectableKind.Device, "SEC_REG_01", "安检查危登记一体机", 1, new Vector3(1.1f, 0.45f, 0.8f));
                else if (n == "禁限物品寄存柜")
                    EnsurePickable(t.gameObject, SelectableKind.Device, "SEC_LOCKER_01", "禁限物品智能寄存柜", 1, Vector3.one);
                else if (n == "检票单元全彩屏" && t.parent != null)
                {
                    string gateId = t.parent.name.Replace("_A03_A04_A05", "");
                    EnsurePickable(t.gameObject, SelectableKind.Device, "GATE_ARCH_" + gateId, gateId, 1, Vector3.one);
                }
                else if (n == "银灰闸机箱体" && t.parent != null && t.parent.name.StartsWith("1A检票口"))
                {
                    EnsurePickable(t.gameObject, SelectableKind.Device, "GATE_ARCH_1A检票口", "1A检票口自动闸机", 1, Vector3.one);
                }
            }
        }

        private static void EnsurePickable(GameObject go, SelectableKind kind, string id, string displayName, int level, Vector3 defaultBoxSize)
        {
            if (go == null) return;
            var col = go.GetComponent<Collider>();
            if (col == null)
            {
                var box = go.AddComponent<BoxCollider>();
                if (go.GetComponent<MeshFilter>() == null)
                    box.size = defaultBoxSize;
            }
            var sel = go.GetComponent<Selectable>();
            if (sel == null) sel = go.AddComponent<Selectable>();
            sel.Kind = kind;
            sel.Id = id;
            sel.DisplayName = displayName;
            sel.Level = level;
        }

        public static bool TryFormatDeviceDetail(string id, int level, System.Text.StringBuilder sb)
        {
            if (string.IsNullOrEmpty(id)) return false;
            string levelName = level >= 0 && level < HubLayout.LevelNames.Length ? HubLayout.LevelNames[level] : "高架候车层";
            if (id == "SEC_XRAY_B06")
            {
                sb.AppendLine("设备编号：SEC-XRAY-B06（7号安检通道）");
                sb.AppendLine("设备类型：双视角X射线行李安检仪");
                sb.AppendLine("运行状态：<color=#4DD8FF>在线运行</color>（健康度 99%）");
                sb.AppendLine("通道能力：1,800 件/小时 · 带速 0.22 m/s");
                sb.AppendLine("所属区域：东进站口安检区（Z_ENTRY_E）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            if (id == "SEC_GATE_07")
            {
                sb.AppendLine("设备编号：SEC-GATE-07");
                sb.AppendLine("设备类型：多区段金属探测 + 红外测温安检门");
                sb.AppendLine("运行状态：<color=#4DD8FF>核验通过</color>（健康度 98%）");
                sb.AppendLine("所属区域：东进站口安检区（Z_ENTRY_E）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            if (id == "SEC_REVIEW_04")
            {
                sb.AppendLine("设备编号：SEC-REVIEW-04（4号复核台）");
                sb.AppendLine("设备类型：可疑箱包开箱人工复核终端");
                sb.AppendLine("运行状态：<color=#4DD8FF>值守待命</color>（健康度 100%）");
                sb.AppendLine("所属区域：东进站口安检区（Z_ENTRY_E）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            if (id == "SEC_REG_01")
            {
                sb.AppendLine("设备编号：SEC-REG-01");
                sb.AppendLine("设备类型：安检查危实名登记与凭条一体机");
                sb.AppendLine("运行状态：<color=#4DD8FF>在线联机</color>（健康度 97%）");
                sb.AppendLine("所属区域：东进站口安检区（Z_ENTRY_E）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            if (id == "SEC_LOCKER_01")
            {
                sb.AppendLine("设备编号：SEC-LOCKER-01");
                sb.AppendLine("设备类型：禁限携带物品智能暂存柜");
                sb.AppendLine("运行状态：<color=#4DD8FF>在柜 14/24 格</color>（健康度 99%）");
                sb.AppendLine("所属区域：东进站口安检区（Z_ENTRY_E）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            if (id.StartsWith("GATE_ARCH_"))
            {
                string unit = id.Substring("GATE_ARCH_".Length);
                sb.AppendLine("设备编号：" + unit);
                sb.AppendLine("设备类型：高铁站台自动检票闸机组（8通道）");
                sb.AppendLine("运行状态：<color=#4DD8FF>自动放行检票</color>（健康度 98%）");
                sb.AppendLine("所属区域：高架候车检票区（Z_CHECK）");
                sb.AppendLine("所在楼层：" + levelName);
                return true;
            }
            return false;
        }

        static void CreateMaterials()
        {
            _white = MeshFactory.Solid(new Color(0.76f, 0.79f, 0.8f), 0.2f, 0.55f);
            _steel = MeshFactory.Solid(new Color(0.48f, 0.54f, 0.58f), 0.6f, 0.65f);
            _dark = MeshFactory.Solid(new Color(0.08f, 0.11f, 0.14f), 0.35f, 0.55f);
            _black = MeshFactory.Solid(new Color(0.015f, 0.02f, 0.025f), 0.1f, 0.3f);
            _glass = MeshFactory.Glass(new Color(0.3f, 0.62f, 0.72f, 0.26f));
            _blue = MeshFactory.Solid(new Color(0.02f, 0.25f, 0.65f), 0.2f, 0.55f, 0.35f);
            _screen = MeshFactory.Solid(new Color(0.02f, 0.18f, 0.32f), 0.15f, 0.6f, 0.9f);
            _yellow = MeshFactory.Solid(new Color(1f, 0.76f, 0.15f), 0.1f, 0.45f, 0.4f);
            _green = MeshFactory.Solid(new Color(0.15f, 0.9f, 0.45f), 0.1f, 0.5f, 0.8f);
            // 普通哑光地坪：metallic 0 / smoothness 0.25，避免掠射角形成镜面式大面积高光。
            _floor = MeshFactory.Solid(new Color(0.46f, 0.5f, 0.53f), 0f, 0.25f);
        }

        static void BuildFloor(Transform parent, float y)
        {
            // 与 A14 大厅可站立完成面同为 y，板厚向下，Z=-116 处直接拼接。
            // 覆盖整个入口过渡带，避免从安检区两侧看到下方轨道而形成大面积中空。
            MeshFactory.Box(parent, "安检区地板_与大厅连续", new Vector3(0f, y - 0.20f, -144.5f),
                new Vector3(448f, 0.4f, 57f), _floor);
            for (int x = -15; x <= 15; x += 5)
                CreateCylinder(parent, "入口隔离石墩", new Vector3(x, y + 0.45f, -168f),
                    0.45f, 0.9f, _white);
            MeshFactory.Box(parent, "行李通道地面引导", new Vector3(SecurityDimensions.BaggageLaneX, y + 0.02f, -151f),
                new Vector3(0.18f, 0.04f, 24f), _yellow);
            MeshFactory.Box(parent, "人员通道地面引导", new Vector3(SecurityDimensions.PassengerLaneX, y + 0.02f, -151f),
                new Vector3(0.18f, 0.04f, 24f), _green);
        }

        static void BuildEntryFacade(Transform parent, float y)
        {
            float z = SecurityDimensions.EntryFacadeZ;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 8f;
                MeshFactory.Box(parent, "入口玻璃门", new Vector3(x, y + 1.6f, z),
                    new Vector3(5.2f, 3.2f, 0.12f), _glass);
                for (int frame = -1; frame <= 1; frame += 2)
                    MeshFactory.Box(parent, "入口门框", new Vector3(x + frame * 2.65f, y + 1.6f, z),
                        new Vector3(0.12f, 3.2f, 0.16f), _steel);
                MeshFactory.Box(parent, "入口门机", new Vector3(x, y + 3.28f, z),
                    new Vector3(5.5f, 0.16f, 0.2f), _steel);
            }
            for (int side = -1; side <= 1; side += 2)
                MeshFactory.Box(parent, "入口固定玻璃", new Vector3(side * 15f, y + 1.6f, z),
                    new Vector3(8f, 3.2f, 0.12f), _glass);

            MeshFactory.Box(parent, "东进站口蓝色导向牌", new Vector3(0f, y + 4.15f, z - 0.15f),
                new Vector3(23f, 0.85f, 0.18f), _blue);
            var title = CreateText(parent, "东进站口  East Entrance", new Vector3(0f, y + 4.15f, z - 0.27f), 0.35f, Color.white, 22f);
            title.transform.localRotation = Quaternion.identity;

            BuildOverheadSign(parent, new Vector3(SecurityDimensions.BaggageLaneX, y + 3.15f, z - 1f), "人工通道");
            BuildOverheadSign(parent, new Vector3(SecurityDimensions.PassengerLaneX, y + 3.15f, z - 1f), "自动通道");
            MeshFactory.Box(parent, "通道编号吊牌", new Vector3(0f, y + 3.15f, z - 1f),
                new Vector3(1.4f, 0.9f, 0.15f), _white);
            var number = CreateText(parent, "7", new Vector3(0f, y + 3.15f, z - 1.1f), 0.35f, _blue.color, 1.3f);
            number.transform.localRotation = Quaternion.identity;
        }

        static void BuildOverheadSign(Transform parent, Vector3 center, string text)
        {
            MeshFactory.Box(parent, text + "标识", center, new Vector3(5.2f, 0.75f, 0.16f), _blue);
            var tm = CreateText(parent, text, center + new Vector3(0f, 0f, -0.1f), 0.35f, Color.white, 5.0f);
            tm.transform.localRotation = Quaternion.identity;
        }

        static void BuildQueue(Transform parent, float y)
        {
            float[] rails = { -12f, -4f, 4f, 12f };
            for (int r = 0; r < rails.Length; r++)
            {
                float x = rails[r];
                for (float z = SecurityDimensions.QueueStartZ; z <= SecurityDimensions.QueueEndZ; z += 2f)
                {
                    MeshFactory.Box(parent, "队列栏杆立柱", new Vector3(x, y + 0.65f, z),
                        new Vector3(0.08f, 1.3f, 0.08f), _steel);
                    MeshFactory.Box(parent, "队列栏杆扶手", new Vector3(x, y + 1.22f, z + 0.85f),
                        new Vector3(0.08f, 0.08f, 1.7f), _steel);
                }
            }
            for (int side = -1; side <= 1; side += 2)
                MeshFactory.Box(parent, "入口导向牌立柱", new Vector3(side * 12f, y + 1.6f, SecurityDimensions.EntryFacadeZ - 1f),
                    new Vector3(0.16f, 3.2f, 0.16f), _steel);
        }

        static void BuildXrayMachine(Transform parent, float y)
        {
            float x = SecurityDimensions.BaggageLaneX;
            float z = SecurityDimensions.MachineZ;
            float bodyH = SecurityDimensions.XrayBodyHeight;
            float bodyW = SecurityDimensions.XrayBodyWidth;
            float bodyD = SecurityDimensions.XrayBodyDepth;

            MeshFactory.Box(parent, "X光机浅灰机壳", new Vector3(x, y + bodyH * 0.5f, z),
                new Vector3(bodyW, bodyH, bodyD), _white);
            MeshFactory.Box(parent, "X光机顶部检测仓", new Vector3(x, y + bodyH + 0.25f, z),
                new Vector3(bodyW * 0.72f, 0.5f, bodyD * 0.72f), _white);

            float conveyorLength = bodyD + SecurityDimensions.ConveyorInputLength + SecurityDimensions.ConveyorOutputLength;
            MeshFactory.Box(parent, "传送带金属框架", new Vector3(x, y + 0.75f, z),
                new Vector3(SecurityDimensions.ConveyorWidth + 0.2f, 0.22f, conveyorLength), _steel);
            MeshFactory.Box(parent, "黑色传送带", new Vector3(x, y + SecurityDimensions.ConveyorHeight, z),
                new Vector3(SecurityDimensions.ConveyorWidth, 0.1f, conveyorLength), _black);

            for (int side = -1; side <= 1; side += 2)
            {
                float openingZ = z + side * (bodyD * 0.5f + 0.03f);
                MeshFactory.Box(parent, "检测通道黑色开口", new Vector3(x, y + 1.35f, openingZ),
                    new Vector3(1.95f, 1.45f, 0.08f), _black);
                for (int strip = 0; strip < 10; strip++)
                    MeshFactory.Box(parent, "通道遮挡帘", new Vector3(x - 0.86f + strip * 0.19f, y + 1.35f, openingZ + side * 0.05f),
                        new Vector3(0.16f, 1.42f, 0.035f), _dark);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                    MeshFactory.Box(parent, "传送带支脚", new Vector3(x + side * 0.62f, y + 0.36f, z + end * 5.4f),
                        new Vector3(0.12f, 0.72f, 0.12f), _steel);
            }

            for (int i = 0; i < 6; i++)
                MeshFactory.Box(parent, "机壳侧面散热孔", new Vector3(x - bodyW * 0.5f - 0.025f, y + 0.45f + i * 0.12f, z),
                    new Vector3(0.04f, 0.035f, 1.1f), _dark);

            var number = CreateText(parent, "06", new Vector3(x, y + 1.95f, z - bodyD * 0.5f - 0.08f), 0.20f, _blue.color, 1.2f);
            number.transform.localRotation = Quaternion.identity;
            MeshFactory.Box(parent, "黄色警示贴", new Vector3(x - 0.85f, y + 1.45f, z - bodyD * 0.5f - 0.08f),
                new Vector3(0.28f, 0.28f, 0.04f), _yellow);
            CreateCylinder(parent, "红色急停按钮", new Vector3(x + 0.85f, y + 1.45f, z - bodyD * 0.5f - 0.1f),
                0.11f, 0.08f, MeshFactory.Solid(Palette.Red), Quaternion.Euler(90f, 0f, 0f));
            BuildOperatorDesk(parent, y);
        }

        static void BuildOperatorDesk(Transform parent, float y)
        {
            float x = SecurityDimensions.BaggageLaneX - 5.5f;
            float z = SecurityDimensions.MachineZ;
            MeshFactory.Box(parent, "安检操作台桌面", new Vector3(x, y + 0.85f, z), new Vector3(3.4f, 0.16f, 1.5f), _white);
            for (int side = -1; side <= 1; side += 2)
                MeshFactory.Box(parent, "安检操作台支腿", new Vector3(x + side * 1.35f, y + 0.42f, z),
                    new Vector3(0.12f, 0.84f, 1.2f), _steel);
            for (int i = 0; i < 2; i++)
            {
                float sx = x - 0.85f + i * 1.7f;
                MeshFactory.Box(parent, "操作显示器", new Vector3(sx, y + 1.55f, z - 0.25f),
                    new Vector3(1.45f, 0.9f, 0.12f), _dark);
                MeshFactory.Box(parent, "操作显示屏", new Vector3(sx, y + 1.55f, z - 0.32f),
                    new Vector3(1.3f, 0.75f, 0.04f), _screen);
                MeshFactory.Box(parent, "显示器支架", new Vector3(sx, y + 1.05f, z - 0.15f),
                    new Vector3(0.1f, 0.35f, 0.1f), _steel);
            }
            MeshFactory.Box(parent, "操作键盘", new Vector3(x, y + 0.97f, z - 0.45f),
                new Vector3(0.9f, 0.06f, 0.32f), _dark);
            MeshFactory.Box(parent, "操作鼠标", new Vector3(x + 0.7f, y + 0.97f, z - 0.45f),
                new Vector3(0.18f, 0.07f, 0.26f), _dark);
        }

        static void BuildSecurityGate(Transform parent, float y)
        {
            float x = SecurityDimensions.PassengerLaneX;
            float z = SecurityDimensions.MachineZ;
            for (int side = -1; side <= 1; side += 2)
            {
                MeshFactory.Box(parent, "测温门门柱", new Vector3(x + side * 1.05f, y + 1.2f, z),
                    new Vector3(0.28f, 2.4f, 0.5f), _white);
                MeshFactory.Box(parent, "测温门黑色底座", new Vector3(x + side * 1.05f, y + 0.08f, z),
                    new Vector3(0.42f, 0.16f, 0.65f), _dark);
                for (int bolt = 0; bolt < 3; bolt++)
                    MeshFactory.Box(parent, "门柱侧面固定件", new Vector3(x + side * 1.2f, y + 0.6f + bolt * 0.55f, z),
                        new Vector3(0.035f, 0.07f, 0.07f), _steel);
            }
            MeshFactory.Box(parent, "测温门顶部显示屏", new Vector3(x, y + 2.28f, z - 0.18f),
                new Vector3(1.65f, 0.72f, 0.18f), _dark);
            MeshFactory.Box(parent, "测温门状态屏", new Vector3(x, y + 2.28f, z - 0.29f),
                new Vector3(1.5f, 0.58f, 0.04f), _screen);
            var status = CreateText(parent, "核验通过", new Vector3(x, y + 2.28f, z - 0.33f), 0.15f, _green.color, 1.45f);
            status.transform.localRotation = Quaternion.identity;
            MeshFactory.Box(parent, "测温摄像头支架", new Vector3(x, y + 2.68f, z),
                new Vector3(0.12f, 0.35f, 0.12f), _steel);
            MeshFactory.Box(parent, "测温摄像头", new Vector3(x, y + 2.86f, z - 0.12f),
                new Vector3(0.35f, 0.22f, 0.35f), _white);
            MeshFactory.Box(parent, "门侧状态灯", new Vector3(x + 1.23f, y + 1.35f, z - 0.28f),
                new Vector3(0.08f, 0.25f, 0.08f), _green);
        }

        static void BuildReviewDesk(Transform parent, float y)
        {
            float z = SecurityDimensions.ReviewZ;
            MeshFactory.Box(parent, "人工复核台柜体", new Vector3(7f, y + 0.5f, z), new Vector3(5.5f, 1f, 1.6f), _steel);
            MeshFactory.Box(parent, "人工复核台台面", new Vector3(7f, y + 1.05f, z), new Vector3(5.8f, 0.14f, 1.9f), _white);
            // "4 安全检查"编号牌：原 x=7 时右半截被测温门顶部显示屏挡住，左移 1.45 m 落到台前空档。
            MeshFactory.Box(parent, "安全检查编号牌", new Vector3(5.55f, y + 1.35f, z - 0.95f), new Vector3(2.6f, 0.55f, 0.12f), _blue);
            var sign = CreateText(parent, "4  安全检查", new Vector3(5.55f, y + 1.35f, z - 1.03f), 0.20f, Color.white, 2.5f);
            sign.transform.localRotation = Quaternion.identity;
            MeshFactory.Box(parent, "复核显示器", new Vector3(6f, y + 1.65f, z), new Vector3(1.2f, 0.75f, 0.12f), _dark);
            MeshFactory.Box(parent, "复核显示屏", new Vector3(6f, y + 1.65f, z - 0.08f), new Vector3(1.05f, 0.62f, 0.04f), _screen);
            MeshFactory.Box(parent, "复核打印设备", new Vector3(8f, y + 1.28f, z), new Vector3(0.8f, 0.42f, 0.65f), _dark);
            CreateCylinder(parent, "台面消毒用品", new Vector3(4.8f, y + 1.25f, z - 0.25f), 0.12f, 0.35f, _white);
            BuildRegistrationTerminal(parent, y);
        }

        static void BuildRegistrationTerminal(Transform parent, float y)
        {
            var root = new GameObject("安检查危登记一体机");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(9.4f, y + 1.2f, SecurityDimensions.ReviewZ - 0.1f);
            root.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            MeshFactory.Box(root.transform, "登记机倾斜面板", Vector3.zero, new Vector3(1.05f, 0.12f, 0.7f), _dark);
            MeshFactory.Box(root.transform, "登记机触摸屏", new Vector3(0f, 0.075f, -0.05f), new Vector3(0.65f, 0.03f, 0.42f), _screen);
            MeshFactory.Box(root.transform, "身份证读取区", new Vector3(0.35f, 0.075f, 0.18f), new Vector3(0.22f, 0.025f, 0.16f), _black);
            MeshFactory.Box(root.transform, "凭条打印口", new Vector3(-0.35f, 0.075f, 0.18f), new Vector3(0.22f, 0.025f, 0.06f), _black);
        }

        static void BuildStorageCabinet(Transform parent, float y)
        {
            float z = SecurityDimensions.ReviewZ;
            MeshFactory.Box(parent, "禁限物品寄存柜", new Vector3(13.5f, y + 1f, z), new Vector3(2f, 2f, 1f), _steel);
            for (int side = -1; side <= 1; side += 2)
            {
                MeshFactory.Box(parent, "寄存柜门", new Vector3(13.5f + side * 0.5f, y + 0.9f, z - 0.52f),
                    new Vector3(0.92f, 1.65f, 0.05f), _white);
                MeshFactory.Box(parent, "寄存柜锁具", new Vector3(13.5f + side * 0.15f, y + 0.9f, z - 0.56f),
                    new Vector3(0.08f, 0.14f, 0.04f), _dark);
            }
            MeshFactory.Box(parent, "寄存柜操作屏", new Vector3(13.5f, y + 2.15f, z - 0.2f), new Vector3(0.8f, 0.45f, 0.12f), _screen);
            MeshFactory.Box(parent, "寄存柜摄像头", new Vector3(13.5f, y + 2.35f, z), new Vector3(0.25f, 0.18f, 0.25f), _white);
        }

        static void BuildLighting(Transform parent, float y)
        {
            var go = new GameObject("安检区补光");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y + 7f, -138f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 22f;
            light.intensity = 0.9f;
            light.color = new Color(0.9f, 0.95f, 1f);
            light.shadows = LightShadows.None;
        }

        /// <summary>targetHeight 为目标字高（米）；maxWidth 为牌面可用宽度（米），超出时自动缩字。</summary>
        static TextMesh CreateText(Transform parent, string content, Vector3 pos, float targetHeight,
            Color color, float maxWidth = 0f)
        {
            var go = new GameObject("Text_" + content);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = content;
            tm.font = MeshFactory.Font;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            WorldText.Apply(tm, targetHeight, maxWidth);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 文字都贴在实体牌面上，不再挂 BillboardText（否则会跟着相机转，背面板面也会露出字）。
            return tm;
        }

        static void CreateCylinder(Transform parent, string name, Vector3 center, float radius, float height,
            Material mat, Quaternion rotation)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }
        }

        static void CreateCylinder(Transform parent, string name, Vector3 center, float radius, float height, Material mat)
        {
            CreateCylinder(parent, name, center, radius, height, mat, Quaternion.identity);
        }
    }
}
