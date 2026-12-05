// ============================================================================
//  Plant Forge · свет для серой сетки (общий для «PlantForge/Grid» и «PlantForge/Grid (Terrain)»):
//  небо (SH), солнце с тенью, остальные источники (в том числе Forward+), мягкий блик, SSAO.
//  Перед включением шейдер объявляет _Smoothness и _Specular и подключает Lighting.hlsl.
// ============================================================================
#ifndef PLANTFORGE_GRID_LIGHTING_INCLUDED
#define PLANTFORGE_GRID_LIGHTING_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

half3 GridLight(Light l, half3 albedo, float3 N, half3 V, half specPow, half specNorm)
{
    half ndl = saturate(dot(N, l.direction));
    half3 lc = l.color * (l.distanceAttenuation * l.shadowAttenuation * ndl);
    half3 H = SafeNormalize(l.direction + V);
    half spec = pow(saturate(dot(N, H)), specPow) * specNorm;
    return lc * (albedo + spec);
}

// Освещённый цвет точки: albedo — цвет сетки, N — нормаль в мире (единичная),
// positionCS — SV_POSITION фрагмента (для экранных эффектов: тени экрана, SSAO, Forward+)
half3 GridShade(half3 albedo, float3 N, float3 positionWS, float4 positionCS)
{
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalWS = N;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float4 shadowCoord = float4(inputData.normalizedScreenSpaceUV, 0, 1);
    #else
        float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
    #endif
    half4 shadowMask = half4(1, 1, 1, 1);
    Light mainLight = GetMainLight(shadowCoord, positionWS, shadowMask);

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
            Light dl = GetAdditionalLight(li, positionWS, shadowMask);
            c += GridLight(dl, albedo, N, inputData.viewDirectionWS, specPow, specNorm);
        }
        #endif
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light light = GetAdditionalLight(lightIndex, positionWS, shadowMask);
            c += GridLight(light, albedo, N, inputData.viewDirectionWS, specPow, specNorm);
        LIGHT_LOOP_END
    #endif
    return c;
}

#endif
