using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Vegetables, flour, fruit, cream, corn, cheese and beef.</summary>
public sealed class FarmFactory : Factory
{
    public override BuildingType Type => BuildingType.FarmFactory;
    public override string Name => "Farm";
    public override int Price => 5000;
    public override int UnlockLevel => 8;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Farm;
    public override string Label => "FARM";
    public override int PowerUse => 6;
    public override int WaterUse => 10;
}
