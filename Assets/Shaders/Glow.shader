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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FadePower;
                half _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float fade = pow(saturate(1.0 - i.uv.y), _FadePower);
                float pulse = 0.7 + 0.3 * sin(_Time.y * _PulseSpeed * 6.2831);
                return half4(_Color.rgb * fade * pulse, 1.0);
            }
            ENDHLSL
        }
    }
}
