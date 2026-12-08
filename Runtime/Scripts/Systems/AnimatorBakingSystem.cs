using SnivelerCode.GpuAnimation.Runtime.Components;
using SnivelerCode.GpuAnimation.Runtime.Utils;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace SnivelerCode.GpuAnimation.Runtime.Systems
{
    [WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
    [UpdateInGroup(typeof(PostBakingSystemGroup), OrderLast = true)]
    public partial struct AnimatorBakingSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SceneAnimatorConfigData>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var sceneConfig = SystemAPI.GetSingleton<SceneAnimatorConfigData>();
            if (!sceneConfig.Blob.IsCreated)
            {
                AnimatorLogger.ErrorManaged("Scene Renderer doesn't initialised");
                return;
            }

            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            ref var blobData = ref sceneConfig.Blob.Value;
            int hashesLength = blobData.Hashes.Length;
            var hashesLookup = new NativeHashMap<ulong, uint>(math.max(hashesLength, 16), Allocator.Temp);
            for (int i = 0; i < hashesLength; i++)
            {
                hashesLookup[blobData.Hashes[i]] = blobData.Offsets[i];
            }

            int entityCount = 0;
            foreach (var data in SystemAPI.Query<RefRW<BlobAnimatorData>>()
                         .WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities))
            {
                ulong matricesHash = data.ValueRO.Value.Value.MatricesHash;
                if (!hashesLookup.TryGetValue(matricesHash, out uint offset)) continue;
                data.ValueRW.Offset = offset;
                entityCount++;
            }

            AnimatorLogger.LogManaged($"Matrices Count: {hashesLookup.Count}");
            AnimatorLogger.LogManaged($"Entity Updated: {entityCount}");

            int lodsCount = 0;
            var defaultColor = new SnivelerMaterialBaseColor {Value = new float4(1f, 1f, 1f, 1f)};
            foreach ((RefRO<MeshLODComponent> _, Entity entity) in SystemAPI.Query<RefRO<MeshLODComponent>>()
                         .WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities)
                         .WithEntityAccess())
            {
                ecb.AddComponent(entity, defaultColor);
                ecb.AddComponent<AnimatorLodTag>(entity);
                ecb.SetComponentEnabled<AnimatorLodTag>(entity, false);
                ecb.AddComponent<SnivelerInstanceID>(entity);

                lodsCount++;
            }

            AnimatorLogger.LogManaged($"Total LODs processed: {lodsCount}");

            ecb.Playback(state.EntityManager);
            hashesLookup.Dispose();
        }
    }
}
