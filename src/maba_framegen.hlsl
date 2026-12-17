//==============================================================================================
// MABA Frame Gen (2x) - extrapolated frame generation, engine-neutral HLSL core. Canonical: src/.
//
// Copyright 2026 MABA Studios (owner: Muhammad Affan Bin Adnan)
// SPDX-License-Identifier: Apache-2.0
//
// Port of maba_framegen.frag.glsl, the build that follows PER-PIXEL motion vectors (camera and objects), unlike
// maba_fg_warp.hlsl, which re-projects camera motion only. See the GLSL file for the description of the algorithm.
//
// CONTRACT: the includer defines, before including this file,
//   float2 MabaFgVelocity(int2 texel)   surface motion in UV units over the last real interval, current UV minus
//                                       previous UV, camera and objects, unjittered
//   float  MabaFgDistance(int2 texel)   view distance of the newest real frame
//   float3 MabaFgColor(float2 uv)       newest real frame, bilinear, kept half a texel inside the image
// and with MABA_FG_HISTORY 1 (the true background where the previous real frame saw it) also
//   float  MabaFgPreviousDistance(int2 texel)
//   float3 MabaFgPreviousColor(float2 uv)
// The colour may have another resolution than the motion: everything is addressed by UV.
//==============================================================================================
#ifndef MABA_FRAMEGEN_HLSL
#define MABA_FRAMEGEN_HLSL

// The motion texture height the probe radius was tuned for; larger ones scale it up.
#ifndef MABA_FG_REF_HEIGHT
#define MABA_FG_REF_HEIGHT 480.0
#endif
// Texels of motion difference around a pixel above which the edge search runs.
#ifndef MABA_FG_THR
#define MABA_FG_THR 1.25
#endif
// How many of the 8 neighbourhood probe taps are read (the 4 cardinal ones come first).
#ifndef MABA_FG_PROBE_TAPS
#define MABA_FG_PROBE_TAPS 8
#endif
#ifndef MABA_FG_HISTORY
#define MABA_FG_HISTORY 0
#endif

static const float2 MabaFgProbe[8] =
{
    float2(6.0, 0.0), float2(-6.0, 0.0), float2(0.0, 6.0), float2(0.0, -6.0),
    float2(10.0, 10.0), float2(-10.0, 10.0), float2(10.0, -10.0), float2(-10.0, -10.0)
};

int2 MabaFgTexel(float2 uv, float2 size)
{
    return clamp(int2(uv * size), int2(0, 0), int2(size) - 1);
}

// uv: the pixel; size: texels of the motion and depth textures; h: how far ahead, 0.5 of a real interval for 2x.
float3 MabaFrameGen(float2 uv, float2 size, float h)
{
    float radius = max(size.y / MABA_FG_REF_HEIGHT, 1.0);

    // Probe the neighbourhood for the fastest and the slowest motion around this pixel.
    float2 vc = MabaFgVelocity(MabaFgTexel(uv, size));
    float2 vmax = vc;
    float2 vmin = vc;
    float mmax = dot(vc, vc);
    float mmin = mmax;
    [unroll] for (int i = 0; i < MABA_FG_PROBE_TAPS; i++)
    {
        float2 v = MabaFgVelocity(MabaFgTexel(saturate(uv + MabaFgProbe[i] * (radius / size)), size));
        float m = dot(v, v);
        vmax = m > mmax ? v : vmax;
        mmax = max(m, mmax);
        vmin = m < mmin ? v : vmin;
        mmin = min(m, mmin);
    }

    [branch] if (length((vmax - vmin) * size) * h < MABA_FG_THR)
    {
        // Smooth motion: pull from where this surface was, refined once.
        float2 s = saturate(uv - h * vc);
        s = saturate(uv - h * MabaFgVelocity(MabaFgTexel(s, size)));
        return MabaFgColor(s);
    }

    // Moving edges: sample velocities along the fast motion. Each velocity proposes a source position, which is valid
    // only if the surface found there really moves with that velocity. The nearest valid surface wins.
    float bestDistance = 1e30;
    float2 bestSource = uv;
    [unroll] for (int j = 0; j < 5; j++)
    {
        float2 v = j == 0 ? vc : MabaFgVelocity(MabaFgTexel(saturate(uv - 0.5 * j * h * vmax), size));
        float2 s = saturate(uv - h * v);
        int2 t = MabaFgTexel(s, size);
        if (length((MabaFgVelocity(t) - v) * size) * h < 1.0)
        {
            float d = MabaFgDistance(t);
            bestSource = d < bestDistance ? s : bestSource;
            bestDistance = min(d, bestDistance);
        }
    }

    [branch] if (bestDistance < 1e30)
        return MabaFgColor(bestSource);

    // Newly uncovered: background only, the farthest surface along the motion.
    float backDistance = -1.0;
    float2 back = uv;
    [unroll] for (int k = 0; k < 5; k++)
    {
        float2 p = saturate(uv - 0.5 * k * h * vmax);
        float d = MabaFgDistance(MabaFgTexel(p, size));
        back = d > backDistance ? p : back;
        backDistance = max(d, backDistance);
    }

#if MABA_FG_HISTORY
    // Try the previous real frame's view of it.
    float2 sp = uv - (1.0 + h) * MabaFgVelocity(MabaFgTexel(back, size));
    [branch] if (all(sp == saturate(sp)) && abs(MabaFgPreviousDistance(MabaFgTexel(sp, size)) - backDistance) < 0.1 * backDistance)
        return MabaFgPreviousColor(sp);
#endif
    return MabaFgColor(back);
}

#endif // MABA_FRAMEGEN_HLSL
