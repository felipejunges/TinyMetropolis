using System;
using System.Linq;
using TinyMetropolis.Models.Items;
using static TinyMetropolis.Models.Catalog.Materials;

namespace TinyMetropolis.Models.Catalog;

/// <summary>Products, grouped by the factory that makes them (PhilCity: Consts/Produtos).
/// Order matters: a product must be declared after the products it requires.</summary>
public static class Products
{
    private static readonly int Offset = Materials.All.Length + Specials.All.Length + Expansions.All.Length;

    private static IItem P(int order, string code, string name, string group, int minutes, int level, int value,
        params (IItem, int)[] requirements) =>
        new Product(Offset + order, code, name, group, TimeSpan.FromMinutes(minutes), level, value, requirements);

    // 1 - Supplies
    private const string GSupplies = "Supplies";
    public static readonly IItem Nails = P(1, "Nails", "Nails", GSupplies, 5, 1, 80, (Iron, 2));
    public static readonly IItem Planks = P(2, "Planks", "Planks", GSupplies, 30, 3, 120, (Wood, 2));
    public static readonly IItem Bricks = P(3, "Bricks", "Bricks", GSupplies, 20, 13, 190, (Minerals, 2));
    public static readonly IItem Cement = P(4, "Cement", "Cement", GSupplies, 50, 14, 440, (Minerals, 2), (Chemicals, 1));
    public static readonly IItem Glue = P(5, "Glue", "Glue", GSupplies, 60, 15, 440, (Plastic, 1), (Chemicals, 2));
    public static readonly IItem Paint = P(6, "Paint", "Paint", GSupplies, 60, 16, 320, (Iron, 2), (Minerals, 1), (Chemicals, 2));
    public static readonly IItem[] Supplies = { Nails, Planks, Bricks, Cement, Glue, Paint };

    // 2 - Tools
    private const string GTools = "Tools";
    public static readonly IItem Hammer = P(7, "Hammer", "Hammer", GTools, 14, 4, 90, (Iron, 1), (Wood, 1));
    public static readonly IItem MeasuringTape = P(8, "MeasuringTape", "Measuring tape", GTools, 20, 6, 110, (Iron, 1), (Plastic, 1));
    public static readonly IItem Shovel = P(9, "Shovel", "Shovel", GTools, 30, 9, 150, (Iron, 1), (Wood, 1), (Plastic, 1));
    public static readonly IItem Cutlery = P(10, "Cutlery", "Cutlery", GTools, 45, 17, 250, (Iron, 2), (Wood, 2), (Plastic, 2));
    public static readonly IItem Ladder = P(11, "Ladder", "Ladder", GTools, 60, 20, 420, (Iron, 2), (Planks, 2));
    public static readonly IItem Drill = P(12, "Drill", "Drill", GTools, 120, 30, 590, (Iron, 2), (Plastic, 2), (ElectricalComponents, 1));
    public static readonly IItem[] Tools = { Hammer, MeasuringTape, Shovel, Cutlery, Ladder, Drill };

    // 4 - Furniture
    private const string GFurniture = "Furniture";
    public static readonly IItem Chair = P(20, "Chair", "Chair", GFurniture, 20, 10, 300, (Wood, 2), (Nails, 1), (Hammer, 1));
    public static readonly IItem Table = P(21, "Table", "Table", GFurniture, 30, 16, 500, (Nails, 2), (Planks, 1), (Hammer, 1));
    public static readonly IItem Rug = P(22, "Rug", "Rug", GFurniture, 75, 25, 610, (Textiles, 2), (MeasuringTape, 1));
    public static readonly IItem ChinaCabinet = P(23, "ChinaCabinet", "China cabinet", GFurniture, 45, 26, 900, (Glass, 2), (Planks, 2), (Paint, 1));
    public static readonly IItem Couch = P(24, "Couch", "Couch", GFurniture, 150, 33, 1810, (Textiles, 3), (Glue, 1), (Drill, 1));
    public static readonly IItem[] Furniture = { Chair, Table, Rug, ChinaCabinet, Couch };

    // 5 - Gardening
    private const string GGardening = "Gardening";
    public static readonly IItem Grass = P(25, "Grass", "Grass", GGardening, 30, 14, 310, (Seeds, 1), (Shovel, 1));
    public static readonly IItem Plant = P(26, "Plant", "Plant", GGardening, 90, 16, 420, (Seeds, 2), (Shovel, 1));
    public static readonly IItem GardenFurniture = P(27, "GardenFurniture", "Garden furniture", GGardening, 135, 21, 820, (Plastic, 2), (Textiles, 2), (Planks, 2));
    public static readonly IItem FirePit = P(28, "FirePit", "Fire pit", GGardening, 240, 28, 1740, (Bricks, 2), (Cement, 2), (Shovel, 1));
    public static readonly IItem LawnMower = P(29, "LawnMower", "Lawn mower", GGardening, 120, 30, 840, (Iron, 3), (ElectricalComponents, 1), (Paint, 1));
    public static readonly IItem GardenGnome = P(30, "GardenGnome", "Garden gnome", GGardening, 90, 34, 1600, (Cement, 2), (Glue, 1));
    public static readonly IItem[] Gardening = { Grass, Plant, GardenFurniture, FirePit, LawnMower, GardenGnome };

