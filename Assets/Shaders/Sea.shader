Shader "Ferry/Sea"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.012, 0.045, 0.07, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            // Отражения неба отключены: вода остаётся тёмной, блики дают только луна и фонарь.
            #define _ENVIRONMENTREFLECTIONS_OFF 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
            CBUFFER_END

            // Из мира в систему координат лодки, задаётся скриптом HullWaterCutout.
            float4x4 _FerryBoatWorldToLocal;
            float _FerryCutoutEnabled;

            // Внешняя полуширина корпуса на высоте h в системе лодки (форма из модели Blender).
            // Возвращает отрицательное число, если на этой высоте корпуса нет.
            float HullHalfWidth(float z, float h)
            {
                float a = abs(z) / 2.1;
                if (a >= 1.0) return -1.0;

                float w = 0.72 * pow(max(0.0, 1.0 - pow(a, 2.4)), 0.55);
                float zb = -0.22 + 0.16 * a * a * a;
                float zt = 0.38 + 0.30 * pow(a, 2.2);

                if (h < zb || h > zt) return -1.0;

                float chine = zb + 0.22;
                float width = h < chine
                    ? lerp(0.62 * w, 0.97 * w, (h - zb) / 0.22)
                    : lerp(0.97 * w, w, (h - chine) / max(0.001, zt - chine));
                return width;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Вырез: внутри корпуса моря нет, там виден пол лодки.
                if (_FerryCutoutEnabled > 0.5)
                {
                    float3 lp = mul(_FerryBoatWorldToLocal, float4(i.positionWS, 1.0)).xyz;
                    float width = HullHalfWidth(lp.z, lp.y);
                    if (width > 0.0 && abs(lp.x) < width - 0.015)
                    {
                        discard;
                    }
                }

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = _BaseColor.rgb;
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0.0, 0.0, 1.0);
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = normalize(i.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.vertexLighting = half3(0.0, 0.0, 0.0);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                return color;
            }
            ENDHLSL
        }
    }
}
