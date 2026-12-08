using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Mathematics;
using UnityEngine;

namespace SnivelerCode.GpuAnimation.Runtime.Utils
{
    internal sealed class DummyBuffer
    {
        private static readonly float3x4[] _emptyMatrices = {float3x4.zero, float3x4.zero};
        private readonly GpuInstanceAnimState[] _stateStaging = new GpuInstanceAnimState[2];
        private GraphicsBuffer _buffer;
        private GraphicsBuffer _stateBuffer;

        public void Init()
        {
            if (_buffer == null || !_buffer.IsValid())
            {
                _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 2, 48);
                _buffer.SetData(_emptyMatrices);
                Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferLbs, _buffer);
            }

            if (_stateBuffer == null || !_stateBuffer.IsValid())
            {
                _stateBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 2, 16);
                _stateStaging[0] = default;
                _stateStaging[1] = default;
                _stateBuffer.SetData(_stateStaging);
                Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferState, _stateBuffer);
            }
        }

        public void Release()
        {
            if (_buffer != null)
            {
                Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferLbs, (GraphicsBuffer) null);
                if (_buffer.IsValid()) _buffer.Dispose();
                _buffer = null;
            }

            if (_stateBuffer != null)
            {
                Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferState, (GraphicsBuffer) null);
                if (_stateBuffer.IsValid()) _stateBuffer.Dispose();
                _stateBuffer = null;
            }
        }

        public void Set()
        {
            Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferLbs, _buffer);
            Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferState, _stateBuffer);
        }

        public void Set(in GpuInstanceAnimState data)
        {
            if (_stateBuffer == null || !_stateBuffer.IsValid()) return;
            _stateStaging[0] = default;
            _stateStaging[1] = data;
            _stateBuffer.SetData(_stateStaging);
            Shader.SetGlobalBuffer(AnimatorUtils.AnimBufferState, _stateBuffer);
        }
    }
}
