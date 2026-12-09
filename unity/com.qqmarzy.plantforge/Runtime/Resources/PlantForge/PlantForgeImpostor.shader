// Plant Forge · плод-импостер: эллипсоид с долями на одной карточке, шейдер пишет настоящую глубину
Shader "PlantForge/PlantImpostor"
{
    Properties
    {
        _Tint ("Оттенок", Color) = (1, 1, 1, 1)
        _WindScale ("Сила ветра", Range(0, 3)) = 1
        _Translucency ("Просвет", Range(0, 2)) = 1
        _ShadowLift ("Свет в тени", Range(0, 1)) = 0.18
        _ShadowTint ("Цвет тени", Color) = (0.86, 0.88, 1, 1)
        _Wrap ("Мягкость света", Range(0, 1)) = 0.25
        _Rim ("Свечение контура", Range(0, 1)) = 0.25
        [Toggle] _PFClassic ("Классический свет (0.6)", Float) = 0
        [HideInInspector] _PFSel ("Подсветка: часть", Float) = -1
        [HideInInspector] _PFSelAmt ("Подсветка: сила", Range(0, 1)) = 0
        [HideInInspector] _PFMorph ("Плавный рост: доля перехода", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #define _ALPHATEST_ON 1      // растение всегда с вырезом по контуру: включает AlphaClip URP (alpha-to-coverage)
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _WindScale;
            half _Translucency;
            half _ShadowLift;
            half4 _ShadowTint;
            half _Wrap;
            half _Rim;
            float _PFClassic;
            float _PFSel;
            half _PFSelAmt;
            float _PFMorph;
        CBUFFER_END
        float4 _PFWind;
        #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeCommon.hlsl"

        struct ImpVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 color : TEXCOORD1;
            nointerpolation float4 uv : TEXCOORD2;
            nointerpolation float4 sh : TEXCOORD3;
            nointerpolation float4 sh2 : TEXCOORD4;
            nointerpolation float3 center : TEXCOORD5;
            nointerpolation float3 axis : TEXCOORD6;
            nointerpolation float3 partScale : TEXCOORD7;   // x — часть, y — масштаб, z — код поверхности
            float fog : TEXCOORD8;
        };

        // карточка вокруг центра плода, повёрнутая к точке зрения (с запасом на перспективу)
        ImpVaryings ImpVert(PFAttributes v, float3 viewPos, float3 viewDir, bool useDir)
        {
            PFApplyMorph(v);
            ImpVaryings o = (ImpVaryings)0;
            float sc = PFObjectScale();
            float3 C = TransformObjectToWorld(v.positionOS.xyz);
            float3 axisWS = normalize(TransformObjectToWorldDir(v.normalOS));
            C = PFWindOffset(C, axisWS, v.flex);
            float r = max(v.sh.x, v.sh.y) * sc;
            float3 V; float rr;
            if (useDir) { V = viewDir; rr = r * 1.03; }
            else
            {
                float3 e = viewPos - C;
                float D = max(length(e), r * 1.05);
                V = normalize(e);
                rr = r * D / sqrt(D * D - r * r) * 1.03;
            }
            float3 R = cross(float3(0, 1, 0), V);
            R = length(R) < 1e-3 ? float3(1, 0, 0) : normalize(R);
            float3 U = cross(V, R);
            o.positionWS = C + (R * v.uv0.x + U * v.uv0.y) * rr;
            o.center = C; o.axis = axisWS; o.color = v.color.rgb; o.uv = v.uv0; o.sh = v.sh; o.sh2 = v.sh2;
            o.partScale = float3(v.flex.z, sc, v.color.a);
            return o;
        }

        // пересечение луча с эллипсоидом с долями; возвращает «запас» до силуэта (> 0 — попали)
        float FruitHit(ImpVaryings i, float3 ro, float3 rd, out float3 hit, out float3 N, out float3 pe, out float lf)
        {
            float3 F = i.axis;
            float3 X = normalize(cross(F, abs(F.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0))), Y = cross(F, X);
            float3 o = ro - i.center;
            float sc = i.partScale.y;
            float R = i.sh.x * sc, H = i.sh.y * sc, lN = floor(i.sh.z), lD = i.sh.z - lN, ph = i.uv.w * 6.2832;
            float k = 1.0, s = 0.0, t = 0.0;
            lf = 0.0; pe = float3(0, 0, 0);
            for (int it = 0; it < 3; it++)
            {
                float Rk = R * k;
                float3 oe = float3(dot(o, X) / Rk, dot(o, Y) / Rk, dot(o, F) / H);
                float3 de = float3(dot(rd, X) / Rk, dot(rd, Y) / Rk, dot(rd, F) / H);
                float a = dot(de, de), b = dot(oe, de), c = dot(oe, oe) - 1.0;
                float disc = b * b - a * c;
                t = (-b - sqrt(max(disc, 0.0))) / a;
                s = 1.0 - sqrt(max(0.0, 1.0 - disc / a));
                pe = oe + de * t;
                if (lN < 0.5 || lD <= 0.0) break;
                float phi = atan2(pe.y, pe.x), sinT = saturate(length(pe.xy));
                lf = 1.0 - pow(abs(cos(lN * phi * 0.5 + ph)), 0.6);
                k = 1.0 - lD * lf * pow(sinT, 0.6);
            }
            hit = ro + rd * t;
            float Rk2 = R * k;
            N = normalize(X * pe.x / Rk2 + Y * pe.y / Rk2 + F * pe.z / H);
            if (lN > 0.5 && lD > 0.0)                        // наклон нормали на склонах долей
            {
                float phi = atan2(pe.y, pe.x), sinT = saturate(length(pe.xy));
                float uu = lN * phi * 0.5 + ph, cu = cos(uu);
                float dlf = 0.3 * lN * pow(max(abs(cu), 0.06), -0.4) * sign(cu) * sin(uu);
                float dk = -lD * dlf * pow(sinT, 0.6);
                N = normalize(N - (-sin(phi) * X + cos(phi) * Y) * dk / max(k, 0.3));
            }
            return s;
        }
        void CameraRay(float3 positionWS, out float3 ro, out float3 rd)
        {
            if (IsPerspectiveProjection()) { ro = _WorldSpaceCameraPos; rd = normalize(positionWS - _WorldSpaceCameraPos); }
            else { float3 f = GetViewForwardDir(); ro = positionWS - f * 50.0; rd = f; }
        }
        ImpVaryings ImpVertCamera(PFAttributes v)
        {
            ImpVaryings o = ImpVert(v, _WorldSpaceCameraPos, -GetViewForwardDir(), !IsPerspectiveProjection());
            o.positionCS = TransformWorldToHClip(o.positionWS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            AlphaToMask On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeLighting.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            ImpVaryings vert(PFAttributes v)
            {
                ImpVaryings o = ImpVertCamera(v);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(ImpVaryings i, out float outDepth : SV_Depth) : SV_Target
            {
                float3 ro, rd; CameraRay(i.positionWS, ro, rd);
                float3 hit, N, pe; float lf;
                float s = FruitHit(i, ro, rd, hit, N, pe, lf);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                half alpha = AlphaClip(aa(s, fwidth(s)), 0.5);
                float4 hcs = TransformWorldToHClip(hit);
                outDepth = PFDeviceDepth(hcs);
                half3 col = lerp(i.color, i.sh2.xyz, saturate(pe.z * 0.5 + 0.5));
                float lD = i.sh.z - floor(i.sh.z), dent = frac(i.sh.w), gloss = floor(i.sh.w) / 20.0;
                col *= 1.0 - 0.3 * lf * lD;
                col *= 1.0 - dent * 0.35 * (1.0 - smoothstep(-1.0, -0.72, pe.z));
                float4 sf = PFSurfDecode(i.partScale.z);
                half sharp = 0.5, soft = 0.0, sheen = 0.0;
                if (sf.x >= 0.0 && _PFClassic < 0.5)
                {
                    gloss = max(gloss, sf.x); sharp = sf.y; sheen = sf.z; soft = sf.w;
                    // кожица не идеальна: плавные пологие неровности (не шум) — блик живой, а не точка на шаре
                    float3 q = pe * 2.3 + i.uv.w * 17.0;
                    float3 g = float3(sin(q.y * 2.1 + q.z * 1.3), sin(q.z * 1.7 + q.x * 2.4), sin(q.x * 1.9 + q.y * 1.6));
                    N = normalize(N + (g - N * dot(g, N)) * 0.045);
                }
                col *= _Tint.rgb;
                half3 c = PFShade(i.positionCS, hit, hit + N * 0.002, N, col, 0.25 * (1.0 + soft), gloss, sharp, soft, sheen);
                c = PFHighlight(c, i.partScale.x);
                c = MixFog(c, i.fog);
                return half4(c, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            ImpVaryings vertShadow(PFAttributes v)
            {
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    ImpVaryings o = ImpVert(v, _LightPosition, float3(0, 1, 0), false);
                    float3 L = normalize(_LightPosition - o.positionWS);
                #else
                    ImpVaryings o = ImpVert(v, float3(0, 0, 0), _LightDirection, true);
                    float3 L = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, L, L)));
                return o;
            }
            half4 fragShadow(ImpVaryings i, out float outDepth : SV_Depth) : SV_Target
            {
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ro = _LightPosition, rd = normalize(i.positionWS - _LightPosition);
                    float3 L = -rd;
                #else
                    float3 ro = i.positionWS + _LightDirection * 50.0, rd = -_LightDirection;
                    float3 L = _LightDirection;
                #endif
                float3 hit, N, pe; float lf;
                clip(FruitHit(i, ro, rd, hit, N, pe, lf));
                outDepth = PFDeviceDepth(ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(hit, N, L))));
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ImpVertCamera
            #pragma fragment fragDepth
            half fragDepth(ImpVaryings i, out float outDepth : SV_Depth) : SV_Target
            {
                float3 ro, rd; CameraRay(i.positionWS, ro, rd);
                float3 hit, N, pe; float lf;
                clip(FruitHit(i, ro, rd, hit, N, pe, lf));
                outDepth = PFDeviceDepth(TransformWorldToHClip(hit));
                return outDepth;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ImpVertCamera
            #pragma fragment fragDN
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 fragDN(ImpVaryings i, out float outDepth : SV_Depth) : SV_Target
            {
                float3 ro, rd; CameraRay(i.positionWS, ro, rd);
                float3 hit, N, pe; float lf;
                clip(FruitHit(i, ro, rd, hit, N, pe, lf));
                outDepth = PFDeviceDepth(TransformWorldToHClip(hit));
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(N);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(N), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    Fallback Off
}
