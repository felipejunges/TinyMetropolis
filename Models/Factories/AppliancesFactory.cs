using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Grills, refrigerators, lamps, TVs and microwaves.</summary>
public sealed class AppliancesFactory : Factory
{
    public override BuildingType Type => BuildingType.AppliancesFactory;
    public override string Name => "Home Appliances Factory";
    public override int Price => 30000;
    public override int UnlockLevel => 29;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Appliances;
    public override string Label => "APPL";
    public override int PowerUse => 14;
    public override int WaterUse => 6;
}
