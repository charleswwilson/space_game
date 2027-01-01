using System.Numerics;

namespace SpaceGame.Sim;

public enum OrderKind : byte { Move, Attack, AttackMove, Retreat, Stop }

/// <summary>
/// The only way anyone changes a battle. The mouse, the computer opponent and,
/// later, a player on another machine all send these.
/// </summary>
public sealed record Command(
    byte Player, OrderKind Kind, int[] Ships,
    Vector2 Point = default, float? Facing = null, int Target = -1, bool Queue = false);

/// <summary>An order as held by one ship.</summary>
public struct Order
{
    public OrderKind Kind;
    public Vector2 Point;
    public float Facing;     // radians, NaN when it does not matter
    public int Target;
    public float SpeedLimit; // keeps a mixed group together while it travels
}

public enum BattleEventKind : byte { Fired, Hit, ShieldHit, Destroyed, JumpStarted, Jumped }

/// <summary>Something that happened this tick, for pictures and sound only.</summary>
public readonly record struct BattleEvent(
    BattleEventKind Kind, int Ship, int Other, Vector2 From, Vector2 To, float Amount);
