// What Elden Ring's enchantment makes of a shield's own look (its PhantomParam): drawn over it, its colour times one, and light added, most at the edges.
Shader "Eldenheim/Sheen"
{
    Properties
    {
        _Tint ("Its colour times this", Vector) = (1, 1, 1, 1)
        _Front ("Light on all of it", Vector) = (0, 0, 0, 0)
        _Edge ("Light at its edges (w: how narrow)", Vector) = (0, 0, 0, 1)
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #pragma vertex Vertex
    #pragma target 3.0

    float4 _Tint, _Front, _Edge;

    struct Point
    {
        float4 pos : SV_POSITION;
        float3 normal : TEXCOORD0;
        float3 world : TEXCOORD1;
    };

    Point Vertex(appdata_base v)
    {
        Point o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.normal = UnityObjectToWorldNormal(v.normal);
        o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
        return o;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        ZWrite Off
        Offset -1, -1

        Pass
        {
            Blend DstColor Zero
            CGPROGRAM
            #pragma fragment Times
            float4 Times(Point p) : SV_Target
            {
                return float4(_Tint.rgb, 1);
            }
            ENDCG
        }

        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma fragment Light
            float4 Light(Point p) : SV_Target
            {
                float edge = 1 - abs(dot(normalize(p.normal), normalize(_WorldSpaceCameraPos - p.world)));
                return float4(_Front.rgb + _Edge.rgb * pow(edge, _Edge.w), 0);
            }
            ENDCG
        }
    }
}
