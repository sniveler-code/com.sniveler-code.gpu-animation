using System.Collections.Generic;
using SnivelerCode.GpuAnimation.Runtime.Components;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace SnivelerCode.GpuAnimation.Runtime.Authoring
{
    public sealed class AnimatorAuthoring : MonoBehaviour
    {
        public int BonesCount;
        public AnimatorMatricesAsset Matrices;
        public byte DefaultAnimation;
        public List<MonoBlobAnimator> Animations = new();
        public List<MonoBlobAnimatorParameter> Parameters;

        private sealed class MaterialAnimatorBaker : Baker<AnimatorAuthoring>
        {
            public override void Bake(AnimatorAuthoring data)
            {
                if (data.Matrices == null) return;
                DependsOn(data.Matrices);

                using var builder = new BlobBuilder(Allocator.Temp);
                ref BlobAnimatorAsset blobAsset = ref builder.ConstructRoot<BlobAnimatorAsset>();

                blobAsset.BoneCount = (byte) data.BonesCount;
                blobAsset.MatricesHash = data.Matrices.UniqueId;

                Entity entity = GetEntity(TransformUsageFlags.Dynamic);

                uint triggerMask = 0;
                var paramsBuffer = AddBuffer<AnimatorParameterData>(entity);
                if (data.Parameters != null)
                {
                    int paramCount = data.Parameters.Count;
                    paramsBuffer.EnsureCapacity(paramCount);
                    for (int i = 0; i < paramCount; i++)
                    {
                        var parameter = data.Parameters[i];
                        paramsBuffer.Add(new AnimatorParameterData {Value = parameter.Value});
                        if (parameter.IsTrigger) triggerMask |= 1u << i;
                    }
                }

                blobAsset.TriggerMask = triggerMask;

                int animCount = data.Animations?.Count ?? 0;
                BlobBuilderArray<BlobAnimationAsset> animationArray =
                    builder.Allocate(ref blobAsset.Animations, animCount);
                for (int i = 0; i < animationArray.Length; ++i)
                {
                    MonoBlobAnimator monoAnimation = data.Animations[i];
                    monoAnimation.ToBlobAsset(ref animationArray[i]);
                    int transCount = monoAnimation.Transitions?.Count ?? 0;
                    if (transCount <= 0) continue;

                    BlobBuilderArray<BlobTransitionAsset> transitionArray = builder.Allocate(
                        ref animationArray[i].Transitions,
                        transCount);

                    for (int k = 0; k < transitionArray.Length; ++k)
                    {
                        MonoBlobTransition monoTransition = monoAnimation.Transitions[k];
                        monoTransition.ToBlobAsset(ref transitionArray[k]);

                        int condCount = monoTransition.Conditions?.Count ?? 0;
                        BlobBuilderArray<BlobConditionAsset> conditionsArray =
                            builder.Allocate(ref transitionArray[k].Conditions, condCount);

                        for (int m = 0; m < conditionsArray.Length; ++m)
                        {
                            monoTransition.Conditions[m].ToBlobAsset(ref conditionsArray[m]);
                        }
                    }
                }

                BlobAssetReference<BlobAnimatorAsset> blobAssetReference =
                    builder.CreateBlobAssetReference<BlobAnimatorAsset>(Allocator.Persistent);

                AddBlobAsset(ref blobAssetReference, out _);
                AddComponent(entity, new BlobAnimatorData {Value = blobAssetReference});
                AddComponent(entity, new AnimatorData {Index = data.DefaultAnimation});
            }
        }
    }
}
