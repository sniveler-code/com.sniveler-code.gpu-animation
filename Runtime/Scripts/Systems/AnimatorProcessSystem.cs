using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace SnivelerCode.GpuAnimation.Runtime.Systems
{
    [UpdateBefore(typeof(TransformSystemGroup))]
    [BurstCompile]
    public partial struct AnimatorProcessSystem : ISystem
    {
        private EntityQuery _query;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<AnimatorData>()
                .WithAll<BlobAnimatorData>()
                .WithAll<AnimatorParameterData, AnimatorGpuIndex>()
                .Build(ref state);

            state.RequireForUpdate<DoubleBufferData>();
            state.RequireForUpdate<AnimatorIndexState>();
            state.RequireForUpdate(_query);

            state.EntityManager.AddComponentData(state.SystemHandle, new DoubleBufferData
            {
                WriteIndex = 0,
                Capacity = 0
            });
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            var bufferData = SystemAPI.GetSingleton<DoubleBufferData>();
            bufferData.Handle0.Complete();
            bufferData.Handle1.Complete();
            if (bufferData.Array0.IsCreated) bufferData.Array0.Dispose();
            if (bufferData.Array1.IsCreated) bufferData.Array1.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ref var bufferData = ref SystemAPI.GetSingletonRW<DoubleBufferData>().ValueRW;
            var indexState = SystemAPI.GetSingleton<AnimatorIndexState>();

            int requiredCapacity = indexState.Value;
            if (requiredCapacity == 0) return;

            if (requiredCapacity > bufferData.Capacity)
            {
                bufferData.Handle0.Complete();
                bufferData.Handle1.Complete();

                int newCapacity = math.max(requiredCapacity, 256);
                newCapacity = math.ceilpow2(newCapacity);

                var newArray0 = new NativeArray<GpuInstanceAnimState>(newCapacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                var newArray1 = new NativeArray<GpuInstanceAnimState>(newCapacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);

                if (bufferData.Array0.IsCreated)
                {
                    NativeArray<GpuInstanceAnimState>.Copy(bufferData.Array0, newArray0, bufferData.Capacity);
                    bufferData.Array0.Dispose();
                }

                if (bufferData.Array1.IsCreated)
                {
                    NativeArray<GpuInstanceAnimState>.Copy(bufferData.Array1, newArray1, bufferData.Capacity);
                    bufferData.Array1.Dispose();
                }

                bufferData.Capacity = newCapacity;
                bufferData.Array0 = newArray0;
                bufferData.Array1 = newArray1;
            }

            bufferData.WriteIndex = 1 - bufferData.WriteIndex;
            bool writeZero = bufferData.WriteIndex == 0;
            var currentArray = writeZero ? bufferData.Array0 : bufferData.Array1;
            var prevWriteHandle = writeZero ? bufferData.Handle0 : bufferData.Handle1;

            var job = new AnimatorUpdateJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                GpuStateArray = currentArray
            };

            var combinedDep = JobHandle.CombineDependencies(state.Dependency, prevWriteHandle);
            var handle = job.ScheduleParallel(_query, combinedDep);
            state.Dependency = handle;

            if (writeZero) bufferData.Handle0 = handle;
            else bufferData.Handle1 = handle;
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, FloatMode = FloatMode.Fast, DisableSafetyChecks = true)]
        private unsafe partial struct AnimatorUpdateJob : IJobEntity
        {
            public float DeltaTime;
            [NativeDisableParallelForRestriction] public NativeArray<GpuInstanceAnimState> GpuStateArray;

            private void Execute(in AnimatorGpuIndex gpuIndex, ref AnimatorData anim, in BlobAnimatorData blob,
                DynamicBuffer<AnimatorParameterData> @params)
            {
                ref var blobAnimator = ref blob.Value.Value;
                ref var animA = ref blobAnimator.Animations[anim.Index];
                float newTime = anim.Time + DeltaTime;

                float fpsA = animA.Fps * animA.Speed;
                float rcpFpsA = math.rcp(fpsA);
                float durationA = animA.Frames * rcpFpsA;

                float loopedTime = newTime - math.floor(newTime * math.rcp(durationA)) * durationA;
                float clampedTime = math.min(newTime, durationA - 0.001f);
                anim.Time = math.select(clampedTime, loopedTime, animA.Loop);

                float floatFrameA = anim.Time * fpsA;
                ushort curFrame = (ushort) floatFrameA;
                anim.PrevFrame = anim.Frame;
                anim.Frame = curFrame;

                int transitionsCount = animA.Transitions.Length;
                if (transitionsCount > 0)
                {
                    int paramCount = @params.Length;
                    float* paramsPtr = (float*) @params.GetUnsafePtr();
                    uint animatorTriggerMask = blobAnimator.TriggerMask;

                    for (int i = 0; i < transitionsCount; i++)
                    {
                        ref var transition = ref animA.Transitions[i];
                        if (curFrame < transition.Start) continue;

                        int condCount = transition.Conditions.Length;
                        bool conditionsMet = true;
                        uint triggerResetMask = 0;

                        for (int c = 0; c < condCount; c++)
                        {
                            ref var condition = ref transition.Conditions[c];
                            int paramIndex = condition.Parameter;
                            if ((uint) paramIndex >= (uint) paramCount)
                            {
                                conditionsMet = false;
                                break;
                            }

                            float pValue = paramsPtr[paramIndex];
                            byte mode = condition.Mode;
                            float threshold = condition.Threshold;
                            float diff = math.abs(pValue - threshold);

                            bool isMet =
                                (mode == 1 & pValue > 0.5f) |
                                (mode == 2 & pValue < 0.5f) |
                                (mode == 3 & pValue > threshold) |
                                (mode == 4 & pValue < threshold) |
                                (mode == 6 & diff < 1e-5f) |
                                (mode == 7 & diff >= 1e-5f);

                            if (!isMet)
                            {
                                conditionsMet = false;
                                break;
                            }

                            uint maskBit = 1u << paramIndex;
                            triggerResetMask |= math.select(0u, maskBit, mode == 1);
                        }

                        if (conditionsMet)
                        {
                            uint actualTriggers = triggerResetMask & animatorTriggerMask;
                            while (actualTriggers != 0)
                            {
                                int bitIndex = math.tzcnt(actualTriggers);
                                paramsPtr[bitIndex] = 0.0f;
                                actualTriggers &= actualTriggers - 1;
                            }

                            anim.Index = transition.Index;
                            curFrame = 0;
                            anim.Frame = 0;
                            anim.PrevFrame = 0;
                            anim.Time = 0f;
                            animA = ref blobAnimator.Animations[anim.Index];
                            floatFrameA = 0f;
                            break;
                        }
                    }
                }

                float lerpFactor = floatFrameA - curFrame;
                bool isEnd = curFrame + 1 >= animA.Frames;
                uint wrappedFrame = math.select((uint) curFrame, 0u, animA.Loop);
                uint nextFrameA = math.select((uint) curFrame + 1u, wrappedFrame, isEnd);

                uint bCount = blobAnimator.BoneCount;
                uint baseOffset = blob.Offset + animA.Start;
                uint offsetA0 = baseOffset + curFrame * bCount;
                uint offsetA1 = baseOffset + nextFrameA * bCount;

                ((GpuInstanceAnimState*) GpuStateArray.GetUnsafePtr())[gpuIndex.Value] = new GpuInstanceAnimState
                {
                    FrameA0 = offsetA0,
                    FrameA1 = offsetA1,
                    LerpA = lerpFactor,
                    Padding = 0
                };
            }
        }

        public struct DoubleBufferData : IComponentData
        {
            public int WriteIndex;
            public int Capacity;
            public NativeArray<GpuInstanceAnimState> Array0;
            public NativeArray<GpuInstanceAnimState> Array1;
            public JobHandle Handle0;
            public JobHandle Handle1;
        }
    }
}
