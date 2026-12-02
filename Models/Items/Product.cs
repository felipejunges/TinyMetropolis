using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyMetropolis.Models.Items;

/// <summary>Item made from other items (PhilCity: Produto).</summary>
public sealed class Product : IItem
{
    public Product(int order, string code, string name, string group, TimeSpan productionTime, int unlockLevel, int value,
        (IItem Item, int Quantity)[] requirements)
    {
        Order = order;
        Code = code;
        Name = name;
        Group = group;
        ProductionTime = productionTime;
        UnlockLevel = unlockLevel;
        Value = value;
        Requirements = requirements;
        Tier = requirements.Any() ? requirements.Max(r => r.Item.Tier) + 1 : 1;
    }

    public int Order { get; }
    public string Code { get; }
    public string Name { get; }
    public string Group { get; }
    public TimeSpan ProductionTime { get; }
    public int UnlockLevel { get; }
    public int Value { get; }
    public int Tier { get; }
    public IReadOnlyList<(IItem Item, int Quantity)> Requirements { get; }
}
