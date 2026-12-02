using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Nails, planks, bricks, cement, glue and paint.</summary>
public sealed class SuppliesFactory : Factory
{
    public override BuildingType Type => BuildingType.SuppliesFactory;
    public override string Name => "Construction Supplies Factory";
    public override int Price => 100;
    public override int UnlockLevel => 1;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Supplies;
    public override string Label => "SUPPLY";
    public override int PowerUse => 4;
    public override int WaterUse => 2;
}
