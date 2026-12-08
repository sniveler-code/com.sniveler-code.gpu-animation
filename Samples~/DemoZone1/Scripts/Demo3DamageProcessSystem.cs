using SnivelerCode.GpuAnimation.Runtime.Components;
using SnivelerCode.GpuAnimation.Runtime.Systems;
using SnivelerCode.GpuAnimation.Runtime.Utils;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(AnimatorProcessSystem))]
    [BurstCompile]
    public partial struct Demo3DamageProcessSystem : ISystem
    {
        private EntityQuery _query;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<Demo3CombatData, AnimatorData>()
                .WithAll<Demo3UnitConfig, AnimatorGpuIndex>()
                .WithDisabledRW<Demo3DeadData>()
                .Build(ref state);

            state.RequireForUpdate(_query);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var decisionSystem = state.WorldUnmanaged.GetExistingUnmanagedSystem<Demo3CombatDecisionSystem>();
            ref var combatSys = ref state.WorldUnmanaged.GetUnsafeSystemRef<Demo3CombatDecisionSystem>(decisionSystem);
            if (!combatSys.DamageBuffer.IsCreated) return;

            var combinedDependency = JobHandle.CombineDependencies(state.Dependency, combatSys.MailboxWriterDependency);

            state.Dependency = new ProcessDamageJob
            {
                DamageBuffer = combatSys.DamageBuffer.AsReadOnly()
            }.ScheduleParallel(_query, combinedDependency);
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        public partial struct ProcessDamageJob : IJobEntity
        {
            [ReadOnly] public NativeArray<int>.ReadOnly DamageBuffer;

            private void Execute(
                in Demo3UnitConfig config, in AnimatorGpuIndex gpuIndex,
                ref Demo3CombatData combat, ref AnimatorData animator,
                EnabledRefRW<Demo3DeadData> deadTag)
            {
                ushort idx = gpuIndex.Value;
                if (idx >= DamageBuffer.Length) return;

                int dmgInt = DamageBuffer[idx];
                if (dmgInt == 0) return;

                combat.Health -= dmgInt * 0.01f;

                ref readonly Demo3UnitConfigBlob staticData = ref config.Value.Value;

                if (combat.Health <= 0f)
                {
                    deadTag.ValueRW = true;
                    animator.Play(staticData.AnimationDeathIndex);
                }
                else if (animator.Index == 1)
                {
                    animator.Play(staticData.AnimationHitIndex);
                }
            }
        }
    }
}
