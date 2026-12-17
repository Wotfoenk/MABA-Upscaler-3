// MABA's temporal super-resolution behind Unity's upscaler interface (URP 17.3+, scripting define ENABLE_UPSCALER_FRAMEWORK).
// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
#if ENABLE_UPSCALER_FRAMEWORK
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Maba3.Urp
{
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoad]
#endif
    internal static class MabaTsrRegistration
    {
        static MabaTsrRegistration() => Register();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => UpscalerRegistry.Register<MabaTsrUpscaler, MabaTsrOptions>(MabaTsrUpscaler.Name);
    }

    /// <summary>
    /// One fullscreen pass at output resolution writes the shown image, the new history and its depth; an optional second one
    /// sharpens the shown image.
    /// </summary>
    public sealed class MabaTsrUpscaler : AbstractUpscaler, IDisposable
    {
        public const string Name = "MABA Upscaler 3 (temporal)";

        private const float k_SharpnessScale = 0.12f; // MABA's: the setting 0..1 to the strength of the kernel
        private const string k_DilateKeyword = "_MABA_DILATE";
        private const string k_CubicKeyword = "_MABA_CUBIC_HISTORY";

        private static readonly int s_History = Shader.PropertyToID("_MabaHistory");
        private static readonly int s_Depth = Shader.PropertyToID("_MabaDepth");
        private static readonly int s_PrevDepth = Shader.PropertyToID("_MabaPrevDepth");
        private static readonly int s_Velocity = Shader.PropertyToID("_MabaVelocity");
        private static readonly int s_Params = Shader.PropertyToID("_MabaParams");
        private static readonly int s_Region = Shader.PropertyToID("_MabaRegion");
        private static readonly int s_OutInfo = Shader.PropertyToID("_MabaOutInfo");
        private static readonly int s_Jitter = Shader.PropertyToID("_MabaJitter");
        private static readonly int s_Sharpness = Shader.PropertyToID("_MabaSharpness");

        private readonly MabaTsrOptions m_Options;
        private readonly MabaTsrHistory.Cameras m_Histories = new MabaTsrHistory.Cameras();
        private Material m_Material;
        private Vector2 m_Jitter;

        private sealed class PassData
        {
            public Material material;
            public TextureHandle color;
            public TextureHandle depth;
            public TextureHandle velocity;
            public TextureHandle history;
            public TextureHandle historyDepth;
        }

        [UnityEngine.Scripting.Preserve] // called by reflection only, a stripped player would lose it
        public MabaTsrUpscaler(MabaTsrOptions options)
        {
            m_Options = options ? options : ScriptableObject.CreateInstance<MabaTsrOptions>(); // the URP asset has none yet
        }

        public override string GetName() => Name;
        public override UpscalerOptions GetOptions() => m_Options;
        public override bool IsTemporalUpscaler() => true;

        public override void CalculateJitter(int frameIndex, out Vector2 jitter, out bool allowScaling)
        {
            int phase = frameIndex % m_Options.phases + 1;
            jitter = m_Jitter = new Vector2(HaltonSequence.Get(phase, 2) - 0.5f, HaltonSequence.Get(phase, 3) - 0.5f);
            allowScaling = false;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UpscalingIO io = frameData.Get<UpscalingIO>();
            if (m_Material == null)
                m_Material = CoreUtils.CreateEngineMaterial(GraphicsSettings.GetRenderPipelineSettings<MabaUrpResources>().Tsr);

            Vector2Int output = io.postUpscaleResolution;
            MabaTsrHistory history = m_Histories.Of(frameData.Get<UniversalCameraData>().camera, io.frameIndex);
            bool continues = history.Advance(output, io.frameIndex) && !io.resetHistory && io.motionVectorColor.IsValid();

            m_Material.SetVector(s_Params, new Vector4(0f, m_Options.depthTolerance, continues ? 0f : 1f, m_Options.clipGamma));
            m_Material.SetVector(s_Region, new Vector4(io.preUpscaleResolution.x, io.preUpscaleResolution.y));
            m_Material.SetVector(s_OutInfo, new Vector4(output.x, output.y, 1f / output.x, 1f / output.y));
            m_Material.SetVector(s_Jitter, m_Jitter);
            m_Material.SetFloat(s_Sharpness, m_Options.sharpness * k_SharpnessScale);
            CoreUtils.SetKeyword(m_Material, k_DilateKeyword, m_Options.dilate);
            CoreUtils.SetKeyword(m_Material, k_CubicKeyword, m_Options.cubicHistory);

            TextureDesc desc = io.cameraColor.GetDescriptor(renderGraph);
            desc.width = output.x;
            desc.height = output.y;
            desc.msaaSamples = MSAASamples.None;
            desc.clearBuffer = false;
            desc.useMipMap = false;
            desc.name = "_MabaShown";
            TextureHandle shown = renderGraph.CreateTexture(desc);

            var keep = new ImportResourceParams { clearOnFirstUse = false, discardOnLastUse = false };
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("MABA TSR Resolve", out PassData data))
            {
                data.material = m_Material;
                data.color = io.cameraColor;
                data.depth = io.cameraDepth;
                data.velocity = io.motionVectorColor.IsValid() ? io.motionVectorColor : renderGraph.defaultResources.blackTexture;
                data.history = renderGraph.ImportTexture(history.PreviousColor, keep);
                data.historyDepth = renderGraph.ImportTexture(history.PreviousDepth, keep);
                builder.UseTexture(data.color);
                builder.UseTexture(data.depth);
                builder.UseTexture(data.velocity);
                builder.UseTexture(data.history);
                builder.UseTexture(data.historyDepth);
                builder.SetRenderAttachment(shown, 0, AccessFlags.WriteAll);
                builder.SetRenderAttachment(renderGraph.ImportTexture(history.Color, keep), 1, AccessFlags.WriteAll);
                builder.SetRenderAttachment(renderGraph.ImportTexture(history.Depth, keep), 2, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    data.material.SetTexture(s_Depth, data.depth, RenderTextureSubElement.Depth);
                    data.material.SetTexture(s_Velocity, data.velocity);
                    data.material.SetTexture(s_History, data.history);
                    data.material.SetTexture(s_PrevDepth, data.historyDepth);
                    Blitter.BlitTexture(context.cmd, data.color, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            if (m_Options.sharpness > 0f)
            {
                desc.name = "_MabaSharpened";
                TextureHandle sharpened = renderGraph.CreateTexture(desc);
                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("MABA TSR Sharpen", out PassData data))
                {
                    data.material = m_Material;
                    data.color = shown;
                    builder.UseTexture(shown);
                    builder.SetRenderAttachment(sharpened, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, data.color, new Vector4(1, 1, 0, 0), data.material, 1));
                }

                shown = sharpened;
            }

            io.cameraColor = shown;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Histories.Dispose();
        }
    }
}
#endif
