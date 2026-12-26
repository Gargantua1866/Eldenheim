// A player under Unseen Form: their own pictures, see-through but for the outline; or on the way to it, or to nothing (Miriam's Vanishing). (Valheim's own player and gear shaders are never see-through.)
Shader "Eldenheim/Unseen"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _SkinColor ("Skin or hair", Color) = (1, 1, 1, 1)
        _ChestTex ("Shirt", 2D) = "black" {}
        _LegsTex ("Trousers", 2D) = "black" {}
        _Seen ("1 as they are, 0 see-through, -1 gone", Range(-1, 1)) = 0
        // (Not drawn: kept for Valheim, which changes them as clothes are.)
        _ChestBumpMap ("", 2D) = "bump" {}
        _ChestMetal ("", 2D) = "black" {}
        _LegsBumpMap ("", 2D) = "bump" {}
        _LegsMetal ("", 2D) = "black" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #pragma vertex Vertex
    #pragma target 3.0

    sampler2D _MainTex, _ChestTex, _LegsTex;
    float4 _MainTex_ST, _Color, _SkinColor;
    float _Seen;

    struct Point
    {
        float4 pos : SV_POSITION;
        float2 uv : TEXCOORD0;
        float3 normal : TEXCOORD1;
        float3 world : TEXCOORD2;
    };

    Point Vertex(appdata_base v)
    {
        Point o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
        o.normal = UnityObjectToWorldNormal(v.normal);
        o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
        return o;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off

        Pass  // what is nearest, so nothing shows through itself
        {
            ColorMask 0
            CGPROGRAM
            #pragma fragment Near
            float4 Near(Point p) : SV_Target
            {
                clip(tex2D(_MainTex, p.uv).a - 0.3);
                clip(_Seen + 0.99);
                return 0;
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma fragment Seen
            float4 Seen(Point p) : SV_Target
            {
                float4 c = tex2D(_MainTex, p.uv) * _Color;
                c.rgb *= _SkinColor.rgb;
                float4 legs = tex2D(_LegsTex, p.uv), chest = tex2D(_ChestTex, p.uv);
                c.rgb = lerp(lerp(c.rgb, legs.rgb, legs.a), chest.rgb, chest.a);
                float3 n = normalize(p.normal), eye = normalize(_WorldSpaceCameraPos - p.world);
                n = dot(n, eye) < 0 ? -n : n;
                float3 light = max(0, ShadeSH9(float4(n, 1))) + _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz));
                float edge = pow(1 - saturate(dot(n, eye)), 2.5);
                float through = saturate(1 - _Seen), alpha = lerp(0.16, 0.6, edge);
                return float4(c.rgb * light + through * edge * 0.15 * (light + 0.05), _Seen > 0 ? lerp(alpha, 1, _Seen) : alpha * (1 + _Seen));
            }
            ENDCG
        }
    }
}
