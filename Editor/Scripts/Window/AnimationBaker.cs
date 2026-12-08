#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using SnivelerCode.GpuAnimation.Runtime.Components;
using SnivelerCode.GpuAnimation.Runtime.Utils;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

#if SNC_USE_RIGGING
using UnityEngine.Animations.Rigging;
#endif

namespace SnivelerCode.GpuAnimation.Editor.Window
{
    public sealed class AnimationBaker : IAnimationBaker
    {
        public AnimationBakeResult BakeAnimations(PrefabInstance instance)
        {
            var enabledAnimations = new List<ClipInstance>(instance.Clips.Count);
            var enabledStateMap = new Dictionary<string, int>(instance.Clips.Count);
            for (int i = 0; i < instance.Clips.Count; i++)
            {
                var clip = instance.Clips[i];
                if (!clip.Enable) continue;
                enabledAnimations.Add(clip);
                enabledStateMap[clip.StateName] = enabledAnimations.Count;
            }

            AnimatorStateMachine stateMachine = instance.Animator.layers[0].stateMachine;
            var stateLookup = new Dictionary<string, AnimatorState>(stateMachine.states.Length);
            for (int i = 0; i < stateMachine.states.Length; i++)
            {
                var st = stateMachine.states[i].state;
                if (st != null) stateLookup[st.name] = st;
            }

            int masterBoneCount = instance.MasterBones.Length;
            int totalEstimatedFrames = 1;
            for (int i = 0; i < enabledAnimations.Count; i++)
            {
                var clip = enabledAnimations[i];
                if (stateLookup.TryGetValue(clip.StateName, out var st) && st.motion is AnimationClip ac)
                {
                    totalEstimatedFrames += (ushort) (ac.length * clip.Fps);
                }
            }

            var result = new AnimationBakeResult
            {
                BakedMatricesLbs = new List<float3x4>(totalEstimatedFrames * masterBoneCount),
                Animations = new List<MonoBlobAnimator>(enabledAnimations.Count + 1)
                {
                    new()
                    {
                        Name = "TPose",
                        Frames = 1,
                        Start = 0,
                        Speed = 1
                    }
                },
                Bones = new MonoBlobBones(instance.MasterBones),
                MaxBounds = new Bounds(),
                Errors = new List<string>()
            };

            Matrix4x4 sourceWorldToLocal = instance.Source.transform.worldToLocalMatrix;
            for (int boneIndex = 0; boneIndex < masterBoneCount; boneIndex++)
            {
                Transform bone = instance.MasterBones[boneIndex];
                Matrix4x4 bindpose = instance.MasterBindposes[boneIndex];
                Matrix4x4 finalMatrix = (sourceWorldToLocal * bone.localToWorldMatrix) * bindpose;
                result.BakedMatricesLbs.Add(finalMatrix.Compress());
            }

            GameObject clonedPrefab = Object.Instantiate(instance.Source);
            try
            {
                var clonedRenderers = clonedPrefab.GetComponentsInChildren<SkinnedMeshRenderer>();
                for (int i = 0; i < clonedRenderers.Length; i++) clonedRenderers[i].updateWhenOffscreen = true;
                if (clonedRenderers.Length > 0) result.MaxBounds = clonedRenderers[0].localBounds;

                string lodAssetPath = AssetDatabase.GetAssetPath(instance.Lods[0].Skins[0].sharedMesh);
                if (!clonedPrefab.TryGetComponent(out Animator animatorComponent))
                    animatorComponent = clonedPrefab.AddComponent<Animator>();

                Avatar extractedAvatar = null;
                Object[] allSubAssets = AssetDatabase.LoadAllAssetsAtPath(lodAssetPath);
                for (int i = 0; i < allSubAssets.Length; i++)
                {
                    if (allSubAssets[i] is Avatar avatar)
                    {
                        extractedAvatar = avatar;
                        break;
                    }
                }

                if (extractedAvatar == null)
                {
                    ModelImporter modelImporter = AssetImporter.GetAtPath(lodAssetPath) as ModelImporter;
                    if (modelImporter != null && modelImporter.avatarSetup == ModelImporterAvatarSetup.CopyFromOther)
                    {
                        extractedAvatar = modelImporter.sourceAvatar;
                    }
                }

                if (extractedAvatar == null) throw new Exception("Avatar not found in the mesh asset.");

                animatorComponent.avatar = extractedAvatar;
                animatorComponent.applyRootMotion = false;
                animatorComponent.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animatorComponent.runtimeAnimatorController = null;

                Transform[] allClonedTransforms = clonedPrefab.GetComponentsInChildren<Transform>();
                var clonedTransformMap = new Dictionary<string, Transform>(allClonedTransforms.Length);
                for (int i = 0; i < allClonedTransforms.Length; i++)
                {
                    var t = allClonedTransforms[i];
                    clonedTransformMap.TryAdd(t.name, t);
                }

                Transform[] clonedMasterBones = new Transform[masterBoneCount];
                for (int i = 0; i < masterBoneCount; i++)
                {
                    clonedTransformMap.TryGetValue(instance.MasterBones[i].name, out clonedMasterBones[i]);
                }

                for (int cIdx = 0; cIdx < enabledAnimations.Count; cIdx++)
                {
                    ClipInstance clip = enabledAnimations[cIdx];
                    if (!stateLookup.TryGetValue(clip.StateName, out AnimatorState state)) continue;

                    var animationClip = (AnimationClip) state.motion;
                    ushort frameCount = (ushort) (animationClip.length * clip.Fps);
                    var materialAnimation = new MonoBlobAnimator
                    {
                        FPS = (byte) clip.Fps,
                        Frames = frameCount,
                        Start = (uint) result.BakedMatricesLbs.Count,
                        Loop = animationClip.isLooping,
                        Speed = state.speed,
                        Transitions = new List<MonoBlobTransition>(),
                        Name = CodeGenerator.ToCamelCase(animationClip.name)
                    };

                    clonedPrefab.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                    PlayableGraph graph = PlayableGraph.Create("BakeGraph");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

                    var output = AnimationPlayableOutput.Create(graph, "Animation", animatorComponent);
                    var clipPlayable = AnimationClipPlayable.Create(graph, animationClip);
                    clipPlayable.Pause();
                    Playable finalPlayable = clipPlayable;
#if SNC_USE_RIGGING
                    var rigBuilder = clonedPrefab.GetComponent<RigBuilder>();
                    if (rigBuilder != null && rigBuilder.enabled)
                    {
                        rigBuilder.StartPreview();
                        finalPlayable = rigBuilder.BuildPreviewGraph(graph, clipPlayable);
                    }
#endif
                    output.SetSourcePlayable(finalPlayable);
                    graph.Play();

                    float invFps = 1f / clip.Fps;
                    Matrix4x4 scaleMatrix = ScaleMatrix(clonedPrefab.transform.lossyScale);

                    for (int frame = 0; frame < frameCount; frame++)
                    {
                        float time = frame * invFps;
                        float dt = frame == 0 ? 0f : invFps;
                        clipPlayable.SetTime(time);
#if SNC_USE_RIGGING
                        if (rigBuilder != null && rigBuilder.enabled) rigBuilder.UpdatePreviewGraph(graph);
#endif
                        graph.Evaluate(dt);

                        for (int r = 0; r < clonedRenderers.Length; r++)
                        {
                            result.MaxBounds.Encapsulate(clonedRenderers[r].localBounds);
                        }

                        for (int boneIndex = 0; boneIndex < masterBoneCount; boneIndex++)
                        {
                            Transform bone = clonedMasterBones[boneIndex];
                            Matrix4x4 matrix = bone.localToWorldMatrix * (instance.MasterBindposes[boneIndex] * scaleMatrix);
                            result.BakedMatricesLbs.Add(matrix.Compress());
                        }
                    }
#if SNC_USE_RIGGING
                    if (rigBuilder != null && rigBuilder.enabled) rigBuilder.StopPreview();
#endif
                    if (graph.IsValid()) graph.Destroy();
                    result.Animations.Add(materialAnimation);
                }

                SceneView.RepaintAll();

                var parameterIndices = new Dictionary<string, int>(instance.Animator.parameters.Length);
                for (int p = 0; p < instance.Animator.parameters.Length; p++)
                {
                    parameterIndices[instance.Animator.parameters[p].name] = p;
                }

                var anyStateTransitionsData =
                    new List<(MonoBlobTransition blob, bool canTransitionToSelf, int targetIndex)>(
                        stateMachine.anyStateTransitions.Length);

                for (int i = 0; i < stateMachine.anyStateTransitions.Length; i++)
                {
                    AnimatorStateTransition anyTransition = stateMachine.anyStateTransitions[i];
                    if (anyTransition.destinationState == null) continue;
                    if (!enabledStateMap.TryGetValue(anyTransition.destinationState.name, out int targetIndex)) continue;

                    var conditions = new List<MonoBlobCondition>(anyTransition.conditions.Length);
                    for (int c = 0; c < anyTransition.conditions.Length; c++)
                    {
                        var cond = anyTransition.conditions[c];
                        if (parameterIndices.TryGetValue(cond.parameter, out int paramIndex))
                        {
                            conditions.Add(new MonoBlobCondition
                            {
                                Mode = (byte) cond.mode,
                                Threshold = cond.threshold,
                                Parameter = paramIndex
                            });
                        }
                    }

                    var blobTransition = new MonoBlobTransition
                    {
                        Index = (byte) targetIndex,
                        Start = 0,
                        Conditions = conditions
                    };

                    anyStateTransitionsData.Add((blobTransition, anyTransition.canTransitionToSelf, targetIndex));
                }

                for (int j = 0; j < enabledAnimations.Count; ++j)
                {
                    ClipInstance clip = enabledAnimations[j];
                    if (!stateLookup.TryGetValue(clip.StateName, out AnimatorState state)) continue;

                    var animationClip = (AnimationClip) state.motion;
                    ushort frameCount = (ushort) (animationClip.length * clip.Fps);

                    int currentAnimIndex = j + 1;
                    MonoBlobAnimator baseAnimation = result.Animations[currentAnimIndex];

                    for (int a = 0; a < anyStateTransitionsData.Count; a++)
                    {
                        var anyData = anyStateTransitionsData[a];
                        if (!anyData.canTransitionToSelf && anyData.targetIndex == currentAnimIndex)
                        {
                            continue;
                        }

                        baseAnimation.Transitions.Add(anyData.blob);
                    }

                    for (int t = 0; t < state.transitions.Length; t++)
                    {
                        AnimatorStateTransition transition = state.transitions[t];
                        if (transition.destinationState == null) continue;
                        if (!enabledStateMap.TryGetValue(transition.destinationState.name, out int targetIndex)) continue;

                        ushort startFrame = 0;
                        if (transition.hasExitTime)
                        {
                            startFrame = (ushort) math.max(0, frameCount - 3);
                        }

                        var conditions = new List<MonoBlobCondition>(transition.conditions.Length);
                        for (int c = 0; c < transition.conditions.Length; c++)
                        {
                            var cond = transition.conditions[c];
                            if (parameterIndices.TryGetValue(cond.parameter, out int paramIndex))
                            {
                                conditions.Add(new MonoBlobCondition
                                {
                                    Mode = (byte) cond.mode,
                                    Threshold = cond.threshold,
                                    Parameter = paramIndex
                                });
                            }
                        }

                        baseAnimation.Transitions.Add(new MonoBlobTransition
                        {
                            Index = (byte) targetIndex,
                            Start = startFrame,
                            Conditions = conditions
                        });
                    }
                }
            }
            finally
            {
                if (clonedPrefab != null) Object.DestroyImmediate(clonedPrefab);
            }

            return result;
        }

        private static Matrix4x4 ScaleMatrix(Vector3 scale) =>
            Matrix4x4.Scale(new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z));
    }
}

#endif
