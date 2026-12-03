using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TinyMetropolis.Models;

/// <summary>What happened while the game was closed.</summary>
public sealed class OfflineReport
{
    public TimeSpan Elapsed { get; init; }
    public bool Capped { get; init; }
    public int Days { get; set; }
    public long Income { get; set; }
    public long Expenses { get; set; }
    public long MoneyBefore { get; init; }
    public long MoneyAfter { get; set; }
    /// <summary>Items finished while away, by item name.</summary>
    public Dictionary<string, int> Produced { get; } = new();
    public int CooldownsFinished { get; set; }
    public long InterestEarned { get; set; }
    public long InterestPaid { get; set; }
    public int FullFactories { get; set; }
    /// <summary>Christmas gifts received while away (special item names).</summary>
    public List<string> Gifts { get; } = new();

    public static string FormatRealTime(TimeSpan t) =>
        t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" :
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" :
        t.TotalMinutes >= 1 ? $"{t.Minutes}m {t.Seconds}s" : $"{t.Seconds}s";

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.Append($"You were away for {FormatRealTime(Elapsed)}");
        sb.AppendLine(Capped ? $" (progress is limited to {FormatRealTime(City.MaxOfflineTime)})." : ".");
        sb.AppendLine($"{Days} day(s) passed in your city.");
        sb.AppendLine();
        sb.AppendLine($"Income:           +${Income:N0}");
        sb.AppendLine($"Expenses:         -${Expenses:N0}");
        if (InterestEarned > 0 || InterestPaid > 0)
            sb.AppendLine($"  (bank: +${InterestEarned:N0} earned, -${InterestPaid:N0} paid)");
        var delta = MoneyAfter - MoneyBefore;
        sb.AppendLine($"Balance:          {(delta >= 0 ? "+" : "-")}${Math.Abs(delta):N0}");
        sb.AppendLine();
        if (Produced.Count == 0)
            sb.AppendLine("No products were finished.");
        else
        {
            sb.AppendLine("Products finished (waiting at the factories):");
            foreach (var (p, n) in Produced.OrderBy(p => p.Key))
                sb.AppendLine($"  • {n} {p}");
        }

        foreach (var gift in Gifts)
            sb.AppendLine($"\n🎄 Merry Christmas! The city got a {gift} as a gift.");
        if (CooldownsFinished > 0)
            sb.AppendLine($"\n🏠 {CooldownsFinished} house(s) are ready to evolve again.");
        if (FullFactories > 0)
            sb.AppendLine($"⚠ {FullFactories} factory(ies) are full — send their products to a warehouse!");
        return sb.ToString().TrimEnd();
    }
}
