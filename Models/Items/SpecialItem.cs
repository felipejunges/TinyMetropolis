using System;
using System.Collections.Generic;

namespace TinyMetropolis.Models.Items;

/// <summary>
/// Item that can't be produced (PhilCity: Especial). Warehouse specials (<see cref="Catalog.Specials"/>)
/// are found by chance (houses that evolve, delivery trucks, Christmas) and upgrade warehouses;
/// expansion items (<see cref="Catalog.Expansions"/>) come with every delivered daily order and buy land.
/// </summary>
public sealed class SpecialItem : IItem
{
    public SpecialItem(int order, string code, string name, int value, string group, string use)
    {
        Group = group;
        Use = use;
        Order = order;
        Code = code;
        Name = name;
        Value = value;
    }

    public int Order { get; }
    public string Code { get; }
    public string Name { get; }
    public string Group { get; }

    /// <summary>What it is for, e.g. "upgrades warehouses" (help texts and messages).</summary>
    public string Use { get; }
    public TimeSpan ProductionTime => TimeSpan.Zero;
    public int UnlockLevel => 1;
    public int Value { get; }
    public int Tier => 1;
    public IReadOnlyList<(IItem Item, int Quantity)> Requirements => Array.Empty<(IItem, int)>();
}
