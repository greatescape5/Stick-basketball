// Leaves and grass: cut out of a texture, seen from both sides, with light wrapping softly round the whole crown.
Shader "DH/Leaf"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Cut ("Cut", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Leaf alphatest:_Cut addshadow noforwardadd
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; };
        half4 LightingLeaf (SurfaceOutput s, half3 lightDir, half atten)
        {
            half d = saturate(dot(s.Normal, lightDir) * 0.6 + 0.4);
            return half4(s.Albedo * _LightColor0.rgb * d * d * lerp(0.35, 1, atten), s.Alpha);
        }
        void surf (Input i, inout SurfaceOutput o)
        {
            fixed4 t = tex2D(_MainTex, i.uv_MainTex);
            o.Albedo = t.rgb * _Color.rgb * i.color.rgb;
            o.Alpha = t.a;
        }
        ENDCG
    }
    FallBack "Transparent/Cutout/VertexLit"
}
