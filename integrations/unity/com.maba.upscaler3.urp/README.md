# MABA Upscaler 3 for URP

MABA's temporal super-resolution as an upscaler of the Universal Render Pipeline, and the frame generation shader that
follows per-pixel motion vectors. It does not need `com.maba.upscaler3`, the camera component for the built-in pipeline,
and shares no code with it but the HLSL cores.

What is different from the component:

| | `com.maba.upscaler3` | this package |
|---|---|---|
| Where it runs | after the camera, on its finished image in a render texture | inside URP's Render Graph, before post-processing |
| Colour | finished LDR | linear HDR, accumulated in a perceptual range |
| Motion | rebuilt from depth, camera only | URP's motion vectors, camera and objects |
| Frame generation | re-projects camera motion | moves every surface by its own motion |
| Asks of the project | a component on the camera | URP 17.3 (Unity 6000.3) or newer |

## The upscaler

1. Add the package. Add `ENABLE_UPSCALER_FRAMEWORK` to the scripting define symbols.
2. In the URP asset, choose *Upscaling Filter > MABA Upscaler 3 (temporal)* and a *Render Scale* below 1.
3. On the camera, choose *Anti-aliasing > Temporal (TAA)*. URP then jitters the camera and draws motion vectors; its own TAA pass
   is replaced by the upscaler.

**Player builds.** URP creates upscalers by reflection, and code stripping removes constructors nobody calls. This package keeps
its own. Unity's `STPIUpscaler`, which the define registers too, does not: with *Managed Stripping Level* High on IL2CPP (Unity
6000.4) every frame throws `Constructor on type 'STPIUpscaler' not found` and the screen stays black. Until Unity keeps it, add
`[UnityEngine.Scripting.Preserve]` to that constructor in an embedded copy of `com.unity.render-pipelines.core`, or a `link.xml`
in `Assets` (this way has not been tried here):

```xml
<linker>
  <assembly fullname="Unity.RenderPipelines.Core.Runtime">
    <type fullname="STPIUpscaler" preserve="all" />
  </assembly>
</linker>
```

| Option | Meaning |
|---|---|
| `sharpness` | Sharpening of the shown image in a second pass, 0 to 1. 0 removes the pass |
| `clipGamma` | Width of the colour clamp that rejects ghosts |
| `depthTolerance` | How much nearer the surface seen here last frame has to be to count as one that hid this one |
| `dilate` | Take motion and depth from the nearest surface of the 2x2 block |
| `cubicHistory` | Read the history with five taps instead of one: a little sharper in motion, 4 more reads per pixel |
| `phases` | Length of the jitter sequence |

### What it gains

PSNR in dB and SSIM against a reference with 16 samples per pixel, output 1600x720, a detailed city street: the mean of four
scenes with a camera that drives at 14 m/s and films 30 frames per second, and one scene at rest. Sharpening off.

| | moving, 50 % | moving, 70 % | at rest, 50 % | at rest, 70 % |
|---|---|---|---|---|
| the resolve without the two options below | 24.53 / 0.791 | 25.81 / 0.836 | 26.38 / 0.827 | 27.45 / 0.867 |
| **this package** | 25.10 / 0.799 | 26.22 / 0.840 | 27.51 / 0.864 | 28.24 / 0.889 |
| URP's STP | 25.01 / 0.803 | 25.83 / 0.832 | 27.58 / 0.866 | 27.92 / 0.886 |
| URP's TAA (High) at 100 % | 26.07 / 0.826 | | 29.62 / 0.902 | |

Two options of the core make the difference, both described at the top of `MabaTsr.hlsl`:

- `MABA_TSR_REJECT_HIDDEN`. The depth test compared the distance of last frame with that of this one, with a tolerance of
  1 %. A camera that moves forward comes nearer to everything: at 14 m/s and 30 fps the history of all that is nearer than
  47 m was dropped in every frame, and the picture was as jagged as without a history. Now only a nearer surface rejects.
- `MABA_TSR_STILL`. A line thinner than a texel is missing from the 2x2 texels around in some phases of the jitter, and the
  clamp erased it from the history. The clamp is wider for pixels that rest.

The resolve takes 12.8 cycles per output pixel on a Mali-G52 by Arm's offline compiler, the sharpening 4.9. Measured in a
game on a phone with a Mali-G52 MC2, output 1600x720, the whole frame in millions of GPU cycles (load times clock, the spread
of two runs):

| | 50 % | 70 % |
|---|---|---|
| bilinear, no anti-aliasing | 12.7 | 18.3 |
| URP's TAA, then bilinear | 15.5 - 17.6 | 22.5 |
| this package | 38 - 41 | 42 |
| this package, `sharpness` 0 and `dilate` off | 32.5 | 37 |
| URP's STP | 32.7 | 43.3 |

Both temporal upscalers are too dear for such a GPU: it has about 30 at 30 fps. Part of the difference is not the upscaler's own: after it,
post-processing runs at the output resolution. On an Adreno 750 at 2340x1080 the frame with the package at 50 - 70 % took no
more than one without it at 85 %.

Memory: two half float colour textures and two 32-bit depth textures at output resolution per camera (24 bytes per
pixel). They are released when the camera has not rendered for 30 frames.

## Frame generation

`MabaFrameGenerator` draws the frame half an interval ahead of the newest real one. Showing it is up to the project:
Unity has no API to present an image without a loop of the game.

```csharp
var generator = new MabaFrameGenerator();

// Every real frame, in RenderPipelineManager.beginCameraRendering:
generator.KeepMotion(cameraData);                 // UniversalAdditionalCameraData

// For a generated frame, with the newest real image (after post-processing, before the UI):
generator.Prepare(imageSize, 0.5f);
Blitter.BlitTexture(cmd, image, scaleBias, generator.Material, 0);
```

The image may have another resolution than the motion. Draw the UI after it. The shader extrapolates, so it adds no latency,
and what a moving object uncovers is filled with the background next to it.

## What is verified

- Runs in the Unity 6000.4 editor, URP 17.4, Play Mode on Windows with Direct3D 12: both passes of the upscaler, the kept
  motion, the generated frame.
- The shaders compile for Vulkan with glslc (`test/compile_shaders.ps1`, the core alone) and dxc.
- The upscaler runs in an IL2CPP player on Android with Vulkan, on a Mali-G52 MC2 and an Adreno 750. Only a scene at rest was
  looked at there.
- **Not run on a phone yet**: the frame generation.

## Limits

- One view: no XR.
- Transparent surfaces have no motion vectors in URP and are accumulated with the motion of what is behind them.

## Licence

Apache-2.0, see `LICENSE` and `NOTICE`. Based on MABA Upscaler 3, Copyright 2026 MABA Studios. The URP integration, the HLSL port
of the per-pixel frame generation and the options `MABA_TSR_ENCODE`, `MABA_TSR_DILATE`, `MABA_TSR_REJECT_HIDDEN`,
`MABA_TSR_STILL`, `MABA_TSR_HISTORY_CUBIC` and depth mode 2 of `MabaTsr.hlsl` are changes made in this fork.
