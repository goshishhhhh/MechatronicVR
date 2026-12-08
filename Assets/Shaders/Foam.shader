Shader "Ferry/Foam"
{
    Properties
    {
        _Color ("Tint", Color) = (0.85, 0.92, 1.0, 1)
        _Softness ("Edge softness", Range(0.2, 3)) = 1.4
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
                float2 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Softness;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = (Varyings)0;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 puv = (floor(i.uv * 8.0) + 0.5) / 8.0;
                float d = length(puv - 0.5) * 2.0;
                float stepped = floor(pow(saturate(1.0 - d), _Softness) * 3.0) / 3.0;
                if (stepped <= 0.01) discard;
                float alpha = stepped * i.color.a;
                half3 rgb = MixFog(_Color.rgb * i.color.rgb, i.fog);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
