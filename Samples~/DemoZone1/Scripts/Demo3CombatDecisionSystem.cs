using SnivelerCode.GpuAnimation.Runtime.Components;
using SnivelerCode.GpuAnimation.Runtime.Systems;
using SnivelerCode.GpuAnimation.Runtime.Utils;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(AnimatorProcessSystem))]
    [BurstCompile]
    public partial struct Demo3CombatDecisionSystem : ISystem
    {
        private EntityQuery _aliveUnitsQuery;
        private ComponentLookup<AnimatorGpuIndex> _gpuIndicesLookup;
        public NativeArray<int> DamageBuffer;
        public JobHandle MailboxWriterDependency;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _aliveUnitsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<LocalTransform, AnimatorData>()
                .WithAllRW<Demo3CombatData>()
                .WithAll<Demo3UnitConfig, AnimatorParameterData>()
                .WithNone<Demo3DeadData>()
                .Build(ref state);

            _gpuIndicesLookup = state.GetComponentLookup<AnimatorGpuIndex>(true);

            state.RequireForUpdate(_aliveUnitsQuery);
            state.RequireForUpdate<Demo3BattleData>();
            state.RequireForUpdate<AnimatorIndexState>();
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            if (DamageBuffer.IsCreated) DamageBuffer.Dispose();
        }

        [BurstCompile]
        public unsafe void OnUpdate(ref SystemState state)
        {
            var indexState = SystemAPI.GetSingleton<AnimatorIndexState>();
            int requiredCapacity = indexState.Value;

            if (requiredCapacity == 0) return;

            if (!DamageBuffer.IsCreated || DamageBuffer.Length < requiredCapacity)
            {
                if (DamageBuffer.IsCreated) DamageBuffer.Dispose();
                DamageBuffer = new NativeArray<int>(
                    math.max(math.ceilpow2(requiredCapacity), 1024),
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            UnsafeUtility.MemClear(DamageBuffer.GetUnsafePtr(), (long) requiredCapacity * sizeof(int));

            var hashSystem = state.WorldUnmanaged.GetExistingUnmanagedSystem<Demo3HashSystem>();
            ref var hashSystemRef = ref state.WorldUnmanaged.GetUnsafeSystemRef<Demo3HashSystem>(hashSystem);
            if (!hashSystemRef.SortedSpatialData.IsCreated || !hashSystemRef.MicroGridOffsets.IsCreated ||
                !hashSystemRef.Heatmap.IsCreated || hashSystemRef.MicroGridWidth <= 0 ||
                hashSystemRef.MicroGridHeight <= 0) return;
            var battleData = SystemAPI.GetSingleton<Demo3BattleData>();

            _gpuIndicesLookup.Update(ref state);

            state.Dependency = new CombatDecisionJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                SortedSpatialData = hashSystemRef.SortedSpatialData.AsReadOnly(),
                MicroGridOffsets = hashSystemRef.MicroGridOffsets.AsReadOnly(),
                GridWidth = hashSystemRef.MicroGridWidth,
                GridHeight = hashSystemRef.MicroGridHeight,
                DamageBuffer = DamageBuffer,
                BattleConfig = battleData,
                InvMicroCellSize = math.rcp(battleData.MicroCellSize),
                Heatmap = hashSystemRef.Heatmap.AsReadOnly(),
                GpuIndices = _gpuIndicesLookup
            }.ScheduleParallel(_aliveUnitsQuery, state.Dependency);

            MailboxWriterDependency = state.Dependency;
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        private unsafe partial struct CombatDecisionJob : IJobEntity
        {
            public float DeltaTime;
            [ReadOnly] public NativeArray<Demo3SpatialData>.ReadOnly SortedSpatialData;
            [ReadOnly] public NativeArray<int2>.ReadOnly MicroGridOffsets;
            public int GridWidth;
            public int GridHeight;
            [ReadOnly] public Demo3BattleData BattleConfig;
            public float InvMicroCellSize;
            [ReadOnly] public NativeArray<HeatmapCell>.ReadOnly Heatmap;
            [NativeDisableParallelForRestriction] public NativeArray<int> DamageBuffer;
            [ReadOnly] public ComponentLookup<AnimatorGpuIndex> GpuIndices;

            private void Execute(Entity myEntity, ref LocalTransform transform,
                in Demo3UnitConfig config, ref Demo3CombatData combat, ref AnimatorData animData,
                DynamicBuffer<AnimatorParameterData> animParams)
            {
                float2 myPosXz = transform.Position.xz;

                float2 separationForce = float2.zero;
                int alliesCount = 0;
                float trafficJamFactor = 0f;

                Entity closestEnemy = Entity.Null;
                float closestEnemyDistSq = float.MaxValue;
                float2 closestEnemyPosXz = float2.zero;

                bool hasLockedTarget = combat.CurrentTarget != Entity.Null;
                bool lockedTargetFound = false;

                if (hasLockedTarget && combat.CurrentTarget == myEntity)
                {
                    int lockedIndex = combat.LockedHeatmapCell.y * BattleConfig.GridSize.x + combat.LockedHeatmapCell.x;
                    HeatmapCell lockedHeat = Heatmap[lockedIndex];
                    int lockedEnemyCount = combat.Team == Demo3Faction.Red ? lockedHeat.BlueCount : lockedHeat.RedCount;

                    if (lockedEnemyCount > 0)
                    {
                        lockedTargetFound = true;
                        closestEnemy = myEntity;
                        closestEnemyPosXz = BattleConfig.GridOrigin +
                            ((float2) combat.LockedHeatmapCell + 0.5f) * BattleConfig.HeatCellSize;

                        closestEnemyDistSq = math.distancesq(myPosXz, closestEnemyPosXz);
                    }
                    else
                    {
                        combat.CurrentTarget = Entity.Null;
                        combat.LockedHeatmapCell = new int2(-1, -1);
                        hasLockedTarget = false;
                    }
                }

                float2 myForwardXz = combat.Team == Demo3Faction.Red ? new float2(1f, 0f) : new float2(-1f, 0f);
                if (hasLockedTarget) myForwardXz = math.normalizesafe(closestEnemyPosXz - myPosXz);

                float2 posOffset = myPosXz + new float2(100f, 100f);
                int2 myCell = math.clamp((int2) math.floor(posOffset * InvMicroCellSize), int2.zero,
                    new int2(GridWidth - 1, GridHeight - 1));

                var rnd = Random.CreateFromIndex((uint) myEntity.Index + (uint) (animData.Time * 1000f));
                int enemiesFoundCount = 0;
                ref readonly Demo3UnitConfigBlob staticData = ref config.Value.Value;
                float minDistance = staticData.Radius * 2.0f;
                float minDistanceSq = minDistance * minDistance;
                float invMinDistance = math.rcp(minDistance);

                int minX = math.max(0, myCell.x - 1);
                int maxX = math.min(GridWidth - 1, myCell.x + 1);
                int minY = math.max(0, myCell.y - 1);
                int maxY = math.min(GridHeight - 1, myCell.y + 1);

                for (int nY = minY; nY <= maxY; nY++)
                {
                    int rowOffset = nY * GridWidth;
                    for (int nX = minX; nX <= maxX; nX++)
                    {
                        int2 offsetData = MicroGridOffsets[rowOffset + nX];
                        int start = offsetData.x;
                        int end = start + offsetData.y;

                        for (int i = start; i < end; i++)
                        {
                            var otherData = SortedSpatialData[i];
                            if (myEntity == otherData.Entity) continue;
                            float2 diff = myPosXz - otherData.Position;
                            float distSq = math.lengthsq(diff);

                            if (otherData.Team == combat.Team)
                            {
                                if (distSq > 0.0001f && distSq < minDistanceSq)
                                {
                                    float invDist = math.rsqrt(distSq);
                                    float2 dirFromAlly = diff * invDist;
                                    float force = (minDistance - distSq * invDist) * invMinDistance;
                                    separationForce += dirFromAlly * force;
                                    alliesCount++;

                                    bool ahead = -math.dot(myForwardXz, dirFromAlly) > 0.3f;
                                    trafficJamFactor = math.select(trafficJamFactor, math.max(trafficJamFactor, force), ahead);
                                }
                            }
                            else
                            {
                                CheckEnemy(otherData, distSq, hasLockedTarget, combat.CurrentTarget,
                                    ref closestEnemy, ref closestEnemyPosXz, ref closestEnemyDistSq,
                                    ref lockedTargetFound, ref rnd, ref enemiesFoundCount);
                            }
                        }
                    }
                }

                const float dropDistanceSq = 25.0f;
                if (hasLockedTarget && (!lockedTargetFound || closestEnemyDistSq > dropDistanceSq))
                {
                    combat.CurrentTarget = Entity.Null;
                    combat.CurrentAttackProfileIndex = 255;
                    if (lockedTargetFound)
                    {
                        closestEnemy = Entity.Null;
                    }
                }

                float2 desiredDirXz;
                bool isAttacking = false;

                if (combat.CurrentCooldown > 0f) combat.CurrentCooldown -= DeltaTime;

                if (closestEnemy != Entity.Null)
                {
                    desiredDirXz = math.normalizesafe(closestEnemyPosXz - myPosXz);

                    if (combat.CurrentAttackProfileIndex != 255)
                    {
                        isAttacking = true;

                        if (!combat.HasDealtDamage &&
                            animData.Index == staticData.Attacks.AnimationIndex &&
                            animData.Frame >= staticData.Attacks.DamageFrame)
                        {
                            if (GpuIndices.TryGetComponent(closestEnemy, out var targetGpuIndex))
                            {
                                int dmgInt = (int) (staticData.Attacks.Damage * 100f);
                                System.Threading.Interlocked.Add(
                                    ref ((int*) DamageBuffer.GetUnsafePtr())[targetGpuIndex.Value], dmgInt);
                            }

                            combat.HasDealtDamage = true;
                        }

                        if (combat.CurrentCooldown <= 0f)
                        {
                            combat.CurrentAttackProfileIndex = 255;
                        }
                    }
                    else
                    {
                        bool inRange = closestEnemyDistSq <= staticData.Attacks.RangeSq;
                        if (combat.CurrentCooldown <= 0f && inRange)
                        {
                            isAttacking = true;
                            animData.Play(staticData.Attacks.AnimationIndex);
                            staticData.ParamSpeedIndex.Value(0f).Apply(animParams);

                            combat.CurrentCooldown = staticData.Attacks.Cooldown + rnd.NextFloat(0.1f, 0.4f);
                            combat.CurrentAttackProfileIndex = 0;
                            combat.HasDealtDamage = false;
                            combat.CurrentTarget = closestEnemy;
                        }
                        else if (inRange)
                        {
                            isAttacking = true;
                            combat.CurrentTarget = closestEnemy;
                        }
                    }
                }
                else
                {
                    desiredDirXz = combat.Team == Demo3Faction.Red ? new float2(1f, 0f) : new float2(-1f, 0f);
                    combat.CurrentAttackProfileIndex = 255;
                    combat.CurrentTarget = Entity.Null;
                }

                float2 finalDirXZ = desiredDirXz;
                if (alliesCount > 0)
                {
                    finalDirXZ = math.normalizesafe(desiredDirXz + separationForce * 0.2f);
                    transform.Position.xz += separationForce * (DeltaTime * 1.5f);
                }

                if (isAttacking && closestEnemy != Entity.Null)
                {
                    float2 dirToEnemy = closestEnemyPosXz - myPosXz;
                    float3 lookDirection3D = new float3(dirToEnemy.x, 0f, dirToEnemy.y);
                    float lenSq = math.lengthsq(lookDirection3D);
                    if (lenSq > 0.01f)
                    {
                        quaternion targetRot = quaternion.LookRotation(lookDirection3D * math.rsqrt(lenSq), math.up());
                        transform.Rotation = math.slerp(transform.Rotation, targetRot, math.saturate(DeltaTime * 25.0f));
                    }
                }
                else
                {
                    float3 lookDirection3D = new float3(finalDirXZ.x, 0f, finalDirXZ.y);
                    float lenSq = math.lengthsq(lookDirection3D);
                    if (lenSq > 0.01f)
                    {
                        quaternion targetRot = quaternion.LookRotation(lookDirection3D * math.rsqrt(lenSq), math.up());
                        transform.Rotation = math.slerp(transform.Rotation, targetRot, math.saturate(DeltaTime * 4.0f));
                    }
                }

                float forwardProgress = math.select(math.dot(desiredDirXz, finalDirXZ), 0f, isAttacking);
                float targetAnimSpeed = math.max(0f, math.saturate(forwardProgress) - trafficJamFactor * 1.5f);
                float currentSpeed = animParams[staticData.ParamSpeedIndex].Value;

                animParams[staticData.ParamSpeedIndex] = new AnimatorParameterData
                {
                    Value = math.lerp(currentSpeed, targetAnimSpeed, math.saturate(DeltaTime * 10f))
                };
            }

            private static void CheckEnemy(in Demo3SpatialData otherData, float distSq, bool hasLockedTarget,
                Entity currentTarget, ref Entity closestEnemy, ref float2 closestEnemyPosXZ,
                ref float closestEnemyDistSq, ref bool lockedTargetFound, ref Random rnd, ref int enemiesFoundCount)
            {
                if (hasLockedTarget && otherData.Entity == currentTarget)
                {
                    closestEnemy = otherData.Entity;
                    closestEnemyPosXZ = otherData.Position;
                    closestEnemyDistSq = distSq;
                    lockedTargetFound = true;
                    return;
                }

                if (!lockedTargetFound)
                {
                    enemiesFoundCount++;
                    bool shouldReplace = distSq < 9.0f
                        ? distSq < closestEnemyDistSq
                        : rnd.NextFloat() * enemiesFoundCount < 1.0f;

                    if (shouldReplace)
                    {
                        closestEnemyDistSq = distSq;
                        closestEnemy = otherData.Entity;
                        closestEnemyPosXZ = otherData.Position;
                    }
                }
            }
        }
    }
}
