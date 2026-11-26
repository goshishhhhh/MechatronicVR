Shader "Ferry/Sea"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.012, 0.045, 0.07, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.8
        _DetailStrength ("Ripple strength", Range(0, 2)) = 0.55
        _FoamColor ("Foam", Color) = (0.55, 0.62, 0.70, 1)

        [Header(Sky reflected in water)]
        _ZenithColor ("Zenith", Color) = (0.01, 0.02, 0.06, 1)
        _HorizonColor ("Horizon", Color) = (0.10, 0.15, 0.27, 1)
        _MoonColor ("Moon", Color) = (0.93, 0.95, 1.0, 1)
        _MoonSize ("Moon angular radius (rad)", Range(0.005, 0.2)) = 0.045
        _HaloSize ("Halo angular radius (rad)", Range(0.02, 1.0)) = 0.30
        _HaloStrength ("Halo strength", Range(0, 2)) = 0.55
        _ReflectionStrength ("Reflection strength", Range(0, 3)) = 1.0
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            // Отражение неба считаем сами (диск луны, ореол, звёзды), встроенное отключено.
            #define _ENVIRONMENTREFLECTIONS_OFF 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                half _DetailStrength;
                half4 _FoamColor;
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _MoonColor;
                float _MoonSize;
                float _HaloSize;
                float _HaloStrength;
                float _ReflectionStrength;
            CBUFFER_END

            // Задаются скриптами HullWaterCutout и SkyMoon.
            float4x4 _FerryBoatWorldToLocal;
            float _FerryCutoutEnabled;
            float4 _FerryMoonDir;
            float4 _FerryBanks[3];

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

            // Blurred sky reflection. Individual stars are too small to read in moving water.
            float3 SkyColor(float3 dir)
            {
                float h = max(dir.y, 0.0);
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(h), 0.45));

                float3 moonDir = normalize(_FerryMoonDir.xyz);
                float ang = acos(clamp(dot(dir, moonDir), -1.0, 1.0));
                float halo = exp(-pow(ang / _HaloSize, 1.4)) * _HaloStrength;
                halo += exp(-pow(ang / (_MoonSize * 2.2), 1.2)) * 0.5;
                col += _MoonColor.rgb * halo * 0.35;

                float glint = exp(-ang * ang / (_MoonSize * _MoonSize * 2.3));
                col += _MoonColor.rgb * glint * .62;
                return col;
            }

            // Градиент высоты от шести бегущих волн разной длины: мелкая рябь поверх крупных волн сетки.
            float2 WaveGradient(float2 p, float t)
            {
                float patch = .5 + .5 * sin(p.x * .32 + sin(p.y * .25) + t * .27);
                p += .39 * float2(sin(p.y * .79 + t * .59), sin(p.x * .57 - t * .48));
                p += .16 * float2(sin(p.x * 2.7 - t * .88), sin(p.y * 1.92 + t * .56));
                float2 g = 0.0;
                g += float2(.80, .60) * (.085 * patch * cos(8.8 * dot(float2(.80, .60), p) + 2.6 * t));
                g += float2(-.50, .87) * (.12 * cos(5.7 * dot(float2(-.50, .87), p) + 2.1 * t));
                g += float2(.95, -.30) * (.16 * cos(3.3 * dot(float2(.95, -.30), p) + 1.7 * t));
                g += float2(-.90, -.44) * (.115 * cos(1.9 * dot(float2(-.90, -.44), p) + 1.3 * t));
                g += float2(0.30, 0.95) * (0.08 * cos(1.14 * dot(float2(0.30, 0.95), p) + 1.0 * t));
                g += float2(-0.70, 0.71) * (0.06 * cos(0.7 * dot(float2(-0.70, 0.71), p) + 0.8 * t));
                return g;
            }

            float BankDistance(float2 position)
            {
                float bank = 10000.0;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float radius = _FerryBanks[i].z;
                    float2 offset = position - _FerryBanks[i].xy;
                    float dist = length(offset);
                    // Broken banks, rather than a perfect foam ring.
                    float shape = .42 * sin(offset.x * 1.13 + offset.y * .81)
                        + .23 * sin(offset.x * 2.57 - offset.y * 1.33);
                    bank = min(bank, radius > 0.0 ? dist - radius + shape : 10000.0);
                }
                return bank;
            }

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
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

                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float t = _Time.y;

                // Нормаль: крупные волны из сетки + мелкая рябь, вдали рябь затухает, чтобы не мерцала.
                float detailFade = lerp(1.0, .16, smoothstep(12.0, 110.0, dist));
                float2 g = WaveGradient(i.positionWS.xz, t) * _DetailStrength * detailFade;
                float3 broadNormal = lerp(float3(0, 1, 0), normalize(i.normalWS), .77);
                float3 N = normalize(broadNormal + float3(-g.x, 0.0, -g.y));

                // Пена на самых высоких гребнях.
                float crest = smoothstep(0.17, 0.33, i.positionWS.y);
                float2 p = i.positionWS.xz;
                float breakup = .52 + .30 * sin(dot(p, float2(2.51, 1.70)) + t * 1.3)
                    + .18 * sin(dot(p, float2(-3.92, 4.37)) - t * 1.1);
                float shore = BankDistance(p);
                float shallows = 1.0 - smoothstep(-.15, 2.4, shore);
                float wash = .5 + .5 * sin(shore * 7.2 + t * 1.7 + .65 * sin(p.x * 2.1 + p.y * 2.7));
                float shoreFoam = smoothstep(-.8, -.05, shore) * (1.0 - smoothstep(.2, 1.24, shore))
                    * smoothstep(.70, .97, wash) * smoothstep(.37, .78, breakup) * .42;
                float foam = max(crest * smoothstep(.53, .87, breakup) * .5, shoreFoam);

                SurfaceData surfaceData = (SurfaceData)0;
                float depth = .85 + .15 * breakup;
                float3 waterColor = _BaseColor.rgb * depth + float3(.017, .042, .028) * shallows;
                surfaceData.albedo = lerp(waterColor, _FoamColor.rgb, foam);
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = lerp(_Smoothness, 0.15, foam);
                surfaceData.normalTS = half3(0.0, 0.0, 1.0);
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.vertexLighting = half3(0.0, 0.0, 0.0);
                inputData.bakedGI = SampleSH(N);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                // Отражение неба с френелем: у горизонта вода светлее, в ряби дробится лунная дорожка.
                float3 R = reflect(-V, N);
                float fresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(N, V)), 5.0);
                color.rgb += SkyColor(R) * fresnel * _ReflectionStrength * (1.0 - foam * 0.7);

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                return color;
            }
            ENDHLSL
        }
    }
}
