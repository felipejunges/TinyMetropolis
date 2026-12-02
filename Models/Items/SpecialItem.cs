using System;
using System.Collections.Generic;

namespace TinyMetropolis.Models.Items;

/// <summary>
/// Item that can't be produced (PhilCity: Especial). Found by chance when products are delivered
/// to the warehouse; used to upgrade warehouses.
/// </summary>
public sealed class SpecialItem : IItem
{
    public SpecialItem(int order, string code, string name, int value)
    {
        Order = order;
        Code = code;
        Name = name;
        Value = value;
    }

    public int Order { get; }
    public string Code { get; }
    public string Name { get; }
    public string Group => "Special";
    public TimeSpan ProductionTime => TimeSpan.Zero;
    public int UnlockLevel => 1;
    public int Value { get; }
    public int Tier => 1;
    public IReadOnlyList<(IItem Item, int Quantity)> Requirements => Array.Empty<(IItem, int)>();
}
