Shader "Hidden/AnimeCS/Viewmodel Composite"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always Blend Off
        Pass
        {
            Name "Private depth"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CopyDepth
            #define USE_FULL_PRECISION_BLIT_TEXTURE
            #include "Packages/com.unity.render-pipelines.danbaidong/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float CopyDepth(Varyings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord, 0).r;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Depth masked HDR"
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Composite
            #include "Packages/com.unity.render-pipelines.danbaidong/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ViewmodelColor);
            TEXTURE2D_FLOAT(_ViewmodelDepth);
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                o.uv = GetFullScreenTriangleTexCoord(id);
                return o;
            }
            float4 Composite(Varyings input) : SV_Target
            {
                float depth = SAMPLE_TEXTURE2D_LOD(_ViewmodelDepth, sampler_PointClamp, input.uv, 0).r;
                if (depth == UNITY_RAW_FAR_CLIP_VALUE) discard;
                return SAMPLE_TEXTURE2D_LOD(_ViewmodelColor, sampler_PointClamp, input.uv, 0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Visible first-person shadow receivers"
            ZTest Equal
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.danbaidong/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS);
            }
            float4 Frag() : SV_Target { return 1; }
            ENDHLSL
        }
    }
}
