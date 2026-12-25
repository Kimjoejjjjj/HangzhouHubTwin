using System;
using System.Collections.Generic;
using UnityEngine;

namespace HubTwin.View
{
    /// <summary>
    /// 楼层控制器：控制各层显隐与"分层展开"（爆炸轴测）动画。
    /// 各层几何使用统一世界坐标建模，展开只是整体抬高该层 Root，
    /// 动态对象（人流/热力/设备）通过 OffsetOf(level) 同步偏移。
    /// </summary>
    public class FloorController : MonoBehaviour
    {
        [Serializable]
        public class Floor
        {
            public int Level;
            public Transform Root;
        }

        public List<Floor> Floors = new List<Floor>();
        public Transform Shell;

        [Range(0f, 1f)] public float TargetExplode;

        public bool[] LevelVisible = { true, true, false, false, false };
        public bool ShellVisible = true;

        private float _explode;

        /// <summary>首次展开时是否已经自动打开过地下三层。仅本次运行有效，不序列化。</summary>
        private bool _undergroundAutoOpened;

        public float CurrentExplode { get { return _explode; } }

        public void Register(int level, Transform root)
        {
            Floors.Add(new Floor { Level = level, Root = root });
        }

        public Transform GetRoot(int level)
        {
            for (int i = 0; i < Floors.Count; i++)
                if (Floors[i].Level == level) return Floors[i].Root;
            return null;
        }

        public float OffsetOf(int level)
        {
            return _explode * HubTwin.Core.HubLayout.FloorExplodeOffset(level);
        }

        public bool IsVisible(int level)
        {
            if (level < 0 || level >= LevelVisible.Length) return true;
            // 收拢到 0 附近时地下三层强制隐藏（只影响显示，不改用户的手动开关标记）
            if (level >= 2 && _explode <= 0.03f) return false;
            // 展开状态完全服从手动开关：首次展开由 Update 默认打开一次，之后不再自动覆盖
            return LevelVisible[level];
        }

        public void SetExplode(float value)
        {
            TargetExplode = Mathf.Clamp01(value);
        }

        public void ToggleLevel(int level, bool visible)
        {
            if (level >= 0 && level < LevelVisible.Length) LevelVisible[level] = visible;
        }

        public void ToggleShell(bool visible)
        {
            ShellVisible = visible;
        }

        private void Update()
        {
            _explode = Mathf.Lerp(_explode, TargetExplode, 1f - Mathf.Exp(-4f * Time.deltaTime));
            if (Mathf.Abs(_explode - TargetExplode) < 0.001f) _explode = TargetExplode;

            // 首次进入展开时把地下三层默认打开一次，否则五层展开会少三层。
            // 只自动开这一次，此后用户的关闭/打开一律不再被覆盖。
            if (!_undergroundAutoOpened && _explode > 0.03f)
            {
                _undergroundAutoOpened = true;
                for (int i = 2; i < LevelVisible.Length; i++) LevelVisible[i] = true;
            }

            for (int i = 0; i < Floors.Count; i++)
            {
                var f = Floors[i];
                if (f.Root == null) continue;
                f.Root.localPosition = new Vector3(0f, OffsetOf(f.Level), 0f);
                bool visible = IsVisible(f.Level);
                if (f.Root.gameObject.activeSelf != visible) f.Root.gameObject.SetActive(visible);
            }
            if (Shell != null)
            {
                bool shellVisible = ShellVisible && _explode < 0.03f;
                if (Shell.gameObject.activeSelf != shellVisible) Shell.gameObject.SetActive(shellVisible);
            }
        }
    }
}
