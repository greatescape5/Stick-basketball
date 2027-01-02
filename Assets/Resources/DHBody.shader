// Players. The base colour is near-white skin and a grey training kit, and the two masks say what to tint:
// _Mask red is the kit and green the eyebrows, _Looks red is the shorts, green a buzz cut and blue how open the surface is. Built-in render pipeline only.
Shader "DH/Body"
{
    Properties
    {
        _MainTex ("Base colour", 2D) = "white" {}
        _Mask ("Tint mask", 2D) = "black" {}
        _Looks ("Shorts, hair and folds mask", 2D) = "white" {}
        _Cover ("Hidden under clothes", 2D) = "black" {}
        _Face ("Face, as half the skin tone", 2D) = "gray" {}
        _Edge ("Where the face shows", 2D) = "black" {}
        _Bare ("Show skin in place of the kit's top", Range(0,1)) = 0
        _Skin ("Skin", Color) = (0.6,0.4,0.3,1)
        _Top ("Top", Color) = (1,1,1,1)
        _Shorts ("Shorts", Color) = (0.1,0.1,0.1,1)
        _Hair ("Hair", Color) = (0.05,0.04,0.035,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.0
        sampler2D _MainTex, _Mask, _Looks, _Cover, _Face, _Edge;
        half _Bare;
        fixed4 _Skin, _Top, _Shorts, _Hair;
        struct Input { float2 uv_MainTex; float3 worldPos; float3 worldNormal; };
        // Tight spots like eyelids and lips can have triangles squeezed to nothing, whose normals would shine as bright specks.
        void vert (inout appdata_full v)
        {
            float n = dot(v.normal, v.normal);
            v.normal = n > 1e-6 && n < 1e6 ? v.normal / sqrt(n) : float3(0, 1, 0);
        }
        void surf (Input i, inout SurfaceOutputStandard o)
        {
            // What is safely under clothes is left out, so it cannot poke through them.
            clip(0.5 - tex2D(_Cover, i.uv_MainTex).r);
            half3 b = tex2D(_MainTex, i.uv_MainTex).rgb, m = tex2D(_Mask, i.uv_MainTex).rgb, l = tex2D(_Looks, i.uv_MainTex).rgb;
            // The face has its own map, over the head's part of the body's. These four numbers are also in Tools/Faces/build_faces.py.
            float2 at = (i.uv_MainTex - float2(0.640, 0.005)) / float2(0.356, 0.820);
            float2 inside = step(0, at) * step(at, 1);
            half face = tex2D(_Edge, at).r * inside.x * inside.y;
            b = lerp(b, tex2D(_Face, at).rgb * 2, face);
            m.g *= 1 - face;
            // Plain skin covers all of the painted top, its seams and soft edges too. 0.847 is the skin's base colour.
            half bare = saturate(m.r * 4) * (1 - l.r) * _Bare;
            b = lerp(b, 0.847, bare);
            m.r = max(0, m.r - bare);
            half hair = max(m.g, l.g * 0.92) * (1 - m.r);
            fixed3 kit = lerp(_Top.rgb, _Shorts.rgb, l.r) * 2.0;
            o.Albedo = b * lerp(lerp(_Skin.rgb * 1.15, _Hair.rgb, hair), kit, m.r) * lerp(0.3, 1, l.b);
            // Light leaks into nostrils and the corners of eyes and lips, because shadows are too coarse to reach them.
            o.Occlusion = l.b;
            // Where the surface turns sharply within a pixel, such as nostrils and eyelids, a shine would sparkle, so it is softened.
            float3 wn = i.worldNormal;
            half sharp = saturate((dot(fwidth(wn), 1) - 0.15) * 2);
            o.Smoothness = lerp(lerp(0.36, 0.16, hair), 0.08, m.r) * (1 - sharp) * l.b;
            // A little light through the edges keeps skin from looking like clay.
            half rim = 1 - saturate(dot(normalize(_WorldSpaceCameraPos - i.worldPos), wn));
            o.Emission = _Skin.rgb * half3(1, 0.62, 0.5) * rim * rim * rim * 0.1 * (1 - m.r) * (1 - hair) * l.b;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
