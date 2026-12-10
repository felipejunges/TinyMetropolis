using System;
using TinyMetropolis.Models.Factories;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

/// <summary>
/// Overtime (👷) and Rush: a capped pool, refilled on the real clock (UTC, so clock changes and
/// daylight saving don't matter), spent to finish a producing item at once. The cost follows the
/// production time left (<see cref="OvertimeRules.Cost"/>); afterwards that factory can't rush for a while.
/// Manual only: auto-build never rushes.
/// </summary>
public sealed partial class City
{
    /// <summary>Overtime points available (0 – <see cref="OvertimeRules.Max"/>).</summary>
    public int Overtime { get; private set; } = OvertimeRules.Start;

    /// <summary>Real moment (UTC) the refill timer counts from; reset while the pool is full.</summary>
    private DateTime _overtimeClockUtc = DateTime.UtcNow;

    public bool OvertimeFull => Overtime >= OvertimeRules.Max;

    /// <summary>Real time until the next point (zero when full).</summary>
    public TimeSpan NextOvertimeIn(DateTime utcNow) =>
        OvertimeFull ? TimeSpan.Zero : _overtimeClockUtc + OvertimeRules.RefillEvery - utcNow;

    /// <summary>Adds the points earned since the last check. Cheap; runs on the UI timer, also while paused.</summary>
    public void UpdateOvertime(DateTime utcNow)
    {
        if (utcNow < _overtimeClockUtc) _overtimeClockUtc = utcNow; // the clock went back: restart the wait
        if (OvertimeFull)
        {
            _overtimeClockUtc = utcNow; // a full pool earns nothing
            return;
        }

        var earned = (int)((utcNow - _overtimeClockUtc).Ticks / OvertimeRules.RefillEvery.Ticks);
        if (earned <= 0) return;
        Overtime = Math.Min(OvertimeRules.Max, Overtime + earned);
        _overtimeClockUtc = OvertimeFull ? utcNow : _overtimeClockUtc + OvertimeRules.RefillEvery * earned;
        RaiseChanged();
    }

    /// <summary>PhilCity minutes of production left on a slot.</summary>
    private static double MinutesLeft(ProductionSlot slot) => slot.Remaining / ItemRules.SecondsPerMinute;

    /// <summary>Overtime needed to finish this slot now.</summary>
    public static int RushCost(ProductionSlot slot) => OvertimeRules.Cost(MinutesLeft(slot));

    /// <summary>Real time until this factory's workers can rush again (zero = now).</summary>
    public static TimeSpan RushCooldownLeft(Building building, DateTime utcNow) =>
        building.RushReadyAtUtc is { } at && at > utcNow ? at - utcNow : TimeSpan.Zero;

    public string? CheckRush(Building building, ProductionSlot slot, DateTime utcNow)
    {
        if (building.Factory is not { } f || !f.Queue.Contains(slot)) return "Not in this factory";
        var state = f.StateOf(slot);
        if (state == SlotState.Ready) return "Already ready";
        if (state != SlotState.Producing) return "Only the item in production can be rushed";
        if (!building.Operational) return "The factory is stopped (needs road, power, water and sewage)";
        var rest = RushCooldownLeft(building, utcNow);
        if (rest > TimeSpan.Zero) return $"Workers are resting: can rush again in {RealTimeText(rest)}";
        var cost = RushCost(slot);
        return Overtime < cost ? $"Needs {OvertimeRules.Text(cost)} Overtime (you have {Overtime})" : null;
    }

    /// <summary>Spends Overtime to finish the item at once; the factory then rests before its next rush.</summary>
    public bool TryRush(Building building, ProductionSlot slot, out string? error)
    {
        var now = DateTime.UtcNow;
        UpdateOvertime(now);
        error = CheckRush(building, slot, now);
        if (error != null) return false;

        var cost = RushCost(slot);
        if (OvertimeFull) _overtimeClockUtc = now; // the refill timer starts when the pool stops being full
        Overtime -= cost;
        slot.Remaining = 0;
        var rest = OvertimeRules.CooldownPerPoint * cost;
        building.RushReadyAtUtc = now + rest;

        RaiseMessage($"👷 Overtime at the {building.DisplayName}: {slot.Item.Name} is ready! " +
                     $"Spent {OvertimeRules.Text(cost)} ({Overtime}/{OvertimeRules.Max} left); the workers rest for {RealTimeText(rest)}.");
        RaiseChanged();
        return true;
    }

    /// <summary>Real-clock duration as "1h 05m" or "12m".</summary>
    public static string RealTimeText(TimeSpan t)
    {
        var minutes = (int)Math.Ceiling(Math.Max(0, t.TotalMinutes));
        return minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{Math.Max(1, minutes)}m";
    }

    /// <summary>New city (also the reset before loading, which RestoreOvertime then overrides).</summary>
    private void ClearOvertime()
    {
        Overtime = OvertimeRules.Start;
        _overtimeClockUtc = DateTime.UtcNow;
    }

    /// <summary>Older saves (no Overtime yet) start with a full pool.</summary>
    private void RestoreOvertime(SaveData data)
    {
        Overtime = Math.Clamp(data.Overtime ?? OvertimeRules.Max, 0, OvertimeRules.Max);
        _overtimeClockUtc = data.OvertimeClockUtc ?? DateTime.UtcNow; // the UI timer adds what was earned meanwhile
    }
}
