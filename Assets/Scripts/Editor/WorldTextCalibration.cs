using HubTwin.View;
using UnityEditor;
using UnityEngine;

namespace HubTwin.EditorTools
{
    /// <summary>
    /// 实测 TextMesh 在 characterSize=1、fontSize=64 时的真实字高，
    /// 用于 WorldText.HeightPerUnit 的米制换算。批处理模式也可调用。
    /// </summary>
    public static class WorldTextCalibration
    {
        [MenuItem("HubTwin/9. 标定世界文字字高")]
        public static void Measure()
        {
            var go = new GameObject("~TextCalibrationProbe");
            try
            {
                var tm = go.AddComponent<TextMesh>();
                tm.font = MeshFactory.Font;
                tm.fontSize = 64;
                tm.characterSize = 1f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.text = "杭州东站Ag";
                tm.font.RequestCharactersInTexture(tm.text, 64, FontStyle.Normal);

                var renderer = go.GetComponent<MeshRenderer>();
                float h = renderer.bounds.size.y;
                Debug.Log($"[WorldText标定] characterSize=1 时整行包围盒高度 = {h:F4} 米；" +
                          $"WorldText.HeightPerUnit 当前 = {WorldText.HeightPerUnit:F4}。" +
                          "若两者不同，请把常量改为实测值后重建场景。");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
