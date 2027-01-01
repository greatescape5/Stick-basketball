// Chain link fence: lit and see-through, from both sides.
Shader "DH/Wire"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Cull Off
        ZWrite Off
        CGPROGRAM
        #pragma surface surf Wire alpha:fade noforwardadd noshadow
        sampler2D _MainTex;
        fixed4 _Color;
        struct Input { float2 uv_MainTex; };
        half4 LightingWire (SurfaceOutput s, half3 lightDir, half atten) { return half4(s.Albedo * _LightColor0.rgb * 0.55, s.Alpha); }
        void surf (Input i, inout SurfaceOutput o)
        {
            fixed4 t = tex2D(_MainTex, i.uv_MainTex) * _Color;
            o.Albedo = t.rgb;
            o.Alpha = t.a;
        }
        ENDCG
    }
}
