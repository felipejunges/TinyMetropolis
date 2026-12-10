using System;

namespace TinyMetropolis.Models;

/// <summary>
/// Early-game help: roads, services (police, fire, hospital, school, plaza) and utilities (power, water, sewage)
/// pay only part of their daily running cost (base upkeep + usage) while the city level is low.
/// Construction and upgrade prices are not affected. Change <see cref="FreeUpToLevel"/> / <see cref="FullAtLevel"/> to retune.
/// </summary>
public static class InfraCostRamp
{
    /// <summary>Up to this city level (inclusive) the daily cost is free.</summary>
    public const int FreeUpToLevel = 5;

    /// <summary>From this city level on the full daily cost is paid; in between, the share grows evenly each level.</summary>
    public const int FullAtLevel = 20;

    /// <summary>Share of the daily cost paid at this city level (0–1): 0 up to Lv 5, then +1/15 per level, 100% at Lv 20.</summary>
    public static double Share(int cityLevel) =>
        Math.Clamp((double)(cityLevel - FreeUpToLevel) / (FullAtLevel - FreeUpToLevel), 0, 1);

    /// <summary>Buildings that get the discount: roads, service stations and utilities.</summary>
    public static bool Applies(BuildingType type) => FinanceInfo.UpkeepOf(type) is { } c && Applies(c);

    public static bool Applies(FinanceCategory category) =>
        category is FinanceCategory.UpkeepRoads or FinanceCategory.UpkeepServices or FinanceCategory.UpkeepUtilities;

    /// <summary>Daily total actually paid for an upkeep category at this city level. Rounded once per category,
    /// not per building, so $1 road tiles aren't rounded away.</summary>
    public static long Paid(FinanceCategory category, long fullCost, int cityLevel) =>
        Applies(category)
            ? (long)Math.Round(fullCost * Share(cityLevel), MidpointRounding.AwayFromZero)
            : fullCost;

    /// <summary>Daily cost paid for one building at this city level (inspector text).</summary>
    public static int Paid(Building b, int cityLevel) =>
        Applies(b.Type) ? (int)Math.Round(b.DailyCost * Share(cityLevel), MidpointRounding.AwayFromZero) : b.DailyCost;
}
