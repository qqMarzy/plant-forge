// Plant Forge · серая сетка для пола и блоков (URP 17, Unity 6)
// Сетка считается в шейдере по положению в мире, без текстур: клетки одного размера на любых
// кубах и полах, линии чёткие вблизи и не рябят вдали (по мере удаления плавно сливаются в тон).
// Тонкие линии — клетки, толстые — каждые N клеток, крестики — на пересечениях толстых линий.
Shader "PlantForge/Grid"
{
    Properties
    {
        _BaseColor ("Основа", Color) = (0.235, 0.235, 0.25, 1)
        _MinorColor ("Тонкие линии (альфа — сила)", Color) = (0.33, 0.33, 0.35, 1)
        _MajorColor ("Толстые линии (альфа — сила)", Color) = (0.55, 0.55, 0.57, 1)
        _CrossColor ("Крестики (альфа — сила)", Color) = (0.68, 0.68, 0.7, 1)
        _Cell ("Клетка, м", Float) = 0.25
        _MajorEvery ("Толстая линия через, клеток", Float) = 4
        _CrossEvery ("Крестик через, толстых линий", Float) = 2
        _MinorWidth ("Толщина тонких, м", Float) = 0.008
        _MajorWidth ("Толщина толстых, м", Float) = 0.022
        _CrossSize ("Крестик: размах в каждую сторону, м", Float) = 0.26
        _CrossWidth ("Крестик: толщина, м", Float) = 0.06
        _Smoothness ("Гладкость", Range(0, 1)) = 0.3
        _Specular ("Блик", Range(0, 2)) = 1
        [Toggle] _ObjectSpace ("Сетка по объекту (для наклонённых)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _MinorColor;
            half4 _MajorColor;
            half4 _CrossColor;
            float _Cell;
            float _MajorEvery;
            float _CrossEvery;
            float _MinorWidth;
            float _MajorWidth;
            float _CrossSize;
            float _CrossWidth;
            half _Smoothness;
            half _Specular;
            float _ObjectSpace;
        CBUFFER_END

        struct GridAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct GridVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 gridPos : TEXCOORD2;     // где считать сетку: мир или объект (в метрах)
            float3 gridNrm : TEXCOORD3;     // по какой оси грань — выбирает плоскость сетки
            float fogFactor : TEXCOORD4;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        GridVaryings GridVert(GridAttributes v)
        {
            GridVaryings o = (GridVaryings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 P = TransformObjectToWorld(v.positionOS.xyz);
            float3 N = TransformObjectToWorldNormal(v.normalOS);
            o.positionCS = TransformWorldToHClip(P);
            o.positionWS = P;
            o.normalWS = N;
            // по объекту: оси и начало — объекта, размер клетки — в метрах (учитывая масштаб)
            float4x4 m = GetObjectToWorldMatrix();
            float3 scale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
            float3 gp = v.positionOS.xyz * scale;
            float3 gn = v.normalOS / max(scale, 1e-5);
            o.gridPos = _ObjectSpace > 0.5 ? gp : P;
            o.gridNrm = _ObjectSpace > 0.5 ? gn : N;
            return o;
        }

        // Линии сетки без ступенек и ряби (метод «pristine grid» Бена Голуса):
        // uv — в клетках, width — толщина линии в долях клетки. Вдали линии плавно
        // переходят в свою среднюю яркость, поэтому пол не мерцает.
        float GridLines(float2 uv, float width)
        {
            float2 lineWidth = saturate(float2(width, width));
            float4 uvDDXY = float4(ddx(uv), ddy(uv));
            float2 uvDeriv = float2(length(uvDDXY.xz), length(uvDDXY.yw));
            bool2 invertLine = lineWidth > 0.5;
            float2 targetWidth = invertLine ? 1.0 - lineWidth : lineWidth;
            float2 drawWidth = clamp(targetWidth, uvDeriv, 0.5);
            float2 lineAA = max(uvDeriv, 0.000001) * 1.5;
            float2 gridUV = abs(frac(uv) * 2.0 - 1.0);
            gridUV = invertLine ? gridUV : 1.0 - gridUV;
            float2 grid2 = smoothstep(drawWidth + lineAA, drawWidth - lineAA, gridUV);
            grid2 *= saturate(targetWidth / drawWidth);
            grid2 = lerp(grid2, targetWidth, saturate(uvDeriv * 2.0 - 1.0));
            grid2 = invertLine ? 1.0 - grid2 : grid2;
            return lerp(grid2.x, 1.0, grid2.y);
        }

        // Крестики «+» в узлах: p — метры, period — шаг крестиков
        float GridCrosses(float2 p, float period, float halfLen, float halfWidth)
        {
            float2 q = abs(frac(p / period + 0.5) - 0.5) * period;     // расстояние до ближайшего узла
            float2 fw = max(fwidth(p), 1e-6);
            float a = smoothstep(halfWidth + fw.y, halfWidth - fw.y, q.y) * smoothstep(halfLen + fw.x, halfLen - fw.x, q.x);
            float b = smoothstep(halfWidth + fw.x, halfWidth - fw.x, q.x) * smoothstep(halfLen + fw.y, halfLen - fw.y, q.y);
            float c = max(a, b);
            // вдали, когда крестик тоньше пикселя, — гасим его в средний тон, а не в рябь
            float avg = (4.0 * halfLen * halfWidth * 2.0 - 4.0 * halfWidth * halfWidth) / (period * period);
            float fade = saturate(1.5 - max(fw.x, fw.y) / max(halfWidth, 1e-4));
            return lerp(avg, c, fade);
        }

        half3 GridAlbedo(float3 gridPos, float3 gridNrm)
        {
            float3 an = abs(gridNrm);
            float2 p = an.y >= max(an.x, an.z) ? gridPos.xz : (an.x >= an.z ? gridPos.zy : gridPos.xy);
            float cell = max(_Cell, 1e-3);
            float major = cell * max(_MajorEvery, 1.0);
            half3 c = _BaseColor.rgb;
            c = lerp(c, _MinorColor.rgb, GridLines(p / cell, _MinorWidth / cell) * _MinorColor.a);
            c = lerp(c, _MajorColor.rgb, GridLines(p / major, _MajorWidth / major) * _MajorColor.a);
            if (_CrossColor.a > 0.0)
                c = lerp(c, _CrossColor.rgb, GridCrosses(p, major * max(_CrossEvery, 1.0), _CrossSize, _CrossWidth * 0.5) * _CrossColor.a);
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertLit
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            GridVaryings vertLit(GridAttributes v)
            {
                GridVaryings o = GridVert(v);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half3 GridLight(Light l, half3 albedo, float3 N, half3 V, half specPow, half specNorm)
            {
                half ndl = saturate(dot(N, l.direction));
                half3 lc = l.color * (l.distanceAttenuation * l.shadowAttenuation * ndl);
                half3 H = SafeNormalize(l.direction + V);
                half spec = pow(saturate(dot(N, H)), specPow) * specNorm;
                return lc * (albedo + spec);
            }

            half4 frag(GridVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 N = normalize(i.normalWS);
                half3 albedo = GridAlbedo(i.gridPos, i.gridNrm);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = float4(inputData.normalizedScreenSpaceUV, 0, 1);
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(shadowCoord, i.positionWS, shadowMask);

                // мягкий блик: нормированный Блинн-Фонг, F0 диэлектрика 4 %
                half specPow = exp2(_Smoothness * 10.0h + 1.0h);
                half specNorm = 0.04h * _Specular * (specPow + 8.0h) / 25.1327h;

                half3 c = albedo * SampleSH(N);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
                    c *= ao.indirectAmbientOcclusion;
                    mainLight.color *= ao.directAmbientOcclusion;
                #endif
                c += GridLight(mainLight, albedo, N, inputData.viewDirectionWS, specPow, specNorm);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = (uint)GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                    {
                        Light dl = GetAdditionalLight(li, i.positionWS, shadowMask);
                        c += GridLight(dl, albedo, N, inputData.viewDirectionWS, specPow, specNorm);
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, i.positionWS, shadowMask);
                        c += GridLight(light, albedo, N, inputData.viewDirectionWS, specPow, specNorm);
                    LIGHT_LOOP_END
                #endif
                c = MixFog(c, i.fogFactor);
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            float4 vertShadow(GridAttributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 P = TransformObjectToWorld(v.positionOS.xyz);
                float3 N = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 L = normalize(_LightPosition - P);
                #else
                    float3 L = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(P, N, L)));
            }
            half4 fragShadow() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GridVert
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            half fragDepth(GridVaryings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GridVert
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 fragDN(GridVaryings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(n), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    Fallback Off
}
