using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Catalog;

/// <summary>Special items (PhilCity: Consts/Especiais). They can't be produced, only found; they upgrade warehouses.</summary>
public static class Specials
{
    private const string Group = "Special";
    private const string Use = "upgrades warehouses";

    public static readonly IItem Drain = new SpecialItem(12, "Drain", "Drain", 650, Group, Use);
    public static readonly IItem Lock = new SpecialItem(13, "Lock", "Lock", 650, Group, Use);
    public static readonly IItem Camera = new SpecialItem(14, "Camera", "Camera", 650, Group, Use);

    public static readonly IItem[] All = { Drain, Lock, Camera };
}
