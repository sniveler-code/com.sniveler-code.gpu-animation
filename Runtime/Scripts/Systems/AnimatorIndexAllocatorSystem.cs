using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace SnivelerCode.GpuAnimation.Runtime.Systems
{
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [BurstCompile]
    public partial struct AnimatorIndexAllocatorSystem : ISystem
    {
        private NativeQueue<ushort> _freeIndices;
        private EntityQuery _cleanupQuery;
        private EntityQuery _allocateQuery;

        public void OnCreate(ref SystemState state)
        {
            _freeIndices = new NativeQueue<ushort>(Allocator.Persistent);

            _cleanupQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<AnimatorGpuIndex>()
                .WithNone<AnimatorData>()
                .Build(ref state);

            _allocateQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<AnimatorData>()
                .WithNone<AnimatorGpuIndex>()
                .Build(ref state);

            state.EntityManager.AddComponentData(state.SystemHandle,
                new AnimatorIndexState {Value = 0});

            state.RequireForUpdate<AnimatorIndexState>();
            state.RequireForUpdate<EndInitializationEntityCommandBufferSystem.Singleton>();
            state.RequireAnyForUpdate(_cleanupQuery, _allocateQuery);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            if (_freeIndices.IsCreated) _freeIndices.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecb = SystemAPI.GetSingleton<EndInitializationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);

            if (!_cleanupQuery.IsEmptyIgnoreFilter)
            {
                state.Dependency = new CleanupIndicesJob
                {
                    FreeIndices = _freeIndices,
                    Ecb = ecb
                }.Schedule(_cleanupQuery, state.Dependency);
            }

            if (!_allocateQuery.IsEmptyIgnoreFilter)
            {
                var indexStateLookup = SystemAPI.GetComponentLookup<AnimatorIndexState>();
                var indexStateEntity = SystemAPI.GetSingletonEntity<AnimatorIndexState>();

                state.Dependency = new AllocateIndicesJob
                {
                    FreeIndices = _freeIndices,
                    Ecb = ecb,
                    IndexStateLookup = indexStateLookup,
                    IndexStateEntity = indexStateEntity
                }.Schedule(_allocateQuery, state.Dependency);
            }
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, DisableSafetyChecks = true)]
        [WithNone(typeof(AnimatorData))]
        private partial struct CleanupIndicesJob : IJobEntity
        {
            public NativeQueue<ushort> FreeIndices;
            public EntityCommandBuffer Ecb;

            private void Execute(Entity entity, in AnimatorGpuIndex gpuIndex)
            {
                FreeIndices.Enqueue(gpuIndex.Value);
                Ecb.RemoveComponent<AnimatorGpuIndex>(entity);
            }
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, DisableSafetyChecks = true)]
        [WithAll(typeof(AnimatorData))]
        [WithNone(typeof(AnimatorGpuIndex))]
        private partial struct AllocateIndicesJob : IJobEntity
        {
            public NativeQueue<ushort> FreeIndices;
            public EntityCommandBuffer Ecb;
            public ComponentLookup<AnimatorIndexState> IndexStateLookup;
            public Entity IndexStateEntity;

            private void Execute(Entity entity)
            {
                var state = IndexStateLookup[IndexStateEntity];
                ushort index = FreeIndices.TryDequeue(out ushort reused) ? reused : state.Value++;
                IndexStateLookup[IndexStateEntity] = state;
                Ecb.AddComponent(entity, new AnimatorGpuIndex {Value = index});
            }
        }
    }
}
