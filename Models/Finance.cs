using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using TinyMetropolis.Models.Catalog;

namespace TinyMetropolis.Models;

public enum FinanceCategory
{
    // Income
    Taxes,
    ProductSales,
    InvestmentInterest,
    LevelRewards,
    DeliveryOrders, // saves store category names, so inserting here is safe

    // Expenses
    Construction,
    Upgrades,
    Production,
    UpkeepRoads,
    UpkeepUtilities,
    UpkeepServices,
    UpkeepIndustry,
    LoanInterest,
    BankFees,
    Robberies,

    // Bank transfers (cash moves, but no profit or loss)
    Borrowed,
    Repaid,
    Invested,
    Withdrawn
}

public enum FinanceGroup
{
    Income,
    Expenses,
    Bank
}

public static class FinanceInfo
{
    public static FinanceGroup GroupOf(FinanceCategory c) => c switch
    {
        <= FinanceCategory.DeliveryOrders => FinanceGroup.Income,
        <= FinanceCategory.Robberies => FinanceGroup.Expenses,
        _ => FinanceGroup.Bank
    };

    public static string NameOf(FinanceCategory c) => c switch
    {
        FinanceCategory.Taxes => "Residential taxes",
        FinanceCategory.ProductSales => "Product sales",
        FinanceCategory.InvestmentInterest => "Investment interest",
        FinanceCategory.LevelRewards => "Level-up rewards",
        FinanceCategory.DeliveryOrders => "Delivery orders",
        FinanceCategory.Construction => "Construction",
        FinanceCategory.Upgrades => "Upgrades",
        FinanceCategory.Production => "Production orders",
        FinanceCategory.UpkeepRoads => "Upkeep: roads",
        FinanceCategory.UpkeepUtilities => "Upkeep: power, water & sewage",
        FinanceCategory.UpkeepServices => "Upkeep: services & plazas",
        FinanceCategory.UpkeepIndustry => "Upkeep: industry",
        FinanceCategory.LoanInterest => "Loan interest",
        FinanceCategory.BankFees => "Early withdrawal fees",
        FinanceCategory.Robberies => "Robberies",
        FinanceCategory.Borrowed => "Borrowed",
        FinanceCategory.Repaid => "Loan repaid",
        FinanceCategory.Invested => "Invested",
        FinanceCategory.Withdrawn => "Withdrawn",
        _ => c.ToString()
    };

    /// <summary>Which upkeep line a construction's daily cost belongs to (null = none).</summary>
    public static FinanceCategory? UpkeepOf(BuildingType t) => t switch
    {
        BuildingType.Road => FinanceCategory.UpkeepRoads,
        BuildingType.PowerPlant or BuildingType.WaterPump or BuildingType.SewagePlant => FinanceCategory.UpkeepUtilities,
        _ when Services.ForStation(t) != null => FinanceCategory.UpkeepServices,
        BuildingType.Warehouse => FinanceCategory.UpkeepIndustry,
        _ when FactoryCatalog.IsFactory(t) => FinanceCategory.UpkeepIndustry,
        _ => null
    };
}

/// <summary>All money that moved during one game day, by category (positive = cash in).</summary>
public sealed class DayLedger
{
    public int Day { get; set; }
    public Dictionary<FinanceCategory, long> Amounts { get; set; } = new();

    public long Get(FinanceCategory c) => Amounts.GetValueOrDefault(c);

    [JsonIgnore]
    public long Income => Amounts.Where(a => FinanceInfo.GroupOf(a.Key) == FinanceGroup.Income).Sum(a => a.Value);

    /// <summary>Positive number: total spent on expenses.</summary>
    [JsonIgnore]
    public long Expenses => -Amounts.Where(a => FinanceInfo.GroupOf(a.Key) == FinanceGroup.Expenses).Sum(a => a.Value);
}

/// <summary>Bookkeeping of the city's money: today, recent days and all-time totals.</summary>
public sealed class FinanceLedger
{
    public const int HistoryDays = 60;

    public DayLedger Today { get; private set; } = new();
    public List<DayLedger> History { get; private set; } = new(); // oldest first, excludes today
    public Dictionary<FinanceCategory, long> AllTime { get; private set; } = new();

    public void Record(FinanceCategory category, long amount)
    {
        if (amount == 0) return;
        Today.Amounts[category] = Today.Get(category) + amount;
        AllTime[category] = AllTime.GetValueOrDefault(category) + amount;
    }

    /// <summary>Closes the current day and starts the next one.</summary>
    public void EndDay()
    {
        History.Add(Today);
        if (History.Count > HistoryDays) History.RemoveRange(0, History.Count - HistoryDays);
        Today = new DayLedger { Day = Today.Day + 1 };
    }

    public DayLedger? Yesterday => History.Count > 0 ? History[^1] : null;

    /// <summary>Sum over the last n finished days plus today.</summary>
    public long LastDays(FinanceCategory c, int n) =>
        Today.Get(c) + History.Skip(Math.Max(0, History.Count - (n - 1))).Sum(d => d.Get(c));

    public void Reset(int day)
    {
        Today = new DayLedger { Day = day };
        History = new List<DayLedger>();
        AllTime = new Dictionary<FinanceCategory, long>();
    }

    public void Load(DayLedger? today, List<DayLedger>? history, Dictionary<FinanceCategory, long>? allTime, int day)
    {
        Today = today ?? new DayLedger { Day = day };
        History = history?.TakeLast(HistoryDays).ToList() ?? new List<DayLedger>();
        AllTime = allTime ?? new Dictionary<FinanceCategory, long>();
    }
}
