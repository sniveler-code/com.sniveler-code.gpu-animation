using System.Runtime.InteropServices;
using Unity.Entities;
using Unity.Mathematics;

namespace SnivelerCode.GpuAnimation.Runtime.Components
{
    [StructLayout(LayoutKind.Sequential)]
    public struct BlobAnimatorData : IComponentData
    {
        public BlobAssetReference<BlobAnimatorAsset> Value;
        public uint Offset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlobAnimatorAsset
    {
        public ulong MatricesHash;
        public BlobArray<BlobAnimationAsset> Animations;
        public uint TriggerMask;
        public byte BoneCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlobAnimationAsset
    {
        public BlobArray<BlobTransitionAsset> Transitions;
        public uint Start;
        public float Speed;
        public ushort Frames;
        public byte Fps;
        public bool Loop;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlobTransitionAsset
    {
        public BlobArray<BlobConditionAsset> Conditions;
        public ushort Start;
        public byte Index;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlobConditionAsset
    {
        public float Threshold;
        public byte Parameter;
        public byte Mode;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GpuBlobAnimationAsset
    {
        public BlobArray<float3x4> MatricesLbs;
        public BlobArray<uint> Offsets;
        public BlobArray<ulong> Hashes;
    }
}
