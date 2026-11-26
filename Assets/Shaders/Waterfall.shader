Shader "Ferry/Waterfall"
{
    Properties
    {
        _Color ("Water", Color) = (.30, .48, .64, 1)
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
                float y = uv.y + _Time.y * .78;
                float ribbons = sin(uv.x * 83 + sin(y * 9.1) * .65) * .5 + .5;
                float streaks = pow(saturate(sin(uv.x * 230 + sin(y * 27) * 1.2)), 4);
                float foam = (1 - smoothstep(0, .16, uv.y)) * (.6 + .4 * sin(y * 33 + uv.x * 39));
                float edges = smoothstep(0, .15, min(uv.x, 1 - uv.x)) * smoothstep(0, .06, uv.y);
                half3 color = _Color.rgb * (.60 + ribbons * .50 + streaks * .85 + foam * 1.2);
                return half4(MixFog(color, i.fog), edges * (.66 + .28 * ribbons));
            }
            ENDHLSL
        }
    }
}
