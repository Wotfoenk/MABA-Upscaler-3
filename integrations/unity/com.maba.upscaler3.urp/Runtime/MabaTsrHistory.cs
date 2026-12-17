// Copyright 2026 MABA Studios and contributors. SPDX-License-Identifier: Apache-2.0
#if ENABLE_UPSCALER_FRAMEWORK
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Maba3.Urp
{
    /// <summary>What a camera keeps between frames, at output resolution: colour with its weight, and depth.</summary>
    internal sealed class MabaTsrHistory : IDisposable
    {
        private const int k_IdleFrames = 30;

        private readonly RTHandle[] m_Color = new RTHandle[2];
        private readonly RTHandle[] m_Depth = new RTHandle[2];
        private Vector2Int m_Size;
        private int m_Current;
        private int m_LastFrame = -1;

        public RTHandle PreviousColor => m_Color[1 - m_Current];
        public RTHandle PreviousDepth => m_Depth[1 - m_Current];
        public RTHandle Color => m_Color[m_Current];
        public RTHandle Depth => m_Depth[m_Current];

        /// <summary>Moves on to the next frame. False if there is nothing to continue from.</summary>
        public bool Advance(Vector2Int size, int frame)
        {
            bool continues = m_Size == size && m_LastFrame >= 0;
            if (m_Size != size)
            {
                Dispose();
                m_Size = size;
                for (int i = 0; i < 2; i++)
                {
                    m_Color[i] = RTHandles.Alloc(size.x, size.y, GraphicsFormat.R16G16B16A16_SFloat, filterMode: FilterMode.Bilinear,
                        wrapMode: TextureWrapMode.Clamp, name: "_MabaHistory" + i);
                    m_Depth[i] = RTHandles.Alloc(size.x, size.y, GraphicsFormat.R32_SFloat, filterMode: FilterMode.Point,
                        wrapMode: TextureWrapMode.Clamp, name: "_MabaHistoryDepth" + i);
                }
            }

            m_LastFrame = frame;
            m_Current = 1 - m_Current;
            return continues;
        }

        public void Dispose()
        {
            for (int i = 0; i < 2; i++)
            {
                m_Color[i]?.Release();
                m_Depth[i]?.Release();
                m_Color[i] = m_Depth[i] = null;
            }

            m_Size = default;
            m_LastFrame = -1;
        }

        /// <summary>The histories of all cameras. One whose camera stopped rendering is released.</summary>
        internal sealed class Cameras : IDisposable
        {
            private readonly Dictionary<EntityId, MabaTsrHistory> m_Histories = new Dictionary<EntityId, MabaTsrHistory>();
            private readonly List<EntityId> m_Idle = new List<EntityId>();

            public MabaTsrHistory Of(Camera camera, int frame)
            {
                foreach (var pair in m_Histories)
                {
                    if (frame - pair.Value.m_LastFrame > k_IdleFrames)
                        m_Idle.Add(pair.Key);
                }

                foreach (EntityId id in m_Idle)
                {
                    m_Histories[id].Dispose();
                    m_Histories.Remove(id);
                }

                m_Idle.Clear();
                EntityId key = camera.GetEntityId();
                if (!m_Histories.TryGetValue(key, out MabaTsrHistory history))
                    m_Histories[key] = history = new MabaTsrHistory();
                return history;
            }

            public void Dispose()
            {
                foreach (MabaTsrHistory history in m_Histories.Values)
                    history.Dispose();
                m_Histories.Clear();
            }
        }
    }
}
#endif
