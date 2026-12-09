// ============================================================================
//  Plant Forge · освещение растения в URP: солнце с мягкой тенью, просвет
//  листьев, блеск, небо (SH), остальные источники (в том числе Forward+)
// ============================================================================
#ifndef PLANTFORGE_LIGHTING_INCLUDED
#define PLANTFORGE_LIGHTING_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

half PFSchlick(half f0, half c) { half m = 1.0h - c; half m2 = m * m; return f0 + (1.0h - f0) * m2 * m2 * m; }

// Свет одного источника.
// gloss — блеск, sharp — чёткость блика (0 — широкий мягкий отсвет, 1 — маленький яркий блик),
// soft — мягкость: свет рассеивается внутри органа (мягче граница света и тени, цвет у неё гуще).
// _PFClassic — свет Plant Forge 0.6 без изменений (для сравнения и для тех, кому он нужен).
half3 PFLight(Light l, half3 albedo, float3 N, half3 Vd, half trans, half gloss, half sharp, half soft)
{
    half nl = dot(N, l.direction);
    half w = _Wrap + soft * 0.3h;
    half ndl = saturate((nl + w) / (1.0h + w));        // мягкий переход к тени — без жёсткого терминатора
    half tr = saturate(-nl);
    half sh = l.shadowAttenuation;
    half3 lc = l.color * l.distanceAttenuation;
    // в тени остаётся часть света с оттенком неба — растение не проваливается в серую черноту
    half3 shade = lerp(_ShadowLift * _ShadowTint.rgb, half3(1.0h, 1.0h, 1.0h), sh);
    // свет насквозь — теплее и желтее, как у настоящего листа на солнце
    half3 tcol = albedo * half3(1.1h, 1.15h, 0.75h) + half3(0.015h, 0.025h, 0.0h);
    half3 diff = albedo * ndl;
    if (soft > 0.0h)
    {
        half band = saturate(1.0h - abs(nl) / max(w, 0.05h));
        diff += albedo * albedo * band * soft * 0.8h;
    }
    half3 c = lc * (diff + tcol * (trans * _Translucency * tr)) * shade;
    if (gloss > 0.0)
    {
        half3 H = normalize(l.direction + Vd);
        if (_PFClassic > 0.5)
            c += lc * pow(saturate(dot(N, H)), 40.0 + 60.0 * gloss) * gloss * 0.55 * sh;
        else
        {
            // нормированный Блинн-Фонг с френелем: чем чётче, тем меньше и ярче блик; у края — сильнее
            half rough = lerp(0.65h, 0.12h, sharp);
            half a2 = rough * rough * rough * rough;
            half n = max(2.0h / max(a2, 1e-4h) - 2.0h, 1.0h);
            half F = PFSchlick(0.04h, saturate(dot(l.direction, H)));
            half spec = (n + 8.0h) / 25.1327h * pow(saturate(dot(N, H)), n) * F * saturate(nl);
            c += lc * spec * sh * (0.5h + 1.5h * gloss);
        }
    }
    return c;
}

// positionWS — точка поверхности; shadowWS — где брать тень (у карточек — их центр, чтобы не затеняли сами себя)
half3 PFShade(float4 positionCS, float3 positionWS, float3 shadowWS, float3 N, half3 albedo, half trans, half gloss, half sharp, half soft, half sheen)
{
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalWS = N;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        inputData.shadowCoord = float4(inputData.normalizedScreenSpaceUV, 0, 1);
    #else
        inputData.shadowCoord = TransformWorldToShadowCoord(shadowWS);
    #endif
    inputData.bakedGI = SampleSH(N);
    half4 shadowMask = half4(1, 1, 1, 1);
    Light mainLight = GetMainLight(inputData.shadowCoord, shadowWS, shadowMask);
    half3 c = albedo * inputData.bakedGI;
    #if defined(_SCREEN_SPACE_OCCLUSION)
        // экранное затенение на тонкой вырезанной листве крапчатое и на ветру рябит — на растении берём его на 40 %
        // (на земле и блоках под растением оно остаётся полным: растение «сидит» в своей тени)
        AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
        c *= lerp(1.0h, ao.indirectAmbientOcclusion, 0.4h);
        mainLight.color *= lerp(1.0h, ao.directAmbientOcclusion, 0.4h);
    #endif
    c += PFLight(mainLight, albedo, N, inputData.viewDirectionWS, trans, gloss, sharp, soft);
    // мягкое свечение по контуру от неба: силуэт читается и на тёмном фоне
    half rim = 1.0h - saturate(abs(dot(N, inputData.viewDirectionWS)));
    // у глянцевого органа вместо придуманного свечения контура — честный френель (ниже)
    half rimK = _PFClassic > 0.5 ? 1.0h : saturate(1.0h - gloss * 1.5h);
    c += albedo * inputData.bakedGI * (rim * rim * rim) * (_Rim * 2.0h) * rimK;
    if (_PFClassic < 0.5)
    {
        half nv = saturate(dot(N, inputData.viewDirectionWS));
        if (gloss > 0.0)                                // отражение неба: слабое, размытое, по френелю
        {
            half3 R = reflect(-inputData.viewDirectionWS, N);
            c += SampleSH(R) * PFSchlick(0.04h, nv) * gloss * 0.35h;
        }
        if (sheen > 0.0)                                // бархат: светлый мягкий край ворсистого или сизого органа
        {
            half sk = 1.0h - nv; sk = sk * sk * sk * sheen;
            half3 lit = inputData.bakedGI + mainLight.color * mainLight.shadowAttenuation * saturate(dot(N, mainLight.direction) + 0.35h);
            c += lit * sk * 0.35h;
        }
    }
    #if defined(_ADDITIONAL_LIGHTS)
        uint pixelLightCount = (uint)GetAdditionalLightsCount();
        #if USE_CLUSTER_LIGHT_LOOP
        [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
        {
            Light dl = GetAdditionalLight(li, positionWS, shadowMask);
            c += PFLight(dl, albedo, N, inputData.viewDirectionWS, trans, gloss, sharp, soft);
        }
        #endif
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light light = GetAdditionalLight(lightIndex, positionWS, shadowMask);
            c += PFLight(light, albedo, N, inputData.viewDirectionWS, trans, gloss, sharp, soft);
        LIGHT_LOOP_END
    #endif
    return c;
}

// подсветка выбранной части в конструкторе
half3 PFHighlight(half3 c, float part)
{
    if (_PFSelAmt > 0.0 && abs(part - _PFSel) < 0.5)
    {
        half p = 0.55 + 0.45 * sin(_Time.y * 6.0);
        c = lerp(c, c * 1.35 + half3(0.09, 0.06, 0.02), _PFSelAmt * p);
    }
    return c;
}


#endif
