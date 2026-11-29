Shader "LunarEscape/Launch Cloud Veil"
{
    Properties { _Density("Cloud passage", Range(0,1))=0 _FilmTime("Journey time", Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Density, _FilmTime;
            CBUFFER_END
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output Vert(Input input)
            {
                Output output; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex=TransformObjectToHClip(input.vertex.xyz); output.uv=input.uv; return output;
            }
            half4 Frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p=input.uv*float2(13,9)+float2(.21,-.16)*_FilmTime;
                float billows=.5+.22*sin(p.x+sin(p.y))+.16*sin(p.y*2.1-p.x*.3)+.1*sin(p.x*3.7+p.y*2.8);
                float density=saturate(.64+billows*.4)*_Density;
                return half4(lerp(half3(.61,.70,.77),half3(.95,.97,.99),billows),density*.93);
            }
            ENDHLSL
        }
    }
}
