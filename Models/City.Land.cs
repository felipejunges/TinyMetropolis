using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>Land: the plots the city owns (tuning in <see cref="LandRules"/>). Nothing can be built outside them.</summary>
public sealed partial class City
{
    private readonly bool[,] _ownedPlots = new bool[LandRules.PlotsX, LandRules.PlotsY];

    public int OwnedPlots { get; private set; }
    public static int TotalPlots => LandRules.PlotsX * LandRules.PlotsY;

    public static (int PX, int PY) PlotOf(int x, int y) => (x / LandRules.PlotSize, y / LandRules.PlotSize);

    public static bool PlotInBounds(int px, int py) =>
        px >= 0 && py >= 0 && px < LandRules.PlotsX && py < LandRules.PlotsY;

    public bool IsPlotOwned(int px, int py) => PlotInBounds(px, py) && _ownedPlots[px, py];

    /// <summary>The tile belongs to the city.</summary>
    public bool IsOwned(int x, int y) => InBounds(x, y) && _ownedPlots[x / LandRules.PlotSize, y / LandRules.PlotSize];

    /// <summary>Every tile of the footprint belongs to the city.</summary>
    public bool IsOwned(int x, int y, int w, int h)
    {
        for (var i = x; i < x + w; i++)
        for (var j = y; j < y + h; j++)
            if (!IsOwned(i, j)) return false;
        return true;
    }

    /// <summary>Returns null when the plot can be bought now, otherwise the reason it can't.</summary>
    public string? CheckExpand(int px, int py)
    {
        if (!PlotInBounds(px, py)) return "Out of the map";
        if (_ownedPlots[px, py]) return "This land is already the city's";
        if (!IsPlotOwned(px - 1, py) && !IsPlotOwned(px + 1, py) && !IsPlotOwned(px, py - 1) && !IsPlotOwned(px, py + 1))
            return "Only land next to the city can be bought";
        if (!HasItems(LandRules.PlotCost)) return $"Missing {MissingText(LandRules.PlotCost)}";
        return null;
    }

    public bool TryExpand(int px, int py, out string? error)
    {
        error = CheckExpand(px, py);
        if (error != null) return false;
        Take(LandRules.PlotCost);
        Own(px, py);
        RaiseMessage($"🗺 New land! The city now owns {OwnedPlots} of {TotalPlots} plots ({LandRules.PlotCostText} used).");
        Recompute(); // road routes may now go through the new plot
        return true;
    }

    private void Own(int px, int py)
    {
        if (_ownedPlots[px, py]) return;
        _ownedPlots[px, py] = true;
        OwnedPlots++;
    }

    private void ClearLand()
    {
        Array.Clear(_ownedPlots);
        OwnedPlots = 0;
    }

    /// <summary>The starting block (<see cref="LandRules.InitialPlots"/>²) around the highway, kept inside the map.</summary>
    private void GrantInitialLand()
    {
        var highway = _buildings.FirstOrDefault(b => b.IsHighway);
        var (hx, hy) = highway == null ? (0, Height / 2) : PlotOf(highway.X, highway.Y);
        var n = LandRules.InitialPlots;
        var x0 = Math.Clamp(hx - n / 2, 0, LandRules.PlotsX - n);
        var y0 = Math.Clamp(hy - n / 2, 0, LandRules.PlotsY - n);
        for (var px = x0; px < x0 + n; px++)
        for (var py = y0; py < y0 + n; py++)
            Own(px, py);
    }

    private List<int[]>? SaveLand()
    {
        var plots = new List<int[]>();
        for (var px = 0; px < LandRules.PlotsX; px++)
        for (var py = 0; py < LandRules.PlotsY; py++)
            if (_ownedPlots[px, py]) plots.Add(new[] { px, py });
        return plots;
    }

    /// <summary>Call after the buildings are restored: saves from before land get the starting block plus every plot they built on.</summary>
    private void RestoreLand(SaveData data)
    {
        if (data.OwnedLand is { } plots)
        {
            foreach (var p in plots)
                if (p.Length == 2 && PlotInBounds(p[0], p[1])) Own(p[0], p[1]);
            if (OwnedPlots > 0) return;
        }

        GrantInitialLand();
        foreach (var b in _buildings)
        for (var i = b.X; i < b.X + b.Width; i++)
        for (var j = b.Y; j < b.Y + b.Height; j++)
        {
            var (px, py) = PlotOf(i, j);
            Own(px, py);
        }

        if (data.OwnedLand == null)
            RaiseMessage($"🗺 New: land. The city owns {OwnedPlots} plots; buy more next to them with expansion items ({LandRules.PlotCostText}).");
    }
}
