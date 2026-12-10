using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

public enum BuildingType
{
    Road,
    House,
    MaterialsFactory,
    SuppliesFactory,
    ToolsFactory,
    FarmFactory,
    FurnitureFactory,
    GardeningFactory,
    FoodFactory,
    ClothingFactory,
    FastFoodFactory,
    AppliancesFactory,
    Warehouse,
    PowerPlant,
    WaterPump,
    Ruin,
    PoliceStation,
    FireStation,
    Hospital,
    School,
    SewagePlant,
    Plaza
}

/// <summary>Static data describing a kind of construction.</summary>
public sealed record BuildingDef(
    BuildingType Type,
    string Name,
    int Width,
    int Height,
    int Cost,
    int Upkeep,
    int PowerUse,
    int WaterUse,
    int PowerOutput,
    int WaterOutput,
    int ServiceRange,
    string Description,
    int SewageOutput = 0);

public static class Defs
{
    public static readonly IReadOnlyDictionary<BuildingType, BuildingDef> All = Build();

    private static Dictionary<BuildingType, BuildingDef> Build()
    {
        var defs = Fixed();
        // Factories take their price and needs from the factory classes (Models/Factories).
        foreach (var f in FactoryCatalog.All)
            defs[f.Type] = new BuildingDef(f.Type, f.Name, 2, 2, f.Price, f.Upkeep, f.PowerUse, f.WaterUse, 0, 0, 0,
                $"{(f.ProducesInParallel ? "Parallel" : "Sequential")} production. Makes: {string.Join(", ", f.Items.Select(i => i.Name))}.");
        return defs;
    }

    private static Dictionary<BuildingType, BuildingDef> Fixed() => new()
    {
        [BuildingType.Road] = new(BuildingType.Road, "Road", 1, 1, 10, 1, 0, 0, 0, 0, 0,
            "Connects constructions. Must touch an existing road."),
        [BuildingType.House] = new(BuildingType.House, "House", 2, 2, 300, 0, 3, 2, 0, 0, 0,
            "An empty lot: build the house on it with a few products, then keep upgrading it."),
        [BuildingType.Warehouse] = new(BuildingType.Warehouse, "Warehouse", 2, 2, 1500, 8, 2, 0, 0, 0, 0,
            "Stores 40 products. Factories must reach it by road."),
        [BuildingType.PowerPlant] = new(BuildingType.PowerPlant, "Power Plant", 2, 2, 3000, 15, 0, 0, 60, 0, 0,
            $"Produces 60 MW of electricity. Costs a base upkeep plus ${UtilityCosts.PerMwUsed:0.##}/day per MW the city uses."),
        [BuildingType.WaterPump] = new(BuildingType.WaterPump, "Water Pump", 1, 1, 1200, 6, 4, 0, 0, 40, 0,
            $"Pumps 40 kL of water. Needs electricity. Costs a base upkeep plus ${UtilityCosts.PerKlUsed:0.##}/day per kL used."),
        [BuildingType.Ruin] = new(BuildingType.Ruin, "Burned Ruins", 2, 2, 0, 0, 0, 0, 0, 0, 0,
            "What is left after a fire. Rebuild it, bulldoze it, or wait until it is cleared."),
        [BuildingType.PoliceStation] = new(BuildingType.PoliceStation, "Police Station", 2, 2, 2000, 25, 5, 2, 0, 0, 8,
            $"Protects up to 600 residents in houses up to 8 road tiles away (nearest first). {ServiceCosts.Text}"),
        [BuildingType.FireStation] = new(BuildingType.FireStation, "Fire Station", 2, 2, 2000, 25, 5, 4, 0, 0, 7,
            $"Protects up to 600 residents in houses up to 7 road tiles away (nearest first). {ServiceCosts.Text}"),
        [BuildingType.Hospital] = new(BuildingType.Hospital, "Hospital", 2, 2, 2500, 30, 6, 4, 0, 0, 8,
            $"Treats up to 600 residents in houses up to 8 road tiles away (nearest first). {ServiceCosts.Text}"),
        [BuildingType.School] = new(BuildingType.School, "School", 2, 2, 2200, 20, 4, 2, 0, 0, 8,
            $"Teaches up to 600 residents in houses up to 8 road tiles away (nearest first): +{Services.Get(ServiceKind.Education).CoveredPoints} happiness. {ServiceCosts.Text}"),
        [BuildingType.SewagePlant] = new(BuildingType.SewagePlant, "Sewage Plant", 2, 2, 2000, 10, 4, 0, 0, 0, 0,
            $"Treats 40 kL of sewage (every building makes as much sewage as the water it uses). Needs electricity. " +
            $"Costs a base upkeep plus ${UtilityCosts.PerSewageKlUsed:0.##}/day per kL treated.",
            SewageOutput: 40),
        [BuildingType.Plaza] = new(BuildingType.Plaza, "Plaza", 2, 2, 800, 5, 0, 0, 0, 0, 6,
            $"A green square: houses up to 6 road tiles away get +{Services.Get(ServiceKind.Leisure).CoveredPoints} happiness (no capacity limit). Needs only a road."),
    };

