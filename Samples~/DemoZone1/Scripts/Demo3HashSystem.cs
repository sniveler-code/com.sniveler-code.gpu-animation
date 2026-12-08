using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(Demo3CombatDecisionSystem))]
    public partial struct Demo3HashSystem : ISystem
    {
        private EntityQuery _aliveUnitsQuery;
        private int _microGridWidth;
        private int _microGridHeight;

        public NativeArray<Demo3SpatialData> SortedSpatialData;
        public NativeArray<int2> MicroGridOffsets;
        public NativeArray<HeatmapCell> Heatmap;
        public int MicroGridWidth => _microGridWidth;
        public int MicroGridHeight => _microGridHeight;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _aliveUnitsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<LocalTransform, Demo3CombatData>()
                .WithNone<Demo3DeadData>()
                .Build(ref state);

            state.RequireForUpdate(_aliveUnitsQuery);
            state.RequireForUpdate<Demo3BattleData>();
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            if (SortedSpatialData.IsCreated) SortedSpatialData.Dispose();
            if (MicroGridOffsets.IsCreated) MicroGridOffsets.Dispose();
            if (Heatmap.IsCreated) Heatmap.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var battle = SystemAPI.GetSingleton<Demo3BattleData>();
            int entityCount = _aliveUnitsQuery.CalculateEntityCount();

            if (entityCount == 0) return;

            const float mapSize = 200f;
            float invMicroCellSize = math.rcp(battle.MicroCellSize);
            _microGridWidth = (int) math.ceil(mapSize * invMicroCellSize);
            _microGridHeight = (int) math.ceil(mapSize * invMicroCellSize);
            int totalMicroCells = _microGridWidth * _microGridHeight;

            if (!SortedSpatialData.IsCreated || SortedSpatialData.Length < entityCount)
            {
                if (SortedSpatialData.IsCreated) SortedSpatialData.Dispose();
                SortedSpatialData = new NativeArray<Demo3SpatialData>(
                    math.max(math.ceilpow2(entityCount), 65536),
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            if (!MicroGridOffsets.IsCreated || MicroGridOffsets.Length < totalMicroCells)
            {
                if (MicroGridOffsets.IsCreated) MicroGridOffsets.Dispose();
                MicroGridOffsets = new NativeArray<int2>(
                    totalMicroCells,
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            int heatCells = battle.GridSize.x * battle.GridSize.y;
            if (!Heatmap.IsCreated || Heatmap.Length < heatCells)
            {
                if (Heatmap.IsCreated) Heatmap.Dispose();
                Heatmap = new NativeArray<HeatmapCell>(
                    heatCells,
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            var populateJob = new PopulateSpatialDataJob
            {
                InvMicroCellSize = invMicroCellSize,
                GridWidth = _microGridWidth,
                GridHeight = _microGridHeight,
                MapOffset = new float2(100f, 100f),
                SpatialData = SortedSpatialData
            }.ScheduleParallel(_aliveUnitsQuery, state.Dependency);

            var sortJob = SortedSpatialData
                .GetSubArray(0, entityCount)
                .SortJob(new SortRequestsByEntityIndex())
                .Schedule(populateJob);

            state.Dependency = new BuildOffsetsAndHeatmapJob
            {
                EntityCount = entityCount,
                SpatialData = SortedSpatialData,
                MicroGridOffsets = MicroGridOffsets,
                Heatmap = Heatmap,
                InvHeatCellSize = math.rcp(battle.HeatCellSize),
                HeatGridSize = battle.GridSize,
                HeatGridOrigin = battle.GridOrigin
            }.Schedule(sortJob);
        }

        private struct SortRequestsByEntityIndex : IComparer<Demo3SpatialData>
        {
            public int Compare(Demo3SpatialData x, Demo3SpatialData y) => x.CellIndex - y.CellIndex;
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        private unsafe partial struct PopulateSpatialDataJob : IJobEntity
        {
            public float InvMicroCellSize;
            public int GridWidth;
            public int GridHeight;
            public float2 MapOffset;
            [NativeDisableParallelForRestriction] public NativeArray<Demo3SpatialData> SpatialData;

            private void Execute([EntityIndexInQuery] int index, Entity entity, in LocalTransform transform,
                in Demo3CombatData combat)
            {
                float2 pos = transform.Position.xz + MapOffset;
                int2 cell = math.clamp((int2) math.floor(pos * InvMicroCellSize), int2.zero,
                    new int2(GridWidth - 1, GridHeight - 1));

                ((Demo3SpatialData*) SpatialData.GetUnsafePtr())[index] = new Demo3SpatialData
                {
                    CellIndex = cell.y * GridWidth + cell.x,
                    Entity = entity,
                    Position = transform.Position.xz,
                    Team = combat.Team
                };
            }
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        private unsafe struct BuildOffsetsAndHeatmapJob : IJob
        {
            public int EntityCount;
            [ReadOnly] public NativeArray<Demo3SpatialData> SpatialData;
            public NativeArray<int2> MicroGridOffsets;
            public NativeArray<HeatmapCell> Heatmap;

            public float InvHeatCellSize;
            public int2 HeatGridSize;
            public float2 HeatGridOrigin;

            public void Execute()
            {
                int2* offsetsPtr = (int2*) MicroGridOffsets.GetUnsafePtr();
                HeatmapCell* heatPtr = (HeatmapCell*) Heatmap.GetUnsafePtr();
                Demo3SpatialData* spatialPtr = (Demo3SpatialData*) SpatialData.GetUnsafeReadOnlyPtr();

                UnsafeUtility.MemClear(offsetsPtr, (long) MicroGridOffsets.Length * sizeof(int2));
                UnsafeUtility.MemClear(heatPtr, (long) Heatmap.Length * sizeof(HeatmapCell));

                if (EntityCount == 0) return;

                int currentCell = spatialPtr[0].CellIndex;
                int currentStart = 0;
                int currentCount = 0;

                for (int i = 0; i < EntityCount; i++)
                {
                    var data = spatialPtr[i];
                    if (data.CellIndex != currentCell)
                    {
                        offsetsPtr[currentCell] = new int2(currentStart, currentCount);
                        currentCell = data.CellIndex;
                        currentStart = i;
                        currentCount = 0;
                    }

                    currentCount++;

                    float2 localPos = data.Position - HeatGridOrigin;
                    int2 hCell = (int2) math.floor(localPos * InvHeatCellSize);

                    if ((uint) hCell.x < (uint) HeatGridSize.x && (uint) hCell.y < (uint) HeatGridSize.y)
                    {
                        int hIndex = hCell.y * HeatGridSize.x + hCell.x;
                        int isRed = math.select(0, 1, data.Team == Demo3Faction.Red);
                        heatPtr[hIndex].RedCount += isRed;
                        heatPtr[hIndex].BlueCount += 1 - isRed;
                    }
                }

                offsetsPtr[currentCell] = new int2(currentStart, currentCount);
            }
        }
    }
}
