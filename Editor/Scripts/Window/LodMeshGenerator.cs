#if UNITY_EDITOR

using System.Collections.Generic;
using System.IO;
using SnivelerCode.GpuAnimation.Editor.Utils;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnivelerCode.GpuAnimation.Editor.Window
{
    public sealed class LodMeshGenerator : ILodMeshGenerator
    {
        public GameObject BuildLodMeshProcess(PrefabInstance instance, string folder)
        {
            var rootObject = new GameObject(instance.Source.name);
            var lodGroupComponent = rootObject.AddComponent<LODGroup>();
            var lodsGroups = new List<LOD>(instance.Lods.Count);
            var tempMeshes = new List<Mesh>();

            var masterBoneIndexMap = new Dictionary<string, int>(instance.MasterBones.Length);
            for (int m = 0; m < instance.MasterBones.Length; m++)
            {
                masterBoneIndexMap.TryAdd(instance.MasterBones[m].name, m);
            }

            Vector3 localScale = instance.Source.transform.lossyScale;
            Matrix4x4 sourceWorldToLocal = instance.Source.transform.worldToLocalMatrix;

            for (int i = 0; i < instance.Lods.Count; ++i)
            {
                LodInstance lodInstance = instance.Lods[i];
                var combineInstances = new List<CombineInstance>();
                var allMaterials = new List<Material>();
                tempMeshes.Clear();

                for (int s = 0; s < lodInstance.Skins.Length; s++)
                {
                    var skin = lodInstance.Skins[s];
                    if (skin == null || skin.sharedMesh == null) continue;
                    Mesh originalMesh = skin.sharedMesh;
                    PrepareMesh(originalMesh);

                    Mesh tempMesh = Object.Instantiate(originalMesh);
                    tempMeshes.Add(tempMesh);

                    Vector3[] originalVerts = tempMesh.vertices;
                    for (int k = 0; k < originalVerts.Length; ++k)
                    {
                        originalVerts[k] = Vector3.Scale(originalVerts[k], localScale);
                    }

                    tempMesh.vertices = originalVerts;
                    tempMesh.RecalculateNormals();

                    int skinBoneCount = skin.bones.Length;
                    int[] boneMap = new int[skinBoneCount];
                    for (int b = 0; b < skinBoneCount; b++)
                    {
                        string boneName = skin.bones[b].name;
                        if (!masterBoneIndexMap.TryGetValue(boneName, out int masterIndex))
                        {
                            Debug.LogWarning($"[SCGpuAnimation] Bone {boneName} not found in MasterBones!");
                            masterIndex = 0;
                        }

                        boneMap[b] = masterIndex;
                    }

                    BoneWeight[] meshBoneWeights = tempMesh.boneWeights;
                    int bwCount = meshBoneWeights.Length;
                    var boneIndexes = new Vector4[bwCount];
                    var boneWeights = new Vector4[bwCount];

                    for (int bwIdx = 0; bwIdx < bwCount; bwIdx++)
                    {
                        BoneWeight bw = meshBoneWeights[bwIdx];
                        boneIndexes[bwIdx] = new Vector4(
                            boneMap[bw.boneIndex0],
                            boneMap[bw.boneIndex1],
                            boneMap[bw.boneIndex2],
                            boneMap[bw.boneIndex3]
                        );
                        boneWeights[bwIdx] = new Vector4(bw.weight0, bw.weight1, bw.weight2, bw.weight3);
                    }

                    tempMesh.SetUVs(2, boneIndexes);
                    tempMesh.SetUVs(3, boneWeights);

                    Matrix4x4 skinTransform = sourceWorldToLocal * skin.transform.localToWorldMatrix;
                    Material[] skinSharedMats = skin.sharedMaterials;
                    int subMeshCount = tempMesh.subMeshCount;

                    for (int subMeshIndex = 0; subMeshIndex < subMeshCount; subMeshIndex++)
                    {
                        combineInstances.Add(new CombineInstance
                        {
                            mesh = tempMesh,
                            subMeshIndex = subMeshIndex,
                            transform = skinTransform
                        });

                        allMaterials.Add(subMeshIndex < skinSharedMats.Length && skinSharedMats[subMeshIndex] != null
                            ? skinSharedMats[subMeshIndex]
                            : new Material(instance.Shader));
                    }
                }

                Mesh finalMergedMesh = new Mesh {indexFormat = IndexFormat.UInt32};
                finalMergedMesh.CombineMeshes(combineInstances.ToArray(), false, true);
                if (finalMergedMesh.vertexCount <= 65535)
                {
                    finalMergedMesh.indexFormat = IndexFormat.UInt16;
                }

                for (int tm = 0; tm < tempMeshes.Count; tm++)
                {
                    Object.DestroyImmediate(tempMeshes[tm]);
                }

                AssetDatabase.CreateAsset(finalMergedMesh, Path.Combine(folder, $"lod{i}.asset"));

                var lodObject = new GameObject($"_lod{i}");
                lodObject.transform.SetParent(rootObject.transform);

                var meshFilter = lodObject.AddComponent<MeshFilter>();
                meshFilter.mesh = finalMergedMesh;
                var meshRenderer = lodObject.AddComponent<MeshRenderer>();
                meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                meshRenderer.lightProbeUsage = LightProbeUsage.Off;

                var materialSet = new Dictionary<GUID, Material>(finalMergedMesh.subMeshCount);
                var sharedMaterials = new Material[finalMergedMesh.subMeshCount];

                for (int k = 0; k < finalMergedMesh.subMeshCount; ++k)
                {
                    var sourceMaterial = allMaterials[k];
                    var materialGuid = AssetDatabase.GUIDFromAssetPath(AssetDatabase.GetAssetPath(sourceMaterial));

                    if (!materialSet.TryGetValue(materialGuid, out Material material))
                    {
                        material = new Material(instance.Shader);

                        if (sourceMaterial.HasProperty(AnimatorShaderProperty.BaseColorId))
                            material.SetColor(AnimatorShaderProperty.BaseColorId,
                                sourceMaterial.GetColor(AnimatorShaderProperty.BaseColorId));
                        else if (sourceMaterial.HasProperty(AnimatorShaderProperty.ColorId))
                            material.SetColor(AnimatorShaderProperty.BaseColorId,
                                sourceMaterial.GetColor(AnimatorShaderProperty.ColorId));

                        if (sourceMaterial.HasProperty(AnimatorShaderProperty.BaseMapId))
                            material.SetTexture(AnimatorShaderProperty.BaseMapId,
                                sourceMaterial.GetTexture(AnimatorShaderProperty.BaseMapId));
                        else if (sourceMaterial.HasProperty(AnimatorShaderProperty.MainTexId))
                            material.SetTexture(AnimatorShaderProperty.BaseMapId,
                                sourceMaterial.GetTexture(AnimatorShaderProperty.MainTexId));

                        material.enableInstancing = true;

                        materialSet[materialGuid] = material;
                        AssetDatabase.CreateAsset(material, Path.Combine(folder, $"lod{i}_{k}.mat"));
                        EditorUtility.SetDirty(material);
                    }

                    sharedMaterials[k] = material;
                }

                meshRenderer.sharedMaterials = sharedMaterials;
                meshRenderer.shadowCastingMode = ShadowCastingMode.On;

                lodsGroups.Add(new LOD
                {
                    screenRelativeTransitionHeight = lodInstance.Percent * 0.01f,
                    renderers = new Renderer[] {meshRenderer}
                });
            }

            lodGroupComponent.SetLODs(lodsGroups.ToArray());
            return rootObject;
        }

        private static void PrepareMesh(Mesh mesh)
        {
            if (mesh == null) return;
            string assetPath = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(assetPath)) return;
            var modelImporter = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (modelImporter == null || modelImporter.isReadable) return;

            modelImporter.isReadable = true;
            modelImporter.SaveAndReimport();
            Debug.Log($"[GPU Animation] Read/Write enable: {assetPath}");
        }
    }
}

#endif
