Shader "HubTwin/UnlitTransparent"
{
    Properties
    {
        _MainTex("Base (RGB) Alpha (A)", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            Lighting Off
            SetTexture[_MainTex] { combine texture * primary }
        }
    }
}
