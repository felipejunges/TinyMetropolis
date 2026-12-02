using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Grass, plants, garden furniture, fire pits, lawn mowers and gnomes.</summary>
public sealed class GardeningFactory : Factory
{
    public override BuildingType Type => BuildingType.GardeningFactory;
    public override string Name => "Gardening Factory";
    public override int Price => 13000;
    public override int UnlockLevel => 14;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Gardening;
    public override string Label => "GARDEN";
    public override int PowerUse => 6;
    public override int WaterUse => 8;
}
