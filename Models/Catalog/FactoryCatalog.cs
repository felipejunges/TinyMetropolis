using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Factories;

namespace TinyMetropolis.Models.Catalog;

/// <summary>Every factory type of the game (PhilCity: Consts/Fabricas).</summary>
public static class FactoryCatalog
{
    /// <summary>One instance of each factory, used to read its static information.</summary>
    public static readonly IReadOnlyList<Factory> All = new Factory[]
    {
        new MaterialsFactory(),
        new SuppliesFactory(),
        new ToolsFactory(),
        new FarmFactory(),
        new FurnitureFactory(),
        new GardeningFactory(),
        new FoodFactory(),
        new ClothingFactory(),
        new FastFoodFactory(),
        new AppliancesFactory(),
    };

    private static readonly Dictionary<BuildingType, Factory> ByType = All.ToDictionary(f => f.Type);

    public static bool IsFactory(BuildingType type) => ByType.ContainsKey(type);

    /// <summary>Static information of a factory type.</summary>
    public static Factory Info(BuildingType type) => ByType[type];

    /// <summary>A new factory (with its own empty queue) for a building.</summary>
    public static Factory Create(BuildingType type) => type switch
    {
        BuildingType.MaterialsFactory => new MaterialsFactory(),
        BuildingType.SuppliesFactory => new SuppliesFactory(),
        BuildingType.ToolsFactory => new ToolsFactory(),
        BuildingType.FarmFactory => new FarmFactory(),
        BuildingType.FurnitureFactory => new FurnitureFactory(),
        BuildingType.GardeningFactory => new GardeningFactory(),
        BuildingType.FoodFactory => new FoodFactory(),
        BuildingType.ClothingFactory => new ClothingFactory(),
        BuildingType.FastFoodFactory => new FastFoodFactory(),
        BuildingType.AppliancesFactory => new AppliancesFactory(),
        _ => throw new ArgumentException($"{type} is not a factory")
    };
}
