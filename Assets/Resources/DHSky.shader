// Dusk over the city: a warm band on the horizon, deep blue overhead, a few thin clouds and stars.
Shader "DH/Sky"
{
    Properties
    {
        _Top ("Overhead", Color) = (0.05,0.08,0.16,1)
        _Mid ("Middle", Color) = (0.16,0.22,0.34,1)
        _Low ("Horizon", Color) = (0.62,0.42,0.34,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            fixed4 _Top, _Mid, _Low;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz; return o; }
            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float3 c = lerp(_Low.rgb, _Mid.rgb, smoothstep(0, 0.28, h));
                c = lerp(c, _Top.rgb, smoothstep(0.2, 0.85, h));
                float2 p = d.xz / (h + 0.16) * float2(1.1, 2.4);
                float n = noise(p) * 0.5 + noise(p * 2.1 + 7) * 0.3 + noise(p * 4.3 + 3) * 0.2;
                c += (_Low.rgb * 0.5 + 0.05) * smoothstep(0.5, 0.85, n) * (1 - h) * 0.45 * smoothstep(0.02, 0.15, h);
                float2 s = d.xz / (h + 0.3) * 130;
                float star = hash(floor(s));
                c += step(0.9965, star) * smoothstep(0.3, 0.05, length(frac(s) - 0.5)) * smoothstep(0.25, 0.6, h) * 0.55;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
