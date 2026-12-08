#ifndef SNIVELER_ANIMATION_CORE_INCLUDED
#define SNIVELER_ANIMATION_CORE_INCLUDED

StructuredBuffer<float3x4> _SnivelerAnimBufferLBS;

struct GpuInstanceAnimState
{
    uint FrameA0;
    uint FrameA1;
    float LerpA;
    uint Padding;
};

StructuredBuffer<GpuInstanceAnimState> _SnivelerInstanceAnimState;

float3x4 SnivelerGetBlendedBoneMatrix(uint frame, uint4 indices, float4 weights)
{
    float3x4 m = _SnivelerAnimBufferLBS[frame + indices.x] * weights.x;
    m += _SnivelerAnimBufferLBS[frame + indices.y] * weights.y;
    m += _SnivelerAnimBufferLBS[frame + indices.z] * weights.z;
    m += _SnivelerAnimBufferLBS[frame + indices.w] * weights.w;
    return m;
}

void ApplySnivelerGPUAnimation(
    inout float3 posOS,
    inout float3 normOS,
    inout float3 tangentOS,
    float4 indices,
    float4 weights,
    uint instanceID)
{
    GpuInstanceAnimState state = _SnivelerInstanceAnimState[instanceID];
    uint4 boneIndices = (uint4) indices;

    float3x4 finalMatrix = SnivelerGetBlendedBoneMatrix(state.FrameA0, boneIndices, weights);

    [branch]
    if (state.FrameA0 != state.FrameA1 && state.LerpA > 1e-4)
    {
        float3x4 matrixA1 = SnivelerGetBlendedBoneMatrix(state.FrameA1, boneIndices, weights);
        finalMatrix = finalMatrix + (matrixA1 - finalMatrix) * state.LerpA;
    }

    posOS = mul(finalMatrix, float4(posOS, 1.0));

    float3x3 rotMatrix = (float3x3) finalMatrix;
    normOS = normalize(mul(rotMatrix, normOS));
    tangentOS = normalize(mul(rotMatrix, tangentOS));
}

#endif
