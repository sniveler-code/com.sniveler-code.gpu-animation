using System;
using SnivelerCode.GpuAnimation.Editor.Utils;
using SnivelerCode.GpuAnimation.Runtime.Authoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using RuntimeAnimatorUtils = SnivelerCode.GpuAnimation.Runtime.Utils.AnimatorUtils;

namespace SnivelerCode.GpuAnimation.Editor
{
    [InitializeOnLoad]
    public static class PrefabModeObserver
    {
        private static GraphicsBuffer _gpuBufferLbs;
        private static MaterialPropertyBlock _sharedPropertyBlock;

        static PrefabModeObserver()
        {
            RuntimeAnimatorUtils.InitDummyBuffer();
            PrefabStage.prefabStageOpened += OnPrefabStageOpened;
            PrefabStage.prefabStageClosing += OnPrefabStageClosing;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.quitting += OnEditorQuitting;
            AppDomain.CurrentDomain.DomainUnload += OnDomainUnload;
        }

        private static void OnPrefabStageOpened(PrefabStage prefabStage)
        {
            GameObject root = prefabStage.prefabContentsRoot;
            if (root == null) return;

            var animator = root.GetComponent<AnimatorAuthoring>();
            if (animator == null || animator.Matrices == null || animator.Matrices.MatricesLbs == null) return;

            TogglePropertyBlock(animator, 1f);

            var matrices = animator.Matrices.MatricesLbs;
            int lengthLbs = matrices.Length;
            if (lengthLbs > 0)
            {
                ReleaseGpuBuffer();
                _gpuBufferLbs = new GraphicsBuffer(GraphicsBuffer.Target.Structured, lengthLbs, 48);
                _gpuBufferLbs.SetData(matrices);

                if (!_gpuBufferLbs.IsValid()) return;
                Shader.SetGlobalBuffer(RuntimeAnimatorUtils.AnimBufferLbs, _gpuBufferLbs);
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) ResetStatics();
        }

        private static void OnDomainUnload(object sender, EventArgs e) => Cleanup();

        private static void OnBeforeAssemblyReload() => Cleanup();

        private static void OnEditorQuitting() => Cleanup();

        private static void OnPrefabStageClosing(PrefabStage prefabStage)
        {
            RuntimeAnimatorUtils.SetDummyBuffer();
            ReleaseGpuBuffer();

            GameObject root = prefabStage.prefabContentsRoot;
            if (root == null) return;

            var animator = root.GetComponent<AnimatorAuthoring>();
            if (animator == null) return;
            TogglePropertyBlock(animator, 0f);
        }

        private static void TogglePropertyBlock(AnimatorAuthoring animator, float value)
        {
            _sharedPropertyBlock ??= new MaterialPropertyBlock();
            var renderers = animator.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                renderer.GetPropertyBlock(_sharedPropertyBlock);
                _sharedPropertyBlock.SetFloat(AnimatorShaderProperty.InstanceID, value);
                renderer.SetPropertyBlock(_sharedPropertyBlock);
            }
        }

        private static void Cleanup()
        {
            ReleaseGpuBuffer();
            _sharedPropertyBlock = null;
            RuntimeAnimatorUtils.ReleaseDummyBuffer();
        }

        private static void ResetStatics()
        {
            if (_gpuBufferLbs != null) RuntimeAnimatorUtils.SetDummyBuffer();
            ReleaseGpuBuffer();
            _sharedPropertyBlock = null;
        }

        private static void ReleaseGpuBuffer()
        {
            if (_gpuBufferLbs == null) return;
            if (_gpuBufferLbs.IsValid()) _gpuBufferLbs.Dispose();
            _gpuBufferLbs = null;
        }
    }
}
