// Elden Ring's effects in Unity's built-in renderer. The sums are those of the game's own effect shaders, written anew:
// colours are taken in steps of a square, layers and blending go by the effect file's switches. FxDraw.cs feeds it.
Shader "Eldenheim/Fx"
{
    Properties
    {
        _Tex1 ("Picture, or first layer", 2D) = "white" {}
        _Tex2 ("Second layer", 2D) = "white" {}
        _Tex3 ("Third layer", 2D) = "white" {}
        _Normal ("Normals", 2D) = "bump" {}
        _MainTex ("What a halo spreads from", 2D) = "black" {}
        _FxPlain ("The colour of one whose picture is plain", Vector) = (1, 1, 1, 1)
        // (A copy of a material, as every model's is, has only what is named here. The looks of models were settled by eye without the rest of For's switches.)
        _Adds ("Light that only adds", Int) = 0
        _Src ("Source blend", Int) = 5
        _Dst ("Destination blend", Int) = 10
        _Op ("Blend operation", Int) = 0
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #pragma target 4.0

    #define SPRITE 1
    #define LAYERS 2
    #define PLAIN 3
    #define DISTORTION 6
    #define BLUR 7
    #define MOST 0.7  // brighter than this nothing gets: Valheim's exposure would burn it white (by eye)
    #define COVERS 1  // how much of what is behind it the brightest light hides (by eye)
    #define HOT 5  // how many times brighter lightning is (by eye, in Valheim's day)
    #define GLOW 7  // how bright the models' glow is, by eye for Valheim's day (the game's own sum isn't known)

    sampler2D _Tex1, _Tex2, _Tex3, _Normal, _FxScreen;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    int _Src, _Kind, _ColorMode, _LayerMode, _Layer2, _Layer3, _Premultiply, _Lit, _Bump, _Brighten, _Glows, _Adds;
    // The world's light: FxDraw's, as a command buffer has none.
    float3 _FxSun, _FxSunWay, _FxSky, _FxGround;
    float4 _FxLightAt[8], _FxLightColor[8];
    float _FxBloom;  // how much glow there is about what is bright
    float4 _FxHalo;  // the glow round it: colour, strength (below 0: none, and it hides that of others)
    static float3 Hot = 0;  // lightning's own colour, for the glow round it: its middle is white

    struct Corner
    {
        float3 at : POSITION;
        float3 normal : NORMAL;
        float4 tangent : TANGENT;
        float4 color : TEXCOORD0;
        float4 uv12 : TEXCOORD1;
        float4 uv3 : TEXCOORD2;     // third layer, step to the next frame
        float4 color1 : TEXCOORD3;  // the layers' colours; a distortion's or blur's strength and edge, its place
        float4 color2 : TEXCOORD4;
        float4 color3 : TEXCOORD5;
        float4 much : TEXCOORD6;    // light, opacity, texture alpha to take off, opacity below which nothing is drawn
        float4 soft : TEXCOORD7;    // metres nearer than it is, metres to fade over (0: none), how much of the next frame, how dark it may be (2: lightning, white-hot)
    };

    struct Point
    {
        float4 pos : SV_POSITION;
        float4 color : TEXCOORD0;
        float4 uv12 : TEXCOORD1;
        float4 uv3 : TEXCOORD2;
        nointerpolation float4 color1 : TEXCOORD3;
        nointerpolation float4 color2 : TEXCOORD4;
        nointerpolation float4 color3 : TEXCOORD5;
        nointerpolation float4 much : TEXCOORD6;
        float4 soft : TEXCOORD7;    // depth it counts as, fade, frame, how dark it may be
        float3 normal : TEXCOORD8;
        float3 tangent : TEXCOORD9;
        float3 world : TEXCOORD10;
    };

    Point Place(Corner v, float3 at)
    {
        Point o;
        o.world = at;
        float3 eye = mul(UNITY_MATRIX_V, float4(at, 1)).xyz;
        o.pos = mul(UNITY_MATRIX_P, float4(eye, 1));
        // It is hidden by what is before this depth, not before its own.
        float front = max(-eye.z - v.soft.x, _ProjectionParams.y * 1.02);
        float4 moved = mul(UNITY_MATRIX_P, float4(eye.xy, -front, 1));
        o.pos.z = moved.z / moved.w * o.pos.w;
        o.color = float4(v.color.rgb, saturate(v.color.a));
        o.uv12 = v.uv12;
        o.uv3 = v.uv3;
        o.color1 = v.color1;
        o.color2 = v.color2;
        o.color3 = v.color3;
        o.much = v.much;
        o.soft = float4(front, v.soft.yzw);
        o.normal = v.normal;
        o.tangent = v.tangent.xyz;
        return o;
    }

    float3 Overlay(float3 a, float3 b)
    {
        return b < 0.5 ? 2 * a * b : 1 - 2 * (1 - a) * (1 - b);
    }

    float Bright(float3 c)
    {
        return saturate((c.r + c.g + c.b) / 3);
    }

    // One layer onto what is below it: 0 multiplies, 1 adds, 2 overlays, each by the layer's opacity.
    float3 Onto(float3 below, float3 layer, float a, int how)
    {
        return how == 0 ? below * lerp(1, layer, a) : how == 1 ? below + layer * a : how == 2 ? lerp(below, Overlay(layer, below), a) : below;
    }

    // Texture and colour: multiplied (or overlaid) in roots, the colour's strength apart.
    float3 Tint(float3 t, float a, float3 color)
    {
        float strength = length(color);
        float3 hue = strength > 1e-5 ? color / strength : 0;
        float3 c = _ColorMode == 2 ? Overlay(hue, t * a) : t * hue;
        return c * c * strength;
    }

    float Depth(float2 screen)
    {
        return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(screen, 0, 0)));
    }

    // (some models have no tangents, and the bloom would make a black box of one pixel that is no number)
    float3 Unit(float3 v)
    {
        return v / max(length(v), 1e-5);
    }

    float Most(float3 c)
    {
        return max(c.r, max(c.g, c.b));
    }

    // Dimmed the more the brighter it is: half with its hue kept, half each colour by itself, as film does it (fire goes yellow, not pink).
    float3 Tame(float3 c)
    {
        return lerp(c / (1 + Most(c) / MOST), c / (1 + c / MOST), 0.3);
    }

    float4 Finish(float3 rgb, float a, float4 much, float dark)
    {
        a = a <= much.w ? 0 : a;
        rgb = max(rgb, 0) * (_Brighten && a > 1 ? a : 1);  // (what is more than opaque goes into the light)
        if (_Kind == DISTORTION || _Kind == BLUR)
        {
            return float4(rgb, saturate(a));
        }
        if (dark > 1.5)
        {
            // What is brighter than can be shown goes white, as the game's lightning does in the middle.
            // (Red by way of orange: straight to white it was pink.)
            dark = 0;
            if (_Adds)
            {
                rgb *= HOT;
                Hot = Tame(rgb) * saturate(a);
                rgb += 0.45 * max(Most(rgb) - 1.4, 0) * lerp(1, float3(1, 0.75, 0.4), saturate((rgb.r - rgb.b) / max(Most(rgb), 1e-3)));
            }
        }
        rgb = Tame(rgb);
        if (_Adds)
        {
            // Light only added to Valheim's day is lost in it: gold went white, or nothing. So the brighter it is, the more it also covers what is behind.
            rgb *= saturate(a);
            return float4(rgb, COVERS * saturate(Most(rgb) / MOST));
        }
        // (Putrescence, Caster.PutridDark: a dark purple.)
        rgb += dark > 0.8 && dark < 0.95 ? float3(0.024, 0.007, 0.036) : 0;
        // The black flame (Caster.BlackDark): so many times more than opaque, its pictures' soft edges were cut out hard, black confetti by day. Seen through, as fire is.
        a = dark > 0.95 && dark < 0.995 ? 1.05 * a / (a + 1.5) : a;
        // What glows is laid over a dim world in the game: by Valheim's day its dark parts would be black spots, so those let through what is behind (unless it is to be dark).
        a *= _Glows ? lerp(max(dark, 0.1), 1, smoothstep(0, 0.25, Most(rgb))) : 1;
        return float4(rgb, saturate(a));
    }

    // The effects' own lights, falling off as Unity's do.
    float3 Lights(float3 at, float3 normal)
    {
        float3 sum = 0;
        for (int k = 0; k < 8; k++)
        {
            float3 to = _FxLightAt[k].xyz - at;
            float far = dot(to, to) / (_FxLightAt[k].w * _FxLightAt[k].w);
            // Half round the corner: these are often inside what they light.
            sum += _FxLightColor[k].rgb * (0.5 + 0.5 * dot(normal, to) / max(length(to), 1e-4)) * saturate((1 - far) * 5) / (1 + 25 * far);
        }
        return sum;
    }

    float3 Light(float3 normal, float through)
    {
        return _FxSun * lerp(saturate(dot(normal, _FxSunWay)), 0.25, through) + lerp(_FxGround, _FxSky, normal.y * 0.5 + 0.5);
    }

    float4 Sum(Point i, float2 screen)
    {
        float soft = i.soft.y > 0 ? saturate((Depth(screen) - i.soft.x) / i.soft.y) : 1;
        if (_Kind == PLAIN)
        {
            return Finish(i.color.rgb * i.much.x, i.color.a * i.much.y, i.much, i.soft.w);
        }
        if (_Kind == DISTORTION)
        {
            // A push along the normals, none at the edge.
            float2 off = abs(i.uv12.xy - 0.5) * 2;
            float2 n = tex2D(_Normal, i.uv12.zw).xy * 2 - 1;
            float2 to = screen + max(0, 1 - length(off) / max(i.color1.y, 1e-3)) * 0.01 * n * i.color1.x;
            float3 behind = tex2Dlod(_FxScreen, float4(Depth(to) > i.soft.x ? to : screen, 0, 0)).rgb;
            float4 mask = tex2D(_Tex1, i.uv12.xy);
            float3 c = i.color.rgb * mask.rgb;
            return Finish(behind * c * c * i.much.x, mask.a * i.color.a * i.much.y * soft, i.much, 1);
        }
        if (_Kind == BLUR)
        {
            float a = tex2D(_Tex1, i.uv12.xy).a * i.color.a * soft;
            float4 middle = mul(UNITY_MATRIX_VP, float4(i.color2.xyz, 1));
            float2 step = (float2(0.5, 0.5) + float2(0.5, -0.5) * middle.xy / middle.w - screen) * i.color1.x;
            float3 sum = 0;
            for (int k = 0; k < 16; k++)
            {
                float2 seed = screen + k * step / 16;
                float along = frac(sin(dot(seed, float2(12.9898, 78.233))) * 43758.5453);
                float3 c = tex2Dlod(_FxScreen, float4(screen + along * step, 0, 0)).rgb;
                sum += c * c;
            }
            return Finish(sqrt(sum / 16) * i.color.rgb * i.much.x, a * i.much.y, i.much, 1);
        }
        float4 t = tex2D(_Tex1, i.uv12.xy);
        if (i.soft.z > 0)
        {
            t = lerp(t, tex2D(_Tex1, i.uv12.xy + i.uv3.zw), i.soft.z);
        }
        t.a = saturate(t.a - i.much.z);
        if (_Kind == LAYERS)
        {
            float4 t2 = tex2D(_Tex2, i.uv12.zw), t3 = tex2D(_Tex3, i.uv3.xy);
            t2.a = saturate(t2.a - i.much.z);
            t3.a = saturate(t3.a - i.much.z);
            t *= i.color1;
            t2 *= i.color2;
            t3 *= i.color3;
            if (_Premultiply)
            {
                t.rgb *= t.a;
                t2.rgb *= t2.a;
                t3.rgb *= t3.a;
            }
            // By the mode a layer is a mask (its brightness works on the opacity) or a colour.
            if (_LayerMode == 1 || _LayerMode == 2)
            {
                t.a = Onto(t.a, Bright(t2.rgb), t2.a, _Layer2).x;
            }
            else
            {
                t.rgb = Onto(t.rgb, t2.rgb, t2.a, _Layer2);
            }
            if (_LayerMode == 1)
            {
                t.a = Onto(t.a, Bright(t3.rgb), t3.a, _Layer3).x;
            }
            else
            {
                t.rgb = Onto(t.rgb, t3.rgb, t3.a, _Layer3);
            }
        }
        else if (_Premultiply)
        {
            t.rgb *= t.a;
        }
        float3 rgb = Tint(t.rgb, t.a, i.color.rgb) * i.much.x;
        if (_Lit)
        {
            float3 normal = Unit(i.normal);
            if (_Bump)
            {
                float3 x = Unit(i.tangent), n;
                n.xy = tex2D(_Normal, i.uv12.xy).xy * 2 - 1;
                n.z = sqrt(saturate(1 - dot(n.xy, n.xy)));
                normal = Unit(x * n.x + cross(normal, x) * n.y + normal * n.z);
            }
            rgb = saturate(rgb) * (_Bump ? Light(normal, 1) : _FxSun + (_FxSky + _FxGround) * 0.5);
        }
        return Finish(rgb, t.a * i.color.a * i.much.y * soft, i.much, i.soft.w);
    }

    struct Both
    {
        float4 color : SV_Target0;
        float4 halo : SV_Target1;
    };

    Both Halo(float4 c)
    {
        Both o;
        o.color = c;
        // The game's own halo where the effect has one, and a glow about all that is bright, as its bloom makes.
        float3 glow = (c.rgb + (Most(Hot) > 0 ? 2 * Hot - c.rgb : 0)) * (_Lit || _Kind == DISTORTION || _Kind == BLUR ? 0 : _FxBloom * smoothstep(0.15, 0.7, Most(c.rgb))) + c.rgb * _FxHalo.rgb * max(_FxHalo.w, 0);
        o.halo = _Src == 2 ? 1 : float4(glow, c.a);  // (2: it multiplies)
        return o;
    }

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    float _FxHaloMuch;

    float4 Around(float2 uv, float x, float y)
    {
        return tex2D(_MainTex, uv + float2(x, y) * _MainTex_TexelSize.xy);
    }

    // A model's bones: how each has turned (as a quaternion), how far it has moved. The corners' two more sets say which four hold them, and how much each.
    float4 _FxBones[768];  // three rows a bone
    float _FxBent;

    void Bend(inout appdata_full v)
    {
        if (_FxBent > 0.5)
        {
            float3 at = 0, normal = 0, tangent = 0;
            for (int k = 0; k < 4; k++)
            {
                int bone = 3 * (int)(v.texcoord1[k] + 0.5);
                float3x4 to = float3x4(_FxBones[bone], _FxBones[bone + 1], _FxBones[bone + 2]);
                at += mul(to, float4(v.vertex.xyz, 1)) * v.texcoord2[k];
                normal += mul((float3x3)to, v.normal) * v.texcoord2[k];
                tangent += mul((float3x3)to, v.tangent.xyz) * v.texcoord2[k];
            }
            v.vertex.xyz = at;
            v.normal = normalize(normal + 1e-6);
            v.tangent.xyz = normalize(tangent + 1e-6);
        }
    }

    // Solid models: lit as Valheim's own.
    float4 _FxColor, _FxUv, _FxNext, _FxMuch, _FxGlow;
    float _FxCut, _FxInside, _FxFall;

    Point StoneVert(appdata_full v)
    {
        Bend(v);
        Corner c = (Corner)0;
        c.color = float4(_FxColor.rgb, _FxColor.a * _FxMuch.y);
        c.much = _FxMuch;
        c.uv12 = v.texcoord.xyxy;
        c.normal = UnityObjectToWorldNormal(v.normal);
        c.tangent = float4(Unit(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz)), 1);
        return Place(c, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz);
    }

    Both Stone(Point i)
    {
        float3 z = Unit(i.normal), x = Unit(i.tangent), n = tex2D(_Normal, i.uv12.xy).xyz;
        float smooth = _Bump ? n.z * n.z : 0;  // (its blue says how smooth it is)
        n.xy = n.xy * 2 - 1;
        n.z = sqrt(saturate(1 - dot(n.xy, n.xy)));
        float3 normal = Unit(x * n.x + cross(z, x) * n.y + z * n.z);
        float4 t = tex2D(_Tex1, i.uv12.xy);
        clip(t.a - _FxCut);
        float3 c = i.color.rgb * lerp(t.rgb, 1, 0.2) * t.rgb, glow = tex2D(_Tex2, i.uv12.xy).rgb * _FxGlow.rgb * _FxGlow.a;
        Both o;
        float3 look = normalize(i.world - _WorldSpaceCameraPos), away = reflect(look, normal);
        float edge = 1 - saturate(abs(dot(look, normal)));
        glow = Tame((glow + _FxInside * _FxGlow.rgb * _FxGlow.a * (_FxFall > 0 ? pow(edge, _FxFall) : 0.1 + 0.6 * edge * edge)) * i.color.rgb * GLOW * i.much.x);  // (light held inside: most seen at the edges)
        // (Both colour and picture unsquared or nearly: made for a dim world, dark stone was a black hole by Valheim's day.)
        o.color = float4(c * (Light(normal, 0) + Lights(i.world, normal)) + glow, 1);
        // What it mirrors: most at the edges.
        float shine = smooth * (0.04 + 0.96 * pow(edge, 5));
        o.color.rgb += shine * (lerp(_FxGround, _FxSky, away.y * 0.5 + 0.5) + _FxSun * 8 * pow(saturate(dot(away, _FxSunWay)), 40) + Lights(i.world, away) * 2);
        o.halo = float4(glow * (_FxHalo.rgb * max(_FxHalo.w, 0) + _FxBloom * smoothstep(0.15, 0.7, Most(glow))), 1);
        return o;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        ColorMask RGB
        Cull Off
        ZTest LEqual

        // Flat things: made in world space, many to a mesh.
        Pass
        {
            ZWrite Off
            Blend [_Src] [_Dst]
            BlendOp [_Op]

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            Point Vert(Corner v)
            {
                return Place(v, v.at);
            }

            Both Frag(Point i)
            {
                return Halo(Sum(i, i.pos.xy / _ScreenParams.xy));
            }
            ENDCG
        }

        // Models: one at a time, their numbers from the draw call.
        Pass
        {
            ZWrite Off
            Blend [_Src] [_Dst]
            BlendOp [_Op]

            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            Point Vert(appdata_full v)
            {
                Bend(v);
                Corner c = (Corner)0;
                c.color = _FxColor * v.color;
                c.uv12 = float4(_FxUv.xy + _FxUv.zw * v.texcoord.xy, 0, 0);
                c.uv3 = float4(0, 0, _FxNext.xy);
                c.much = _FxMuch;
                c.soft = float4(0, 0, _FxNext.zw);
                c.normal = UnityObjectToWorldNormal(v.normal);
                c.tangent = float4(Unit(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz)), 1);
                return Place(c, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz);
            }

            Both Frag(Point i)
            {
                return Halo(Sum(i, i.pos.xy / _ScreenParams.xy));
            }
            ENDCG
        }

        // Solid models (stones): lit, and they hide what is behind them.
        Pass
        {
            ZWrite On
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex StoneVert
            #pragma fragment Frag

            Both Frag(Point i)
            {
                clip(i.color.a - (frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(0.06711056, 0.00583715)))) + 0.002));
                return Stone(i);
            }
            ENDCG
        }

        // Halos: half the size, softened.
        Pass
        {
            ZTest Always
            ZWrite Off
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag

            float4 Frag(v2f_img i) : SV_Target
            {
                return Around(i.uv, 0, 0) / 2 + (Around(i.uv, -1, -1) + Around(i.uv, 1, -1) + Around(i.uv, -1, 1) + Around(i.uv, 1, 1)) / 8;
            }
            ENDCG
        }

        // Halos: twice the size, softened, added to what is there.
        Pass
        {
            ZTest Always
            ZWrite Off
            Blend One One

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag

            float4 Frag(v2f_img i) : SV_Target
            {
                return _FxHaloMuch * (Around(i.uv, 0, 0) / 4 + (Around(i.uv, -1, 0) + Around(i.uv, 1, 0) + Around(i.uv, 0, -1) + Around(i.uv, 0, 1)) / 8
                    + (Around(i.uv, -1, -1) + Around(i.uv, 1, -1) + Around(i.uv, -1, 1) + Around(i.uv, 1, 1)) / 16);
            }
            ENDCG
        }

        // A solid model that comes or goes: first how deep it is, so that its far side doesn't show through...
        Pass
        {
            ZWrite On
            ColorMask 0

            CGPROGRAM
            #pragma vertex StoneVert
            #pragma fragment Frag

            Both Frag(Point i)
            {
                return Stone(i);
            }
            ENDCG
        }

        // ...then what is seen of it. (In dots, as the game does it, it was a grid: Valheim has no smoothing over time to hide them.)
        Pass
        {
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex StoneVert
            #pragma fragment Frag

            Both Frag(Point i)
            {
                Both o = Stone(i);
                o.color.a = o.halo.a = i.color.a;
                return o;
            }
            ENDCG
        }
    }
}
