using System.Runtime.CompilerServices;
using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SnivelerCode.GpuAnimation.Runtime.Utils
{
    public static class AnimatorUtils
    {
        public static readonly int AnimBufferLbs = ShaderPropertyIDs.AnimBufferLBS;
        public static readonly int AnimBufferState = ShaderPropertyIDs.AnimBufferState;

        private static readonly DummyBuffer _buffer = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float3x4 Compress(this in Matrix4x4 matrix)
        {
            return new float3x4(
                matrix.m00, matrix.m01, matrix.m02, matrix.m03,
                matrix.m10, matrix.m11, matrix.m12, matrix.m13,
                matrix.m20, matrix.m21, matrix.m22, matrix.m23
            );
        }

        public static void InitDummyBuffer()
        {
            _buffer.Release();
            _buffer.Init();
        }

        public static void SetDummyBuffer() => _buffer.Set();
        public static void SetDummyBuffer(in GpuInstanceAnimState state) => _buffer.Set(in state);
        public static void ReleaseDummyBuffer() => _buffer.Release();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Decompress(this in float3x4 matrix)
        {
            return new float4x4(
                new float4(matrix.c0, 0f),
                new float4(matrix.c1, 0f),
                new float4(matrix.c2, 0f),
                new float4(matrix.c3, 1f)
            );
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static AnimatorParamBuilder Value(this byte index, float value) => new(index, value);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float4x4 Lerp(this in float4x4 a, in float4x4 b, float t)
        {
            return new float4x4(
                math.lerp(a.c0, b.c0, t),
                math.lerp(a.c1, b.c1, t),
                math.lerp(a.c2, b.c2, t),
                math.lerp(a.c3, b.c3, t)
            );
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Play(this ref AnimatorData data, byte anim, float crossFade = 0.15f)
        {
            data.Index = anim;
            data.Time = 0f;
            data.Frame = 0;
            data.PrevFrame = 0;
        }
    }

    public readonly struct AnimatorParamBuilder
    {
        private readonly byte _id;
        private readonly float _value;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AnimatorParamBuilder(byte id, float value)
        {
            _id = id;
            _value = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(DynamicBuffer<AnimatorParameterData> buffer) =>
            buffer[_id] = new AnimatorParameterData {Value = _value};
    }
}
