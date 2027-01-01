namespace SpaceGame.Sim;

public enum ShipType : byte { Interceptor, Bomber, Flak, Destroyer, Colony }

/// <summary>Which column of the damage table a hull uses.</summary>
public enum HullClass : byte { Wing, Warship }

/// <summary>
/// Everything that can be tuned about a ship. Distances are in world units
/// (a destroyer is about 70 long), times in seconds.
/// </summary>
public sealed record ShipStats(
    string Name, string Plural, HullClass Class, int Supply,
    float Hull, float DamagePerSecond, float Cooldown, float Range, float HalfArcDegrees,
    float VsWing, float VsWarship,
    float MaxSpeed, float Acceleration, float TurnDegrees, float Radius, float ShotSpeed)
{
    public GunType Gun { get; init; }
    public DefenceType Defence { get; init; }
    public float Shield { get; init; }
    /// <summary>How well the weapon works against a planet.</summary>
    public float VsPlanet { get; init; }
    public int Credits { get; init; }
    public int Ore { get; init; }
    public float BuildSeconds { get; init; }
    public bool Armed => DamagePerSecond > 0;
    public bool IsWing => Class == HullClass.Wing;
    public float ShotDamage => DamagePerSecond * Cooldown;
    public float Against(HullClass c) => c == HullClass.Wing ? VsWing : VsWarship;
}

public static class Ships
{
    /// <summary>
    /// The design document expects its hull numbers to be too low for fights to last
    /// 30 to 60 seconds. This one number makes every ship tougher by the same amount.
    /// </summary>
    public const float HullScale = 2.0f;

    /// <summary>Extra damage a destroyer takes from behind.</summary>
    public const float RearDamage = 1.5f;

    public const int TypeCount = 5;
    /// <summary>The fighting types come first, so they are 0 to WarshipTypes - 1.</summary>
    public const int WarshipTypes = 4;

    // Supply, hull, damage per second and the damage table come from the design document,
    // and so do prices. Build times are guesses.
    private static readonly ShipStats[] All =
    {
        new("Interceptor wing", "Interceptors", HullClass.Wing, 2,
            120 * HullScale, 10, 0.5f, 190, 50, 1.00f, 0.20f, 185, 225, 160, 22, 900) { VsPlanet = 0.1f, Credits = 60, Ore = 40, BuildSeconds = 7 },
        new("Bomber wing", "Bombers", HullClass.Wing, 3,
            130 * HullScale, 22, 3.0f, 280, 40, 0.10f, 1.00f, 140, 150, 105, 24, 330) { VsPlanet = 1.5f, Credits = 90, Ore = 60, BuildSeconds = 10 },
        new("Flak frigate", "Flak frigates", HullClass.Warship, 4,
            420 * HullScale, 18, 0.8f, 320, 180, 1.50f, 0.35f, 68, 34, 48, 30, 800) { VsPlanet = 0.2f, Credits = 120, Ore = 80, BuildSeconds = 12 },
        new("Destroyer", "Destroyers", HullClass.Warship, 7,
            900 * HullScale, 38, 2.0f, 430, 65, 0.20f, 1.00f, 54, 23, 28, 44, 700) { VsPlanet = 0.8f, Credits = 210, Ore = 140, BuildSeconds = 20 },
        new("Colony ship", "Colony ships", HullClass.Warship, 8,
            500 * HullScale, 0, 1, 0, 180, 0, 0, 60, 26, 32, 40, 1) { Credits = 300, Ore = 100, BuildSeconds = 18 },
    };

    public static ShipStats Of(ShipType t) => All[(int)t];
}
