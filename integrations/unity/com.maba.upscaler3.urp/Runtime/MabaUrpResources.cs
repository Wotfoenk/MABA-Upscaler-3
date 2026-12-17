// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Maba3.Urp
{
    /// <summary>The shaders of the package. The Graphics settings hold them, so a build includes them.</summary>
    [Serializable]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [HideInInspector]
    public sealed class MabaUrpResources : IRenderPipelineResources
    {
        [SerializeField, HideInInspector] int m_Version;
        [SerializeField, ResourcePath("Shaders/MabaTsrUrp.shader")] Shader m_Tsr;
        [SerializeField, ResourcePath("Shaders/MabaFrameGenUrp.shader")] Shader m_FrameGen;

        int IRenderPipelineGraphicsSettings.version => m_Version;
        bool IRenderPipelineGraphicsSettings.isAvailableInPlayerBuild => true;

        public Shader Tsr
        {
            get => m_Tsr;
            set => this.SetValueAndNotify(ref m_Tsr, value);
        }

        public Shader FrameGen
        {
            get => m_FrameGen;
            set => this.SetValueAndNotify(ref m_FrameGen, value);
        }
    }
}
