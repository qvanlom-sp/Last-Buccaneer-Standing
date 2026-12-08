namespace Blackwake.Game;

public enum HazardKind { Lightning, Poison, Kraken, Barrels, Skeletons }
public enum EffectKind { Cannon, Barricade, Ship, Lightning, Poison, Kraken, Barrels, Skeletons, Muzzle, Splash, Misfire }

public sealed record BattleEffect(int Id, EffectKind Kind, float X, float Y, float Scale, float ExpiresAt, int Direction);

public sealed class HazardWarning(int id, float y, float radius, float strikeAt)
{
    public int Id { get; } = id;
    public float Y { get; } = y;
    public float Radius { get; } = radius;
    public float StrikeAt { get; } = strikeAt;
    public bool Resolved { get; set; }
}

public sealed class BattleHazard
{
    private readonly List<HazardWarning> warnings = [];
    private readonly float startedAt;
    private float nextWarning;
    private float poisonX = 585;
    private float? poisonY;
    public BattleHazard(HazardKind kind, float time)
    {
        Kind = kind;
        startedAt = nextWarning = time;
    }

    public HazardKind Kind { get; }
    public IReadOnlyList<HazardWarning> Warnings => warnings;
    public float PoisonX => poisonX;
    public float? PoisonY => poisonY;
    public string Name => Kind switch
    {
        HazardKind.Lightning => "Lightning storm",
        HazardKind.Poison => "Poison cannonball",
        HazardKind.Kraken => "Kraken attack",
        HazardKind.Barrels => "Explosive barrels",
        _ => "Skeleton crew"
    };
    public string Hint => Kind switch
    {
        HazardKind.Lightning => "Move out of the marked strike zones.",
        HazardKind.Poison => "The cannonball tracks your ship. Dodge late.",
        HazardKind.Kraken => "Clear the water above the tentacle.",
        HazardKind.Barrels => "Steer between the blast zones.",
        _ => "Two skeleton skiffs are approaching."
    };

    internal bool Step(Battle battle, float delta)
    {
        var now = battle.Time;
        var player = battle.Player;
        var intensity = battle.HazardLevel;
        var damageScale = 1 + .32f * intensity;
        if (Kind == HazardKind.Skeletons)
        {
            if (now - startedAt < 1.45f - .16f * intensity) return false;
            battle.SpawnSkeletons();
            return true;
        }
        if (Kind == HazardKind.Poison)
        {
            poisonY ??= player.Y;
            if (now - startedAt < .55f - .07f * intensity) return false;
            if (poisonX > 280 - 12 * intensity)
            {
                var tracking = (145 + 15 * intensity) * delta;
                poisonY += Math.Clamp(player.Y - poisonY.Value, -tracking, tracking);
            }
            poisonX -= (295 + 16 * intensity) * delta;
            if (poisonX > player.RailX) return false;
            battle.HazardStrike(EffectKind.Poison, poisonY.Value, 36 + 3 * intensity, 4 * damageScale, poison: true);
            return true;
        }

        var (count, interval, warningTime, radius, damage, effect) = Kind switch
        {
            HazardKind.Lightning => (3, .82f, .72f, 29f, 15f, EffectKind.Lightning),
            HazardKind.Kraken => (2, 1.55f, 1.12f, 19f, 42f, EffectKind.Kraken),
            _ => (3, .54f, .97f, 29f, 22f, EffectKind.Barrels)
        };
        count += Kind == HazardKind.Kraken ? intensity / 3 : (intensity + 1) / 2;
        interval *= 1 - .10f * intensity;
        warningTime *= 1 - .12f * intensity;
        radius *= 1 + .10f * intensity;
        damage *= damageScale;

        if (warnings.Count < count && now >= nextWarning)
        {
            // Barrels spread across nearby lanes while the other hazards target the ship's current lane.
            var offset = Kind == HazardKind.Barrels ? (warnings.Count % 3 - 1) * (48 + 3 * intensity) : 0;
            warnings.Add(new(warnings.Count, Math.Clamp(player.Y + offset, 20, Battle.ArenaHeight - 20), radius, now + warningTime));
            nextWarning = now + interval;
        }

        var unresolved = false;
        foreach (var warning in warnings)
        {
            if (warning.Resolved) continue;
            if (now < warning.StrikeAt) { unresolved = true; continue; }
            warning.Resolved = true;
            battle.HazardStrike(effect, warning.Y, radius, damage);
        }
        return warnings.Count == count && !unresolved;
    }
}
