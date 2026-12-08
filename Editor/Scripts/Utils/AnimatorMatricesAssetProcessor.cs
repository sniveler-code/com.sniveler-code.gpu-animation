using System;
using SnivelerCode.GpuAnimation.Runtime.Components;
using UnityEditor;

namespace SnivelerCode.GpuAnimation.Editor.Utils
{
    [InitializeOnLoad]
    public class AnimatorMatricesAssetProcessor : AssetPostprocessor
    {
        static AnimatorMatricesAssetProcessor()
        {
            EditorApplication.delayCall += ScanAndAssignIds;
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (importedAssets == null || importedAssets.Length == 0) return;

            bool anyChanged = false;
            for (int i = 0; i < importedAssets.Length; i++)
            {
                string path = importedAssets[i];
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
                if (AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(AnimatorMatricesAsset)) continue;

                AnimatorMatricesAsset so = AssetDatabase.LoadAssetAtPath<AnimatorMatricesAsset>(path);
                if (so == null || so.UniqueId != 0) continue;

                so.UniqueId = GenerateId();
                EditorUtility.SetDirty(so);
                anyChanged = true;
            }

            if (anyChanged) AssetDatabase.SaveAssets();
        }

        private static void ScanAndAssignIds()
        {
            string[] guids = AssetDatabase.FindAssets("t:AnimatorMatricesAsset");
            bool anyChanged = false;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AnimatorMatricesAsset so = AssetDatabase.LoadAssetAtPath<AnimatorMatricesAsset>(path);
                if (so == null || so.UniqueId != 0) continue;

                so.UniqueId = GenerateId();
                EditorUtility.SetDirty(so);
                anyChanged = true;
            }

            if (anyChanged) AssetDatabase.SaveAssets();
        }

        private static ulong GenerateId()
        {
            Span<byte> guidBytes = stackalloc byte[16];
            Guid.NewGuid().TryWriteBytes(guidBytes);
            return BitConverter.ToUInt64(guidBytes);
        }
    }
}
