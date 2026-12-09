// Plant Forge · растение: стебли, листья, лепестки, карточки, ленты (URP 17, Unity 6)
Shader "PlantForge/Plant"
{
    Properties
    {
        _Tint ("Оттенок", Color) = (1, 1, 1, 1)
        _WindScale ("Сила ветра", Range(0, 3)) = 1
        _Translucency ("Просвет листьев", Range(0, 2)) = 1.2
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
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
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
        float4 _PFWind;   // глобально: xy — направление ветра (x, z мира), z — сила, w — порывистость
        #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeCommon.hlsl"

        PFVaryings PFFill(PFAttributes v, float3 P, float3 N, float3 R, float3 U, float3 V)
        {
            PFVaryings o = (PFVaryings)0;
            o.positionCS = TransformWorldToHClip(P);
            o.positionWS = P; o.normalWS = N; o.color = v.color.rgb; o.uv = v.uv0.xy; o.kindRnd = v.uv0.zw;
            o.sh = v.sh; o.sh2 = v.sh2; o.sh3 = v.sh3; o.R = R; o.U = U; o.V = V; o.part = float2(v.flex.z, v.color.a);
            o.extra = float4(P, 0);
            return o;
        }
        PFVaryings PFVertCamera(PFAttributes v)
        {
            PFApplyMorph(v);
            float3 N, R, U, V, C; bool facing;
            float3 P = PFVertexWorld(v, _WorldSpaceCameraPos, -GetViewForwardDir(), !IsPerspectiveProjection(), N, R, U, V, C, facing);
            PFVaryings o = PFFill(v, P, N, R, U, V);
            if (facing) o.extra.xyz = C + _MainLightPosition.xyz * 0.003;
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

            PFVaryings vert(PFAttributes v)
            {
                PFVaryings o = PFVertCamera(v);
                o.extra.w = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(PFVaryings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                PFSurface s = PFEvalSurface(i, IS_FRONT_VFACE(face, true, false));
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                half alpha = AlphaClip(s.alpha, 0.5);
                half3 c = PFShade(i.positionCS, i.positionWS, i.extra.xyz, s.normalWS, s.albedo, s.trans, s.gloss, s.sharp, s.soft, s.sheen);
                c = PFHighlight(c, i.part.x);
                c = MixFog(c, i.extra.w);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            float3 _LightDirection;
            float3 _LightPosition;

            // в тенях карточки и ленты разворачиваются к свету
            PFVaryings vertShadow(PFAttributes v)
            {
                PFApplyMorph(v);
                float3 N, R, U, V, C; bool facing;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 P = PFVertexWorld(v, _LightPosition, float3(0, 1, 0), false, N, R, U, V, C, facing);
                    float3 L = normalize(_LightPosition - P);
                #else
                    float3 P = PFVertexWorld(v, float3(0, 0, 0), _LightDirection, true, N, R, U, V, C, facing);
                    float3 L = _LightDirection;
                #endif
                PFVaryings o = PFFill(v, P, N, R, U, V);
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(P, N, L)));
                return o;
            }
            half4 fragShadow(PFVaryings i) : SV_Target
            {
                clip(PFEvalAlpha(i) - 0.5);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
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
            #pragma vertex PFVertCamera
            #pragma fragment fragDepth
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half fragDepth(PFVaryings i) : SV_Target
            {
                clip(PFEvalAlpha(i) - 0.5);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                return i.positionCS.z;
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
            #pragma vertex PFVertCamera
            #pragma fragment fragDN
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif
            half4 fragDN(PFVaryings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                clip(PFEvalAlpha(i) - 0.5);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                float3 n = normalize(i.normalWS);
                if (!IS_FRONT_VFACE(face, true, false) && (i.kindRnd.x < 0.5 || (i.kindRnd.x > 0.5 && i.kindRnd.x < 1.5))) n = -n;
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
