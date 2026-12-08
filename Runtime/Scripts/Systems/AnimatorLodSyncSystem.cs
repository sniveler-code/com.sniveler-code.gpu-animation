using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;

namespace SnivelerCode.GpuAnimation.Runtime.Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AnimatorProcessSystem))]
    [BurstCompile]
    public partial struct AnimatorLodSyncSystem : ISystem
    {
        private EntityQuery _query;
        private ComponentLookup<AnimatorGpuIndex> _rootIndicesLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<SnivelerInstanceID>()
                .WithAll<MeshLODComponent>()
                .WithDisabled<AnimatorLodTag>()
                .Build(ref state);

            _rootIndicesLookup = state.GetComponentLookup<AnimatorGpuIndex>(true);

            state.RequireForUpdate(_query);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            _rootIndicesLookup.Update(ref state);
            state.Dependency = new SyncIdJob
            {
                RootIndices = _rootIndicesLookup
            }.ScheduleParallel(_query, state.Dependency);
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, DisableSafetyChecks = true)]
        private partial struct SyncIdJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<AnimatorGpuIndex> RootIndices;

            private void Execute(ref SnivelerInstanceID id, in MeshLODComponent lod,
                EnabledRefRW<AnimatorLodTag> lodTag)
            {
                if (!RootIndices.TryGetComponent(lod.Group, out var rootIndex)) return;
                id.Value = rootIndex.Value;
                lodTag.ValueRW = true;
            }
        }
    }
}
