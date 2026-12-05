// Plant Forge · серая сетка для пола и блоков (URP 17, Unity 6)
// Сетка считается в шейдере по положению в мире, без текстур: клетки одного размера на любых
// кубах и полах, линии чёткие вблизи и не рябят вдали (по мере удаления плавно сливаются в тон).
// Тонкие линии — клетки, толстые — каждые N клеток, крестики — на пересечениях толстых линий.
// Рисунок и свет — в Runtime/Shaders/PlantForgeGrid*.hlsl (общие с «PlantForge/Grid (Terrain)»).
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

        #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeGrid.hlsl"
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
            #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeGridLighting.hlsl"

            GridVaryings vertLit(GridAttributes v)
            {
                GridVaryings o = GridVert(v);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(GridVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 N = normalize(i.normalWS);
                half3 albedo = GridAlbedo(i.gridPos, i.gridNrm);
                half3 c = GridShade(albedo, N, i.positionWS, i.positionCS);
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
