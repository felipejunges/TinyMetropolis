using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

/// <summary>
/// Daily delivery order (real-world clock): at 12:00 a truck drives from the highway to the warehouse
/// and waits until 20:00 for a list of items. Delivering pays cash, maybe a special item and a trophy.
/// The game must be open to deliver; there is no automatic delivery.
/// </summary>
public sealed partial class City
{
    /// <summary>Today's order (or the last one), null before the first.</summary>
    public DailyOrder? Order { get; private set; }

    /// <summary>Trophies earned by delivering orders (what they buy is decided later).</summary>
    public int Trophies { get; private set; }

    /// <summary>Consecutive days delivered, ending on <see cref="LastDeliveredDate"/>.</summary>
    public int OrderStreak { get; private set; }

    /// <summary>
    /// Last day that kept the streak alive: delivered, or refused (refusing loses nothing, so the
    /// chain continues the next day without growing).
    /// </summary>
    public DateOnly? LastDeliveredDate { get; private set; }

    /// <summary>Good news about the order (new order, delivered): shown as a pop-up.</summary>
    public event Action<string>? OrderNews;

    private bool _truckParked;
    private DateTime _truckSentAt;
    private DateTime _lastOrderCheck;

    public bool HasOpenOrder => Order is { State: OrderState.Open };

    /// <summary>The order truck is waiting at the warehouse (drawn on the map).</summary>
    public bool OrderTruckParked => HasOpenOrder && _truckParked;

    /// <summary>The streak shown to the player today (0 once a day was missed).</summary>
    public int CurrentStreak(DateOnly today) =>
        LastDeliveredDate is { } d && d >= today.AddDays(-1) ? OrderStreak : 0;

    /// <summary>The streak the open order would reach when delivered.</summary>
    public int StreakIfDelivered =>
        Order == null ? 0 : LastDeliveredDate == Order.Date.AddDays(-1) ? OrderStreak + 1 : 1;

    public long OrderCashReward => Order == null ? 0
        : (long)Math.Round(Order.Value * OrderRules.CashMultiplier * (1 + OrderRules.StreakBonus(StreakIfDelivered)));

    private Building? Warehouse => _buildings.FirstOrDefault(b => b.Type == BuildingType.Warehouse);

    /// <summary>
    /// Checks the real clock: closes an order whose deadline passed, reminds in the late afternoon and
    /// creates the day's order from 12:00. Cheap; runs about once a second (always, when forced).
    /// </summary>
    public void UpdateDailyOrder(DateTime now, bool force = false)
    {
        if (!force && (now - _lastOrderCheck).Duration() < TimeSpan.FromSeconds(1)) return;
        _lastOrderCheck = now;
        var today = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);

        if (Order is { State: OrderState.Open } open && now >= open.Deadline)
        {
            open.State = OrderState.Missed;
            OrderStreak = 0;
            SendOrderTruckAway();
            var text = $"🚚 The delivery truck left empty at {OrderRules.CloseTime:HH:mm}: the order of {open.Date:dd/MM} was missed (streak lost).";
            RaiseMessage(text);
            Alert?.Invoke(text, -1, -1);
            RaiseChanged();
        }

        if (Order is { State: OrderState.Open, Reminded: false } late && late.Date == today && time >= OrderRules.ReminderTime)
        {
            late.Reminded = true;
            if (!HasItems(late.Items))
            {
                var text = $"🚚 The delivery truck leaves at {OrderRules.CloseTime:HH:mm}! Still missing: {MissingText(late.Items)}.";
                RaiseMessage(text);
                Alert?.Invoke(text, -1, -1);
            }
        }

        if (time >= OrderRules.OpenTime && time < OrderRules.CloseTime && (Order == null || Order.Date < today))
            CreateOrder(today, now);

