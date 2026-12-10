using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>
/// Moving a construction to another place, free of charge. Everything it has
/// (level, factory queue, house request, timers) goes with it; it may overlap its own old footprint.
/// Roads, ruins and the highway stay where they are.
/// </summary>
public sealed partial class City
{
    /// <summary>Null when this construction can be picked up to move, otherwise the reason it can't.</summary>
    public string? CheckMoveSource(Building b)
    {
        if (b.IsHighway) return "The highway can't be moved";
        if (b.Type == BuildingType.Road) return "Roads can't be moved: build a new one and bulldoze the old";
        if (b.Type == BuildingType.Ruin) return "Ruins can't be moved";
        return _buildings.Contains(b) ? null : "This construction is gone";
    }

    /// <summary>Null when <paramref name="b"/> can move with its top-left corner at (x, y), otherwise the reason it can't.</summary>
    public string? CheckMove(Building b, int x, int y)
    {
        if (CheckMoveSource(b) is { } error) return error;
        if (x == b.X && y == b.Y) return "It is already here";
        if (x < 0 || y < 0 || x + b.Width > Width || y + b.Height > Height) return "Out of the map";
        if (!IsOwned(x, y, b.Width, b.Height)) return NotOwnedText;

        for (var i = x; i < x + b.Width; i++)
        for (var j = y; j < y + b.Height; j++)
            if (_grid[i, j] is { } other && other != b)
                return "Area is occupied";

        return Perimeter(x, y, b.Width, b.Height).Any(p => IsRoad(p.X, p.Y))
            ? null
            : "Must touch a road with at least one side";
    }

    /// <summary>Moves the construction (free).</summary>
    public bool TryMove(Building b, int x, int y, out string? error)
    {
        error = CheckMove(b, x, y);
        if (error != null) return false;

        for (var i = b.X; i < b.X + b.Width; i++)
        for (var j = b.Y; j < b.Y + b.Height; j++)
            _grid[i, j] = null;
        b.MoveTo(x, y);
        for (var i = x; i < x + b.Width; i++)
        for (var j = y; j < y + b.Height; j++)
            _grid[i, j] = b;

        Recompute();
        RaiseMessage($"🚚 {b.DisplayName} moved to ({x},{y}).");
        return true;
    }
}
