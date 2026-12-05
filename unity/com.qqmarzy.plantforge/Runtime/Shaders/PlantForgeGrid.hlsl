// ============================================================================
//  Plant Forge · рисунок серой сетки (общий для «PlantForge/Grid» и «PlantForge/Grid (Terrain)»).
//  Сетка считается по положению в метрах, без текстур: тонкие линии — клетки, толстые — каждые
//  N клеток, крестики — на пересечениях толстых линий. Вблизи линии чёткие, вдали плавно
//  сливаются в средний тон и не рябят.
//  Перед включением шейдер объявляет параметры материала: _BaseColor, _MinorColor, _MajorColor,
//  _CrossColor, _Cell, _MajorEvery, _CrossEvery, _MinorWidth, _MajorWidth, _CrossSize, _CrossWidth.
// ============================================================================
#ifndef PLANTFORGE_GRID_INCLUDED
#define PLANTFORGE_GRID_INCLUDED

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

// Цвет сетки на плоскости: p — координаты на плоскости, в метрах
half3 GridPattern(float2 p)
{
    float cell = max(_Cell, 1e-3);
    float major = cell * max(_MajorEvery, 1.0);
    half3 c = _BaseColor.rgb;
    c = lerp(c, _MinorColor.rgb, GridLines(p / cell, _MinorWidth / cell) * _MinorColor.a);
    c = lerp(c, _MajorColor.rgb, GridLines(p / major, _MajorWidth / major) * _MajorColor.a);
    if (_CrossColor.a > 0.0)
        c = lerp(c, _CrossColor.rgb, GridCrosses(p, major * max(_CrossEvery, 1.0), _CrossSize, _CrossWidth * 0.5) * _CrossColor.a);
    return c;
}

// Сетка на грани: плоскость выбирается по главной оси нормали (пол, стены, кубы)
half3 GridAlbedo(float3 gridPos, float3 gridNrm)
{
    float3 an = abs(gridNrm);
    float2 p = an.y >= max(an.x, an.z) ? gridPos.xz : (an.x >= an.z ? gridPos.zy : gridPos.xy);
    return GridPattern(p);
}

// Сетка на неровной поверхности (ландшафт): три плоскости смешиваются по нормали.
// sharpness — насколько узок переход: при 8 склон до ~38° почти чисто «сверху», круче ~52° — «сбоку».
// Все три плоскости считаются всегда — производные (ddx/ddy) внутри GridLines должны быть у каждой.
half3 GridAlbedoBlend(float3 positionWS, float3 normalWS, float sharpness)
{
    float3 w = pow(abs(normalWS), max(sharpness, 1.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    half3 cTop = GridPattern(positionWS.xz);
    half3 cX = GridPattern(positionWS.zy);
    half3 cZ = GridPattern(positionWS.xy);
    return cX * w.x + cTop * w.y + cZ * w.z;
}

#endif
