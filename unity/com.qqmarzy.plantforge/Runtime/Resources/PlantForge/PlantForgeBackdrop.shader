// Plant Forge · фон-«пустота» для серого демо-стенда: ровный тёмно-серый вверху,
// светлее у горизонта (там же цвет дымки — пол уходит в фон без шва), чуть темнее внизу.
Shader "PlantForge/Backdrop"
{
    Properties
    {
        _TopColor ("Верх", Color) = (0.25, 0.25, 0.275, 1)
        _HorizonColor ("Горизонт (= цвет дымки)", Color) = (0.335, 0.335, 0.36, 1)
        _BottomColor ("Низ", Color) = (0.27, 0.27, 0.29, 1)
        _Spread ("Ширина светлой полосы", Range(0.02, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half _Spread;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float y = normalize(i.dir).y;
                half up = saturate(y / _Spread);
                up = up * up * (3.0h - 2.0h * up);
                half down = saturate(-y / 0.08h);
                half3 c = y >= 0.0 ? lerp(_HorizonColor.rgb, _TopColor.rgb, up) : lerp(_HorizonColor.rgb, _BottomColor.rgb, down);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
