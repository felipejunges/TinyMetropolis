using System;
using System.Collections.Generic;

namespace TinyMetropolis.Models.Items;

/// <summary>Anything that can be produced, stored or used (PhilCity: IInsumo).</summary>
public interface IItem
{
    /// <summary>Display order.</summary>
    int Order { get; }

    /// <summary>Unique code, used in save files and as the inventory key.</summary>
    string Code { get; }

    string Name { get; }
    string Group { get; }

    /// <summary>Production time in "PhilCity minutes" (see <see cref="ItemRules.SecondsPerMinute"/>).</summary>
    TimeSpan ProductionTime { get; }

    /// <summary>City level needed to produce this item.</summary>
    int UnlockLevel { get; }

    /// <summary>Selling price.</summary>
    int Value { get; }

    /// <summary>Depth of the recipe: 1 for raw materials, requirements' max tier + 1 for products.</summary>
    int Tier { get; }

    /// <summary>Items consumed to produce this one (empty for materials and specials).</summary>
    IReadOnlyList<(IItem Item, int Quantity)> Requirements { get; }
}
