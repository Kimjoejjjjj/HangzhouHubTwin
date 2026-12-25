namespace HubTwin.Core
{
    /// <summary>
    /// 安检样板的集中布局参数。数值用于可视化比例，不是杭州东站实测尺寸。
    /// Z 方向为人员动线：入口（较负）→ 安检设备 → 复核区（较正）→ 候车大厅。
    /// </summary>
    public static class SecurityDimensions
    {
        public const float EntryFacadeZ = -140f;
        public const float QueueStartZ = -165f;
        public const float QueueEndZ = -137f;
        public const float MachineZ = -130f;
        public const float ReviewZ = -119f;
        public const float FloorCenterZ = -141f;

        public const float BaggageLaneX = -8f;
        public const float PassengerLaneX = 8f;

        // 以下均为通用比例参数，未确认前不得作为现场工程尺寸引用。
        public const float XrayBodyWidth = 3.0f;
        public const float XrayBodyHeight = 2.35f;
        public const float XrayBodyDepth = 3.4f;
        public const float ConveyorWidth = 1.5f;
        public const float ConveyorHeight = 0.85f;
        public const float ConveyorInputLength = 5.0f;
        public const float ConveyorOutputLength = 5.0f;

        public const float GateWidth = 2.2f;
        public const float GateHeight = 2.45f;
    }
}
