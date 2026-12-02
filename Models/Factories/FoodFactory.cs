using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Donuts, smoothies, brioche, pies, yogurt and coffee.</summary>
public sealed class FoodFactory : Factory
{
    public override BuildingType Type => BuildingType.FoodFactory;
    public override string Name => "Food Factory";
    public override int Price => 17000;
    public override int UnlockLevel => 18;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Food;
    public override string Label => "FOOD";
    public override int PowerUse => 10;
    public override int WaterUse => 8;
}
