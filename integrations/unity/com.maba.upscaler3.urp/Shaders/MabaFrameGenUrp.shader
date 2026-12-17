// MABA Upscaler 3 - draws a generated frame: the newest real image moved half a frame ahead along URP's per-pixel
// motion vectors. Whoever presents the frame binds the textures and draws it with Blitter, see README.md.
// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
Shader "Hidden/MABA3/FrameGenUrp"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZTest Always ZWrite Off Blend Off

        Pass
        {
            Name "MABA Frame Gen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fragment _ _LINEAR_TO_SRGB_CONVERSION
            #pragma multi_compile_local_fragment _ _MABA_HISTORY
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // rg motion in UV, current minus previous; b view distance. _BlitTexture is the newest real image.
            Texture2D _MabaMotion;
            Texture2D _MabaPreviousMotion;
            Texture2D _MabaPreviousImage;
            float4 _MabaMotionSize;       // xy = texels of the motion texture
            float4 _MabaImageSize;        // zw = 1 / texels of the image
            float _MabaAhead;             // 0.5 = half a real interval

            float2 MabaFgVelocity(int2 p) { return _MabaMotion.Load(int3(p, 0)).rg; }
            float MabaFgDistance(int2 p) { return _MabaMotion.Load(int3(p, 0)).b; }
            float2 Inside(float2 uv) { return clamp(uv, 0.5 * _MabaImageSize.zw, 1.0 - 0.5 * _MabaImageSize.zw); }
            float3 MabaFgColor(float2 uv) { return _BlitTexture.SampleLevel(sampler_LinearClamp, Inside(uv), 0).rgb; }

            #ifdef _MABA_HISTORY
                #define MABA_FG_HISTORY 1
                float MabaFgPreviousDistance(int2 p) { return _MabaPreviousMotion.Load(int3(p, 0)).b; }
                float3 MabaFgPreviousColor(float2 uv) { return _MabaPreviousImage.SampleLevel(sampler_LinearClamp, Inside(uv), 0).rgb; }
            #endif
            #include "MabaFrameGen.hlsl"

            float4 Frag(Varyings input) : SV_Target
            {
                float3 c = MabaFrameGen(input.texcoord, _MabaMotionSize.xy, _MabaAhead);
            #ifdef _LINEAR_TO_SRGB_CONVERSION
                c = LinearToSRGB(c);
            #endif
                return float4(c, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MABA Keep Motion"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            Texture2D _MabaDepth;

            // Motion and distance in one half float texture, kept until the next frame. _BlitTexture is URP's motion.
            float4 Frag(Varyings input) : SV_Target
            {
                int3 p = int3(input.positionCS.xy, 0);
                float distance = 1.0 / max(_ZBufferParams.z * _MabaDepth.Load(p).r + _ZBufferParams.w, 1e-7);
                return float4(_BlitTexture.Load(p).rg, min(distance, 60000.0), 1.0);
            }
            ENDHLSL
        }
    }
}
