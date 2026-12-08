using System.Collections.Generic;
using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Hash128 = Unity.Entities.Hash128;

namespace SnivelerCode.GpuAnimation.Runtime.Authoring
{
    public sealed class AnimatorRendererAuthoring : MonoBehaviour
    {
        [SerializeField] private AnimatorMatricesAsset[] matrices;

        private sealed class SceneAnimatorBaker : Baker<AnimatorRendererAuthoring>
        {
            public override unsafe void Bake(AnimatorRendererAuthoring rendererAuthoring)
            {
                var inputMatrices = rendererAuthoring.matrices;
                if (inputMatrices == null || inputMatrices.Length == 0) return;

                var uniqueAssets = new List<AnimatorMatricesAsset>(inputMatrices.Length);
                var seenHashes = new HashSet<ulong>(inputMatrices.Length);
                int totalLbs = 0;

                for (int i = 0; i < inputMatrices.Length; i++)
                {
                    var a = inputMatrices[i];
                    if (a == null || a.MatricesLbs == null || a.MatricesLbs.Length == 0) continue;
                    DependsOn(a);
                    if (!seenHashes.Add(a.UniqueId)) continue;
                    uniqueAssets.Add(a);
                    totalLbs += a.MatricesLbs.Length;
                }

                if (uniqueAssets.Count == 0) return;

                using var builder = new BlobBuilder(Allocator.Temp);
                var entity = GetEntity(TransformUsageFlags.None);

                ref var root = ref builder.ConstructRoot<GpuBlobAnimationAsset>();
                var lbsArray = builder.Allocate(ref root.MatricesLbs, totalLbs);
                var offsets = builder.Allocate(ref root.Offsets, uniqueAssets.Count);
                var blobHashes = builder.Allocate(ref root.Hashes, uniqueAssets.Count);

                float3x4* dstBase = (float3x4*) lbsArray.GetUnsafePtr();
                uint currentOffsetLbs = 0;

                for (int i = 0; i < uniqueAssets.Count; i++)
                {
                    var matricesAsset = uniqueAssets[i];
                    offsets[i] = currentOffsetLbs;
                    blobHashes[i] = matricesAsset.UniqueId;

                    var src = matricesAsset.MatricesLbs;
                    int len = src.Length;
                    fixed (float3x4* srcPtr = src)
                    {
                        UnsafeUtility.MemCpy(dstBase + currentOffsetLbs, srcPtr, (long) len * sizeof(float3x4));
                    }

                    currentOffsetLbs += (uint) len;
                }

                var blobRef = builder.CreateBlobAssetReference<GpuBlobAnimationAsset>(Allocator.Persistent);

                AddBlobAsset(ref blobRef, out Hash128 _);
                AddComponent(entity, new SceneAnimatorConfigData {Blob = blobRef});
            }
        }
    }
}
