using System;

namespace TinyMetropolis.Models;

/// <summary>
/// Tuning of Overtime (👷): a city-wide pool, refilled on the computer's real clock, spent to
/// rush (finish at once) an item a factory is producing. The cap makes each rush a real choice.
/// </summary>
public static class OvertimeRules
{
    /// <summary>Most Overtime the pool holds; refills while full are lost. Below <see cref="MaxCost"/>: items with
    /// more than 120 minutes left (cost 12+) can't be rushed until they get there.</summary>
    public const int Max = 10;

    /// <summary>Overtime a new city starts with (it then earns one per <see cref="RefillEvery"/>). Older saves start full.</summary>
    public const int Start = 0;

    /// <summary>Real time to earn one point (also while the game is closed).</summary>
    public static readonly TimeSpan RefillEvery = TimeSpan.FromHours(1);

    /// <summary>After a rush the factory's workers rest: real time per point spent before it can rush again.</summary>
    public static readonly TimeSpan CooldownPerPoint = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Upper bounds (PhilCity minutes of production left) of the tiers 1–9; above the last one the
    /// tier is 10 (the longest item, Electrical components, takes 420 minutes).
    /// </summary>
    private static readonly int[] TierMinutes = { 15, 30, 60, 90, 120, 180, 240, 300, 360 };

    /// <summary>Overtime points per tier (tier 1 costs this, tier 10 costs 10× this).</summary>
    public const int PointsPerTier = 2;

    public const int MaxCost = 10 * PointsPerTier;

    /// <summary>Overtime needed to finish an item with the given PhilCity minutes of production left.</summary>
    public static int Cost(double minutesLeft)
    {
        var cost = 1;
        foreach (var limit in TierMinutes)
            if (minutesLeft > limit) cost++;
        return Math.Min(cost * PointsPerTier, MaxCost);
    }

    public static string Text(int points) => $"👷 {points}";
}
