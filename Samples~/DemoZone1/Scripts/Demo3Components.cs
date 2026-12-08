using System.Runtime.InteropServices;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace SnivelerCode.GpuAnimation.DemoZone3
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3AttackProfile
    {
        public float RangeSq;
        public float Damage;
        public float Cooldown;
        public ushort DamageFrame;
        public byte AnimationIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3BattleData : IComponentData
    {
        public int2 GridSize;
        public float2 GridOrigin;
        public float MicroCellSize;
        public float HeatCellSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HeatmapCell
    {
        public int RedCount;
        public int BlueCount;
    }

    public enum Demo3UnitType : byte
    {
        Melee = 0,
        Archer = 1
    }

    public enum Demo3Faction : byte
    {
        Red = 0,
        Blue = 1
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3UnitConfigBlob
    {
        public Demo3AttackProfile Attacks;
        public float Radius;
        public Demo3UnitType UnityType;
        public byte AnimationHitIndex;
        public byte ParamSpeedIndex;
        public byte AnimationDeathIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3UnitConfig : IComponentData
    {
        public BlobAssetReference<Demo3UnitConfigBlob> Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3CombatData : IComponentData
    {
        public Entity CurrentTarget;
        public int2 LockedHeatmapCell;
        public float Health;
        public float CurrentCooldown;
        public byte CurrentAttackProfileIndex;
        public Demo3Faction Team;
        public bool HasDealtDamage;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3FactionData : IComponentData
    {
        public Demo3Faction Value;
    }

    public struct Demo3SpawnerTag : IComponentData, IEnableableComponent
    {
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3DeadData : IComponentData, IEnableableComponent
    {
        public float Progress;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3SpatialData
    {
        public Entity Entity;
        public float2 Position;
        public int CellIndex;
        public Demo3Faction Team;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3DamageMessage
    {
        public float Amount;
    }

    [MaterialProperty("_EmissionColor")]
    [StructLayout(LayoutKind.Sequential)]
    public struct Demo3MaterialEmissionColor : IComponentData
    {
        public float4 Value;
    }
}
