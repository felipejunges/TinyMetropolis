using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

public enum OrderState
{
    Open,
    Delivered,
    Missed,

    /// <summary>Turned down by the player: nothing lost, the streak is kept (but doesn't grow).</summary>
    Refused
}

/// <summary>
/// The daily delivery order: a truck comes to the warehouse at <see cref="OrderRules.OpenTime"/>
/// (the player's computer clock) and waits until <see cref="OrderRules.CloseTime"/> for the items.
/// </summary>
public sealed class DailyOrder
{
    /// <summary>The real-world day of the order (at most one per day).</summary>
    public DateOnly Date { get; init; }

    public List<(IItem Item, int Quantity)> Items { get; init; } = new();
    public OrderState State { get; set; }

    /// <summary>The late-afternoon reminder was shown.</summary>
    public bool Reminded { get; set; }

    /// <summary>Market value of the items (what selling them would pay).</summary>
    public int Value => Items.Sum(i => i.Item.Value * i.Quantity);

    public DateTime Deadline => Date.ToDateTime(OrderRules.CloseTime);
}

/// <summary>Tuning of the daily delivery order.</summary>
public static class OrderRules
{
    public static readonly TimeOnly OpenTime = new(12, 0);
    public static readonly TimeOnly CloseTime = new(20, 0);
    public static readonly TimeOnly ReminderTime = new(18, 0);

    /// <summary>Market value of an order: grows with the city level.</summary>
    public static int TargetValue(int cityLevel) => 150 + 90 * cityLevel;

    /// <summary>Kinds of items asked for: 2, then 3 from level 10, 4 from level 20.</summary>
    public static int Kinds(int cityLevel) => 2 + Math.Min(2, cityLevel / 10);

    public const int MaxQuantity = 20;

    /// <summary>Cash paid, as a multiple of the items' market value (before the streak bonus).</summary>
    public const double CashMultiplier = 1.75;

    /// <summary>Extra cash per consecutive day delivered (day 2 = +10%, …), up to <see cref="MaxStreakBonus"/>.</summary>
    public const double StreakBonusPerDay = 0.10;
    public const double MaxStreakBonus = 0.50;

    /// <summary>Special items given with every delivery (always), each one picked at random from <see cref="Catalog.Specials.All"/>.</summary>
    public const int SpecialItemsPerOrder = 1;

    /// <summary>Expansion items given with every delivery (always), each one picked at random from <see cref="Catalog.Expansions.All"/>.</summary>
    public const int ExpansionItemsPerOrder = 1;

    /// <summary>Real seconds after which the truck counts as parked even if it never arrived on the map.</summary>
    public static readonly TimeSpan TruckArrivalTimeout = TimeSpan.FromSeconds(90);

    /// <summary>Cash bonus for the n-th consecutive day delivered.</summary>
    public static double StreakBonus(int streak) => Math.Clamp((streak - 1) * StreakBonusPerDay, 0, MaxStreakBonus);
}