        if (HasOpenOrder && !_truckParked && now - _truckSentAt > OrderRules.TruckArrivalTimeout)
        {
            _truckParked = true; // the truck never showed up on the map (paused, cleared…): count it as there
            RaiseChanged();
        }
    }

    private void CreateOrder(DateOnly today, DateTime now)
    {
        Order = new DailyOrder
        {
            Date = today,
            Items = PickItems(OrderRules.TargetValue(Level), OrderRules.Kinds(Level), OrderRules.MaxQuantity),
            State = OrderState.Open
        };

        // The truck drives in from the highway; it counts as parked when it gets to the warehouse.
        _truckParked = false;
        _truckSentAt = now;
        if (Warehouse is not { } w || !Traffic.SpawnHighwayTruck(w, toWarehouse: true, () => { _truckParked = true; RaiseChanged(); }))
            _truckParked = true;

        var text = $"🚚 New delivery order until {OrderRules.CloseTime:HH:mm}: {HouseLevels.ItemsText(Order.Items)}. " +
                   $"Reward ${OrderCashReward:N0} and a 🏆 trophy.";
        RaiseMessage(text + (Warehouse == null ? " The truck loads at the warehouse — build one!" : ""));
        OrderNews?.Invoke(text);
        RaiseChanged();
    }

    private void SendOrderTruckAway()
    {
        if (_truckParked && Warehouse is { } w) Traffic.SpawnHighwayTruck(w, toWarehouse: false);
        _truckParked = false;
    }

    public string? CheckDeliverOrder()
    {
        if (Order is not { State: OrderState.Open } o) return "No open order right now";
        if (Warehouse is not { } w) return "Build a warehouse: the truck loads there";
        if (!w.Operational) return "The warehouse must be connected to the highway and working (power, water, sewage)";
        if (!_truckParked) return "The truck is still on its way to the warehouse";
        return HasItems(o.Items) ? null : "Missing in warehouse: " + MissingText(o.Items);
    }

    /// <summary>Loads the items on the truck and pays the reward.</summary>
    public bool TryDeliverOrder(out string? error)
    {
        error = CheckDeliverOrder();
        if (error != null) return false;
        var order = Order!;

        var cash = OrderCashReward;
        var streak = StreakIfDelivered;
        Take(order.Items);
        Cash(FinanceCategory.DeliveryOrders, cash);
        Trophies++;
        OrderStreak = streak;
        LastDeliveredDate = order.Date;
        order.State = OrderState.Delivered;

        var text = $"🚚 Order delivered! +${cash:N0} and a 🏆 trophy ({Trophies} in all)." +
                   (streak > 1 ? $" Streak: {streak} days (+{OrderRules.StreakBonus(streak):P0} cash)." : "");
        // Always: expansion item(s) and special item(s), picked at random. Rewards are stored even when the warehouses are full.
        var expansions = new List<string>();
        for (var i = 0; i < OrderRules.ExpansionItemsPerOrder; i++)
        {
            var expansion = Expansions.All[_rng.Next(Expansions.All.Length)];
            Inventory[expansion.Code] = Count(expansion) + 1;
            expansions.Add(expansion.Name);
        }

        text += $" 🗺 Expansion item: {string.Join(", ", expansions)}.";
        var specials = new List<string>();
        for (var i = 0; i < OrderRules.SpecialItemsPerOrder; i++)
        {
            var special = Specials.All[_rng.Next(Specials.All.Length)];
            Inventory[special.Code] = Count(special) + 1;
            specials.Add(special.Name);
        }

        text += $" 🎁 Special item: {string.Join(", ", specials)}.";

        SendOrderTruckAway();
        RaiseMessage(text);
        OrderNews?.Invoke(text);
        RaiseChanged();
        return true;
    }

    /// <summary>Turns down today's order: the truck leaves, nothing is lost and the streak is kept.</summary>
    public bool TryRefuseOrder(out string? error)
    {
        if (Order is not { State: OrderState.Open } order)
        {
            error = "No open order right now";
            return false;
        }

        error = null;
        order.State = OrderState.Refused;
        if (OrderStreak > 0 && LastDeliveredDate == order.Date.AddDays(-1))
            LastDeliveredDate = order.Date; // keep the chain going through today
        SendOrderTruckAway();
        RaiseMessage($"🚚 You turned down today's order; the truck left. Next one tomorrow at {OrderRules.OpenTime:HH:mm}" +
                     (OrderStreak > 0 ? $" — your {OrderStreak}-day streak is kept." : "."));
        RaiseChanged();
        return true;
    }

    private void ClearOrders()
    {
        Order = null;
        Trophies = 0;
        OrderStreak = 0;
        LastDeliveredDate = null;
        _truckParked = false;
        _lastOrderCheck = default;
    }

    private SavedOrder? SaveOrder() => Order == null ? null : new SavedOrder
    {
        Date = Order.Date,
        Items = Order.Items.ToDictionary(i => i.Item.Code, i => i.Quantity),
        State = Order.State,
        Reminded = Order.Reminded
    };

    private void RestoreOrders(SaveData data)
    {
        Trophies = Math.Max(0, data.Trophies);
        OrderStreak = Math.Max(0, data.OrderStreak);
        LastDeliveredDate = data.LastDeliveredDate;
        Order = null;
        if (data.DailyOrder is { } o)
        {
            Order = new DailyOrder
            {
                Date = o.Date,
                Items = o.Items.Select(i => (Item: ItemResolver.Find(i.Key), Qty: i.Value))
                    .Where(i => i.Item != null).Select(i => (i.Item!, Math.Max(1, i.Qty))).ToList(),
                State = o.State,
                Reminded = o.Reminded
            };
        }

        _truckParked = true; // an open order found on load: the truck is already waiting
        _lastOrderCheck = default;
    }
}
