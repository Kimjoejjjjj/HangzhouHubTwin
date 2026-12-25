Shader "HubTwin/SectionCutStandard"
{
    Properties
    {
        _Color ("Color", Color) = (0.16, 0.24, 0.34, 1)
        _SectionX ("Section X", Float) = 0
        _Metallic ("Metallic", Range(0,1)) = 0.15
        _Glossiness ("Smoothness", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        struct Input
        {
            float3 worldPos;
        };

        fixed4 _Color;
        float _SectionX;
        half _Metallic;
        half _Glossiness;

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            clip(_SectionX - IN.worldPos.x);
            o.Albedo = _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = _Color.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
