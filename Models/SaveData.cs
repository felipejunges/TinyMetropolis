using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TinyMetropolis.Models;

public sealed class SaveData
{
    /// <summary>11: warehouse levels add 10 capacity (they added 20 before; see WarehouseLevels.FromOldLevel).</summary>
    public int Version { get; set; } = 11;
    public string? CityName { get; set; }

    // Summary shown on the start screen (not needed to restore the game).
    public int Population { get; set; }
    public string? DateText { get; set; }

    /// <summary>Real-world moment of the save, used to compute offline progress.</summary>
    public DateTime? SavedAtUtc { get; set; }
    public long Money { get; set; }
    /// <summary>Elapsed game time in days.</summary>
    public double Time { get; set; }
    public long LastIncome { get; set; }
    public long LastExpenses { get; set; }
    /// <summary>Old saves only (one open loan / one investment): converted on load, see City.RestoreBank.</summary>
    public long Loan { get; set; }
    public long Invested { get; set; }
    /// <summary>Fixed-term loans and investments (null in older saves).</summary>
    public List<BankLoan>? Loans { get; set; }
    public List<BankDeposit>? Deposits { get; set; }
    public long TotalInterestPaid { get; set; }
    public long TotalInterestEarned { get; set; }
    public Dictionary<string, int> Inventory { get; set; } = new();
    public long Xp { get; set; }

    /// <summary>Auto-build: wanted stock per material code (null in older saves).</summary>
    public Dictionary<string, int>? AutoBuildTargets { get; set; }
    public bool AutoBuildEnabled { get; set; }
    /// <summary>Auto-build first sends ready materials to the warehouse (false in older saves).</summary>
    public bool AutoBuildSendFirst { get; set; }

    /// <summary>Daily delivery order (null before the first one or in older saves).</summary>
    public SavedOrder? DailyOrder { get; set; }
    public int Trophies { get; set; }
    public int OrderStreak { get; set; }
    public DateOnly? LastDeliveredDate { get; set; }

    /// <summary>Overtime points and the real moment (UTC) its refill timer counts from (null in older saves = full).</summary>
    public int? Overtime { get; set; }
    public DateTime? OvertimeClockUtc { get; set; }

    /// <summary>Game time until which buildings work without sewage treatment (null in older saves).</summary>
    public double? SewageGraceUntil { get; set; }
    /// <summary>Plots the city owns, as [plotX, plotY] (null in older saves: see City.RestoreLand).</summary>
    public List<int[]>? OwnedLand { get; set; }
    public List<SavedBuilding> Buildings { get; set; } = new();
    public DayLedger? FinanceToday { get; set; }
    public List<DayLedger>? FinanceHistory { get; set; }
    public Dictionary<FinanceCategory, long>? FinanceAllTime { get; set; }
    public List<SavedIntersection> Intersections { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static SaveData FromJson(string json) =>
        JsonSerializer.Deserialize<SaveData>(json, Options) ?? throw new JsonException("Empty save file");
}

public sealed class SavedBuilding
{
    public BuildingType Type { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Level { get; set; } = 1;
    public double NextUpgradeTime { get; set; }
    public double RequestReadyTime { get; set; }
    public double SickUntil { get; set; }
    public Dictionary<string, int>? UpgradeRequest { get; set; }
    public double ClearTime { get; set; }
    public bool IsHighway { get; set; }
    public int QueueSize { get; set; }
    public List<SavedSlot>? Queue { get; set; }

    /// <summary>Factories: real moment (UTC) until which the workers rest after a rush.</summary>
    public DateTime? RushReadyAtUtc { get; set; }
}

public sealed class SavedIntersection
{
    public int X { get; set; }
    public int Y { get; set; }
    public IntersectionControl Control { get; set; }
    public Axis StopAxis { get; set; }
    public double GreenNS { get; set; } = 6;
    public double GreenEW { get; set; } = 6;
    public double Yellow { get; set; } = 2;

    /// <summary>Origins whose cars may not turn left (None in older saves).</summary>
    public Side NoLeftFrom { get; set; }
}

public sealed class SavedSlot
{
    public string? Item { get; set; }
    public double Remaining { get; set; }
}

public sealed class SavedOrder
{
    public DateOnly Date { get; set; }
    public Dictionary<string, int> Items { get; set; } = new();
    public OrderState State { get; set; }
    public bool Reminded { get; set; }
}
