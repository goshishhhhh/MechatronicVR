Shader "Ferry/Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1.0, 0.65, 0.25, 1)
        _FadePower ("Fade power", Range(0.2, 6)) = 2
        _PulseSpeed ("Pulse speed", Range(0, 4)) = 0.8
        _EdgeFade ("Edge fade", Range(0, 4)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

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
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FadePower;
                half _PulseSpeed;
                half _EdgeFade;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float qv = (floor(i.uv.y * 16.0) + 0.5) / 16.0;
                float fade = floor(pow(saturate(1.0 - qv), _FadePower) * 4.0) / 4.0;
                float qt = floor(_Time.y * 10.0) / 10.0;
                float wave = 0.86 + 0.14 * sin(qv * 18.0 - qt * 1.45 + i.uv.x * 6.2831);
                float pulse = 0.72 + 0.28 * sin(qt * _PulseSpeed * 6.2831);
                float edge = _EdgeFade > 0.01
                    ? pow(saturate(abs(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.positionWS)))), _EdgeFade)
                    : 1.0;
                return half4(_Color.rgb * fade * wave * pulse * edge, 1.0);
            }
            ENDHLSL
        }
    }
}
