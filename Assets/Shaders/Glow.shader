Shader "Ferry/Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1.0, 0.65, 0.25, 1)
        _FadePower ("Fade power", Range(0.2, 6)) = 2
        _PulseSpeed ("Pulse speed", Range(0, 4)) = 0.8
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FadePower;
                half _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float fade = pow(saturate(1.0 - i.uv.y), _FadePower);
                float wave = 0.86 + 0.14 * sin(i.uv.y * 18.0 - _Time.y * 1.45 + i.uv.x * 6.2831);
                float pulse = 0.72 + 0.28 * sin(_Time.y * _PulseSpeed * 6.2831);
                return half4(_Color.rgb * fade * wave * pulse, 1.0);
            }
            ENDHLSL
        }
    }
}
