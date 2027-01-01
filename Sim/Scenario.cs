using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpaceGame.Sim;

public static class Scenario
{
    /// <summary>The first battle: the same 100-supply fleet on each side of one planet.</summary>
    public static readonly (ShipType type, int count)[] StandardFleet =
    {
        (ShipType.Destroyer, 6), (ShipType.Flak, 6), (ShipType.Bomber, 6), (ShipType.Interceptor, 8),
    };

    public static Battle FirstBattle(Loadout? left = null, Loadout? right = null) =>
        Create(StandardFleet, StandardFleet, 1150, left, right);

    public static Battle Create((ShipType type, int count)[] left, (ShipType type, int count)[] right, float distance,
        Loadout? leftFit = null, Loadout? rightFit = null)
    {
        var b = new Battle(leftFit, rightFit);
        Place(b, 0, left, new Vector2(-distance, 0), 0);
        Place(b, 1, right, new Vector2(distance, 0), MathF.PI);
        return b;
    }

    public static void Place(Battle b, byte owner, IEnumerable<(ShipType type, int count)> fleet, Vector2 centre, float facing)
    {
        var fwd = Battle.Direction(facing);
        var side = new Vector2(-fwd.Y, fwd.X);
        float back = -130;
        foreach (var (type, count) in fleet)
        {
            float gap = Ships.Of(type).Radius * 2 + 32;
            for (int i = 0; i < count; i++)
                b.Add(owner, type, centre - fwd * back + side * ((i - (count - 1) / 2f) * gap), facing);
            back += gap;
        }
    }
}
