// The viewer's stand-in for a game's last steps: glow round what is brighter than white, then the filmic curve.
Shader "Eldenheim/FxViewPost"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            #pragma target 4.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;

            float3 Over(float2 uv)
            {
                float3 c = min(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb, 20);
                return c * saturate((max(c.r, max(c.g, c.b)) - 1) * 0.5);
            }

            float4 Frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb, glow = 0;
                float all = 0;
                for (int k = 1; k < 96; k++)
                {
                    float r = k / 96.0, a = k * 2.39996, w = exp(-4 * r);
                    glow += Over(i.uv + float2(cos(a), sin(a) * 16 / 9) * r * r * 0.09) * w;
                    all += w;
                }
                c += glow / all * 0.35;
                c = c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14);
                return float4(saturate(c), 1);
            }
            ENDCG
        }
    }
}
