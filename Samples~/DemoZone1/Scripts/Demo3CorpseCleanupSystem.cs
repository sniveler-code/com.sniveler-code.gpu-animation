using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [BurstCompile]
    public partial struct Demo3CorpseCleanupSystem : ISystem
    {
        private EntityQuery _query;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<Demo3DeadData, LocalTransform>()
                .Build(ref state);

            state.RequireForUpdate(_query);
            state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var ecbSingleton = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();
            var ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);

            state.Dependency = new CleanupJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                CommandBuffer = ecb.AsParallelWriter()
            }.ScheduleParallel(_query, state.Dependency);
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        public partial struct CleanupJob : IJobEntity
        {
            public float DeltaTime;
            public EntityCommandBuffer.ParallelWriter CommandBuffer;

            private void Execute([ChunkIndexInQuery] int chunkIndex, Entity entity,
                ref Demo3DeadData data, ref LocalTransform transform)
            {
                float progress = data.Progress + DeltaTime;
                data.Progress = progress;
                if (progress < 5.0f) return;

                transform.Position.y -= DeltaTime;
                if (progress >= 7.0f)
                {
                    CommandBuffer.DestroyEntity(chunkIndex, entity);
                }
            }
        }
    }
}
