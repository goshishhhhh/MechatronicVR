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
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            // Основное освещение воды от URP, а блики считаются по отдельным нормалям,
            // чтобы длинная волна не превращалась в широкую глянцевую полосу.
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #define _SPECULARHIGHLIGHTS_OFF 1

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
            float4 _FerryWaterLantern;
            float4 _FerryBanks[3];
            float _FerryWindFactor;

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

            float Lattice(float2 p)
            {
                float3 h = frac(p.xyx * .1031);
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }

            // Высота и аналитический градиент гладкого шумового патча.
            float3 RipplePatch(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 derivative = 6.0 * f * (1.0 - f);
                float a = Lattice(cell);
                float b = Lattice(cell + float2(1, 0));
                float c = Lattice(cell + float2(0, 1));
                float d = Lattice(cell + 1.0);
                return float3(derivative.x * lerp(b - a, d - c, u.y),
                    derivative.y * lerp(c - a, d - b, u.x),
                    lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y));
            }

            float3 RiverRipples(float2 p, float t, float footprint)
            {
                const float2 wind = float2(.6, .8);
                const float2 across = float2(.8, -.6);
                float windScale = saturate(_FerryWindFactor);
                float rt = t * (1.0 + windScale * .45);
                float2 windUV = float2(dot(p, across), dot(p, wind));
                float3 coarse = RipplePatch(windUV * float2(1.55, 3.2) + float2(.10, -.65) * rt);
                float3 fine = RipplePatch(p * float2(6.2, 4.8) + float2(-.54, -.26) * rt + 33.1);
                float coarseWeight = 1.0 - smoothstep(.10, .38, footprint);
                float fineWeight = 1.0 - smoothstep(.034, .14, footprint);
                float2 slope = (across * coarse.x * .27 + wind * coarse.y * .43) * coarseWeight;
                slope += fine.xy * (.19 * fineWeight);
                slope *= (1.0 + windScale * .25);
                return float3(slope, lerp(.5, .68 * coarse.z + .32 * fine.z, coarseWeight));
            }

            float LightGlint(float3 normalWS, float3 viewWS, float3 lightWS, float width)
            {
                float3 halfDir = SafeNormalize(viewWS + lightWS);
                float error = 1.0 - saturate(dot(normalWS, halfDir));
                return exp2(-error / width);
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
                    // Неровный контур берега вместо ровного кольца пены.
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
                float2 p = i.positionWS.xz;
                float t = _Time.y;
                float footprint = max(length(ddx(p)), length(ddy(p)));

                // Привязка ряби и береговой линии к мировой пиксельной сетке с защитой от мерцания вдали.
                float texel = 0.12;
                float2 pSnap = (floor(p / texel) + 0.5) * texel;
                float snapMask = 1.0 - smoothstep(0.08, 0.26, footprint);
                float2 pStyle = lerp(p, pSnap, snapMask);

                float3 ripples = RiverRipples(pStyle, t, footprint);
                float3 crossN = cross(ddx(i.positionWS), ddy(i.positionWS));
                float3 smoothMacro = normalize(i.normalWS);
                float3 flatNormal = dot(crossN, crossN) > 1e-8 ? normalize(crossN) : smoothMacro;
                if (flatNormal.y < 0.0) flatNormal = -flatNormal;
                float3 macro = normalize(lerp(smoothMacro, flatNormal, 0.72));
                float3 diffuseNormal = normalize(lerp(float3(0, 1, 0), macro, .31));
                float2 slope = ripples.xy * _DetailStrength;
                float3 facets = normalize(lerp(float3(0, 1, 0), macro, .44) - float3(slope.x, 0, slope.y));

                // Пена на гребнях волн и у берега.
                float windScale = saturate(_FerryWindFactor);
                float crest = smoothstep(0.17 - windScale * 0.04, 0.33 - windScale * 0.04, i.positionWS.y);
                float breakup = ripples.z;
                float shore = BankDistance(pStyle);
                float shallows = 1.0 - smoothstep(-.15, 2.4, shore);
                float wash = .5 + .5 * sin(shore * 7.2 + t * 1.7 + .65 * sin(pStyle.x * 2.1 + pStyle.y * 2.7));
                float shoreFoam = smoothstep(-.8, -.05, shore) * (1.0 - smoothstep(.2, 1.24, shore))
                    * smoothstep(.70, .97, wash) * smoothstep(.37, .78, breakup) * .42;
                float rawFoam = max(crest * smoothstep(.53 - windScale * .08, .87, breakup) * (.5 + windScale * .22), shoreFoam);
                float foam = lerp(rawFoam, saturate(step(0.28, rawFoam) * 0.80 + smoothstep(0.16, 0.30, rawFoam) * 0.20), snapMask * 0.85);

                SurfaceData surfaceData = (SurfaceData)0;
                float depth = .63 + .36 * breakup + .24 * saturate(i.positionWS.y + .15);
                float qDepth = floor(depth * 5.0 + 0.5) / 5.0;
                depth = lerp(depth, qDepth, 0.65 * snapMask);
                float3 waterColor = _BaseColor.rgb * depth + float3(.017, .034, .024) * shallows;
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
                inputData.normalWS = diffuseNormal;
                inputData.viewDirectionWS = V;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.vertexLighting = half3(0.0, 0.0, 0.0);
                inputData.bakedGI = SampleSH(diffuseNormal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                float3 reflectionNormal = normalize(lerp(macro, facets, .63));
                float3 skyRay = reflect(-V, reflectionNormal);
                float3 moon = normalize(_FerryMoonDir.xyz);
                float3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, smoothstep(-.06, .52, skyRay.y));
                float haloWidth = max(.012, _HaloSize * _HaloSize);
                float halo = exp2((dot(skyRay, moon) - 1.0) / haloWidth);
                sky += _MoonColor.rgb * _HaloStrength * halo * .16;
                float fresnel = .025 + .975 * pow(1.0 - saturate(dot(reflectionNormal, V)), 5.0);
                float qFresnel = floor(fresnel * 4.5 + 0.5) / 4.5;
                fresnel = lerp(fresnel, qFresnel, 0.55 * snapMask);
                color.rgb = lerp(color.rgb, sky, saturate(fresnel * _ReflectionStrength * .86) * (1.0 - foam));
                float crestLight = saturate(.5 + 1.75 * dot(reflectionNormal.xz, moon.xz));
                float reflectedHaze = crestLight * (.34 + .66 * breakup) * (1.0 - smoothstep(.20, .45, footprint));
                reflectedHaze = lerp(reflectedHaze, floor(reflectedHaze * 4.0 + 0.5) / 4.0, 0.55 * snapMask);
                color.rgb += float3(.016, .030, .037) * reflectedHaze * (1.0 - foam);

                // На дистанции, где рябь мельче пикселя, расширяем и приглушаем блик,
                // чтобы отражение вдалеке не мерцало в VR.
                float unresolvable = smoothstep(.085, .30, footprint);
                float glintWidth = lerp(.00085, .00275, 1.0 - _Smoothness) + _MoonSize * _MoonSize * .10;
                float glitter = LightGlint(facets, V, moon, glintWidth + .006 * unresolvable);
                float qGlitter = floor(saturate(glitter) * 4.0 + 0.25) / 4.0;
                glitter = lerp(glitter, qGlitter, snapMask * 0.60);
                float sheen = LightGlint(diffuseNormal, V, moon, .017) * .13;
                float energy = lerp(.92, .20, unresolvable);
                color.rgb += _MoonColor.rgb * float3(.77, .90, 1.0) * (glitter * energy + sheen)
                    * (1.0 - foam) * _ReflectionStrength;

                float3 toLamp = _FerryWaterLantern.xyz - i.positionWS;
                float lampDistance = length(toLamp);
                if (_FerryWaterLantern.w > 0.0 && lampDistance < 11.5)
                {
                    float3 lampDir = SafeNormalize(toLamp);
                    float lampGlint = LightGlint(facets, V, lampDir, .006);
                    float qLamp = floor(saturate(lampGlint) * 3.0 + 0.35) / 3.0;
                    lampGlint = lerp(lampGlint, qLamp, snapMask * 0.75);
                    float lampGlow = LightGlint(diffuseNormal, V, lampDir, .045) * .22;
                    float falloff = saturate(1.0 - lampDistance / 11.5) / (1.0 + .18 * lampDistance * lampDistance);
                    color.rgb += float3(1.0, .48, .16) * (lampGlint + lampGlow) * falloff * _FerryWaterLantern.w;
                }

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                return color;
            }
            ENDHLSL
        }
    }
}
