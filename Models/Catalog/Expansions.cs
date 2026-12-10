using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Catalog;

/// <summary>
/// Expansion items: like <see cref="Specials"/> they can't be produced. Every delivered daily order
/// gives one, picked at random (<see cref="OrderRules.ExpansionItemsPerOrder"/>), and house evolutions may give
/// one (<see cref="HouseLevels.GiftItems"/>); they buy new land (<see cref="LandRules"/>).
/// </summary>
public static class Expansions
{
    private const string Group = "Expansion";
    private const string Use = "expands the city's land";

    public static readonly IItem Blade = new SpecialItem(15, "Blade", "Blade", 650, Group, Use);
    public static readonly IItem Exhaust = new SpecialItem(16, "Exhaust", "Exhaust", 650, Group, Use);
    public static readonly IItem Wheel = new SpecialItem(17, "Wheel", "Wheel", 650, Group, Use);

    public static readonly IItem[] All = { Blade, Exhaust, Wheel };
}
