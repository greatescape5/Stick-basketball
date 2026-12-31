// Photo mode filters: saturation, contrast and a tint over the finished picture. Built-in render pipeline only.
Shader "Hidden/DH/Grade"
{
    Properties { _MainTex ("Picture", 2D) = "white" {} _Sat ("Saturation", Float) = 1 _Con ("Contrast", Float) = 1 _Tint ("Tint", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Sat, _Con;
            fixed4 _Tint;
            fixed4 frag (v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                c = lerp(dot(c, float3(0.3, 0.59, 0.11)).xxx, c, _Sat);
                c = (c - 0.4) * _Con + 0.4;
                return fixed4(saturate(c * _Tint.rgb), 1);
            }
            ENDCG
        }
    }
}
