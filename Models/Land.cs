using System.Linq;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

/// <summary>
/// Tuning of the city's land: the map is cut into square plots; a new city owns only a small block
/// around the highway and buys the plots next to it with expansion items (<see cref="Expansions"/>).
/// </summary>
public static class LandRules
{
    /// <summary>Side of a plot, in tiles. The map (240×180) holds 20×15 plots.</summary>
    public const int PlotSize = 12;

    public const int PlotsX = City.Width / PlotSize;
    public const int PlotsY = City.Height / PlotSize;

    /// <summary>A new city owns InitialPlots × InitialPlots plots (36×36 tiles) around the highway.</summary>
    public const int InitialPlots = 3;

    /// <summary>Of each expansion item, per plot bought.</summary>
    public const int ItemsPerPlot = 2;

    /// <summary>Price of one plot: <see cref="ItemsPerPlot"/> of every expansion item.</summary>
    public static readonly (IItem Item, int Quantity)[] PlotCost =
        Expansions.All.Select(i => (i, ItemsPerPlot)).ToArray();

    public static string PlotCostText => string.Join(" · ", PlotCost.Select(c => $"{c.Quantity} {c.Item.Name}"));
}
