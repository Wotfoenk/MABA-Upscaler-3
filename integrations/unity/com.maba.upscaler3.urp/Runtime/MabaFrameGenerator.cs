// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Maba3.Urp
{
    /// <summary>
    /// Draws the frame between the newest real one and the next, from the newest real image and its motion. It keeps the
    /// motion of every real frame; the image is the caller's, and so is the presentation.
    /// </summary>
    public sealed class MabaFrameGenerator : IDisposable
    {
        private const int k_KeepMotionPass = 1;

        private static readonly int s_Motion = Shader.PropertyToID("_MabaMotion");
        private static readonly int s_MotionSize = Shader.PropertyToID("_MabaMotionSize");
        private static readonly int s_ImageSize = Shader.PropertyToID("_MabaImageSize");
        private static readonly int s_Ahead = Shader.PropertyToID("_MabaAhead");
        private static readonly int s_Depth = Shader.PropertyToID("_MabaDepth");

        private readonly KeepMotionPass m_Pass;

        public MabaFrameGenerator()
        {
            Material = CoreUtils.CreateEngineMaterial(GraphicsSettings.GetRenderPipelineSettings<MabaUrpResources>().FrameGen);
            m_Pass = new KeepMotionPass(Material);
        }

        /// <summary>Its first pass draws the generated frame through Blitter, the newest real image as the source.</summary>
        public Material Material { get; }

        /// <summary>False until a real frame has been kept; nothing can be generated before.</summary>
        public bool HasMotion => m_Pass.Motion != null;

        /// <summary>Call it in RenderPipelineManager.beginCameraRendering for every real frame of the camera.</summary>
        public void KeepMotion(UniversalAdditionalCameraData camera) => camera.scriptableRenderer.EnqueuePass(m_Pass);

        /// <summary>Call it before drawing. ahead: which part of the real interval after the newest real frame, 0.5 for 2x.</summary>
        public void Prepare(Vector2Int imageSize, float ahead)
        {
            Material.SetTexture(s_Motion, m_Pass.Motion);
            Material.SetVector(s_MotionSize, new Vector4(m_Pass.Motion.rt.width, m_Pass.Motion.rt.height));
            Material.SetVector(s_ImageSize, new Vector4(imageSize.x, imageSize.y, 1f / imageSize.x, 1f / imageSize.y));
            Material.SetFloat(s_Ahead, ahead);
        }

        public void Dispose()
        {
            m_Pass.Dispose();
            CoreUtils.Destroy(Material);
        }

        private sealed class KeepMotionPass : ScriptableRenderPass, IDisposable
        {
            private readonly Material m_Material;

            private sealed class PassData
            {
                public Material material;
                public TextureHandle motion;
                public TextureHandle depth;
            }

            public KeepMotionPass(Material material)
            {
                m_Material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Motion);
            }

            public RTHandle Motion { get; private set; }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                TextureDesc desc = renderGraph.GetTextureDesc(resources.motionVectorColor);
                if (Motion == null || Motion.rt.width != desc.width || Motion.rt.height != desc.height)
                {
                    Motion?.Release();
                    Motion = RTHandles.Alloc(desc.width, desc.height, GraphicsFormat.R16G16B16A16_SFloat, name: "_MabaMotion");
                }

                using IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("MABA Keep Motion", out PassData data);
                data.material = m_Material;
                data.motion = resources.motionVectorColor;
                data.depth = resources.cameraDepth;
                builder.UseTexture(data.motion);
                builder.UseTexture(data.depth);
                builder.SetRenderAttachment(renderGraph.ImportTexture(Motion,
                    new ImportResourceParams { clearOnFirstUse = false, discardOnLastUse = false }), 0, AccessFlags.WriteAll);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    data.material.SetTexture(s_Depth, data.depth, RenderTextureSubElement.Depth);
                    Blitter.BlitTexture(context.cmd, data.motion, new Vector4(1, 1, 0, 0), data.material, k_KeepMotionPass);
                });
            }

            public void Dispose()
            {
                Motion?.Release();
                Motion = null;
            }
        }
    }
}
