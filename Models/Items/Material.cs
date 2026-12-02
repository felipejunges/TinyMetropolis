using System;
using System.Collections.Generic;

namespace TinyMetropolis.Models.Items;

/// <summary>Raw material, made from nothing in the Materials Factory (PhilCity: Material).</summary>
public sealed class Material : IItem
{
    public Material(int order, string code, string name, string group, TimeSpan productionTime, int unlockLevel, int value)
    {
        Order = order;
        Code = code;
        Name = name;
        Group = group;
        ProductionTime = productionTime;
        UnlockLevel = unlockLevel;
        Value = value;
    }

    public int Order { get; }
    public string Code { get; }
    public string Name { get; }
    public string Group { get; }
    public TimeSpan ProductionTime { get; }
    public int UnlockLevel { get; }
    public int Value { get; }
    public int Tier => 1;
    public IReadOnlyList<(IItem Item, int Quantity)> Requirements => Array.Empty<(IItem, int)>();
}
