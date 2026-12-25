// The viewer's copy of Valheim's last steps, with the numbers of its "ingame" post-processing profile: bloom (threshold
// 0.7, knee 0.7, intensity 0.3, radius 5), exposure +1, temperature -8, contrast 1.2, the ACES film curve.
// shortcut: no lens dirt, which adds some more glow in spots; add it if bright effects look too clean here.
Shader "Eldenheim/FxViewPost"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} _Bloom ("Bloom", 2D) = "black" {} }

    CGINCLUDE
    #include "UnityCG.cginc"
    #pragma target 4.0
    sampler2D _MainTex, _Bloom;
    float4 _MainTex_TexelSize, _Bloom_TexelSize;

    float3 Four(float2 uv)
    {
        float2 d = _MainTex_TexelSize.xy;
        return (tex2D(_MainTex, uv + d).rgb + tex2D(_MainTex, uv - d).rgb + tex2D(_MainTex, uv + d * float2(1, -1)).rgb + tex2D(_MainTex, uv + d * float2(-1, 1)).rgb) / 4;
    }

    float3 Tent(sampler2D from, float2 uv, float2 d)
    {
        float3 sum = 0;
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                sum += tex2D(from, uv + d * float2(x, y)).rgb * ((2 - abs(x)) * (2 - abs(y)) / 16.0);
            }
        }
        return sum;
    }

    // The film curve as Unity's post-processing has it (its fit of ACES' RRT and ODT), from ACES to screen.
    float3 Film(float3 aces)
    {
        float most = max(aces.r, max(aces.g, aces.b)), least = min(aces.r, min(aces.g, aces.b));
        float hue = degrees(atan2(sqrt(3) * (aces.g - aces.b), 2 * aces.r - aces.g - aces.b));
        float red = smoothstep(0, 1, 1 - abs(2 * hue / 135));
        aces.r += red * red * (most - least) / max(most, 0.01) * (0.03 - aces.r) * 0.18;
        static const float3x3 toAp1 = { 1.4514393, -0.2365107, -0.2149286, -0.0765538, 1.1762297, -0.0996759, 0.0083161, -0.0060324, 0.9977163 };
        static const float3 luma = float3(0.272229, 0.674082, 0.0536895);
        float3 x = max(0, mul(toAp1, aces));
        x = lerp(dot(x, luma), x, 0.96);
        x = x * (278.5085 * x + 10.7772) / (x * (293.6045 * x + 88.7122) + 80.6889);
        x *= pow(max(dot(x, luma), 1e-5), 0.9811 - 1);
        x = lerp(dot(x, luma), x, 0.93);
        static const float3x3 toScreen = { 1.70505, -0.62179, -0.08326, -0.13026, 1.14080, -0.01055, -0.02400, -0.12897, 1.15297 };
        return mul(toScreen, x);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass  // what is bright enough to bloom
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            float4 Frag(v2f_img i) : SV_Target
            {
                float3 c = Four(i.uv);
                float bright = max(c.r, max(c.g, c.b)), limit = 0.448, knee = limit * 0.7 + 1e-5;
                float soft = clamp(bright - limit + knee, 0, knee * 2);
                return float4(c * max(soft * soft * 0.25 / knee, bright - limit) / max(bright, 1e-5), 1);
            }
            ENDCG
        }

        Pass  // half the size
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            float4 Frag(v2f_img i) : SV_Target
            {
                return float4(Four(i.uv), 1);
            }
            ENDCG
        }

        Pass  // twice the size, added to what is there
        {
            Blend One One

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            float4 Frag(v2f_img i) : SV_Target
            {
                return float4(Tent(_MainTex, i.uv, _MainTex_TexelSize.xy), 1);
            }
            ENDCG
        }

        Pass  // all of it
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            float4 Frag(v2f_img i) : SV_Target
            {
                float3 c = (tex2D(_MainTex, i.uv).rgb + Tent(_Bloom, i.uv, _Bloom_TexelSize.xy) * 0.3) * 2;
                static const float3x3 toAces = { 0.4397010, 0.3829780, 0.1773350, 0.0897923, 0.8134230, 0.0967616, 0.0175440, 0.1115440, 0.8707040 };
                static const float3x3 toAp1 = { 1.4514393, -0.2365107, -0.2149286, -0.0765538, 1.1762297, -0.0996759, 0.0083161, -0.0060324, 0.9977163 };
                static const float3x3 back = { 0.6954522, 0.1406787, 0.1638691, 0.0447946, 0.8596711, 0.0955343, -0.0055259, 0.0040252, 1.0015007 };
                static const float3x3 toLms = { 0.390405, 0.549941, 0.00892632, 0.0708416, 0.963172, 0.00135775, 0.0231082, 0.128021, 0.936245 };
                static const float3x3 fromLms = { 2.85847, -1.62879, -0.0248910, -0.210182, 1.15820, 0.000324281, -0.0418120, -0.118169, 1.06867 };
                c = mul(toAces, c);
                c = 0.18 * pow(max(c, 1e-6) / 0.18, 1.2);
                c = mul(fromLms, mul(toLms, mul(toAp1, c)) * float3(0.97577, 1.00355, 1.12927));
                return float4(saturate(Film(mul(back, c))), 1);
            }
            ENDCG
        }
    }
}
