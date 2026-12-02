using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Chairs, tables, rugs, china cabinets and couches.</summary>
public sealed class FurnitureFactory : Factory
{
    public override BuildingType Type => BuildingType.FurnitureFactory;
    public override string Name => "Furniture Factory";
    public override int Price => 8000;
    public override int UnlockLevel => 10;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Furniture;
    public override string Label => "FURN";
    public override int PowerUse => 8;
    public override int WaterUse => 4;
}
