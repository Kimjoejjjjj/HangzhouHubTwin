using HubTwin.Core;
using HubTwin.View;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HubTwin.UI
{
    /// <summary>
    /// 纯代码 uGUI 构建工具。界面不使用预制体，全部运行时生成，便于版本管理与二次开发。
    /// 中文直接使用系统字体（微软雅黑/黑体），无需制作字体图集。
    /// </summary>
    public static class UiKit
    {
        public static Font MainFont { get { return MeshFactory.Font; } }

        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        /// <summary>以固定尺寸放置在某个锚点上。</summary>
        public static RectTransform Place(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = Rect(parent, name, anchor, anchor, Vector2.zero, Vector2.zero);
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Panel(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var rt = Place(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = true;
            return img;
        }

        public static void AddBorder(Image panel, Color color, float thickness = 1.5f)
        {
            var parent = panel.rectTransform;
            var size = parent.sizeDelta;
            MakeBar(parent, "Top", new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(size.x, thickness), color);
            MakeBar(parent, "Bottom", new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(size.x, thickness), color);
            MakeBar(parent, "Left", new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(thickness, size.y), color);
            MakeBar(parent, "Right", new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(thickness, size.y), color);
        }

        private static Image MakeBar(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var img = Panel(parent, name, anchor, pos, size, color);
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(RectTransform parent, string name, string content, int fontSize, Color color,
            Vector2 anchor, Vector2 pos, Vector2 size, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Place(parent, name, anchor, pos, size);
            var txt = rt.gameObject.AddComponent<Text>();
            txt.font = MainFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.supportRichText = true;
            return txt;
        }

        public static Button Button(RectTransform parent, string name, string caption, Vector2 anchor, Vector2 pos,
            Vector2 size, UnityAction onClick, int fontSize = 16)
        {
            var rt = Place(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.09f, 0.2f, 0.3f, 0.95f);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.35f, 1.45f);
            colors.pressedColor = new Color(0.7f, 1.1f, 1.3f);
            colors.selectedColor = Color.white;
            btn.colors = colors;
            Label(rt, "Caption", caption, fontSize, Palette.TextMain, new Vector2(0.5f, 0.5f), Vector2.zero,
                size, TextAnchor.MiddleCenter);
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        public static void SetButtonActive(Button btn, bool active)
        {
            var img = btn.GetComponent<Image>();
            img.color = active ? new Color(0.1f, 0.45f, 0.6f, 0.98f) : new Color(0.09f, 0.2f, 0.3f, 0.95f);
        }

        public static Toggle Toggle(RectTransform parent, string name, string caption, bool isOn,
            Vector2 anchor, Vector2 pos, Vector2 size, UnityAction<bool> onChange)
        {
            var rt = Place(parent, name, anchor, pos, size);
            var toggle = rt.gameObject.AddComponent<Toggle>();

            var bg = Panel(rt, "Background", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(18f, 18f),
                new Color(0.08f, 0.16f, 0.24f, 1f));
            bg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var check = Panel(bg.rectTransform, "Checkmark", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f),
                Palette.Cyan);
            check.raycastTarget = false;

            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            toggle.targetGraphic = hit;
            toggle.graphic = check;
            toggle.isOn = isOn;
            Label(rt, "Caption", caption, 15, Palette.TextMain, new Vector2(0f, 0.5f), new Vector2(26f, 0f),
                new Vector2(size.x - 26f, size.y));
            if (onChange != null) toggle.onValueChanged.AddListener(onChange);
            return toggle;
        }

        public static Slider Slider(RectTransform parent, string name, float min, float max, float value,
            Vector2 anchor, Vector2 pos, Vector2 size, UnityAction<float> onChange)
        {
            var rt = Place(parent, name, anchor, pos, size);
            var slider = rt.gameObject.AddComponent<Slider>();

            var bg = Panel(rt, "Background", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x, 5f),
                new Color(0.1f, 0.22f, 0.32f, 1f));
            bg.raycastTarget = false;

            var fillArea = Rect(rt, "Fill Area", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0f, -2.5f), new Vector2(0f, 2.5f));
            var fillRt = Rect(fillArea, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var fill = fillRt.gameObject.AddComponent<Image>();
            fill.color = new Color(0.15f, 0.6f, 0.8f, 1f);
            fill.raycastTarget = false;

            var handleArea = Rect(rt, "Handle Slide Area", Vector2.zero, Vector2.one,
                new Vector2(6f, 0f), new Vector2(-6f, 0f));
            var handle = Panel(handleArea, "Handle", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 20f),
                Palette.Cyan);

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;
            if (onChange != null) slider.onValueChanged.AddListener(onChange);
            return slider;
        }
    }
}
