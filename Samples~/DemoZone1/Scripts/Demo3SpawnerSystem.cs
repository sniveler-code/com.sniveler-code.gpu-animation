using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [BurstCompile]
    public partial struct Demo3SpawnerSystem : ISystem
    {
        private EntityQuery _query;
        private uint _seedCounter;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _seedCounter = 1u;
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<LocalTransform>()
                .WithAllRW<Demo3SpawnerData>()
                .Build(ref state);

            state.RequireForUpdate(_query);
            state.RequireForUpdate<Demo3BattleData>();
            state.RequireForUpdate<EndInitializationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var buffer = SystemAPI.GetSingleton<EndInitializationEntityCommandBufferSystem.Singleton>();
            var commandBuffer = buffer.CreateCommandBuffer(state.WorldUnmanaged);
            _seedCounter += 10007u;

            state.Dependency = new ProgressJob
            {
                CommandBuffer = commandBuffer.AsParallelWriter(),
                RandomSeed = _seedCounter,
                DeltaTime = SystemAPI.Time.DeltaTime
            }.ScheduleParallel(_query, state.Dependency);
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        public partial struct ProgressJob : IJobEntity
        {
            public uint RandomSeed;
            public EntityCommandBuffer.ParallelWriter CommandBuffer;
            public float DeltaTime;

            private void Execute([ChunkIndexInQuery] int chunkIndex, [EntityIndexInQuery] int entityIndex,
                in LocalTransform transform, ref Demo3SpawnerData data)
            {
                data.Progress += DeltaTime;
                if (data.Progress < data.SpawnTime) return;
                data.Progress = 0f;

                int count = data.Count;
                var entities = new NativeArray<Entity>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                CommandBuffer.Instantiate(chunkIndex, data.Prefab, entities);

                int columns = math.max(1, (int) data.Columns);
                int rows = (count + columns - 1) / columns;
                float spacing = data.Spacing;
                float offsetX = (columns - 1) * spacing * 0.5f;
                float offsetZ = (rows - 1) * spacing * 0.5f;
                var rnd = Random.CreateFromIndex(RandomSeed + (uint) entityIndex * 4099u);

                for (int i = 0; i < count; i++)
                {
                    var entity = entities[i];
                    int column = i % columns;
                    int row = i / columns;

                    float3 localPos = new float3(
                        column * spacing - offsetX,
                        0f,
                        row * spacing - offsetZ
                    );

                    float3 worldPos = transform.Position + math.mul(transform.Rotation, localPos);
                    CommandBuffer.SetComponent(chunkIndex, entity,
                        LocalTransform.FromPositionRotation(worldPos, transform.Rotation));

                    CommandBuffer.SetComponent(chunkIndex, entity, new Demo3CombatData
                    {
                        Health = 100f,
                        CurrentCooldown = rnd.NextFloat(0f, 1f),
                        CurrentAttackProfileIndex = 255,
                        HasDealtDamage = false,
                        LockedHeatmapCell = new int2(-1, -1),
                        Team = data.Faction
                    });
                }
            }
        }
    }
}
