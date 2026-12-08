Shader "Ferry/NightSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.01, 0.02, 0.06, 1)
        _HorizonColor ("Horizon", Color) = (0.10, 0.15, 0.27, 1)
        _GroundColor ("Ground", Color) = (0.03, 0.05, 0.08, 1)
        _MoonColor ("Moon", Color) = (0.93, 0.95, 1.0, 1)
        _MoonSize ("Moon angular radius (rad)", Range(0.005, 0.2)) = 0.045
        _HaloSize ("Halo angular radius (rad)", Range(0.02, 1.0)) = 0.30
        _HaloStrength ("Halo strength", Range(0, 2)) = 0.55
        _StarDensity ("Star density", Range(0, 0.2)) = 0.045
        _StarBrightness ("Star brightness", Range(0, 4)) = 1.6
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
                float3 dir : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _MoonColor;
                float _MoonSize;
                float _HaloSize;
                float _HaloStrength;
                float _StarDensity;
                float _StarBrightness;
            CBUFFER_END

            // Направление на луну в мире, задаётся скриптом SkyMoon.
            float4 _FerryMoonDir;
            float _FerryWindFactor;

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash12(i);
                float b = Hash12(i + float2(1, 0));
                float c = Hash12(i + float2(0, 1));
                float d = Hash12(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 4; k++)
                {
                    v += amp * ValueNoise(p);
                    p *= 2.03;
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Bayer4x4(float2 pos)
            {
                int2 p = int2(floor(pos)) & 3;
                int idx = p.x + p.y * 4;
                static const float m[16] = {
                     0.0/16.0,  8.0/16.0,  2.0/16.0, 10.0/16.0,
                    12.0/16.0,  4.0/16.0, 14.0/16.0,  6.0/16.0,
                     3.0/16.0, 11.0/16.0,  1.0/16.0,  9.0/16.0,
                    15.0/16.0,  7.0/16.0, 13.0/16.0,  5.0/16.0
                };
                return m[idx] - 0.5;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 dir = normalize(i.dir);
                float h = dir.y;
                float dither = Bayer4x4(i.positionCS.xy * 0.5);

                float grad = saturate(pow(saturate(h), 0.45) + dither * (1.0 / 28.0));
                grad = floor(grad * 14.0 + 0.5) / 14.0;
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, grad);
                col = lerp(col, _GroundColor.rgb, saturate(-h * 5.0));

                // Два слоя дрейфующего шума у горизонта формируют мягко квантованные полосы облаков.
                float wind = saturate(_FerryWindFactor);
                float azimuth = atan2(dir.x, dir.z);
                float2 cloudUV = float2(azimuth * 1.45 + _Time.y * (.006 + wind * .014), h * 11.0);
                float cloud = ValueNoise(cloudUV) * .68 + ValueNoise(cloudUV * 2.2 + 12.7) * .32;
                float cloudBand = smoothstep(.01, .09, h) * (1.0 - smoothstep(.18 + wind * .08, .46 + wind * .12, h));
                cloud = smoothstep(.38 - wind * .08, .76, cloud) * cloudBand;
                cloud = floor(saturate(cloud) * 6.0 + 0.5) / 6.0;

                float3 moonDir = normalize(_FerryMoonDir.xyz);
                float ang = acos(clamp(dot(dir, moonDir), -1.0, 1.0));
                float cloudRim = pow(saturate(dot(dir, moonDir)), 6.0);
                col = lerp(col, _HorizonColor.rgb * 1.24 + _MoonColor.rgb * (.16 * cloudRim), cloud * (.57 + wind * .18));

                float halo = exp(-pow(max(0.0, ang / _HaloSize), 1.4)) * _HaloStrength;
                halo += exp(-pow(max(0.0, ang / (_MoonSize * 2.2)), 1.2)) * 0.5;

                // Звёзды: чёткие квадратно-ромбовидные ретро-звёзды без мерцания у горизонта.
                float3 p = dir * 140.0;
                float3 cell = floor(p);
                float3 local = frac(p) - 0.5;
                float rnd = Hash13(cell);
                float isStar = step(1.0 - _StarDensity, rnd);
                float twinkle = 0.78 + 0.22 * sin(_Time.y * (1.2 + rnd * 2.8) + rnd * 62.83);
                float bright = lerp(0.35, 1.0, Hash13(cell + 17.0)) * twinkle;
                float boxDist = max(abs(local.x), max(abs(local.y), abs(local.z)));
                float star = isStar * bright * step(boxDist, 0.22);
                star *= smoothstep(0.03, 0.25, h);
                star *= saturate(1.0 - halo * 1.5) * (1.0 - cloud * .88);
                half3 starTint = lerp(half3(.82, .91, 1.0), half3(1.0, .93, .80), Hash13(cell + 53.0));
                col += starTint * (star * _StarBrightness);

                col += _MoonColor.rgb * halo * 0.35;

                // Поверхность луны: пиксельная сетка 10x10 с кратерами и квантованным свечением края.
                float disc = smoothstep(_MoonSize, _MoonSize * 0.89, ang);
                if (disc > 0.001)
                {
                    float3 mRight = normalize(cross(float3(0.0, 1.0, 0.0), moonDir));
                    float3 mUp = cross(moonDir, mRight);
                    float2 ml = float2(dot(dir, mRight), dot(dir, mUp)) / _MoonSize;
                    float2 mlPx = (floor(ml * 5.0) + 0.5) / 5.0;
                    float maria = step(0.50, Fbm(mlPx * 1.7 + 3.1));
                    float craters = step(0.62, Fbm(mlPx * 4.2 + 11.0));
                    float surface = lerp(1.0, .68, maria * .85) * (1.0 - .18 * craters);
                    float limb = floor(lerp(.72, 1.0, smoothstep(1.0, .25, ang / _MoonSize)) * 4.0 + 0.5) / 4.0;
                    col = lerp(col, _MoonColor.rgb * limb * surface * 1.25, disc * (1.0 - cloud * .28));
                }

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
