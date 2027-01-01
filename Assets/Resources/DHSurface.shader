// Everything solid on the court: a tiling texture and normal map, a tint, and soft shading baked into the vertex colours.
// Where the texture has alpha, _Glow makes it shine, for lit windows and lamps. Built-in render pipeline only.
Shader "DH/Surface"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Bump ("Normal", 2D) = "gray" {}
        _BumpScale ("Normal strength", Range(0,2)) = 0
        _Smooth ("Smoothness", Range(0,1)) = 0.1
        _Glow ("Glow", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _Bump;
        fixed4 _Color;
        half _BumpScale, _Smooth, _Glow;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; };
        void surf (Input i, inout SurfaceOutputStandard o)
        {
            fixed4 t = tex2D(_MainTex, i.uv_MainTex);
            o.Albedo = t.rgb * _Color.rgb * i.color.rgb;
            o.Occlusion = i.color.r;
            half3 n = tex2D(_Bump, i.uv_MainTex).rgb * 2 - 1;
            o.Normal = normalize(half3(n.xy * _BumpScale, 1));
            o.Smoothness = _Smooth;
            o.Emission = t.rgb * _Color.rgb * t.a * _Glow;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
