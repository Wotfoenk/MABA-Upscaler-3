// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
#if ENABLE_UPSCALER_FRAMEWORK
using UnityEngine;
using UnityEngine.Rendering;

namespace Maba3.Urp
{
    /// <summary>Settings of the upscaler, a sub-asset of the URP asset.</summary>
    public sealed class MabaTsrOptions : UpscalerOptions
    {
        [Tooltip("Sharpening of the shown image, a pass of its own. 0 = no pass. 0.5 is MABA's default.")]
        [Range(0f, 1f)] public float sharpness = 0.5f;

        [Tooltip("Width of the colour clamp that rejects ghosts. Lower rejects them harder.")]
        [Range(0.5f, 3f)] public float clipGamma = 1.25f;

        [Tooltip("How much nearer, relative to the distance, the surface seen here last frame has to be to count as one that hid this one.")]
        [Range(0.01f, 0.2f)] public float depthTolerance = 0.05f;

        [Tooltip("Take motion and depth from the nearest surface of the 2x2 block, so that the rim of a moving object keeps its history. 3 more depth reads per pixel.")]
        public bool dilate = true;

        [Tooltip("Read the history with five taps instead of one: a little sharper in motion, 4 more half float reads per pixel.")]
        public bool cubicHistory;

        [Tooltip("Length of the jitter sequence. MABA uses 16, enough down to a render scale of 0.7; 0.5 needs 32.")]
        [Range(4, 64)] public int phases = 16;
    }
}
#endif