    // 3 - Farm
    private const string GFarm = "Farm";
    public static readonly IItem Vegetables = P(13, "Vegetables", "Vegetables", GFarm, 20, 8, 160, (Seeds, 2));
    public static readonly IItem Flour = P(14, "Flour", "Flour", GFarm, 30, 17, 570, (Seeds, 2), (Textiles, 2));
    public static readonly IItem Fruit = P(15, "Fruit", "Fruit", GFarm, 90, 18, 730, (Seeds, 2), (Plant, 1));
    public static readonly IItem Cream = P(16, "Cream", "Cream", GFarm, 75, 23, 440, (AnimalFeed, 1));
    public static readonly IItem Corn = P(17, "Corn", "Corn", GFarm, 60, 24, 280, (Minerals, 1), (Seeds, 4));
    public static readonly IItem Cheese = P(18, "Cheese", "Cheese", GFarm, 105, 26, 660, (AnimalFeed, 2));
    public static readonly IItem Beef = P(19, "Beef", "Beef", GFarm, 150, 27, 860, (AnimalFeed, 3));
    public static readonly IItem[] Farm = { Vegetables, Flour, Fruit, Cream, Corn, Cheese, Beef };

    // 6 - Food (PhilCity: "Loja de doces")
    private const string GFood = "Food";
    public static readonly IItem Donuts = P(31, "Donuts", "Donuts", GFood, 45, 18, 950, (Sugar, 1), (Flour, 1));
    public static readonly IItem GreenSmoothie = P(32, "GreenSmoothie", "Green smoothie", GFood, 30, 20, 1150, (Vegetables, 1), (Fruit, 1));
    public static readonly IItem Brioche = P(33, "Brioche", "Brioche", GFood, 60, 25, 1840, (Flour, 2), (Cream, 1));
    public static readonly IItem CherryPie = P(34, "CherryPie", "Cherry pie", GFood, 90, 27, 2240, (Flour, 1), (Fruit, 1), (Cheese, 1));
    public static readonly IItem Yogurt = P(35, "Yogurt", "Yogurt", GFood, 240, 28, 1750, (Sugar, 1), (Fruit, 1), (Cream, 1));
    public static readonly IItem Coffee = P(36, "Coffee", "Coffee", GFood, 60, 33, 750, (Seeds, 2), (Sugar, 1), (Cream, 1));
    public static readonly IItem[] Food = { Donuts, GreenSmoothie, Brioche, CherryPie, Yogurt, Coffee };

    // 7 - Clothing (PhilCity: "Loja da moda")
    private const string GClothing = "Clothing";
    public static readonly IItem Cap = P(37, "Cap", "Cap", GClothing, 60, 19, 600, (Textiles, 2), (MeasuringTape, 1));
    public static readonly IItem Shoes = P(38, "Shoes", "Shoes", GClothing, 75, 21, 980, (Plastic, 1), (Textiles, 2), (Glue, 1));
    public static readonly IItem Watch = P(39, "Watch", "Watch", GClothing, 90, 22, 580, (Plastic, 2), (Chemicals, 1), (Glass, 1));
    public static readonly IItem Suit = P(40, "Suit", "Suit", GClothing, 210, 32, 1170, (Textiles, 3), (Glue, 1), (MeasuringTape, 1));
    public static readonly IItem Backpack = P(41, "Backpack", "Backpack", GClothing, 150, 34, 430, (Plastic, 2), (Textiles, 2), (MeasuringTape, 1));
    public static readonly IItem[] Clothing = { Cap, Shoes, Watch, Suit, Backpack };

    // 9 - Home appliances
    private const string GAppliances = "Home appliances";
    public static readonly IItem Grill = P(48, "Grill", "Grill", GAppliances, 165, 29, 530, (Iron, 3), (Cutlery, 1));
    public static readonly IItem Refrigerator = P(49, "Refrigerator", "Refrigerator", GAppliances, 210, 35, 1060, (Plastic, 2), (Chemicals, 2), (ElectricalComponents, 2));
    public static readonly IItem Lamp = P(50, "Lamp", "Lamp", GAppliances, 105, 36, 890, (Chemicals, 1), (Glass, 1), (ElectricalComponents, 1));
    public static readonly IItem Tv = P(51, "TV", "TV", GAppliances, 150, 38, 1280, (Plastic, 2), (Glass, 2), (ElectricalComponents, 2));
    public static readonly IItem Microwave = P(52, "Microwave", "Microwave", GAppliances, 120, 42, 480, (Iron, 4), (Glass, 1), (ElectricalComponents, 1));
    public static readonly IItem[] Appliances = { Grill, Refrigerator, Lamp, Tv, Microwave };

    // 8 - Fast food
    private const string GFastFood = "Fast food";
    public static readonly IItem IceCreamSandwich = P(42, "IceCreamSandwich", "Ice cream sandwich", GFastFood, 14, 25, 2560, (Cream, 1), (Brioche, 1));
    public static readonly IItem Pizza = P(43, "Pizza", "Pizza", GFastFood, 24, 28, 2560, (Flour, 1), (Cheese, 1), (Beef, 1));
    public static readonly IItem Burger = P(44, "Burger", "Burger", GFastFood, 35, 31, 3620, (Beef, 1), (Brioche, 1), (Grill, 1));
    public static readonly IItem Fries = P(45, "Fries", "French fries", GFastFood, 20, 33, 1050, (Vegetables, 1), (Cheese, 1));
    public static readonly IItem Lemonade = P(46, "Lemonade", "Lemonade", GFastFood, 60, 37, 1690, (Sugar, 2), (Glass, 2), (Fruit, 1));
    public static readonly IItem Popcorn = P(47, "Popcorn", "Popcorn", GFastFood, 30, 43, 1250, (Corn, 2), (Microwave, 1));
    public static readonly IItem[] FastFood = { IceCreamSandwich, Pizza, Burger, Fries, Lemonade, Popcorn };

    public static readonly IItem[] All = Supplies
        .Concat(Tools).Concat(Furniture).Concat(Gardening).Concat(Farm)
        .Concat(Food).Concat(Clothing).Concat(Appliances).Concat(FastFood)
        .ToArray();
}
