using System;
using System.Linq;

namespace SpaceGame.Sim;

public enum GunType : byte { Cannon, Laser, Plasma }
public enum DefenceType : byte { Plain, Armor, Shields }

/// <summary>
/// The upgrades one side brings: a gun and a defence for each ship type. Anything
/// but the standard fit costs a point. On the map there is no limit: upgrades are
/// bought instead, and research should later fill in the same slots.
/// </summary>
public sealed class Loadout
{
    public const int Points = 5;
    public int Limit { get; init; } = Points;

    public const float LaserRange = 1.25f, LaserVsShield = 1.5f, LaserVsArmor = 0.8f;
    public const float PlasmaDamage = 1.15f, PlasmaVsShield = 0.8f, PlasmaVsArmor = 1.4f;
    public const float ArmorTakes = 0.75f, ArmorSpeed = 0.9f;
    public const float ShieldShare = 0.25f;      // of hull
    public const float ShieldDelay = 5;         // seconds without a hit before it recharges
    public const float ShieldRecharge = 0.08f;  // of the full shield, each second

    private readonly GunType[] _guns = new GunType[Ships.TypeCount];
    private readonly DefenceType[] _defences = new DefenceType[Ships.TypeCount];

    public GunType Gun(ShipType t) => _guns[(int)t];
    public DefenceType Defence(ShipType t) => _defences[(int)t];
    public int Spent => _guns.Count(g => g != GunType.Cannon) + _defences.Count(d => d != DefenceType.Plain);

    /// <summary>Changes a slot, unless that would cost more points than there are.</summary>
    public bool Set(ShipType t, GunType g) => Change(_guns, t, g);
    public bool Set(ShipType t, DefenceType d) => Change(_defences, t, d);

    private bool Change<T>(T[] slots, ShipType t, T value) where T : struct, Enum
    {
        if ((int)t >= Ships.WarshipTypes) return false;
        var old = slots[(int)t];
        slots[(int)t] = value;
        if (Spent <= Limit) return true;
        slots[(int)t] = old;
        return false;
    }

    public Loadout Copy()
    {
        var c = new Loadout { Limit = Limit };
        _guns.CopyTo(c._guns, 0);
        _defences.CopyTo(c._defences, 0);
        return c;
    }

    public ShipStats Apply(ShipType t)
    {
        var s = Ships.Of(t) with { Gun = Gun(t), Defence = Defence(t) };
        if (s.Gun == GunType.Laser) s = s with { Range = s.Range * LaserRange, ShotSpeed = 6000 };
        if (s.Gun == GunType.Plasma) s = s with { DamagePerSecond = s.DamagePerSecond * PlasmaDamage, ShotSpeed = s.ShotSpeed * 0.7f };
        if (s.Defence == DefenceType.Armor) s = s with { MaxSpeed = s.MaxSpeed * ArmorSpeed };
        if (s.Defence == DefenceType.Shields) s = s with { Shield = s.Hull * ShieldShare };
        return s;
    }

    /// <summary>A reasonable mix to start from.</summary>
    public static Loadout Suggested()
    {
        var l = new Loadout();
        l.Set(ShipType.Destroyer, GunType.Plasma);
        l.Set(ShipType.Destroyer, DefenceType.Armor);
        l.Set(ShipType.Flak, GunType.Laser);
        l.Set(ShipType.Flak, DefenceType.Shields);
        l.Set(ShipType.Bomber, DefenceType.Shields);
        return l;
    }

    /// <summary>Spends every point at random.</summary>
    public static Loadout Random(Random r)
    {
        var l = new Loadout();
        while (l.Spent < Points)
        {
            var t = (ShipType)r.Next(Ships.WarshipTypes);
            if (r.Next(2) == 0) { if (l.Gun(t) == GunType.Cannon) l.Set(t, (GunType)r.Next(1, 3)); }
            else if (l.Defence(t) == DefenceType.Plain) l.Set(t, (DefenceType)r.Next(1, 3));
        }
        return l;
    }

    /// <summary>Fills one standard slot at random, if any is left.</summary>
    public void AddRandom(Random r)
    {
        var open = Enumerable.Range(0, Ships.WarshipTypes * 2)
            .Where(i => i % 2 == 0 ? _guns[i / 2] == GunType.Cannon : _defences[i / 2] == DefenceType.Plain).ToArray();
        if (open.Length == 0) return;
        int slot = open[r.Next(open.Length)];
        if (slot % 2 == 0) Set((ShipType)(slot / 2), (GunType)r.Next(1, 3)); else Set((ShipType)(slot / 2), (DefenceType)r.Next(1, 3));
    }
}
