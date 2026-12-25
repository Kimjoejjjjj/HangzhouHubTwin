Shader "HubTwin/UnlitColor"
{
    Properties { _Color("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            ZWrite On
            Cull Off
            Lighting Off
            Color [_Color]
        }
    }
}
