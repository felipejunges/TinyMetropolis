using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Caps, shoes, watches, suits and backpacks.</summary>
public sealed class ClothingFactory : Factory
{
    public override BuildingType Type => BuildingType.ClothingFactory;
    public override string Name => "Clothing Factory";
    public override int Price => 22000;
    public override int UnlockLevel => 19;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Clothing;
    public override string Label => "CLOTH";
    public override int PowerUse => 10;
    public override int WaterUse => 6;
}
