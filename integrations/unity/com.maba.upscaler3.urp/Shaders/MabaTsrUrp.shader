// MABA Upscaler 3 - the temporal super-resolution as a pass of URP: linear HDR colour before post-processing, URP's
// per-pixel motion vectors and its reversed depth. Runs at OUTPUT resolution.
// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
Shader "Hidden/MABA3/TsrUrp"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    // The accumulation works in a perceptual [0,1] range: a bright sample does not outweigh its neighbours, and the
    // clamp to the neighbourhood is even from the shadows to the lights.
    float3 MabaEncode(float3 c)
    {
        c = max(c, 0.0);
        return sqrt(c / (1.0 + max(c.r, max(c.g, c.b))));
    }

    float3 MabaDecode(float3 c)
    {
        c = min(c * c, 0.995);
        return c / (1.0 - max(c.r, max(c.g, c.b)));
    }

    #define MABA_TSR_ENCODE(c) MabaEncode(c)
    #define MABA_TSR_DEPTH_MODE 2
    #define MABA_TSR_LINEAR_DEPTH(d) (1.0 / max(_ZBufferParams.z * (d) + _ZBufferParams.w, 1e-7))
    #define MABA_TSR_VELOCITY_TEX 1
    #define MABA_TSR_REJECT_HIDDEN 1
    #define MABA_TSR_STILL 0.1
    #define MABA_TSR_MOTION_K 0.1
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZTest Always ZWrite Off Blend Off

        Pass
        {
            Name "MABA TSR Resolve"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_local_fragment _ _MABA_DILATE
            #pragma multi_compile_local_fragment _ _MABA_CUBIC_HISTORY
            #ifdef _MABA_DILATE
                #define MABA_TSR_DILATE 1
            #endif
            #ifdef _MABA_CUBIC_HISTORY
                #define MABA_TSR_HISTORY_CUBIC 1
            #endif
            #include "MabaTsr.hlsl"

            Texture2D _MabaHistory;       // output resolution: rgb encoded colour, a = weight
            Texture2D _MabaDepth;         // this frame's depth, render resolution
            Texture2D _MabaPrevDepth;     // last frame's depth, output resolution, negative where the surface moved
            Texture2D _MabaVelocity;      // current UV minus previous UV
            float4 _MabaParams;           // y depth tolerance, z reset, w clip gamma
            float4 _MabaRegion;           // xy = render size in texels
            float4 _MabaOutInfo;          // xy = output size, zw = 1 / output size
            float4 _MabaJitter;           // xy = this frame's jitter in render texels

            struct Out
            {
                float4 shown : SV_Target0;
                float4 hist : SV_Target1;
                float depth : SV_Target2;
            };

            Out Frag(Varyings input)
            {
                MabaTsrOut r = MabaTsrResolve(_BlitTexture, _MabaHistory, _MabaDepth, _MabaPrevDepth, _MabaVelocity,
                    sampler_LinearClamp, input.positionCS.xy, _MabaParams, float2(0, 0), _MabaRegion.xy, _MabaOutInfo,
                    _MabaJitter.xy, float2(0, 0));
                Out o;
                o.shown = float4(MabaDecode(r.shown.rgb), 1.0);
                o.hist = r.hist;
                o.depth = r.depth;
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "MABA TSR Sharpen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            float4 _MabaOutInfo;
            float _MabaSharpness;

            float3 Load(int2 p)
            {
                return MabaEncode(_BlitTexture.Load(int3(clamp(p, int2(0, 0), int2(_MabaOutInfo.xy) - 1), 0)).rgb);
            }

            // MabaTsrPresent of the core, in the encoded range.
            float4 Frag(Varyings input) : SV_Target
            {
                int2 p = int2(input.positionCS.xy);
                float3 c = Load(p), n = Load(p + int2(0, 1)), s = Load(p - int2(0, 1)), e = Load(p + int2(1, 0)), w = Load(p - int2(1, 0));
                float3 lo = min(min(min(n, s), min(e, w)), c);
                float3 hi = max(max(max(n, s), max(e, w)), c);
                return float4(MabaDecode(clamp(c + _MabaSharpness * (4.0 * c - n - s - e - w), lo, hi)), 1.0);
            }
            ENDHLSL
        }
    }
}
