using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Catalog;

namespace TinyMetropolis.Models.Items;

/// <summary>Finds any item by its code (PhilCity: InsumoResolver).</summary>
public static class ItemResolver
{
    /// <summary>Every item of the game, in display order.</summary>
    public static readonly IReadOnlyList<IItem> All = Materials.All
        .Concat(Specials.All)
        .Concat(Products.All)
        .OrderBy(i => i.Order)
        .ToList();

    private static readonly Dictionary<string, IItem> ByCode = All.ToDictionary(i => i.Code);

    public static IItem Get(string code) =>
        ByCode.TryGetValue(code, out var item) ? item : throw new KeyNotFoundException($"Item not found: {code}");

    public static IItem? Find(string code) => ByCode.GetValueOrDefault(code);
}

/// <summary>How items behave in this game (time scale, production cost, XP).</summary>
public static class ItemRules
{
    /// <summary>Real seconds (at 1x) for each PhilCity minute of production time.</summary>
    public const double SecondsPerMinute = 24;

    public static double ProductionSeconds(this IItem item) => item.ProductionTime.TotalMinutes * SecondsPerMinute;

    /// <summary>Money paid to start producing an item.</summary>
    public static int ProductionCost(this IItem item) => Math.Max(1, item.Value / 10);

    /// <summary>XP earned when the item is delivered to the warehouse.</summary>
    public static int Xp(this IItem item) => Math.Max(1, (int)Math.Round(item.Value / 20.0));

    public static string RequirementsText(this IItem item) => item.Requirements.Count == 0
        ? "no inputs"
        : string.Join(", ", item.Requirements.Select(r => $"{r.Quantity} {r.Item.Name}"));
}
