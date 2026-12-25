using UnityEngine;

namespace HubTwin.View
{
    public enum SelectableKind
    {
        None,
        Platform,
        Train,
        Device,
        Zone
    }

    /// <summary>可拾取对象标记。ID 与数据模型对应，点击后由 UI 从最新快照取详情。</summary>
    public class Selectable : MonoBehaviour
    {
        public SelectableKind Kind;
        public string Id;
        public string DisplayName;
        public int Level;
    }
}
