// Shared by the outside and the inside of the cloth in DHCloth.shader.
#ifndef DH_CLOTH
#define DH_CLOTH
sampler2D _MainTex;
fixed4 _Color, _Trim;
half _Smooth;
float4 _Swing0, _Swing1, _Swing2, _Swing3;
struct Input { float2 uv_MainTex; float3 worldPos; float3 worldNormal; };

void Sway (inout appdata_full v)
{
    float3 by = v.color.r * _Swing0.xyz + v.color.g * _Swing1.xyz + v.color.b * _Swing2.xyz + v.color.a * _Swing3.xyz;
    float3 at = mul(unity_ObjectToWorld, v.vertex).xyz, n = UnityObjectToWorldNormal(v.normal);
    // Cloth is free to leave the body but not to go into it, and small folds run through it while it moves.
    float into = min(dot(n, by), 0);
    float fold = sin(v.texcoord.x * 37.699 + v.texcoord.y * 15) * length(by) * 0.1;
    at += by - n * (into * 0.65) + n * fold;
    v.vertex = mul(unity_WorldToObject, float4(at, 1));
}

void Paint (Input i, inout SurfaceOutputStandard o, half light)
{
    fixed2 t = tex2D(_MainTex, i.uv_MainTex).rg;
    o.Albedo = lerp(_Color.rgb, _Trim.rgb, t.g) * (t.r * 1.1 * light);
    o.Occlusion = light;
    o.Smoothness = _Smooth;
}
#endif