    public static BuildingDef Get(BuildingType type) => All[type];
}

public static class HouseLevels
{
    public const int MaxLevel = 5;

    public static readonly string[] Names = { "Empty Lot", "Shack", "Cottage", "Townhouse", "Apartment", "Tower" };
    public static readonly int[] Residents = { 0, 8, 20, 45, 100, 200 };

    /// <summary>Money needed to reach a level.</summary>
    /// (Apartment and Tower are steep on purpose: they pay the most taxes, so they must take longer to pay back.)
    public static readonly int[] UpgradeCost = { 0, 0, 400, 1200, 6000, 25000 };

    /// <summary>Approximate total value of the items a house asks for to reach a level.</summary>
    public static readonly int[] RequestValue = { 0, 20, 60, 250, 700, 1600 };

    /// <summary>How many different items a house asks for to reach a level (min, max).</summary>
    public static readonly (int Min, int Max)[] RequestKinds = { (0, 0), (1, 1), (1, 2), (2, 2), (2, 3), (3, 3) };

    public static string ItemsText(IEnumerable<(IItem Item, int Quantity)> items) =>
        string.Join(", ", items.Select(i => $"{i.Quantity} {i.Item.Name}"));

    /// <summary>Chance that residents give a gift when their house reaches a level: one of <see cref="GiftItems"/>, at random.</summary>
    public static readonly double[] SpecialItemChance = { 0, 0.01, 0.05, 0.10, 0.25, 0.50 };

    /// <summary>What a house evolution may give: the warehouse specials and the expansion items, all equally likely.</summary>
    public static readonly IItem[] GiftItems = Specials.All.Concat(Expansions.All).ToArray();

    /// <summary>"1% at Lv 1, 5% at Lv 2, …" for help texts.</summary>
    public static string SpecialItemChanceText =>
        string.Join(", ", Enumerable.Range(1, MaxLevel).Select(l => $"{SpecialItemChance[l]:P0} at Lv {l}"));

    /// <summary>Game days a house must wait after reaching a level before it can upgrade again.</summary>
    public static readonly int[] CooldownDays = { 0, 20, 40, 60, 100, 0 };

    /// <summary>Game days to wait for a new request after paying for one, by the level it is for.</summary>
    public static readonly double[] RequestDelayDays = { 0, 1, 1, 2, 3, 4 };

    public static int PowerUse(int level) => level == 0 ? 0 : 1 + level * 2;
    public static int WaterUse(int level) => level * 2;

    /// <summary>How much of a police / fire station's, hospital's or school's capacity a house uses (its residents).</summary>
    public static int ServiceLoad(int level) => Residents[Math.Clamp(level, 0, MaxLevel)];
}

/// <summary>
/// Happiness of a house (0–100): a base plus points from what serves it (per service: see
/// <see cref="Services"/>). Taxes scale with it: 0 → ×0.5, 50 → ×1.0, 100 → ×1.5. See City.HappinessFactors.
/// </summary>
public static class Happiness
{
    /// <summary>Base happiness: with every service covering a house (+50 in all) it reaches exactly 100.</summary>
    public const int Base = 50;
    public const int Sick = -30;

    public static double TaxMultiplier(int happiness) => 0.5 + Math.Clamp(happiness, 0, 100) / 100.0;

    public static string Face(int happiness) => happiness >= 75 ? "😄" : happiness >= 50 ? "🙂" : happiness >= 30 ? "😐" : "☹";
}

/// <summary>Warehouse levels: more capacity, paid with money and special items. There is no maximum level.</summary>
public static class WarehouseLevels
{
    /// <summary>Capacity added by each level.</summary>
    public const int CapacityPerLevel = 10;

    public static int Capacity(int level) => 40 + CapacityPerLevel * (Math.Max(level, 1) - 1);

    /// <summary>$50 per item of the capacity above the first level (the same money per capacity as the old +20 levels).</summary>
    public static int UpgradeCost(int nextLevel) => 500 * (nextLevel - 1);

    /// <summary>Save version from which warehouse levels add <see cref="CapacityPerLevel"/> (before: +20 per level).</summary>
    public const int TenPerLevelSaveVersion = 11;

    /// <summary>Level, in the +10 scale, of a warehouse saved at an old (+20) level: same capacity.</summary>
    public static int FromOldLevel(int oldLevel) => 1 + 2 * (Math.Max(oldLevel, 1) - 1);

    /// <summary>Up to this capacity an upgrade takes 1 of each special item.</summary>
    public const int FirstItemBand = 100;

    /// <summary>Every further band of this much capacity takes one more of each (101–150: 2, 151–200: 3, …).</summary>
    public const int ItemBandSize = 50;

    /// <summary>Of each special item, to upgrade to a level: set by the capacity that level reaches.</summary>
    public static int SpecialItemsPerUpgrade(int nextLevel)
    {
        var capacity = Capacity(nextLevel);
        return capacity <= FirstItemBand ? 1 : 1 + (capacity - FirstItemBand + ItemBandSize - 1) / ItemBandSize;
    }

