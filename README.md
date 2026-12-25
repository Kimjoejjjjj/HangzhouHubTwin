# 杭州东站交通枢纽数字孪生可视化系统

基于 Unity 的枢纽级数字孪生演示系统：公开资料近似还原站房 + 仿真数据驱动 + 大屏可视化。
适用于毕业设计 / 课程设计演示，已预留真实数据接入接口。

## 一、功能清单

| 模块 | 内容 |
| --- | --- |
| 三维场景 | 杭州东站 15 台 30 线、三个车场、站台层 / 高架候车层 / 地下到达层 / 地铁站厅层 / 地铁站台层五层结构、东西广场、周边 6 条道路 |
| 高还原站房 | 曲面主屋顶、光伏板带、椭圆天窗、玻璃立面、空间桁架、树干状分叉柱、连续站台雨棚 |
| 楼层控制 | 各层独立显隐、五层分层展开、站房外壳独立开关 |
| 列车仿真 | 每日 300 列次到发时刻表，G/D/C 车型，进站—停靠—出站全过程，晚点时间，站台股道对应 |
| 客流仿真 | 13 个功能分区，早晚高峰日内曲线 + 列车到发驱动，实例化人流、区域饱和度配色、客流热力图 |
| 路网交通 | 6 条道路拥堵指数、实时车速、双向车流、路面红黄绿色带 |
| 设备监控 | 124 个设备点位（闸机/扶梯/电梯/空调/照明/摄像机/消防），在线/故障/维保/离线状态机，故障红色呼吸闪烁 |
| 告警事件 | 设备故障、区域密度过高、列车晚点三类告警，事件流列表，点击自动飞行定位 |
| 大屏 UI | 6 项 KPI、在站人数趋势折线图、重点区域 TOP5、对象详情、视角切换、图层开关、仿真倍速与暂停 |
| 交互 | 右键旋转、中键平移、滚轮缩放、左键拾取站台/列车/设备查看详情 |

## 二、环境准备

1. 当前使用 **Unity 2022.3.62f3c1**，编辑器位于 `D:\Apps\Unity\Editors\2022.3.62f3c1`。
2. 安装模块保持默认即可；打包 exe 使用 **Mono** 后端，不需要额外勾选 IL2CPP。
3. 首次启动 Unity 需要用 Unity 账号登录激活（Personal 个人版免费）。
4. 本项目使用 **Built-in 渲染管线 + uGUI 1.0.0**，不需要 URP、Shader Graph、Input System 等额外插件。

> 项目已适配当前 Unity 2022.3 环境。原先由 Unity 6.3 保存的场景已备份，需使用菜单重新生成场景。

## 三、打开与运行

1. Unity Hub → **从磁盘添加项目** → 选择 `D:\data\HangzhouHubTwin`，用 **Unity 2022.3.62f3c1** 打开。
2. 等待编译完成，菜单栏出现 **HubTwin**。
3. 点击 **HubTwin → 0. 修复输入设置**，把 Active Input Handling 设为 Both。
4. 点击 **HubTwin → 1. 生成演示场景**：重新创建 `Assets/Scenes/Main.unity`，包含站房、相机、灯光和 System 总装物体，并加入 Build Settings。
5. 点击 **Play**。界面、列车、人流、车流、设备与告警会在运行时自动生成。
6. 初始仿真时间为 **07:30**、倍速 **60x**，一运行即可看到早高峰。

> 修改建模代码后，使用 **HubTwin → 1. 生成演示场景** 创建新场景，或用 **HubTwin → 2. 重建场景** 更新当前几何。
> 旧的已保存场景不会仅因脚本改变而自动重建其中的静态网格。

## 四、操作说明

| 操作 | 效果 |
| --- | --- |
| 鼠标右键拖动 | 旋转视角 |
| 鼠标中键拖动 | 平移 |
| 滚轮 | 缩放 |
| 左键点击站台 / 列车 / 设备 | 显示实时详情并绘制选中框 |
| 底部视角按钮 | 全景总览 / 站台层 / 候车层 / 到达层 / 周边路网 |
| 分层展开滑条 | 五层结构垂直展开，地下层自动露出 |
| 图层开关 | 人流 / 热力图 / 列车 / 车流 / 设备 / 站房外壳 |
| 楼层开关 | 单独显隐五个楼层 |
| 右侧告警条目 | 点击后相机飞到告警设备或区域 |
| 顶部倍速 / 暂停 | 调整仿真时间流速 |
| 切换数据源按钮 | 在内置仿真与 HTTP 实时接口之间切换 |

## 五、打包 Windows exe

1. `File → Build Settings`，确认 `Scenes/Main` 已加入场景列表。
2. Platform 选择 **Windows**，Architecture `x86_64`。
3. 建议在 Player Settings 中设置：
   - Fullscreen Mode 选 `Full Screen Window`；
   - Scripting Backend 选 `Mono`；
   - Api Compatibility Level 保持 `.NET Standard 2.1`。
4. 点击 **Build**，输出到 `D:\data\HangzhouHubTwin\Builds\HangzhouHubTwin.exe`。
5. 运行 exe 无需联网、无需外部资源文件，中文使用操作系统字体。

## 六、目录结构

```
Assets/
  Scripts/
    Core/       SimClock、StationDimensions、HubLayout、SimulationRunner、Bootstrap
    Data/       Models、IDataSource、MockDataSource、HttpJsonDataSource
    View/       StationBuilder、StationArchitecture、FloorController、CameraRig、各类 Visualizer
    UI/         UiKit、LineChart、HudController
    Editor/     一键生成场景菜单
docs/           架构与数据接口、杭州东站建模依据、示例快照 JSON
Packages/       uGUI 与必要内置模块
```

## 七、模型与数据真实性说明

- **站房模型为公开资料近似还原**：主要尺寸和外形参考公开总平面、剖面、工程介绍与实景照片，不是测绘或施工级 BIM。
- 具体依据和近似值见 `docs/杭州东站建模依据.md` 与 `Assets/Scripts/Core/StationDimensions.cs`。
- **所有运行数据均由内置仿真器生成**，不是实际运营数据。
- 接入真实数据的方法见 `docs/架构与数据接口.md`，可视化层无需改动。
