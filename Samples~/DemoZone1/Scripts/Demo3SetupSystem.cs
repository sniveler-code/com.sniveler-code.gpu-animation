using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [BurstCompile]
    public partial struct Demo3SetupSystem : ISystem
    {
        private EntityQuery _query;
        private ComponentLookup<Demo3CombatData> _configLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<MeshLODComponent, AnimatorLodTag>()
                .WithAllRW<Demo3SpawnerTag>()
                .Build(ref state);

            _configLookup = state.GetComponentLookup<Demo3CombatData>(true);

            state.RequireForUpdate(_query);
            state.RequireForUpdate<BeginInitializationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecbSingleton = SystemAPI.GetSingleton<BeginInitializationEntityCommandBufferSystem.Singleton>();
            var ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);

            _configLookup.Update(ref state);

            state.Dependency = new ProcessSetupJob
            {
                CommandBuffer = ecb.AsParallelWriter(),
                Configs = _configLookup
            }.ScheduleParallel(_query, state.Dependency);
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, DisableSafetyChecks = true)]
        public partial struct ProcessSetupJob : IJobEntity
        {
            public EntityCommandBuffer.ParallelWriter CommandBuffer;
            [ReadOnly] public ComponentLookup<Demo3CombatData> Configs;

            private void Execute([ChunkIndexInQuery] int chunkIndex, Entity entity,
                in MeshLODComponent lod, EnabledRefRW<Demo3SpawnerTag> spawnerTag)
            {
                if (!Configs.TryGetComponent(lod.Group, out var config)) return;
                spawnerTag.ValueRW = false;
                CommandBuffer.AddComponent(chunkIndex, entity, new Demo3MaterialEmissionColor
                {
                    Value = config.Team switch
                    {
                        Demo3Faction.Red => new float4(4f, 0.1f, 0f, 1f),
                        Demo3Faction.Blue => new float4(1f, 1f, 4f, 1f),
                        _ => new float4(0f, 0.1f, 0f, 1f)
                    }
                });
            }
        }
    }
}
