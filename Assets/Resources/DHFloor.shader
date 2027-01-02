// Flat ground. The paint stretches over the object, and the asphalt, concrete or grass tiles over the world, so neighbouring slabs line up.
Shader "DH/Floor"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Paint", 2D) = "white" {}
        _Ground ("Ground", 2D) = "gray" {}
        _Bump ("Ground normal", 2D) = "gray" {}
        _Tile ("Metres per repeat", Float) = 2.5
        _Gain ("Ground brightness", Float) = 1
        _BumpScale ("Normal strength", Range(0,2)) = 1
        _Smooth ("Smoothness", Range(0,1)) = 0.1
        _Joint ("Metres between joints, 0 for none", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _Ground, _Bump;
        fixed4 _Color;
        half _Gain, _BumpScale, _Smooth;
        float _Tile, _Joint;
        struct Input { float2 uv_MainTex; float3 worldPos; };
        void surf (Input i, inout SurfaceOutputStandard o)
        {
            float2 w = i.worldPos.xz / _Tile;
            fixed3 g = tex2D(_Ground, w).rgb;
            // The same texture much bigger breaks up the repeat.
            half big = dot(tex2D(_Ground, w * 0.137 + 0.37).rgb, 0.333) / max(0.02, dot(tex2Dlod(_Ground, float4(0.5, 0.5, 0, 9)).rgb, 0.333));
            o.Albedo = tex2D(_MainTex, i.uv_MainTex).rgb * _Color.rgb * g * _Gain * lerp(1, big, 0.45);
            if (_Joint > 0)
            {
                float2 e = abs(frac(i.worldPos.xz / _Joint + 0.5) - 0.5) * _Joint;
                float2 f = fwidth(i.worldPos.xz) + 0.006;
                half2 l = 1 - smoothstep(0.008, 0.008 + f, e);
                o.Albedo *= 1 - 0.5 * max(l.x, l.y);
            }
            half3 n = tex2D(_Bump, w).rgb * 2 - 1;
            o.Normal = normalize(half3(n.xy * _BumpScale, 1));
            o.Smoothness = _Smooth;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
