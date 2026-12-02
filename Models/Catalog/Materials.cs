using System;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Catalog;

/// <summary>Raw materials (PhilCity: Consts/Materiais).</summary>
public static class Materials
{
    private const string Group = "Materials";

    public static readonly IItem Iron = new Material(1, "Iron", "Iron", Group, TimeSpan.FromMinutes(1), 1, 10);
    public static readonly IItem Wood = new Material(2, "Wood", "Wood", Group, TimeSpan.FromMinutes(3), 2, 20);
    public static readonly IItem Plastic = new Material(3, "Plastic", "Plastic", Group, TimeSpan.FromMinutes(9), 5, 25);
    public static readonly IItem Seeds = new Material(4, "Seeds", "Seeds", Group, TimeSpan.FromMinutes(20), 7, 30);
    public static readonly IItem Minerals = new Material(5, "Minerals", "Minerals", Group, TimeSpan.FromMinutes(30), 11, 40);
    public static readonly IItem Chemicals = new Material(6, "Chemicals", "Chemicals", Group, TimeSpan.FromMinutes(120), 13, 60);
    public static readonly IItem Textiles = new Material(7, "Textiles", "Textiles", Group, TimeSpan.FromMinutes(180), 15, 90);
    public static readonly IItem Sugar = new Material(8, "Sugar", "Sugar", Group, TimeSpan.FromMinutes(240), 17, 110);
    public static readonly IItem Glass = new Material(9, "Glass", "Glass", Group, TimeSpan.FromMinutes(300), 19, 120);
    public static readonly IItem AnimalFeed = new Material(10, "AnimalFeed", "Animal feed", Group, TimeSpan.FromMinutes(360), 23, 140);
    public static readonly IItem ElectricalComponents = new Material(11, "ElectricalComponents", "Electrical components", Group, TimeSpan.FromMinutes(420), 29, 160);

    public static readonly IItem[] All =
    {
        Iron, Wood, Plastic, Seeds, Minerals, Chemicals, Textiles, Sugar, Glass, AnimalFeed, ElectricalComponents
    };
}
