using System.Collections.Generic;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class DemoZone3Document : MonoBehaviour
    {
        [SerializeField] private List<Transform> cameraPositions;
        [SerializeField] private Transform cameraTransform;

        private struct HashMap
        {
            public int RedWarriors;
            public int BlueWarriors;
            public int4 Trash1;
            public int4 Trash2;
            public int4 Trash3;
            public int2 Trash4;
        }

        private EntityManager _entityManager;
        private Label _blueWarriorsCount;
        private Label _redWarriorsCount;

        private Label _fpsLabel;
        private Label _gcLabel;

        private float _accumulatedTime;
        private int _framesCount;
        private long _lastFrameMemory;
        private long _currentAlloc;

        private EntityQuery _unitsQuery;
        private EntityQuery _queryRedWarriors;
        private EntityQuery _queryBlueWarriors;

        private NativeArray<HashMap> _threadResults;
        private JobHandle _countJobHandle;
        private bool _jobScheduled;
        private int _lastRedCount = -1;
        private int _lastBlueCount = -1;
        private int _lastFps = -1;
        private long _lastAllocKb = -1;

        private void Start()
        {
            _entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;

            _queryRedWarriors = _entityManager.CreateEntityQuery(
                typeof(Demo3SpawnerData),
                typeof(Demo3DebugRedWarriorTag)
            );

            _queryBlueWarriors = _entityManager.CreateEntityQuery(
                typeof(Demo3SpawnerData),
                typeof(Demo3DebugBlueWarriorTag)
            );

            _unitsQuery = _entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Demo3UnitConfig>(),
                ComponentType.ReadOnly<Demo3CombatData>(),
                ComponentType.Exclude<Demo3DeadData>()
            );

            const int workerCount = JobsUtility.MaxJobThreadCount + 1;
            _threadResults = new NativeArray<HashMap>(workerCount, Allocator.Persistent);

            var document = GetComponent<UIDocument>();

            _fpsLabel = document.rootVisualElement.Q<Label>("StatsFps");
            _gcLabel = document.rootVisualElement.Q<Label>("StatsGc");

            document.rootVisualElement.Q<Button>("blueWarriors").clicked += () =>
                TriggerSpawner(_queryBlueWarriors);

            document.rootVisualElement.Q<Button>("redWarriors").clicked += () =>
                TriggerSpawner(_queryRedWarriors);

            _blueWarriorsCount = document.rootVisualElement.Q<Label>("blueWarriorsCount");
            _redWarriorsCount = document.rootVisualElement.Q<Label>("redWarriorsCount");
        }

        private void OnDestroy()
        {
            if (_jobScheduled)
            {
                _countJobHandle.Complete();
                _jobScheduled = false;
            }

            if (_threadResults.IsCreated)
            {
                _threadResults.Dispose();
            }
        }

        private void Update()
        {
            _accumulatedTime += Time.unscaledDeltaTime;
            _framesCount++;

            long currentMemory = Profiler.GetMonoUsedSizeLong();
            if (currentMemory > _lastFrameMemory)
            {
                _currentAlloc = currentMemory - _lastFrameMemory;
            }
            else if (currentMemory < _lastFrameMemory)
            {
                _currentAlloc = 0;
            }

            _lastFrameMemory = currentMemory;

            if (_accumulatedTime >= 0.5f)
            {
                int fps = Mathf.RoundToInt(_framesCount / _accumulatedTime);
                if (fps != _lastFps)
                {
                    _lastFps = fps;
                    _fpsLabel.text = $"FPS: {fps}";
                }

                _accumulatedTime = 0f;
                _framesCount = 0;

                long allocKb = math.max(0L, _currentAlloc) / 1024L;
                if (allocKb != _lastAllocKb)
                {
                    _lastAllocKb = allocKb;
                    _gcLabel.text = $"GC Alloc: {allocKb:000} KB";
                }
            }
        }

        private void TriggerSpawner(EntityQuery query)
        {
            if (query.IsEmpty) return;
            using var entities = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                var entity = entities[i];
                var spawnData = _entityManager.GetComponentData<Demo3SpawnerData>(entity);
                spawnData.Progress = spawnData.SpawnTime;
                _entityManager.SetComponentData(entity, spawnData);
            }
        }

        private unsafe void LateUpdate()
        {
            if (_jobScheduled && _countJobHandle.IsCompleted)
            {
                _countJobHandle.Complete();
                _jobScheduled = false;

                int blue = 0;
                int red = 0;
                for (int i = 0; i < _threadResults.Length; i++)
                {
                    blue += _threadResults[i].BlueWarriors;
                    red += _threadResults[i].RedWarriors;
                }

                if (blue != _lastBlueCount)
                {
                    _lastBlueCount = blue;
                    _blueWarriorsCount.text = blue.ToString();
                }

                if (red != _lastRedCount)
                {
                    _lastRedCount = red;
                    _redWarriorsCount.text = red.ToString();
                }
            }

            if (!_jobScheduled && Time.frameCount % 16 == 0)
            {
                UnsafeUtility.MemClear(_threadResults.GetUnsafePtr(),
                    (long) _threadResults.Length * sizeof(HashMap));

                var configHandle = _entityManager.GetComponentTypeHandle<Demo3UnitConfig>(true);
                var combatHandle = _entityManager.GetComponentTypeHandle<Demo3CombatData>(true);
                var dependency = _unitsQuery.GetDependency();

                _countJobHandle = new CalcHashChunkJob
                {
                    ThreadResults = _threadResults,
                    ConfigHandle = configHandle,
                    CombatHandle = combatHandle
                }.ScheduleParallel(_unitsQuery, dependency);

                _unitsQuery.AddDependency(_countJobHandle);
                _jobScheduled = true;
            }
        }

        [BurstCompile(OptimizeFor = OptimizeFor.Performance, DisableSafetyChecks = true)]
        private struct CalcHashChunkJob : IJobChunk
        {
            [NativeDisableParallelForRestriction] public NativeArray<HashMap> ThreadResults;
            [NativeSetThreadIndex] private int _threadIndex;
            [ReadOnly] public ComponentTypeHandle<Demo3UnitConfig> ConfigHandle;
            [ReadOnly] public ComponentTypeHandle<Demo3CombatData> CombatHandle;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask,
                in v128 chunkEnabledMask)
            {
                var configArray = chunk.GetNativeArray(ref ConfigHandle);
                var combatArray = chunk.GetNativeArray(ref CombatHandle);
                var localStats = ThreadResults[_threadIndex];

                var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i))
                {
                    ref readonly Demo3UnitConfigBlob staticData = ref configArray[i].Value.Value;
                    if (staticData.UnityType != Demo3UnitType.Melee) continue;
                    int isBlue = math.select(0, 1, combatArray[i].Team == Demo3Faction.Blue);
                    localStats.BlueWarriors += isBlue;
                    localStats.RedWarriors += 1 - isBlue;
                }

                ThreadResults[_threadIndex] = localStats;
            }
        }
    }
}