    /// <summary>Special items needed to reach a level: <see cref="SpecialItemsPerUpgrade"/> of each.</summary>
    public static (IItem Item, int Quantity)[] UpgradeItems(int nextLevel) =>
        Specials.All.Select(s => (s, SpecialItemsPerUpgrade(nextLevel))).ToArray();
}

/// <summary>Running cost of power plants, water pumps and sewage plants: base upkeep + a price per unit actually used.</summary>
public static class UtilityCosts
{
    public const double PerMwUsed = 0.5;
    public const double PerKlUsed = 0.25;
    public const double PerSewageKlUsed = 0.2;
}

/// <summary>
/// Police / fire stations, hospitals and schools: base upkeep + a price per resident they serve,
/// so a city's running costs grow with its population (not only with its number of buildings).
/// </summary>
public static class ServiceCosts
{
    public const double PerResidentServed = 0.0625;

    public static string Text => $"Costs a base upkeep plus ${PerResidentServed:0.####}/day per resident served.";
}

/// <summary>
/// Big cities collect taxes less efficiently: every house's taxes are multiplied by
/// <see cref="Multiplier"/>, which is 1 up to <see cref="FreeResidents"/> and then falls
/// (to ½ at FreeResidents + HalfAtExtra residents), never below <see cref="Floor"/>.
/// The early game is untouched; a huge city still grows, but much more slowly.
/// </summary>
public static class TaxEfficiency
{
    public const int FreeResidents = 2000;
    public const int HalfAtExtra = 25000;
    public const double Floor = 0.4;

    public static double Multiplier(int population) => population <= FreeResidents
        ? 1.0
        : Math.Max(Floor, 1.0 / (1.0 + (population - FreeResidents) / (double)HalfAtExtra));
}

/// <summary>Upgrades of police / fire stations, hospitals, schools, power plants, water pumps and sewage plants.</summary>
public static class FacilityLevels
{
    public const int MaxLevel = 4;

    public static readonly string[] Names = { "", "Basic", "Improved", "Advanced", "Elite" };

    private static readonly double[] OutputMult = { 0, 1, 1.5, 2.15, 3.0 };
    private static readonly int[] RangeBonus = { 0, 0, 3, 6, 9 };
    /// <summary>
    /// Base upkeep grows faster than output / capacity (1.5×, 2.15×, 3×), so evolved buildings cost
    /// more per unit they provide than level 1 ones: upgrading saves space, not money.
    /// </summary>
    private static readonly double[] UpkeepMult = { 0, 1, 1.6, 2.5, 3.8 };
    /// <summary>Multiplier on the per-unit usage price (per MW / kL / resident served).</summary>
    private static readonly double[] UsageRateMult = { 0, 1, 1.1, 1.2, 1.3 };
    private static readonly int[] PowerUseBonus = { 0, 0, 1, 2, 3 };

    /// <summary>Police / fire stations, hospitals and schools: how many residents one can serve.</summary>
    private static readonly int[] Capacity = { 0, 600, 1200, 2000, 3200 };

    /// <summary>Price to reach a level, as a multiple of the build price.</summary>
    private static readonly double[] CostMult = { 0, 0, 1.0, 2.0, 3.5 };

    /// <summary>Capacity services (see <see cref="Services"/>) and utilities can be upgraded; plazas can't.</summary>
    public static bool IsUpgradable(BuildingType t) =>
        Services.ForStation(t) is { HasCapacity: true } ||
        t is BuildingType.PowerPlant or BuildingType.WaterPump or BuildingType.SewagePlant;

    private static int L(int level) => Math.Clamp(level, 1, MaxLevel);

    public static int UpgradeCost(BuildingDef d, int level) => (int)(d.Cost * CostMult[L(level)]);
    public static int ServiceRange(BuildingDef d, int level) => d.ServiceRange == 0 ? 0 : d.ServiceRange + RangeBonus[L(level)];
    /// <remarks>0 for services without capacity (plazas): they reach every house in range and pay no per-resident cost.</remarks>
    public static int ServiceCapacity(BuildingDef d, int level) =>
        Services.ForStation(d.Type) is { HasCapacity: true } ? Capacity[L(level)] : 0;
    public static int PowerOutput(BuildingDef d, int level) => (int)Math.Round(d.PowerOutput * OutputMult[L(level)]);
    public static int WaterOutput(BuildingDef d, int level) => (int)Math.Round(d.WaterOutput * OutputMult[L(level)]);
    public static int SewageOutput(BuildingDef d, int level) => (int)Math.Round(d.SewageOutput * OutputMult[L(level)]);
    public static int Upkeep(BuildingDef d, int level) => (int)Math.Round(d.Upkeep * UpkeepMult[L(level)]);
    public static double UsageRate(double baseRate, int level) => baseRate * UsageRateMult[L(level)];
    public static int PowerUse(BuildingDef d, int level) => d.PowerUse == 0 ? 0 : d.PowerUse + PowerUseBonus[L(level)];
}
