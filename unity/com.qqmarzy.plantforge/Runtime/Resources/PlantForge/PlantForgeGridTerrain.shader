// Plant Forge · серая сетка для Terrain (URP 17, Unity 6)
// Та же сетка, что у «PlantForge/Grid» (материал «Сетка — пол»), но для ландшафта Unity:
// • дыры (Terrain Holes, кисть Paint Holes) — вырезаются в картинке, тенях, глубине и нормалях;
// • рисуется и с «Draw Instanced», и без него (высоты и нормали берутся у ландшафта);
// • на склонах сетка ложится с трёх сторон и плавно смешивается — без шва и растяжки.
// Слои ландшафта (Terrain Layers) этот материал не рисует: весь ландшафт — серый пол с сеткой.
// Дыры требуют включённого «Terrain Holes» в URP Asset (так по умолчанию).
Shader "PlantForge/Grid (Terrain)"
{
    Properties
    {
        _BaseColor ("Основа", Color) = (0.335, 0.335, 0.343, 1)
        _MinorColor ("Тонкие линии (альфа — сила)", Color) = (0.375, 0.375, 0.385, 1)
        _MajorColor ("Толстые линии (альфа — сила)", Color) = (0.52, 0.52, 0.53, 1)
        _CrossColor ("Крестики (альфа — сила)", Color) = (0.62, 0.62, 0.63, 1)
        _Cell ("Клетка, м", Float) = 0.25
        _MajorEvery ("Толстая линия через, клеток", Float) = 4
        _CrossEvery ("Крестик через, толстых линий", Float) = 2
        _MinorWidth ("Толщина тонких, м", Float) = 0.008
        _MajorWidth ("Толщина толстых, м", Float) = 0.022
        _CrossSize ("Крестик: размах в каждую сторону, м", Float) = 0.26
        _CrossWidth ("Крестик: толщина, м", Float) = 0.06
        _Smoothness ("Гладкость", Range(0, 1)) = 0.32
        _Specular ("Блик", Range(0, 2)) = 1
        _Sharpness ("Склоны: резкость перехода сетки «сверху» → «сбоку»", Range(1, 16)) = 8

        // задаёт ландшафт
        [HideInInspector] _TerrainHolesTexture ("Holes Map (RGB)", 2D) = "white" {}
    }

    HLSLINCLUDE
    // ландшафт включает _ALPHATEST_ON на материале, когда у него есть дыры
    #pragma multi_compile_fragment __ _ALPHATEST_ON
    ENDHLSL

    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "False" "TerrainCompatible" = "True" }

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
            float _Sharpness;
        #ifdef UNITY_INSTANCING_ENABLED
            float4 _TerrainHeightmapRecipSize;   // (1/ширина, 1/высота, 1/(ширина-1), 1/(высота-1)) карты высот
        #endif
            float4 _TerrainHeightmapScale;       // (масштаб x, масштаб y / наибольшая высота, масштаб z, 0)
        CBUFFER_END
        #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeGrid.hlsl"

        // ---------- данные ландшафта ----------
        #ifdef UNITY_INSTANCING_ENABLED
            TYPED_TEXTURE2D(float4, _TerrainHeightmapTexture);
            TEXTURE2D(_TerrainNormalmapTexture);
            SAMPLER(sampler_TerrainNormalmapTexture);
        #endif
        UNITY_INSTANCING_BUFFER_START(Terrain)
            UNITY_DEFINE_INSTANCED_PROP(float4, _TerrainPatchInstanceData)  // (xBase, yBase, skipScale, ~)
        UNITY_INSTANCING_BUFFER_END(Terrain)

        #ifdef _ALPHATEST_ON
            TEXTURE2D(_TerrainHolesTexture);
            SAMPLER(sampler_TerrainHolesTexture);
        #endif

        // uv — координаты по всему ландшафту (0..1). Порог, а не «== 0»: со сжатием текстуры дыр
        // «ноль» бывает чуть больше нуля.
        void ClipTerrainHoles(float2 uv)
        {
        #ifdef _ALPHATEST_ON
            clip(SAMPLE_TEXTURE2D(_TerrainHolesTexture, sampler_TerrainHolesTexture, uv).r < 0.0005 ? -1 : 1);
        #endif
        }

        struct TerrainAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 texcoord : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // «Draw Instanced»: ландшафт рисуется одинаковыми кусками, высота и нормаль — из его карт
        void TerrainInstancing(inout float4 positionOS, inout float3 normalOS, inout float2 uv)
        {
        #ifdef UNITY_INSTANCING_ENABLED
            float2 patchVertex = positionOS.xy;
            float4 instanceData = UNITY_ACCESS_INSTANCED_PROP(Terrain, _TerrainPatchInstanceData);
            float2 sampleCoords = (patchVertex.xy + instanceData.xy) * instanceData.z;
            float height = UnpackHeightmap(_TerrainHeightmapTexture.Load(int3(sampleCoords, 0)));
            positionOS.xz = sampleCoords * _TerrainHeightmapScale.xz;
            positionOS.y = height * _TerrainHeightmapScale.y;
            normalOS = _TerrainNormalmapTexture.Load(int3(sampleCoords, 0)).rgb * 2 - 1;
            uv = sampleCoords * _TerrainHeightmapRecipSize.zw;
        #endif
        }

        // Нормаль в мире: при «Draw Instanced» — по пикселю из карты нормалей ландшафта
        // (куски вдали грубее, а свет и сетка на склонах остаются ровными), иначе — из вершин
        float3 TerrainNormalWS(float3 interpolatedNormalWS, float2 uv)
        {
        #ifdef UNITY_INSTANCING_ENABLED
            float2 sampleCoords = (uv / _TerrainHeightmapRecipSize.zw + 0.5) * _TerrainHeightmapRecipSize.xy;
            float3 n = SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, sampleCoords).rgb * 2 - 1;
            return TransformObjectToWorldNormal(normalize(n));
        #else
            return normalize(interpolatedNormalWS);
        #endif
        }

        struct TerrainVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float fogFactor : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        TerrainVaryings TerrainVert(TerrainAttributes v)
        {
            TerrainVaryings o = (TerrainVaryings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            TerrainInstancing(v.positionOS, v.normalOS, v.texcoord);
            float3 P = TransformObjectToWorld(v.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(P);
            o.positionWS = P;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.uv = v.texcoord;
            return o;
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
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeGridLighting.hlsl"

            TerrainVaryings vertLit(TerrainAttributes v)
            {
                TerrainVaryings o = TerrainVert(v);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(TerrainVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                ClipTerrainHoles(i.uv);
                float3 N = TerrainNormalWS(i.normalWS, i.uv);
                half3 albedo = GridAlbedoBlend(i.positionWS, N, _Sharpness);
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
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            ShadowVaryings vertShadow(TerrainAttributes v)
            {
                ShadowVaryings o = (ShadowVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                TerrainInstancing(v.positionOS, v.normalOS, v.texcoord);
                float3 P = TransformObjectToWorld(v.positionOS.xyz);
                float3 N = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 L = normalize(_LightPosition - P);
                #else
                    float3 L = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(P, N, L)));
                o.uv = v.texcoord;
                return o;
            }
            half4 fragShadow(ShadowVaryings i) : SV_Target { ClipTerrainHoles(i.uv); return 0; }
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
            #pragma vertex TerrainVert
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            half fragDepth(TerrainVaryings i) : SV_Target { ClipTerrainHoles(i.uv); return i.positionCS.z; }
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
            #pragma vertex TerrainVert
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 fragDN(TerrainVaryings i) : SV_Target
            {
                ClipTerrainHoles(i.uv);
                float3 n = TerrainNormalWS(i.normalWS, i.uv);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(n), 0.0);
                #endif
            }
            ENDHLSL
        }

        // обводка выделенного ландшафта в окне сцены
        Pass
        {
            Name "SceneSelectionPass"
            Tags { "LightMode" = "SceneSelectionPass" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TerrainVert
            #pragma fragment fragSelection
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            int _ObjectId;
            int _PassValue;
            half4 fragSelection(TerrainVaryings i) : SV_Target { ClipTerrainHoles(i.uv); return half4(_ObjectId, _PassValue, 1.0, 1.0); }
            ENDHLSL
        }

        // выбор ландшафта щелчком в окне сцены
        UsePass "Hidden/Nature/Terrain/Utilities/PICKING"
    }
    Fallback Off
}
