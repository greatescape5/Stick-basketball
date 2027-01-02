// Clothes. The texture's red is the baked folds and stitching, and its green says where the trim colour goes.
// Vertex colours say how loosely each of four areas hangs, and _Swing0 to _Swing3 say how far that area has moved, in metres in the
// world. Sim/Cloth.cs works those out. Built-in render pipeline only.
Shader "DH/Cloth"
{
    Properties
    {
        _MainTex ("Folds and trim", 2D) = "white" {}
        _Color ("Cloth", Color) = (1,1,1,1)
        _Trim ("Trim", Color) = (0.1,0.1,0.1,1)
        _Smooth ("Smoothness", Range(0,1)) = 0.12
        _Swing0 ("Swing 0", Vector) = (0,0,0,0)
        _Swing1 ("Swing 1", Vector) = (0,0,0,0)
        _Swing2 ("Swing 2", Vector) = (0,0,0,0)
        _Swing3 ("Swing 3", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Back
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.0
        #include "DHCloth.cginc"
        void vert (inout appdata_full v) { Sway(v); }
        void surf (Input i, inout SurfaceOutputStandard o)
        {
            Paint(i, o, 1);
            // A soft edge of light, as on the fuzz of real cloth.
            half rim = 1 - saturate(dot(normalize(_WorldSpaceCameraPos - i.worldPos), i.worldNormal));
            o.Emission = o.Albedo * rim * rim * rim * 0.12;
        }
        ENDCG

        // The inside, seen through the neck, the sleeves and the legs.
        Cull Front
        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0
        #include "DHCloth.cginc"
        void vert (inout appdata_full v) { Sway(v); v.normal = -v.normal; }
        void surf (Input i, inout SurfaceOutputStandard o) { Paint(i, o, 0.5); }
        ENDCG
    }
    FallBack "Diffuse"
}
