Shader "Ferry/Waterfall"
{
    Properties
    {
        _Color ("Water", Color) = (.34, .52, .68, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fog : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    v += amp * ValueNoise(p);
                    p = p * float2(2.07, 2.03) + float2(13.1, 7.7);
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
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv;
                float t = _Time.y;

                // Органичные струи: вытянутый по вертикали турбулентный шум вместо ребристой синусоиды.
                float coarse = Fbm(float2(uv.x * 5.5, uv.y * 2.4 + t * 0.95));
                float streaks = Fbm(float2(uv.x * 16.0 + coarse * 0.7, uv.y * 4.5 + t * 1.85));
                float wisps = ValueNoise(float2(uv.x * 32.0 - coarse * 0.4, uv.y * 8.0 + t * 2.5));

                float lipFoam = exp(-pow((uv.y - 0.76) * 10.5, 2.0)) * (0.55 + 0.45 * streaks);
                float crestFoam = smoothstep(0.58, 0.86, uv.y) * smoothstep(0.32, 0.78, coarse) * 0.45 + lipFoam;
                float baseFoam = (1.0 - smoothstep(0.02, 0.24, uv.y)) * (0.60 + 0.40 * streaks);

                // Плавное затухание в глубине верхнего русла и по краям каскада; низ уходит под воду.
                float edgeNoise = (coarse - 0.5) * 0.14;
                float topFade = smoothstep(1.0, 0.88, uv.y + edgeNoise * 0.4);
                float sideDist = min(uv.x, 1.0 - uv.x);
                float sideFade = smoothstep(0.0, 0.18, sideDist + edgeNoise * 0.7);
                float shapeMask = topFade * sideFade;

                float body = saturate(0.38 + coarse * 0.44 + pow(saturate(streaks), 1.6) * 0.72 + wisps * 0.24);
                half3 waterCol = _Color.rgb * (0.68 + body * 0.85);
                half3 foamCol = half3(0.76, 0.88, 0.98);
                half3 color = lerp(waterCol, foamCol, saturate(baseFoam * 0.88 + crestFoam * 0.68 + pow(saturate(streaks), 3.0) * 0.42));

                float alpha = saturate(shapeMask * (0.54 + 0.38 * body + baseFoam * 0.35 + lipFoam * 0.25));
                return half4(MixFog(color, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
