using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Ice cream sandwiches, pizza, burgers, fries, lemonade and popcorn.</summary>
public sealed class FastFoodFactory : Factory
{
    public override BuildingType Type => BuildingType.FastFoodFactory;
    public override string Name => "Fast Food Factory";
    public override int Price => 25000;
    public override int UnlockLevel => 25;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.FastFood;
    public override string Label => "FAST";
    public override int PowerUse => 12;
    public override int WaterUse => 10;
}
