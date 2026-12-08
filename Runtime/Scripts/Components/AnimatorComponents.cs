using System.Runtime.InteropServices;
using Unity.Entities;

namespace SnivelerCode.GpuAnimation.Runtime.Components
{
    [StructLayout(LayoutKind.Sequential)]
    public struct SceneAnimatorConfigData : IComponentData
    {
        public BlobAssetReference<GpuBlobAnimationAsset> Blob;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AnimatorData : IComponentData
    {
        public float Time;
        public ushort Frame;
        public ushort PrevFrame;
        public byte Index;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GpuInstanceAnimState
    {
        public uint FrameA0;
        public uint FrameA1;
        public float LerpA;
        public uint Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AnimatorGpuIndex : ICleanupComponentData
    {
        public ushort Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AnimatorIndexState : IComponentData
    {
        public ushort Value;
    }

    [InternalBufferCapacity(4)]
    [StructLayout(LayoutKind.Sequential)]
    public struct AnimatorParameterData : IBufferElementData
    {
        public float Value;
    }

    public struct AnimatorLodTag : IComponentData, IEnableableComponent
    {
    }
}
