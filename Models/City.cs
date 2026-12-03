using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Factories;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models;

public enum OverlayMode
{
    None,
    Utilities,
    Police,
    Fire,
    Health,
    Education,
    Plaza,
    Happiness
}

/// <summary>
/// The whole game state and rules: placement, road connectivity, utilities,
/// road-distance service coverage and the day-by-day simulation.
/// </summary>
public sealed class City
{
    public const int Width = 240;
    public const int Height = 180;
    public const int Unreached = int.MaxValue;

    /// <summary>Real seconds (at 1x speed) that one game day lasts.</summary>
    public const double SecondsPerDay = 40;
    public const int DaysPerMonth = 30;
    public const int TaxPerResident = 4;

    /// <summary>Day of the year (0-based) of December 25: 11 months of 30 days, plus 24.</summary>
    public const int ChristmasDayOfYear = 11 * DaysPerMonth + 24;

    private static readonly string[] MonthNames =
        { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

    private readonly Building?[,] _grid = new Building?[Width, Height];
    private readonly List<Building> _buildings = new();
    private readonly Random _rng = new();
    private int _nextId = 1;

    public City()
    {
        Traffic = new TrafficSim(this);
        NewGame();
    }

    /// <summary>Cars on the roads (visual simulation, not saved).</summary>
    public TrafficSim Traffic { get; }

    /// <summary>The name the player gave to this city.</summary>
    public string Name { get; set; } = "My City";

    public void NewGame(string? name = null)
    {
        ClearAll();
        Name = string.IsNullOrWhiteSpace(name) ? "My City" : name.Trim();
        Money = 20000;
        SewageGraceUntil = SewageGraceDays;
        // The highway is the city's link to the outside world: every road network
        // must be connected to it for the buildings to work.
        var y = Height / 2;
        for (var x = 0; x < 4; x++)
            AddBuilding(BuildingType.Road, x, y, isHighway: true);
        Recompute();
    }

    private void ClearAll()
    {
        _buildings.Clear();
        Array.Clear(_grid);
        _nextId = 1;
        _intersections.Clear();
        Traffic.Clear();
        Time = 0;
        LastIncome = 0;
        LastExpenses = 0;
        Loan = 0;
        Invested = 0;
        TotalInterestPaid = 0;
        TotalInterestEarned = 0;
        LastLoanInterest = 0;
        LastInvestmentInterest = 0;
        Inventory.Clear();
        foreach (var item in ItemResolver.All) Inventory[item.Code] = 0;
        Xp = 0;
        Finance.Reset(0);
        AutoBuildTargets.Clear();
        AutoBuildEnabled = false;
    }

    public IReadOnlyList<Building> Buildings => _buildings;
    public long Money { get; private set; } = 20000;
    /// <summary>Elapsed game time in days (fractional part = time of day).</summary>
    public double Time { get; private set; }
    public int Day => (int)Math.Floor(Time);
    public double DayProgress => Time - Day;

    /// <summary>Products stored in the warehouses.</summary>
    /// <summary>Items stored in the warehouses, by item code.</summary>
    public Dictionary<string, int> Inventory { get; } = new();

    public int Count(IItem item) => Inventory.GetValueOrDefault(item.Code);
    public int StoredItems => Inventory.Values.Sum();
    public int WarehouseCapacity => _buildings.Where(b => b.Type == BuildingType.Warehouse && b.Operational)
        .Sum(b => WarehouseLevels.Capacity(b.Level));
    public bool AnyProducing => _buildings.Any(b => b.Factory?.IsProducing == true);

    private bool HasItems(IEnumerable<(IItem Item, int Quantity)> items) => items.All(i => Count(i.Item) >= i.Quantity);

    private string MissingText(IEnumerable<(IItem Item, int Quantity)> items) => string.Join(", ",
        items.Where(i => Count(i.Item) < i.Quantity).Select(i => $"{i.Quantity - Count(i.Item)} {i.Item.Name}"));

    private void Take(IEnumerable<(IItem Item, int Quantity)> items)
    {
        foreach (var (item, qty) in items) Inventory[item.Code] -= qty;
    }

    // -------------------------------------------------------------- XP & level

    /// <summary>Experience earned by delivering products, building and upgrading.</summary>
    public long Xp { get; private set; }

    public const int MaxLevel = 50;

    /// <summary>Total XP needed to reach a level: 30 × (level − 1)².</summary>
    public static long XpForLevel(int level) => 30L * (level - 1) * (level - 1);

    public int Level
    {
        get
        {
            var level = 1;
            while (level < MaxLevel && Xp >= XpForLevel(level + 1)) level++;
            return level;
        }
    }

    /// <summary>Raised when the city reaches a new level (new level, what it unlocked).</summary>
    public event Action<int, string>? LevelUp;

    public void AddXp(long amount)
    {
        if (amount <= 0) return;
        var before = Level;
        Xp += amount;
        for (var level = before + 1; level <= Level; level++)
        {
            var reward = 100L * level;
            Cash(FinanceCategory.LevelRewards, reward);
            var unlocked = FactoryCatalog.All.Where(f => f.UnlockLevel == level).Select(f => f.Name)
                .Concat(ItemResolver.All.Where(i => i.UnlockLevel == level && i is not SpecialItem).Select(i => i.Name))
                .ToList();
            var text = $"⭐ Level {level}! Reward: ${reward:N0}." +
                       (unlocked.Count > 0 ? $" Unlocked: {string.Join(", ", unlocked)}." : "");
            RaiseMessage(text);
            if (_offline == null) LevelUp?.Invoke(level, text);
        }
    }
    public int Population { get; private set; }
    public int PowerSupply { get; private set; }
    public int PowerUsed { get; private set; }
    public int PowerDemand { get; private set; }
    public int WaterSupply { get; private set; }
    public int WaterUsed { get; private set; }
    public int WaterDemand { get; private set; }
    public int SewageSupply { get; private set; }
    public int SewageUsed { get; private set; }
    public int SewageDemand { get; private set; }

    /// <summary>Days of grace before buildings need sewage treatment (new cities, and saves from before sewage).</summary>
    public const double SewageGraceDays = 10;

    /// <summary>Game time until which buildings work without sewage treatment.</summary>
    public double SewageGraceUntil { get; private set; }

    public bool SewageGraceActive => Time < SewageGraceUntil;
    public long LastIncome { get; private set; }
    public long LastExpenses { get; private set; }

    public bool[,] RoadConnected { get; } = new bool[Width, Height];

    /// <summary>Id of the road network each road tile belongs to (0 = not a road).</summary>
    public int[,] RoadComponent { get; } = new int[Width, Height];
    /// <summary>Road distance to the station whose coverage reaches furthest past this tile.</summary>
    public int[,] PoliceDistance { get; } = new int[Width, Height];
    public int[,] FireDistance { get; } = new int[Width, Height];
    public int[,] HealthDistance { get; } = new int[Width, Height];
    public int[,] EducationDistance { get; } = new int[Width, Height];
    public int[,] PlazaDistance { get; } = new int[Width, Height];

    /// <summary>How many more road tiles the coverage extends beyond this tile (-1 = not covered).</summary>
    public int[,] PoliceReach { get; } = new int[Width, Height];
    public int[,] FireReach { get; } = new int[Width, Height];
    public int[,] HealthReach { get; } = new int[Width, Height];
    public int[,] EducationReach { get; } = new int[Width, Height];
    public int[,] PlazaReach { get; } = new int[Width, Height];

    public int MaxServiceRange(BuildingType station) =>
        _buildings.Where(b => b.Type == station).Select(b => b.ServiceRange).DefaultIfEmpty(Defs.Get(station).ServiceRange).Max();

    public string DateText
    {
        get
        {
            var month = Day / DaysPerMonth;
            return $"{MonthNames[month % 12]} {Day % DaysPerMonth + 1}, Year {month / 12 + 1}";
        }
    }

    public string ClockText
    {
        get
        {
            var minutes = (int)(DayProgress * 24 * 60);
            return $"{minutes / 60:00}:{minutes % 60 / 10 * 10:00}";
        }
    }

    /// <summary>Formats a game-time duration given in days, e.g. "1d 4h", "5h", "40m".</summary>
    public static string FormatDuration(double days)
    {
        var minutes = (int)Math.Ceiling(Math.Max(0, days) * 24 * 60);
        var d = minutes / (24 * 60);
        var h = minutes / 60 % 24;
        var m = minutes % 60;
        if (d > 0) return h > 0 ? $"{d}d {h}h" : $"{d}d";
        if (h > 0) return $"{h}h";
        return $"{Math.Max(m, 1)}m";
    }

    /// <summary>Production time of a product, converted from real seconds to game days.</summary>
    public static double ProductionDays(IItem item) => item.ProductionSeconds() / SecondsPerDay;

    public double CooldownLeft(Building b) => Math.Max(0, b.NextUpgradeTime - Time);

    /// <summary>Days until a house's newly asked-for request arrives (0 = it is here).</summary>
    public double RequestWaitLeft(Building b) => Math.Max(0, b.RequestReadyTime - Time);

    /// <summary>A house is waiting: residents settling in, or a new request on its way.</summary>
    public bool AnyCooldown => _buildings.Any(b => b.Type == BuildingType.House && (b.NextUpgradeTime > Time || b.RequestReadyTime > Time));

    public event Action? Changed;
    public event Action<string>? Message;

    /// <summary>December 25: the city got a special item as a gift. Not raised offline (see the report).</summary>
    public event Action<IItem>? ChristmasGift;

    /// <summary>A special item was found while delivering (special, delivered item). Not raised offline.</summary>
    public event Action<IItem, IItem>? SpecialFound;

    /// <summary>Important event at a map position (e.g. a fire), shown as a pop-up.</summary>
    public event Action<string, int, int>? Alert;

    public const double FireChancePerDay = 0.03;
    public const int FireGraceDays = 10;
    public const double RuinDays = 5;
    public const double BurnDays = 0.6;

    public static int RebuildCost => Defs.Get(BuildingType.House).Cost / 2;

    // Disease: houses without hospital coverage can fall sick; it spreads to uncovered neighbours.
    public const double DiseaseChancePerDay = 0.03;
    public const double SickDays = 6;
    public const double DiseaseSpreadChance = 0.3;
    public const int DiseaseSpreadTiles = 6;

    public bool IsSick(Building b) => b.SickUntil > Time;
    public double SickLeft(Building b) => Math.Max(0, b.SickUntil - Time);

    private double ClearTime(Building ruin) => Math.Max(0, ruin.ClearTime - Time);

    public bool AnyBurning => _buildings.Any(b => b.BurningUntil > Time);
    public bool FireGraceActive => Time < FireGraceDays;

    /// <summary>Non-null while catching up on time that passed while the game was closed.</summary>
    private OfflineReport? _offline;

    /// <summary>Goes up every time the buildings change (see <see cref="Recompute"/>): lets views cache map-wide work.</summary>
    public int Version { get; private set; }

    private void RaiseChanged()
    {
        if (_offline == null) Changed?.Invoke();
    }

    private void RaiseMessage(string message)
    {
        if (_offline == null) Message?.Invoke(message);
    }

    // ------------------------------------------------------------------ queries

    public static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public Building? At(int x, int y) => InBounds(x, y) ? _grid[x, y] : null;

    public bool IsRoad(int x, int y) => At(x, y)?.Type == BuildingType.Road;

    public int CountOf(BuildingType type) => _buildings.Count(b => b.Type == type);

    // ------------------------------------------------------------ intersections

    private readonly Dictionary<(int X, int Y), IntersectionSettings> _intersections = new();

    public int RoadNeighbours(int x, int y) => Perimeter(x, y, 1, 1).Count(p => IsRoad(p.X, p.Y));

    /// <summary>A road tile where 3 or 4 roads meet.</summary>
    public bool IsIntersection(int x, int y) => IsRoad(x, y) && RoadNeighbours(x, y) >= 3;

    /// <summary>Traffic control configured at a tile, or null when uncontrolled.</summary>
    public IntersectionSettings? ControlAt(int x, int y) =>
        _intersections.TryGetValue((x, y), out var s) && s.Control != IntersectionControl.None ? s : null;

    public IntersectionSettings GetOrCreateIntersection(int x, int y)
    {
        if (!_intersections.TryGetValue((x, y), out var s))
            _intersections[(x, y)] = s = new IntersectionSettings();
        return s;
    }

    // ----------------------------------------------------------- road planning

    /// <summary>
    /// Finds a route for a new road between two tiles, going around buildings,
    /// reusing existing roads and preferring straight lines (few turns).
    /// </summary>
    public List<(int X, int Y)>? PlanRoad((int X, int Y) from, (int X, int Y) to)
    {
        bool Passable(int x, int y) => InBounds(x, y) && (_grid[x, y] == null || IsRoad(x, y));
        if (!Passable(from.X, from.Y) || !Passable(to.X, to.Y)) return null;

        (int DX, int DY)[] dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };
        var dist = new double[Width, Height, 5];
        var prev = new (int X, int Y, int D)[Width, Height, 5];
        for (var x = 0; x < Width; x++)
        for (var y = 0; y < Height; y++)
        for (var d = 0; d < 5; d++)
            dist[x, y, d] = double.MaxValue;

        var queue = new PriorityQueue<(int X, int Y, int D), double>();
        dist[from.X, from.Y, 4] = 0; // 4 = no direction yet
        queue.Enqueue((from.X, from.Y, 4), 0);
        (int X, int Y, int D)? goal = null;

        while (queue.TryDequeue(out var cur, out var cost))
        {
            if (cost > dist[cur.X, cur.Y, cur.D]) continue;
            if ((cur.X, cur.Y) == to)
            {
                goal = cur;
                break;
            }

            for (var d = 0; d < 4; d++)
            {
                var nx = cur.X + dirs[d].DX;
                var ny = cur.Y + dirs[d].DY;
                if (!Passable(nx, ny)) continue;
                var step = (IsRoad(nx, ny) ? 0.6 : 1.0) + (cur.D != 4 && cur.D != d ? 0.5 : 0);
                var nc = cost + step;
                if (nc >= dist[nx, ny, d]) continue;
                dist[nx, ny, d] = nc;
                prev[nx, ny, d] = cur;
                queue.Enqueue((nx, ny, d), nc);
            }
        }

        if (goal == null) return null;
        var path = new List<(int X, int Y)>();
        var node = goal.Value;
        while (true)
        {
            path.Add((node.X, node.Y));
            if (node.D == 4) break;
            node = prev[node.X, node.Y, node.D];
        }

        path.Reverse();
        return path;
    }

    public int NewRoadTiles(IEnumerable<(int X, int Y)> path) => path.Count(p => _grid[p.X, p.Y] == null);

    public string? CheckRoadPath(List<(int X, int Y)>? path)
    {
        if (path == null) return "No route: the way is blocked by buildings";
        var tiles = NewRoadTiles(path);
        if (tiles == 0) return "There is already a road here";
        var cost = tiles * Defs.Get(BuildingType.Road).Cost;
        if (Money < cost) return $"Not enough money (${cost:N0} needed)";
        var touches = path.Any(p => IsRoad(p.X, p.Y) || Perimeter(p.X, p.Y, 1, 1).Any(n => IsRoad(n.X, n.Y)));
        return touches ? null : "Roads must start from or touch an existing road";
    }

    public bool TryBuildRoad(List<(int X, int Y)>? path, out string? error)
    {
        error = CheckRoadPath(path);
        if (error != null) return false;
        foreach (var p in path!.Where(p => _grid[p.X, p.Y] == null))
        {
            Cash(FinanceCategory.Construction, -Defs.Get(BuildingType.Road).Cost);
            AddBuilding(BuildingType.Road, p.X, p.Y);
        }

        Recompute();
        return true;
    }

    /// <summary>Orthogonal tiles touching the footprint (no corners).</summary>
    public static IEnumerable<(int X, int Y)> Perimeter(int x, int y, int w, int h)
    {
        for (var i = x; i < x + w; i++)
        {
            if (InBounds(i, y - 1)) yield return (i, y - 1);
            if (InBounds(i, y + h)) yield return (i, y + h);
        }

        for (var j = y; j < y + h; j++)
        {
            if (InBounds(x - 1, j)) yield return (x - 1, j);
            if (InBounds(x + w, j)) yield return (x + w, j);
        }
    }

    public static IEnumerable<(int X, int Y)> Perimeter(Building b) => Perimeter(b.X, b.Y, b.Width, b.Height);

    private IEnumerable<(int X, int Y)> AdjacentRoads(Building b) => Perimeter(b).Where(p => IsRoad(p.X, p.Y));

    // --------------------------------------------------------------- placement

    /// <summary>Returns null when the construction can be placed, otherwise the reason it can't.</summary>
    public string? CheckPlacement(BuildingType type, int x, int y)
    {
        var def = Defs.Get(type);
        if (x < 0 || y < 0 || x + def.Width > Width || y + def.Height > Height)
            return "Out of the map";

        for (var i = x; i < x + def.Width; i++)
        for (var j = y; j < y + def.Height; j++)
            if (_grid[i, j] != null)
                return "Area is occupied";

        if (FactoryCatalog.IsFactory(type))
        {
            var info = FactoryCatalog.Info(type);
            if (Level < info.UnlockLevel) return $"Unlocks at level {info.UnlockLevel}";
            var allowed = info.MaxCount(Level);
            if (CountOf(type) >= allowed)
                return $"Your level allows only {allowed} {info.Name}{(allowed == 1 ? "" : "s")}" +
                       (info.NextLevelForMore(Level) is { } next ? $" (one more at level {next})" : "");
        }

        if (type == BuildingType.Warehouse && CountOf(type) >= 1)
            return "The city can have only one Warehouse (upgrade it for more space)";

        if (Money < def.Cost)
            return $"Not enough money (${def.Cost:N0} needed)";

        if (!Perimeter(x, y, def.Width, def.Height).Any(p => IsRoad(p.X, p.Y)))
            return type == BuildingType.Road
                ? "Roads must extend an existing road"
                : "Must touch a road with at least one side";

        return null;
    }

    public bool TryPlace(BuildingType type, int x, int y, out string? error)
    {
        error = CheckPlacement(type, x, y);
        if (error != null) return false;

        var def = Defs.Get(type);
        Cash(FinanceCategory.Construction, -def.Cost);
        var b = AddBuilding(type, x, y);
        if (type != BuildingType.Road) AddXp(5);
        if (type == BuildingType.House)
            NewUpgradeRequest(b); // an empty lot (Lv 0): the house can be built right away
        Recompute();
        return true;
    }

    private Building AddBuilding(BuildingType type, int x, int y, bool isHighway = false)
    {
        var b = new Building(_nextId++, Defs.Get(type), x, y, isHighway);
        _buildings.Add(b);
        for (var i = x; i < x + b.Width; i++)
        for (var j = y; j < y + b.Height; j++)
            _grid[i, j] = b;
        return b;
    }

    private void RemoveBuilding(Building b)
    {
        _buildings.Remove(b);
        for (var i = b.X; i < b.X + b.Width; i++)
        for (var j = b.Y; j < b.Y + b.Height; j++)
            _grid[i, j] = null;
    }

    public string? CheckDemolish(Building b)
    {
        if (b.IsHighway) return "The highway can't be demolished";
        if (b.Type != BuildingType.Road) return null;

        // A construction must always keep at least one road touching it.
        var neighbours = Perimeter(b)
            .Select(p => At(p.X, p.Y))
            .Where(n => n != null && n.Type != BuildingType.Road && n.Type != BuildingType.Ruin)
            .Distinct();
        foreach (var n in neighbours)
        {
            if (!AdjacentRoads(n!).Any(p => p.X != b.X || p.Y != b.Y))
                return $"{n!.Def.Name} would lose its only road";
        }

        return null;
    }

    public bool TryDemolish(Building b, out string? error)
    {
        error = CheckDemolish(b);
        if (error != null) return false;
        RemoveBuilding(b);
        Recompute();
        return true;
    }

    // ----------------------------------------------------------------- upgrade

    public string? CheckUpgrade(Building b)
    {
        if (!b.IsUpgradable) return "This construction can't be upgraded";
        if (b.Level >= b.MaxLevel) return "Already at maximum level";
        if (b.Type != BuildingType.House) return CheckFacilityUpgrade(b);

        var next = b.Level + 1;
        if (CooldownLeft(b) > 0) return $"Residents are settling in: ready in {FormatDuration(CooldownLeft(b))}";
        if (RequestWaitLeft(b) > 0) return $"Waiting for the new request: arrives in {FormatDuration(RequestWaitLeft(b))}";
        if (IsSick(b)) return $"Residents are sick: they recover in {FormatDuration(SickLeft(b))} (or at once with a hospital)";
        if (!b.Connected) return "Needs a road connection to the highway";
        // An empty lot uses nothing yet; the spare power/water check below covers the new house.
        if (b.Level > 0 && !b.Powered) return "Needs electricity";
        if (b.Level > 0 && !b.Watered) return "Needs water";
        if (b.Level > 0 && !b.Sewered) return "Needs sewage treatment";
        if (next >= HouseLevels.HealthRequiredFrom && !b.HealthCovered)
            return b.HealthOverloaded ? "Hospitals nearby are full: build or upgrade one" : "Needs hospital coverage (by road)";
        if (next >= HouseLevels.PoliceRequiredFrom && !b.PoliceCovered)
            return b.PoliceOverloaded ? "Police stations nearby are full: build or upgrade one" : "Needs police coverage (by road)";
        if (next >= HouseLevels.FireRequiredFrom && !b.FireCovered)
            return b.FireOverloaded ? "Fire stations nearby are full: build or upgrade one" : "Needs fire coverage (by road)";

        var extraPower = HouseLevels.PowerUse(next) - HouseLevels.PowerUse(b.Level);
        var extraWater = HouseLevels.WaterUse(next) - HouseLevels.WaterUse(b.Level);
        if (PowerSupply - PowerUsed < extraPower) return $"Needs {extraPower} MW spare electricity";
        if (WaterSupply - WaterUsed < extraWater) return $"Needs {extraWater} kL spare water";
        if (!SewageGraceActive && SewageSupply - SewageUsed < extraWater) return $"Needs {extraWater} kL spare sewage treatment";

        if (Money < HouseLevels.UpgradeCost[next]) return $"Needs ${HouseLevels.UpgradeCost[next]:N0}";
        if (!HasItems(b.UpgradeRequest))
            return "Missing in warehouse: " + MissingText(b.UpgradeRequest);
        return null;
    }

    private string? CheckFacilityUpgrade(Building b)
    {
        var next = b.Level + 1;
        if (!b.Connected) return "Needs a road connection to the highway";
        if (b.Type == BuildingType.Warehouse)
        {
            var price = WarehouseLevels.UpgradeCost(next);
            if (Money < price) return $"Needs ${price:N0}";
            var items = WarehouseLevels.UpgradeItems(next);
            return HasItems(items) ? null : "Missing special items: " + MissingText(items);
        }

        var cost = FacilityLevels.UpgradeCost(b.Def, next);
        if (Money < cost) return $"Needs ${cost:N0}";
        return null;
    }

    /// <summary>
    /// Gives a house the request it should have now: none while residents settle in (the list is
    /// only picked when the upgrade cooldown ends, see <see cref="Tick"/>), otherwise a new one.
    /// </summary>
    private void ResetUpgradeRequest(Building house)
    {
        if (CooldownLeft(house) > 0) house.UpgradeRequest.Clear();
        else NewUpgradeRequest(house);
    }

    /// <summary>
    /// Houses past their cooldown that still have no request (cooldown just ended, older saves,
    /// or nothing was unlocked when it was due) get one now. Returns true if any was picked.
    /// </summary>
    private bool FillMissingRequests()
    {
        var any = false;
        foreach (var h in _buildings.Where(h => h.Type == BuildingType.House && h.Level < HouseLevels.MaxLevel &&
                                                h.UpgradeRequest.Count == 0 && CooldownLeft(h) <= 0))
        {
            NewUpgradeRequest(h);
            any |= h.UpgradeRequest.Count > 0;
        }

        return any;
    }

    /// <summary>
    /// Picks the items a house asks for to reach its next level: random items the city can
    /// already produce (unlocked at the current level), worth about <see cref="HouseLevels.RequestValue"/>.
    /// Only called when the house is past its upgrade cooldown.
    /// </summary>
    public void NewUpgradeRequest(Building house)
    {
        house.UpgradeRequest.Clear();
        var next = house.Level + 1;
        if (house.Type != BuildingType.House || next > HouseLevels.MaxLevel) return;

        var available = ItemResolver.All.Where(i => i is not SpecialItem && i.UnlockLevel <= Level).ToList();
        if (available.Count == 0) return;

        var (minKinds, maxKinds) = HouseLevels.RequestKinds[next];
        var kinds = Math.Min(available.Count, _rng.Next(minKinds, maxKinds + 1));
        if (kinds == 0) return;
        var perKind = HouseLevels.RequestValue[next] / (double)kinds;

        // Prefer items whose price suits the budget (not 50 Iron, not one item worth 10x the budget).
        var suitable = available.Where(i => i.Value >= perKind / 6 && i.Value <= perKind * 1.5).ToList();
        var pool = suitable.Count >= kinds
            ? suitable
            : available.OrderBy(i => Math.Abs(Math.Log(i.Value / perKind))).Take(Math.Max(kinds, 4)).ToList();

        foreach (var item in pool.OrderBy(_ => _rng.Next()).Take(kinds))
        {
            var quantity = Math.Clamp((int)Math.Round(perKind / item.Value), 1, 5);
            house.UpgradeRequest.Add((item, quantity));
        }
    }

    /// <summary>Price to swap a house's request for a new random one: 25% of its target value (min $25).</summary>
    public static int RerollCost(Building house) =>
        house.Level >= HouseLevels.MaxLevel ? 0 : Math.Max(25, HouseLevels.RequestValue[house.Level + 1] / 4);

    public string? CheckReroll(Building house)
    {
        if (house.Type != BuildingType.House) return "Only houses have requests";
        if (house.Level >= HouseLevels.MaxLevel) return "Already at maximum level";
        if (CooldownLeft(house) > 0) return "Residents are still settling in";
        if (RequestWaitLeft(house) > 0) return $"A new request arrives in {FormatDuration(RequestWaitLeft(house))}";
        return Money < RerollCost(house) ? $"Needs ${RerollCost(house):N0}" : null;
    }

    /// <summary>
    /// Pays for a different random request (tries a few times to avoid getting the same one).
    /// The new request is picked now but stays hidden for <see cref="HouseLevels.RequestDelayDays"/>.
    /// </summary>
    public bool TryReroll(Building house, out string? error)
    {
        error = CheckReroll(house);
        if (error != null) return false;
        Cash(FinanceCategory.Upgrades, -RerollCost(house));
        string Key() => string.Join("|", house.UpgradeRequest.OrderBy(r => r.Item.Code).Select(r => $"{r.Item.Code}:{r.Quantity}"));
        var old = Key();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            NewUpgradeRequest(house);
            if (Key() != old) break;
        }

        house.RequestReadyTime = Time + HouseLevels.RequestDelayDays[house.Level + 1];
        RaiseChanged();
        return true;
    }

    /// <summary>True when the warehouses hold every product the house needs for its next level.</summary>
    public bool HasUpgradeItems(Building b) =>
        b.Type == BuildingType.House && b.Level < HouseLevels.MaxLevel && CooldownLeft(b) <= 0 &&
        RequestWaitLeft(b) <= 0 && HasItems(b.UpgradeRequest);

    public string? CheckRebuild(Building ruin)
    {
        if (ruin.Type != BuildingType.Ruin) return "Only ruins can be rebuilt";
        if (Money < RebuildCost) return $"Needs ${RebuildCost}";
        return null;
    }

    /// <summary>Replaces ruins with a new level 1 house, for half the price of a new one.</summary>
    public Building? TryRebuild(Building ruin, out string? error)
    {
        error = CheckRebuild(ruin);
        if (error != null) return null;
        Cash(FinanceCategory.Construction, -RebuildCost);
        RemoveBuilding(ruin);
        var house = AddBuilding(BuildingType.House, ruin.X, ruin.Y);
        NewUpgradeRequest(house);
        Recompute();
        return house;
    }

    public bool TryUpgrade(Building b, out string? error)
    {
        error = CheckUpgrade(b);
        if (error != null) return false;

        if (b.Type == BuildingType.Warehouse)
        {
            Cash(FinanceCategory.Upgrades, -WarehouseLevels.UpgradeCost(b.Level + 1));
            Take(WarehouseLevels.UpgradeItems(b.Level + 1));
            b.Level++;
            AddXp(20L * b.Level);
            Recompute();
            return true;
        }

        if (b.Type != BuildingType.House)
        {
            Cash(FinanceCategory.Upgrades, -FacilityLevels.UpgradeCost(b.Def, b.Level + 1));
            b.Level++;
            AddXp(20L * b.Level);
            Recompute();
            return true;
        }

        b.Level++;
        Cash(FinanceCategory.Upgrades, -HouseLevels.UpgradeCost[b.Level]);
        b.NextUpgradeTime = Time + HouseLevels.CooldownDays[b.Level];
        Take(b.UpgradeRequest);
        ResetUpgradeRequest(b); // empty until residents settle in (Tick picks it then)
        AddXp(25L * b.Level);
        Recompute();
        return true;
    }

    // -------------------------------------------------------------- simulation

    /// <summary>Recomputes connectivity, utilities and service coverage.</summary>
    public void Recompute()
    {
        Version++;
        ComputeRoadConnectivity();
        ComputeRoadComponents();

        foreach (var b in _buildings)
        {
            b.Connected = b.Type == BuildingType.Road
                ? RoadConnected[b.X, b.Y]
                : AdjacentRoads(b).Any(p => RoadConnected[p.X, p.Y]);
        }

        ComputeUtilities();

        var police = AssignService(BuildingType.PoliceStation);
        var fire = AssignService(BuildingType.FireStation);
        var health = AssignService(BuildingType.Hospital);
        var education = AssignService(BuildingType.School);
        ComputeCoverage(BuildingType.PoliceStation, PoliceDistance, PoliceReach);
        ComputeCoverage(BuildingType.FireStation, FireDistance, FireReach);
        ComputeCoverage(BuildingType.Hospital, HealthDistance, HealthReach);
        ComputeCoverage(BuildingType.School, EducationDistance, EducationReach);

        // Plazas have no capacity: they reach every house within range by road.
        foreach (var p in _buildings.Where(b => b.Type == BuildingType.Plaza))
            p.EffectiveRange = p.Operational ? p.ServiceRange : -1;
        ComputeCoverage(BuildingType.Plaza, PlazaDistance, PlazaReach);

        foreach (var b in _buildings.Where(b => b.Type != BuildingType.Road))
        {
            if (b.Type == BuildingType.House)
            {
                b.PoliceCovered = police.Assigned.TryGetValue(b, out var pa);
                b.FireCovered = fire.Assigned.TryGetValue(b, out var fa);
                b.PoliceBy = pa.Station;
                b.FireBy = fa.Station;
                b.PoliceDistance = b.PoliceCovered ? pa.Distance : Unreached;
                b.FireDistance = b.FireCovered ? fa.Distance : Unreached;
                b.PoliceOverloaded = !b.PoliceCovered && police.InRange.Contains(b);
                b.FireOverloaded = !b.FireCovered && fire.InRange.Contains(b);
                b.HealthCovered = health.Assigned.TryGetValue(b, out var ha);
                b.HealthBy = ha.Station;
                b.HealthDistance = b.HealthCovered ? ha.Distance : Unreached;
                b.HealthOverloaded = !b.HealthCovered && health.InRange.Contains(b);
                b.EducationCovered = education.Assigned.TryGetValue(b, out var ea);
                b.EducationBy = ea.Station;
                b.EducationDistance = b.EducationCovered ? ea.Distance : Unreached;
                b.EducationOverloaded = !b.EducationCovered && education.InRange.Contains(b);
                b.PlazaDistance = BestRoadDistance(b, PlazaDistance, PlazaReach);
            }
            else
            {
                b.PoliceDistance = BestRoadDistance(b, PoliceDistance, PoliceReach);
                b.FireDistance = BestRoadDistance(b, FireDistance, FireReach);
                b.PoliceCovered = b.PoliceDistance != Unreached;
                b.FireCovered = b.FireDistance != Unreached;
                b.HealthDistance = BestRoadDistance(b, HealthDistance, HealthReach);
                b.HealthCovered = b.HealthDistance != Unreached;
                b.EducationDistance = BestRoadDistance(b, EducationDistance, EducationReach);
                b.EducationCovered = b.EducationDistance != Unreached;
            }
        }

        // A hospital reaching a sick house treats it at once.
        foreach (var h in _buildings.Where(b => b.Type == BuildingType.House && b.HealthCovered && IsSick(b)))
        {
            h.SickUntil = 0;
            RaiseMessage($"💊 A hospital treated the sick residents at ({h.X},{h.Y}).");
        }

        Population = _buildings.Sum(b => b.Residents);

        foreach (var key in _intersections.Keys.Where(k => !IsIntersection(k.X, k.Y)).ToList())
            _intersections.Remove(key);
        Traffic.ValidateRoutes();
        RaiseChanged();
    }

    private void ComputeRoadConnectivity()
    {
        Array.Clear(RoadConnected);
        var queue = new Queue<(int X, int Y)>();
        foreach (var h in _buildings.Where(b => b.IsHighway))
        {
            RoadConnected[h.X, h.Y] = true;
            queue.Enqueue((h.X, h.Y));
        }

        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            foreach (var (nx, ny) in Perimeter(x, y, 1, 1))
            {
                if (!RoadConnected[nx, ny] && IsRoad(nx, ny))
                {
                    RoadConnected[nx, ny] = true;
                    queue.Enqueue((nx, ny));
                }
            }
        }
    }

    private void ComputeRoadComponents()
    {
        Array.Clear(RoadComponent);
        var next = 0;
        var queue = new Queue<(int X, int Y)>();
        for (var x = 0; x < Width; x++)
        for (var y = 0; y < Height; y++)
        {
            if (!IsRoad(x, y) || RoadComponent[x, y] != 0) continue;
            next++;
            RoadComponent[x, y] = next;
            queue.Enqueue((x, y));
            while (queue.Count > 0)
            {
                var (cx, cy) = queue.Dequeue();
                foreach (var (nx, ny) in Perimeter(cx, cy, 1, 1))
                {
                    if (IsRoad(nx, ny) && RoadComponent[nx, ny] == 0)
                    {
                        RoadComponent[nx, ny] = next;
                        queue.Enqueue((nx, ny));
                    }
                }
            }
        }
    }

    /// <summary>True when both constructions touch the same road network.</summary>
    public bool ReachableByRoad(Building a, Building b)
    {
        var ca = AdjacentRoads(a).Select(p => RoadComponent[p.X, p.Y]).ToHashSet();
        return AdjacentRoads(b).Any(p => ca.Contains(RoadComponent[p.X, p.Y]));
    }

    private static int PowerPriority(Building b) => b.Type switch
    {
        BuildingType.WaterPump or BuildingType.SewagePlant => 0,
        BuildingType.PoliceStation or BuildingType.FireStation or BuildingType.Hospital or BuildingType.School
            or BuildingType.Warehouse => 1,
        _ when b.IsFactory => 2,
        _ => 3
    };

    private void ComputeUtilities()
    {
        // Electricity: plants feed a city-wide grid; consumers are served by priority.
        PowerSupply = _buildings.Where(b => b.Connected).Sum(b => b.PowerOutput);
        PowerDemand = 0;
        PowerUsed = 0;
        foreach (var b in _buildings.Where(b => b.PowerUse > 0).OrderBy(PowerPriority).ThenBy(b => b.Id))
        {
            b.Powered = false;
            if (!b.Connected) continue;
            PowerDemand += b.PowerUse;
            if (PowerUsed + b.PowerUse <= PowerSupply)
            {
                PowerUsed += b.PowerUse;
                b.Powered = true;
            }
        }

        // Each working plant is charged for its share of the electricity used (proportional to its output).
        ShareUsage(_buildings.Where(b => b.PowerOutput > 0).ToList(), b => b.Connected, PowerUsed, PowerSupply);

        // Water: pumps only work when they have electricity.
        WaterSupply = _buildings.Where(b => b.Connected && b.WaterOutput > 0 && b.Powered)
            .Sum(b => b.WaterOutput);
        WaterDemand = 0;
        WaterUsed = 0;
        foreach (var b in _buildings.Where(b => b.WaterUse > 0).OrderBy(PowerPriority).ThenBy(b => b.Id))
        {
            b.Watered = false;
            if (!b.Connected) continue;
            WaterDemand += b.WaterUse;
            if (WaterUsed + b.WaterUse <= WaterSupply)
            {
                WaterUsed += b.WaterUse;
                b.Watered = true;
            }
        }

        ShareUsage(_buildings.Where(b => b.WaterOutput > 0).ToList(), b => b.Connected && b.Powered, WaterUsed, WaterSupply);

        // Sewage: plants only work with electricity; every building makes as much sewage as the
        // water it gets. During the grace period nothing stops for lack of treatment.
        SewageSupply = _buildings.Where(b => b.Connected && b.SewageOutput > 0 && b.Powered)
            .Sum(b => b.SewageOutput);
        SewageDemand = 0;
        SewageUsed = 0;
        foreach (var b in _buildings.Where(b => b.SewageUse > 0).OrderBy(PowerPriority).ThenBy(b => b.Id))
        {
            b.Sewered = false;
            if (!b.Connected || !b.Watered) continue;
            SewageDemand += b.SewageUse;
            if (SewageUsed + b.SewageUse <= SewageSupply)
            {
                SewageUsed += b.SewageUse;
                b.Sewered = true;
            }
            else if (SewageGraceActive) b.Sewered = true;
        }

        ShareUsage(_buildings.Where(b => b.SewageOutput > 0).ToList(), b => b.Connected && b.Powered, SewageUsed, SewageSupply);
    }

    private static void ShareUsage(List<Building> producers, Func<Building, bool> working, int used, int supply)
    {
        var fraction = supply > 0 ? (double)used / supply : 0;
        foreach (var p in producers)
            p.OutputUsed = working(p) ? p.UtilityOutput * fraction : 0;
    }

    /// <summary>
    /// Shares each station's capacity among the houses it reaches, nearest first.
    /// Houses at the same road distance from a station are taken together; when a ring
    /// does not fit, the station is full and its reach shrinks to the rings before it.
    /// A house left out may still be protected by another station that has room.
    /// </summary>
    private (Dictionary<Building, (Building Station, int Distance)> Assigned, HashSet<Building> InRange) AssignService(BuildingType stationType)
    {
        var assigned = new Dictionary<Building, (Building Station, int Distance)>();
        var inRange = new HashSet<Building>();
        var houses = _buildings.Where(b => b.Type == BuildingType.House).ToList();
        var rings = new List<(Building Station, int Distance, List<Building> Houses)>();

        foreach (var s in _buildings.Where(b => b.Type == stationType))
        {
            s.ServiceLoad = 0;
            s.ServiceFull = false;
            s.EffectiveRange = s.Operational && s.ServiceRange > 0 ? s.ServiceRange : -1;
            if (s.EffectiveRange < 0) continue;

            var dist = RoadDistances(s, s.ServiceRange);
            foreach (var group in houses
                         .Select(h => (House: h, D: AdjacentRoads(h).Select(p => dist.TryGetValue(p, out var d) ? d : Unreached).DefaultIfEmpty(Unreached).Min()))
                         .Where(x => x.D != Unreached)
                         .GroupBy(x => x.D))
            {
                var list = group.Select(x => x.House).ToList();
                inRange.UnionWith(list);
                rings.Add((s, group.Key, list));
            }
        }

        foreach (var (station, d, ring) in rings.OrderBy(r => r.Distance).ThenBy(r => r.Station.Id))
        {
            if (station.ServiceFull) continue;
            var free = ring.Where(h => !assigned.ContainsKey(h)).ToList();
            var load = free.Sum(h => HouseLevels.ServiceLoad(h.Level));
            if (station.ServiceLoad + load > station.ServiceCapacity)
            {
                station.ServiceFull = true;
                station.EffectiveRange = d - 1;
                continue;
            }

            station.ServiceLoad += load;
            foreach (var h in free) assigned[h] = (station, d);
        }

        return (assigned, inRange);
    }

    /// <summary>Road distance from a station to every connected road tile within <paramref name="range"/>.</summary>
    private Dictionary<(int X, int Y), int> RoadDistances(Building station, int range)
    {
        var dist = new Dictionary<(int X, int Y), int>();
        if (range < 0) return dist;
        var queue = new Queue<(int X, int Y)>();
        foreach (var p in AdjacentRoads(station).Where(p => RoadConnected[p.X, p.Y]))
            if (dist.TryAdd(p, 0)) queue.Enqueue(p);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            var d = dist[cur];
            if (d >= range) continue;
            foreach (var n in Perimeter(cur.X, cur.Y, 1, 1))
                if (IsRoad(n.X, n.Y) && RoadConnected[n.X, n.Y] && dist.TryAdd(n, d + 1))
                    queue.Enqueue(n);
        }

        return dist;
    }

    /// <summary>
    /// Multi-source BFS along connected roads. Coverage is measured as the number of
    /// road tiles travelled from the station, NOT the straight-line area around it.
    /// </summary>
    private void ComputeCoverage(BuildingType stationType, int[,] dist, int[,] reach)
    {
        for (var x = 0; x < Width; x++)
        for (var y = 0; y < Height; y++)
        {
            dist[x, y] = Unreached;
            reach[x, y] = -1;
        }

        // Each station has its own range (it grows with its level), so we spread the
        // "remaining reach" and always expand the tile with the most reach left first.
        var queue = new PriorityQueue<(int X, int Y), int>();
        foreach (var s in _buildings.Where(b => b.Type == stationType && b.EffectiveRange >= 0))
        {
            foreach (var (x, y) in AdjacentRoads(s))
            {
                if (!RoadConnected[x, y] || reach[x, y] >= s.EffectiveRange) continue;
                reach[x, y] = s.EffectiveRange;
                dist[x, y] = 0;
                queue.Enqueue((x, y), -s.EffectiveRange);
            }
        }

        while (queue.TryDequeue(out var cur, out var priority))
        {
            var r = reach[cur.X, cur.Y];
            if (-priority != r || r <= 0) continue;
            foreach (var (nx, ny) in Perimeter(cur.X, cur.Y, 1, 1))
            {
                if (!IsRoad(nx, ny) || !RoadConnected[nx, ny] || reach[nx, ny] >= r - 1) continue;
                reach[nx, ny] = r - 1;
                dist[nx, ny] = dist[cur.X, cur.Y] + 1;
                queue.Enqueue((nx, ny), -(r - 1));
            }
        }
    }

    /// <summary>Road tiles reached by one station, with their road distance from it (empty when inactive).</summary>
    public Dictionary<(int X, int Y), int> CoverageOf(Building station) =>
        station.Operational ? RoadDistances(station, station.EffectiveRange) : new();

    /// <summary>Houses protected by one station (it reaches them and they fit in its capacity).</summary>
    public HashSet<Building> HousesCoveredBy(Building station) =>
        _buildings.Where(b => b.Type == BuildingType.House && (b.PoliceBy == station || b.FireBy == station || b.HealthBy == station || b.EducationBy == station)).ToHashSet();

    /// <summary>Houses a plaza reaches (any of their road tiles is within its range).</summary>
    public HashSet<Building> HousesNearPlaza(Building plaza)
    {
        var coverage = CoverageOf(plaza);
        return _buildings.Where(h => h.Type == BuildingType.House && AdjacentRoads(h).Any(coverage.ContainsKey)).ToHashSet();
    }

    /// <summary>Distance (by road) to the station that covers this building best, or Unreached.</summary>
    private int BestRoadDistance(Building b, int[,] dist, int[,] reach)
    {
        var bestReach = -1;
        var best = Unreached;
        foreach (var (x, y) in AdjacentRoads(b))
        {
            if (reach[x, y] > bestReach)
            {
                bestReach = reach[x, y];
                best = dist[x, y];
            }
        }

        return best;
    }

    /// <summary>Daily settlement: taxes, upkeep and random events.</summary>
    /// <summary>
    /// Every December 25 the city gets a random special item. It is a gift, so it is stored
    /// even when the warehouses are full (that only stops deliveries until there is room).
    /// </summary>
    private void GiveChristmasGift()
    {
        var gift = Specials.All[_rng.Next(Specials.All.Length)];
        Inventory[gift.Code] = Count(gift) + 1;
        RaiseMessage($"🎄 Merry Christmas! The city got a {gift.Name} as a gift. Use it to upgrade warehouses.");
        if (_offline != null) _offline.Gifts.Add(gift.Name);
        else ChristmasGift?.Invoke(gift);
        RaiseChanged();
    }

    private void AdvanceDay()
    {
        FillMissingRequests();
        Recompute();

        // Taxes and upkeep, booked by category.
        var taxes = ExpectedTaxes;
        Cash(FinanceCategory.Taxes, taxes);
        long upkeep = 0;
        foreach (var (category, amount) in ExpectedUpkeep)
        {
            Cash(category, -amount);
            upkeep += amount;
        }

        // Bank: interest is settled every day together with taxes and upkeep.
        LastLoanInterest = DailyLoanInterest;
        LastInvestmentInterest = DailyInvestmentInterest;
        TotalInterestPaid += LastLoanInterest;
        TotalInterestEarned += LastInvestmentInterest;
        Cash(FinanceCategory.InvestmentInterest, LastInvestmentInterest);
        Cash(FinanceCategory.LoanInterest, -LastLoanInterest);

        var income = taxes + LastInvestmentInterest;
        var expenses = upkeep + LastLoanInterest;
        LastIncome = income;
        LastExpenses = expenses;
        if (_offline != null)
        {
            _offline.Days++;
            _offline.Income += income;
            _offline.Expenses += expenses;
            _offline.InterestEarned += LastInvestmentInterest;
            _offline.InterestPaid += LastLoanInterest;
        }

        RandomEvents();

        if (Money < 0)
            RaiseMessage("⚠ The city is in debt! Build more houses or cut costs.");

        Finance.EndDay();
        Recompute();
    }

    // --------------------------------------------------------------- finances

    /// <summary>Every change of money, booked by category (see the Finances screen).</summary>
    public FinanceLedger Finance { get; } = new();

    private void Cash(FinanceCategory category, long amount)
    {
        Money += amount;
        Finance.Record(category, amount);
    }

    /// <summary>Taxes the houses would pay if the day ended now.</summary>
    public long ExpectedTaxes => _buildings.Where(b => b.Type == BuildingType.House && b.Operational).Sum(b => (long)HouseIncome(b));

    /// <summary>Daily upkeep by category at the current size of the city.</summary>
    public IEnumerable<(FinanceCategory Category, long Amount)> ExpectedUpkeep =>
        _buildings.Where(b => !b.IsHighway && b.DailyCost > 0 && FinanceInfo.UpkeepOf(b.Type) != null)
            .GroupBy(b => FinanceInfo.UpkeepOf(b.Type)!.Value)
            .Select(g => (g.Key, g.Sum(b => (long)b.DailyCost)));

    /// <summary>What a category is expected to bring (+) or cost (-) per day, for recurring items.</summary>
    public long? ExpectedPerDay(FinanceCategory c) => c switch
    {
        FinanceCategory.Taxes => ExpectedTaxes,
        FinanceCategory.InvestmentInterest => DailyInvestmentInterest,
        FinanceCategory.LoanInterest => -DailyLoanInterest,
        FinanceCategory.UpkeepRoads or FinanceCategory.UpkeepUtilities or FinanceCategory.UpkeepServices or FinanceCategory.UpkeepIndustry
            => -ExpectedUpkeep.Where(u => u.Category == c).Sum(u => u.Amount),
        _ => null
    };

    /// <summary>Taxes scale with happiness (see <see cref="Happiness.TaxMultiplier"/>); sick houses pay nothing.</summary>
    public int HouseIncome(Building b)
    {
        if (b.Type != BuildingType.House || !b.Operational || IsSick(b)) return 0;
        return (int)Math.Round(b.Residents * TaxPerResident * Happiness.TaxMultiplier(HappinessOf(b)));
    }

    /// <summary>What adds to or takes from a house's happiness, with the points of each.</summary>
    public List<(string Label, int Points)> HappinessFactors(Building b)
    {
        var f = new List<(string, int)>
        {
            ("police", b.PoliceCovered ? Happiness.PoliceCovered : Happiness.PoliceMissing),
            ("fire", b.FireCovered ? Happiness.FireCovered : Happiness.FireMissing),
            ("hospital", b.HealthCovered ? Happiness.HealthCovered : Happiness.HealthMissing)
        };
        if (b.EducationCovered) f.Add(("school", Happiness.School));
        if (b.PlazaNearby) f.Add(("plaza", Happiness.Plaza));
        if (IsSick(b)) f.Add(("sick", Happiness.Sick));
        return f;
    }

    /// <summary>Happiness of a house, 0–100.</summary>
    public int HappinessOf(Building b) =>
        Math.Clamp(Happiness.Base + HappinessFactors(b).Sum(f => f.Points), 0, 100);

    /// <summary>City happiness: average of the houses, weighted by residents (-1 when nobody lives here).</summary>
    public int AverageHappiness
    {
        get
        {
            var homes = _buildings.Where(b => b.Type == BuildingType.House && b.Residents > 0).ToList();
            var people = homes.Sum(h => h.Residents);
            return people == 0 ? -1 : (int)Math.Round(homes.Sum(h => (double)HappinessOf(h) * h.Residents) / people);
        }
    }

    private void RandomEvents()
    {
        // No disasters while the player is away: coming back to a burned city is no fun.
        if (_offline != null) return;

        foreach (var house in _buildings.Where(b => b.Type == BuildingType.House && b.Level > 0 && b.Operational).ToList())
        {
            // New cities get a few days to build a fire station.
            if (!house.FireCovered && !FireGraceActive && _rng.NextDouble() < FireChancePerDay)
            {
                string text;
                if (house.Level > 1)
                {
                    house.Level--;
                    ResetUpgradeRequest(house);
                    house.BurningUntil = Time + BurnDays;
                    text = $"🔥 Fire! A house at ({house.X},{house.Y}) was damaged and dropped to level {house.Level}.";
                }
                else
                {
                    RemoveBuilding(house);
                    var ruin = AddBuilding(BuildingType.Ruin, house.X, house.Y);
                    ruin.BurningUntil = Time + BurnDays;
                    ruin.ClearTime = Time + RuinDays;
                    text = $"🔥 Fire! A shack at ({house.X},{house.Y}) burned down. Rebuild it or wait for the ruins to be cleared.";
                }

                RaiseMessage(text + " Build a fire station nearby!");
                if (_offline == null) Alert?.Invoke(text, house.X, house.Y);
                continue;
            }

            if (!house.PoliceCovered && _rng.NextDouble() < 0.04)
            {
                var loss = house.Residents * 5;
                Cash(FinanceCategory.Robberies, -loss);
                RaiseMessage($"🚨 Robbery at ({house.X},{house.Y}): -${loss:N0}. Build a police station nearby.");
            }
        }

        SpreadDisease();
    }

    /// <summary>
    /// New outbreaks in houses without hospital coverage, then each sick house may infect
    /// uncovered houses nearby. Houses covered by a hospital never get sick.
    /// </summary>
    private void SpreadDisease()
    {
        if (FireGraceActive) return; // same grace period as fires for new cities

        bool CanCatch(Building h) => h.Type == BuildingType.House && h.Level > 0 && h.Operational &&
                                     !h.HealthCovered && !IsSick(h);

        var sick = _buildings.Where(b => b.Type == BuildingType.House && IsSick(b)).ToList();
        var infected = new List<Building>();
        foreach (var source in sick)
        {
            foreach (var h in _buildings.Where(CanCatch))
            {
                if (infected.Contains(h) || Math.Max(Math.Abs(h.X - source.X), Math.Abs(h.Y - source.Y)) > DiseaseSpreadTiles) continue;
                if (_rng.NextDouble() < DiseaseSpreadChance) infected.Add(h);
            }
        }

        foreach (var h in infected)
        {
            h.SickUntil = Time + SickDays;
            RaiseMessage($"🦠 The disease spread to the house at ({h.X},{h.Y}): no taxes from it until it recovers.");
        }

        foreach (var h in _buildings.Where(CanCatch).ToList())
        {
            if (_rng.NextDouble() >= DiseaseChancePerDay) continue;
            h.SickUntil = Time + SickDays;
            var text = $"🦠 Disease! The residents at ({h.X},{h.Y}) fell sick: no taxes and no upgrades for {SickDays:0} days.";
            RaiseMessage(text + " A hospital nearby cures it and stops it from spreading!");
            Alert?.Invoke(text, h.X, h.Y);
        }
    }

    // -------------------------------------------------------------------- bank

    public const double LoanRatePerDay = 0.005;       // 0.5% per day
    public const double InvestmentRatePerDay = 0.002; // 0.2% per day
    public const long MinInvestment = 1000;

    /// <summary>Money owed to the bank (principal).</summary>
    public long Loan { get; private set; }

    /// <summary>Money deposited in the bank, earning interest.</summary>
    public long Invested { get; private set; }

    public long LastLoanInterest { get; private set; }
    public long LastInvestmentInterest { get; private set; }
    public long TotalInterestPaid { get; private set; }
    public long TotalInterestEarned { get; private set; }

    public long DailyLoanInterest => (long)Math.Ceiling(Loan * LoanRatePerDay);
    public long DailyInvestmentInterest => (long)Math.Floor(Invested * InvestmentRatePerDay);
    public long NetWorth => Money + Invested - Loan;

    /// <summary>The bank lends more to bigger cities.</summary>
    public long CreditLimit => 10_000 + Population * 25L + _buildings.Count(b => b.Type != BuildingType.Road) * 200L;

    public long AvailableCredit => Math.Max(0, CreditLimit - Loan);

    public string? CheckLoan(long amount)
    {
        if (amount <= 0) return "Enter an amount";
        if (amount > AvailableCredit) return $"The bank only lends you up to ${AvailableCredit:N0} more";
        return null;
    }

    public bool TryTakeLoan(long amount, out string? error)
    {
        error = CheckLoan(amount);
        if (error != null) return false;
        Loan += amount;
        Cash(FinanceCategory.Borrowed, amount);
        RaiseChanged();
        return true;
    }

    public string? CheckRepay(long amount)
    {
        if (Loan == 0) return "You have no loan";
        if (amount <= 0) return "Enter an amount";
        if (amount > Loan) return $"You only owe ${Loan:N0}";
        if (amount > Money) return "Not enough cash";
        return null;
    }

    public bool TryRepay(long amount, out string? error)
    {
        error = CheckRepay(amount);
        if (error != null) return false;
        Loan -= amount;
        Cash(FinanceCategory.Repaid, -amount);
        RaiseChanged();
        return true;
    }

    public string? CheckInvest(long amount)
    {
        if (amount < MinInvestment) return $"Minimum investment is ${MinInvestment:N0}";
        if (amount > Money) return "Not enough cash";
        return null;
    }

    public bool TryInvest(long amount, out string? error)
    {
        error = CheckInvest(amount);
        if (error != null) return false;
        Cash(FinanceCategory.Invested, -amount);
        Invested += amount;
        RaiseChanged();
        return true;
    }

    public string? CheckWithdraw(long amount)
    {
        if (Invested == 0) return "You have no investments";
        if (amount <= 0) return "Enter an amount";
        if (amount > Invested) return $"You only have ${Invested:N0} invested";
        return null;
    }

    public bool TryWithdraw(long amount, out string? error)
    {
        error = CheckWithdraw(amount);
        if (error != null) return false;
        Invested -= amount;
        Cash(FinanceCategory.Withdrawn, amount);
        RaiseChanged();
        return true;
    }

    // -------------------------------------------------------------- production

    public string? CheckOrder(Building building, IItem item)
    {
        if (building.Factory is not { } factory) return "Not a factory";
        if (!factory.CanMake(item)) return $"{factory.Name} can't make {item.Name}";
        if (Level < item.UnlockLevel) return $"Unlocks at level {item.UnlockLevel}";
        if (!factory.HasFreeSpace) return "The queue is full — send ready items or expand the queue";
        if (Money < item.ProductionCost()) return $"Needs ${item.ProductionCost():N0}";
        return HasItems(item.Requirements) ? null : "Missing: " + MissingText(item.Requirements);
    }

    /// <summary>Pays for the item, takes its requirements from the warehouse and adds it to the queue.</summary>
    public bool TryOrder(Building building, IItem item, out string? error)
    {
        if (!OrderSilently(building, item, out error)) return false;
        RaiseChanged();
        return true;
    }

    private bool OrderSilently(Building building, IItem item, out string? error)
    {
        error = CheckOrder(building, item);
        if (error != null) return false;
        Cash(FinanceCategory.Production, -item.ProductionCost());
        Take(item.Requirements);
        building.Factory!.Enqueue(item);
        return true;
    }

    // ------------------------------------------------------------- auto-build

    /// <summary>Items auto-build can keep in stock: the basic ones made at the Materials Factory.</summary>
    public static IReadOnlyList<IItem> AutoBuildItems => Materials.All;

    /// <summary>Wanted stock per item code (warehouse + factory queues).</summary>
    public Dictionary<string, int> AutoBuildTargets { get; } = new();

    /// <summary>When on, <see cref="RunAutoBuild"/> runs on every tick.</summary>
    public bool AutoBuildEnabled { get; set; }

    public int AutoBuildTarget(IItem item) => AutoBuildTargets.GetValueOrDefault(item.Code);

    public void SetAutoBuildTarget(IItem item, int quantity)
    {
        if (quantity > 0) AutoBuildTargets[item.Code] = quantity;
        else AutoBuildTargets.Remove(item.Code);
    }

    /// <summary>Units of the item in factory queues (producing, waiting or ready to send).</summary>
    public int InProduction(IItem item) =>
        _buildings.Sum(b => b.Factory?.Queue.Count(s => s.Item == item) ?? 0);

    /// <summary>How many more units auto-build has to order: target − warehouse − in production.</summary>
    public int AutoBuildNeeded(IItem item) =>
        Math.Max(0, AutoBuildTarget(item) - Count(item) - InProduction(item));

    /// <summary>Working factories that can make the item, with at least one free queue slot.</summary>
    private IEnumerable<Building> FreeFactoriesFor(IItem item) =>
        _buildings.Where(b => b.Operational && b.Factory is { HasFreeSpace: true } f && f.CanMake(item));

    /// <summary>Free queue slots in working Materials Factories.</summary>
    public int AutoBuildFreeSlots =>
        _buildings.Where(b => b.Operational && b.Type == BuildingType.MaterialsFactory).Sum(b => b.Factory!.FreeSpace);

    /// <summary>Why an item is not being ordered right now, or null when nothing blocks it.</summary>
    public string? AutoBuildBlocker(IItem item)
    {
        if (Level < item.UnlockLevel) return $"Unlocks at level {item.UnlockLevel}";
        if (AutoBuildNeeded(item) == 0) return null;
        if (!_buildings.Any(b => b.Factory?.CanMake(item) == true)) return "Build a Materials Factory";
        if (!_buildings.Any(b => b.Operational && b.Factory?.CanMake(item) == true))
            return "No working Materials Factory (needs road, power, water and sewage)";
        if (!FreeFactoriesFor(item).Any()) return "Waiting for a free slot (send ready items)";
        return Money < item.ProductionCost() ? $"Not enough money (${item.ProductionCost():N0} each)" : null;
    }

    /// <summary>
    /// Orders what is missing to reach each auto-build target, in free slots of working factories.
    /// Goes round-robin (one unit per item per round) so no item takes every slot. Returns units ordered.
    /// </summary>
    public int RunAutoBuild()
    {
        // Cheap early exit (this runs every tick): one pass over the buildings.
        var factories = _buildings.Where(b => b.Factory != null).ToList();
        var free = factories.Where(b => b.Operational && b.Factory!.HasFreeSpace).ToList();
        if (free.Count == 0) return 0;

        var queued = factories.SelectMany(b => b.Factory!.Queue).GroupBy(s => s.Item).ToDictionary(g => g.Key, g => g.Count());
        var need = new Dictionary<IItem, int>();
        foreach (var item in AutoBuildItems)
        {
            if (Level < item.UnlockLevel || !free.Any(b => b.Factory!.CanMake(item))) continue;
            var left = AutoBuildTarget(item) - Count(item) - queued.GetValueOrDefault(item);
            if (left > 0) need[item] = left;
        }

        var ordered = 0;
        var progress = true;
        while (progress && need.Count > 0)
        {
            progress = false;
            foreach (var item in need.Keys.ToList())
            {
                var factory = free.Where(b => b.Factory!.HasFreeSpace && b.Factory.CanMake(item))
                    .OrderByDescending(b => b.Factory!.FreeSpace).FirstOrDefault();
                if (factory == null || !OrderSilently(factory, item, out _)) continue;
                ordered++;
                progress = true;
                if (--need[item] == 0) need.Remove(item);
            }
        }

        if (ordered > 0) RaiseChanged();
        return ordered;
    }

    /// <summary>Moves a waiting item one place earlier (-1) or later (+1) in a sequential factory's queue.</summary>
    public bool MoveInQueue(Building building, ProductionSlot slot, int direction)
    {
        if (building.Factory is not { } f || !f.Move(slot, direction)) return false;
        RaiseChanged();
        return true;
    }

    public string? CheckExpandQueue(Building building)
    {
        if (building.Factory is not { } f) return "Not a factory";
        if (!f.CanExpand) return $"The queue is already at its maximum ({Factory.MaxQueueSize} slots)";
        return Money < f.ExpandPrice ? $"Needs ${f.ExpandPrice:N0}" : null;
    }

    /// <summary>Adds one slot to the factory queue (PhilCity: evolve factory).</summary>
    public bool TryExpandQueue(Building building, out string? error)
    {
        error = CheckExpandQueue(building);
        if (error != null) return false;
        Cash(FinanceCategory.Upgrades, -building.Factory!.ExpandPrice);
        building.Factory.Expand();
        AddXp(10);
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Advances the game by the given real seconds (already multiplied by speed):
    /// moves the clock, runs production and settles each day that ends.
    /// </summary>
    public void Tick(double seconds)
    {
        var previousDay = Day;
        Time += seconds / SecondsPerDay;
        var before = Time - seconds / SecondsPerDay;
        var cooldownEnded = false;
        foreach (var h in _buildings.Where(b => b.Type == BuildingType.House && b.NextUpgradeTime > before && b.NextUpgradeTime <= Time))
        {
            NewUpgradeRequest(h); // the list is picked only now, with what the city can produce today
            cooldownEnded = true;
        }

        // Sewage grace ends: from now on, untreated buildings stop.
        if (SewageGraceUntil > before && SewageGraceUntil <= Time)
        {
            Recompute();
            var text = SewageDemand > SewageSupply
                ? $"🚽 Sewage grace is over: {SewageDemand - SewageSupply} kL of sewage is untreated and some buildings stopped. Build sewage plants!"
                : "🚽 Sewage grace is over: your sewage plants treat all the city's sewage.";
            RaiseMessage(text);
            if (SewageDemand > SewageSupply && _offline == null) Alert?.Invoke(text, -1, -1);
        }

        // Sick houses that recover now.
        foreach (var h in _buildings.Where(b => b.SickUntil > before && b.SickUntil <= Time))
        {
            RaiseMessage($"🩺 The residents at ({h.X},{h.Y}) recovered from the disease.");
            cooldownEnded = true;
        }

        // Newly asked-for requests that arrive now.
        foreach (var h in _buildings.Where(b => b.RequestReadyTime > before && b.RequestReadyTime <= Time))
        {
            RaiseMessage($"📝 The house at ({h.X},{h.Y}) has a new request: {HouseLevels.ItemsText(h.UpgradeRequest)}.");
            cooldownEnded = true;
        }

        var changed = cooldownEnded;

        // Ruins are cleared after a few days.
        var cleared = false;
        foreach (var ruin in _buildings.Where(b => b.Type == BuildingType.Ruin && b.ClearTime <= Time).ToList())
        {
            RemoveBuilding(ruin);
            RaiseMessage($"🧹 The ruins at ({ruin.X},{ruin.Y}) were cleared. The lot is free again.");
            cleared = true;
        }

        if (cleared)
        {
            Recompute(); // also refreshes the UI
            changed = false;
        }

        // Factories with road, power, water and sewage produce (in parallel or in sequence, per factory type).
        foreach (var b in _buildings)
        {
            if (b.Factory is not { IsProducing: true } f || !b.Operational) continue;
            foreach (var item in f.Advance(seconds))
            {
                changed = true;
                if (_offline != null) _offline.Produced[item.Name] = _offline.Produced.GetValueOrDefault(item.Name) + 1;
            }
        }

        for (var d = previousDay; d < Day; d++)
        {
            AdvanceDay(); // raises Changed through Recompute()
            if ((d + 1) % (DaysPerMonth * 12) == ChristmasDayOfYear) GiveChristmasGift();
            changed = false;
        }

        // Auto-build refills freed slots (raises Changed itself when it orders).
        if (AutoBuildEnabled && AutoBuildTargets.Count > 0 && RunAutoBuild() > 0) changed = false;

        if (changed) RaiseChanged();
    }

    public string? CheckSend(Building building)
    {
        if (building.Factory is not { } f || f.ReadyCount == 0) return "Nothing ready";
        var warehouses = _buildings.Where(b => b.Type == BuildingType.Warehouse).ToList();
        if (warehouses.Count == 0) return "Build a warehouse first";
        if (!warehouses.Any(w => w.Operational && ReachableByRoad(building, w)))
            return "No working warehouse reachable by road";
        if (StoredItems >= WarehouseCapacity) return "Warehouses are full";
        return null;
    }

    /// <summary>Chance of finding a special item when delivering one item (grows with its value).</summary>
    public static double SpecialDropChance(IItem item) => Math.Min(0.25, 0.02 + item.Value / 4000.0);

    /// <summary>
    /// Moves ready items into the warehouses, freeing their queue slots (only <paramref name="only"/>
    /// when given). Delivering earns XP and may turn up a special item. Returns the amount sent.
    /// </summary>
    public int SendToWarehouse(Building building, out string? error, ProductionSlot? only = null)
    {
        error = CheckSend(building);
        if (error == null && only != null && !only.IsReady) error = "This item isn't ready";
        if (error != null) return 0;
        var factory = building.Factory!;
        var sent = 0;
        long xp = 0;
        foreach (var slot in factory.Queue.Where(s => s.IsReady && (only == null || s == only)).ToList())
        {
            if (StoredItems >= WarehouseCapacity) break;
            Inventory[slot.Item.Code]++;
            factory.Remove(slot);
            xp += slot.Item.Xp();
            sent++;

            if (_rng.NextDouble() < SpecialDropChance(slot.Item))
            {
                var special = Specials.All[_rng.Next(Specials.All.Length)];
                if (StoredItems < WarehouseCapacity)
                {
                    Inventory[special.Code]++;
                    RaiseMessage($"🎁 Found a {special.Name} while delivering {slot.Item.Name}! Use it to upgrade warehouses.");
                    if (_offline == null) SpecialFound?.Invoke(special, slot.Item);
                }
            }
        }

        if (factory.ReadyCount > 0 && only == null) error = "Warehouses are full";
        var target = _buildings.FirstOrDefault(w => w.Type == BuildingType.Warehouse && w.Operational && ReachableByRoad(building, w));
        if (sent > 0 && target != null) Traffic.SpawnTruck(building, target);
        AddXp(xp);
        RaiseChanged();
        return sent;
    }

    public int SendAllToWarehouse(out string? error)
    {
        error = null;
        var total = 0;
        foreach (var f in _buildings.Where(b => b.Factory?.ReadyCount > 0).ToList())
        {
            total += SendToWarehouse(f, out var e);
            error ??= e;
        }

        return total;
    }

    public bool TrySell(IItem item)
    {
        if (Count(item) <= 0) return false;
        Inventory[item.Code]--;
        Cash(FinanceCategory.ProductSales, item.Value);
        RaiseChanged();
        return true;
    }

    // --------------------------------------------------------- offline progress

    /// <summary>Maximum real time that is simulated while the game was closed.</summary>
    public static readonly TimeSpan MaxOfflineTime = TimeSpan.FromHours(8);

    /// <summary>
    /// Runs the simulation at normal (1x) speed for the given real time, without raising
    /// UI events for every step, and returns what happened.
    /// </summary>
    public OfflineReport SimulateOffline(TimeSpan elapsed)
    {
        var report = new OfflineReport
        {
            Elapsed = elapsed,
            Capped = elapsed > MaxOfflineTime,
            MoneyBefore = Money
        };
        if (report.Capped) elapsed = MaxOfflineTime;

        var housesWaiting = _buildings.Where(b => b.Type == BuildingType.House && b.NextUpgradeTime > Time).ToList();

        _offline = report;
        try
        {
            const double step = 0.25; // small steps keep queued jobs finishing back to back
            var remaining = elapsed.TotalSeconds;
            while (remaining > 0)
            {
                var dt = Math.Min(step, remaining);
                Tick(dt);
                remaining -= dt;
            }
        }
        finally
        {
            _offline = null;
        }

        report.CooldownsFinished = housesWaiting.Count(h => _buildings.Contains(h) && h.NextUpgradeTime <= Time);
        report.FullFactories = _buildings.Count(b => b.Factory is { HasFreeSpace: false, IsProducing: false });
        report.MoneyAfter = Money;
        Recompute(); // single UI refresh at the end
        return report;
    }

    // ------------------------------------------------------------- save / load

    public SaveData ToSaveData() => new()
    {
        SavedAtUtc = DateTime.UtcNow,
        CityName = Name,
        Population = Population,
        DateText = DateText,
        Money = Money,
        Time = Time,
        LastIncome = LastIncome,
        LastExpenses = LastExpenses,
        Loan = Loan,
        Invested = Invested,
        TotalInterestPaid = TotalInterestPaid,
        TotalInterestEarned = TotalInterestEarned,
        Inventory = Inventory.Where(i => i.Value > 0).ToDictionary(i => i.Key, i => i.Value),
        Xp = Xp,
        SewageGraceUntil = SewageGraceUntil,
        AutoBuildEnabled = AutoBuildEnabled,
        AutoBuildTargets = AutoBuildTargets.Count == 0 ? null : new Dictionary<string, int>(AutoBuildTargets),
        FinanceToday = Finance.Today,
        FinanceHistory = Finance.History,
        FinanceAllTime = Finance.AllTime,
        Buildings = _buildings.Select(b => new SavedBuilding
        {
            Type = b.Type,
            X = b.X,
            Y = b.Y,
            Level = b.Level,
            NextUpgradeTime = b.NextUpgradeTime,
            RequestReadyTime = b.RequestReadyTime,
            SickUntil = b.SickUntil,
            UpgradeRequest = b.UpgradeRequest.Count == 0 ? null
                : b.UpgradeRequest.ToDictionary(r => r.Item.Code, r => r.Quantity),
            ClearTime = b.ClearTime,
            IsHighway = b.IsHighway,
            QueueSize = b.Factory?.QueueSize ?? 0,
            Queue = b.Factory?.Queue.Select(sl => new SavedSlot { Item = sl.Item.Code, Remaining = sl.Remaining }).ToList()
        }).ToList(),
        Intersections = _intersections
            .Where(i => i.Value.Control != IntersectionControl.None)
            .Select(i => new SavedIntersection
            {
                X = i.Key.X,
                Y = i.Key.Y,
                Control = i.Value.Control,
                StopAxis = i.Value.StopAxis,
                GreenNS = i.Value.GreenNS,
                GreenEW = i.Value.GreenEW,
                Yellow = i.Value.Yellow
            }).ToList()
    };

    public void Restore(SaveData data)
    {
        ClearAll();
        Name = string.IsNullOrWhiteSpace(data.CityName) ? "My City" : data.CityName;
        Money = data.Money;
        Time = Math.Max(0, data.Time);
        LastIncome = data.LastIncome;
        LastExpenses = data.LastExpenses;
        Loan = Math.Max(0, data.Loan);
        Invested = Math.Max(0, data.Invested);
        TotalInterestPaid = data.TotalInterestPaid;
        TotalInterestEarned = data.TotalInterestEarned;
        foreach (var (code, count) in data.Inventory)
            if (ItemResolver.Find(code) != null) Inventory[code] = count;
        Xp = Math.Max(0, data.Xp);
        foreach (var (code, qty) in data.AutoBuildTargets ?? new Dictionary<string, int>())
            if (qty > 0 && AutoBuildItems.Any(i => i.Code == code)) AutoBuildTargets[code] = qty;
        AutoBuildEnabled = data.AutoBuildEnabled;
        // Saves from before sewage existed get the same grace as a new city, starting now.
        SewageGraceUntil = data.SewageGraceUntil ?? Time + SewageGraceDays;
        if (data.SewageGraceUntil == null)
            RaiseMessage($"🚽 New: sewage plants. From day {Math.Ceiling(SewageGraceUntil) + 1:0} buildings need sewage treatment to work — build some before then!");
        Finance.Load(data.FinanceToday, data.FinanceHistory, data.FinanceAllTime, Day);

        foreach (var sb in data.Buildings)
        {
            var def = Defs.Get(sb.Type);
            if (sb.X < 0 || sb.Y < 0 || sb.X + def.Width > Width || sb.Y + def.Height > Height) continue;
            var free = true;
            for (var i = sb.X; i < sb.X + def.Width; i++)
            for (var j = sb.Y; j < sb.Y + def.Height; j++)
                free &= _grid[i, j] == null;
            if (!free) continue;

            var b = AddBuilding(sb.Type, sb.X, sb.Y, sb.IsHighway);
            b.Level = Math.Clamp(sb.Level, b.Type == BuildingType.House ? 0 : 1, b.MaxLevel);
            b.NextUpgradeTime = sb.NextUpgradeTime;
            b.RequestReadyTime = sb.RequestReadyTime;
            b.SickUntil = sb.SickUntil;
            if (b.Type == BuildingType.House)
            {
                foreach (var (code, qty) in sb.UpgradeRequest ?? new Dictionary<string, int>())
                    if (ItemResolver.Find(code) is { } item) b.UpgradeRequest.Add((item, Math.Max(1, qty)));
            }
            b.ClearTime = sb.ClearTime;
            b.Factory?.Load(sb.QueueSize, (sb.Queue ?? new List<SavedSlot>())
                .Select(q => (Item: ItemResolver.Find(q.Item ?? ""), q.Remaining))
                .Where(q => q.Item != null)
                .Select(q => (q.Item!, q.Remaining)));
        }

        foreach (var i in data.Intersections)
        {
            if (!IsIntersection(i.X, i.Y)) continue;
            var s = GetOrCreateIntersection(i.X, i.Y);
            s.Control = i.Control;
            s.StopAxis = i.StopAxis;
            s.GreenNS = Math.Clamp(i.GreenNS, 1, 120);
            s.GreenEW = Math.Clamp(i.GreenEW, 1, 120);
            s.Yellow = Math.Clamp(i.Yellow, 0.5, 10);
        }

        foreach (var house in _buildings.Where(h => h.Type == BuildingType.House && CooldownLeft(h) > 0))
            house.UpgradeRequest.Clear();
        FillMissingRequests();

        Recompute();
    }

    // ----------------------------------------------------------------- reports

    public string Describe(Building b)
    {
        var sb = new StringBuilder();
        sb.AppendLine(b.DisplayName);
        sb.AppendLine($"Position: ({b.X}, {b.Y})");
        sb.AppendLine();

        if (b.Type == BuildingType.Road)
        {
            if (IsIntersection(b.X, b.Y))
                sb.AppendLine($"Intersection: {RoadNeighbours(b.X, b.Y)} roads meet here.");
            else
                sb.AppendLine("Tip: where 3 or 4 roads meet, select the tile to set stop signs or traffic lights.");
            sb.AppendLine(b.IsHighway ? "Connection to the outside world." :
                b.Connected ? "Connected to the highway." : "⚠ NOT connected to the highway!");
            if (PoliceDistance[b.X, b.Y] != Unreached) sb.AppendLine($"Police: {PoliceDistance[b.X, b.Y]} tiles from station");
            if (FireDistance[b.X, b.Y] != Unreached) sb.AppendLine($"Fire: {FireDistance[b.X, b.Y]} tiles from station");
            if (HealthDistance[b.X, b.Y] != Unreached) sb.AppendLine($"Health: {HealthDistance[b.X, b.Y]} tiles from hospital");
            if (EducationDistance[b.X, b.Y] != Unreached) sb.AppendLine($"School: {EducationDistance[b.X, b.Y]} tiles from school");
            if (PlazaDistance[b.X, b.Y] != Unreached) sb.AppendLine($"Plaza: {PlazaDistance[b.X, b.Y]} tiles from plaza");
            sb.AppendLine($"Upkeep: ${b.Upkeep}/day");
            return sb.ToString();
        }

        if (b.Type == BuildingType.Ruin)
        {
            sb.AppendLine("A fire destroyed the shack that stood here.");
            sb.AppendLine($"Cleared automatically in {FormatDuration(ClearTime(b))}.");
            sb.AppendLine($"Clear it into an empty lot now for ${RebuildCost} (half price),");
            sb.AppendLine("or bulldoze the ruins for free.");
            return sb.ToString();
        }

        sb.AppendLine(b.Connected ? "Road: connected ✔" : "Road: ⚠ not connected to the highway");
        if (b.PowerUse > 0) sb.AppendLine($"Electricity: {b.PowerUse} MW {(b.Powered ? "✔" : "⚠ NO POWER")}");
        if (b.WaterUse > 0) sb.AppendLine($"Water: {b.WaterUse} kL {(b.Watered ? "✔" : "⚠ NO WATER")}");
        if (b.SewageUse > 0)
            sb.AppendLine($"Sewage: {b.SewageUse} kL {(!b.Watered ? "" : !b.Sewered ? "⚠ NOT TREATED" : SewageGraceActive ? "✔ (grace period)" : "✔")}");
        if (b.PowerOutput > 0) sb.AppendLine($"Produces: {b.PowerOutput} MW");
        if (b.WaterOutput > 0) sb.AppendLine($"Produces: {b.WaterOutput} kL {(b.Operational ? "" : "(stopped)")}");
        if (b.SewageOutput > 0) sb.AppendLine($"Treats: {b.SewageOutput} kL of sewage {(b.Operational ? "" : "(stopped)")}");
        if (b.Type == BuildingType.Plaza)
        {
            sb.AppendLine(b.Operational
                ? $"Reaches {b.ServiceRange} road tiles · 🌳 {HousesNearPlaza(b).Count} house(s) nearby get +{Happiness.Plaza} happiness"
                : $"Reaches {b.ServiceRange} road tiles (inactive: needs a road to the highway)");
        }
        else if (b.ServiceRange > 0)
        {
            if (!b.Operational)
                sb.AppendLine($"Covers: {b.ServiceRange} road tiles (inactive)\n🛡 Serves nothing right now (needs road, power, water and sewage)");
            else
            {
                sb.AppendLine(b.ServiceFull
                    ? $"Covers: {Math.Max(0, b.EffectiveRange)} of {b.ServiceRange} road tiles (⚠ full)"
                    : $"Covers: {b.ServiceRange} road tiles");
                sb.AppendLine($"🛡 Serves {HousesCoveredBy(b).Count} house(s): {b.ServiceLoad:N0} / {b.ServiceCapacity:N0} residents");
                if (b.ServiceFull)
                    sb.AppendLine("  Houses further away are left out: build another station or upgrade this one.");
            }
        }
        if (b.UtilityOutput > 0)
        {
            var unit = b.PowerOutput > 0 ? "MW" : "kL";
            var rate = b.PowerOutput > 0 ? UtilityCosts.PerMwUsed
                : b.WaterOutput > 0 ? UtilityCosts.PerKlUsed : UtilityCosts.PerSewageKlUsed;
            sb.AppendLine($"In use: {b.OutputUsed:0.#} of {b.UtilityOutput} {unit}");
            sb.AppendLine($"Cost: ${b.Upkeep} base + ${rate:0.##}/{unit} used = ${b.DailyCost}/day");
        }
        else if (b.Upkeep > 0) sb.AppendLine($"Upkeep: ${b.Upkeep}/day");

        if (FacilityLevels.IsUpgradable(b.Type))
        {
            sb.AppendLine();
            if (b.Level >= FacilityLevels.MaxLevel)
                sb.AppendLine("⭐ Maximum level reached.");
            else
            {
                var n = b.Level + 1;
                var next = new Building(0, b.Def, b.X, b.Y) { Level = n };
                sb.AppendLine($"Next: {FacilityLevels.Names[n]} (Lv {n}) for ${FacilityLevels.UpgradeCost(b.Def, n):N0}");
                if (next.PowerOutput > 0) sb.AppendLine($"  Output: {b.PowerOutput} → {next.PowerOutput} MW");
                if (next.WaterOutput > 0) sb.AppendLine($"  Output: {b.WaterOutput} → {next.WaterOutput} kL");
                if (next.SewageOutput > 0) sb.AppendLine($"  Treatment: {b.SewageOutput} → {next.SewageOutput} kL");
                if (next.ServiceRange > 0) sb.AppendLine($"  Coverage: {b.ServiceRange} → {next.ServiceRange} road tiles");
                if (next.ServiceCapacity > 0) sb.AppendLine($"  Capacity: {b.ServiceCapacity:N0} → {next.ServiceCapacity:N0} residents");
                if (next.PowerUse > 0) sb.AppendLine($"  Electricity: {b.PowerUse} → {next.PowerUse} MW");
                sb.AppendLine(b.UtilityOutput > 0
                    ? $"  Base upkeep: ${b.Upkeep} → ${next.Upkeep}/day (+ usage)"
                    : $"  Upkeep: ${b.Upkeep} → ${next.Upkeep}/day");
            }
        }

        if (b.Factory is { } factory)
        {
            var allowed = factory.MaxCount(Level);
            sb.AppendLine($"Built: {CountOf(b.Type)} of {allowed} allowed" +
                          (factory.NextLevelForMore(Level) is { } more ? $" (one more at level {more})" : ""));
            sb.AppendLine(factory.ProducesInParallel
                ? $"Production: parallel — all {factory.QueueSize} slots work at once"
                : $"Production: sequential — one item at a time, {factory.QueueSize} queue slots");
            if (!b.Operational) sb.AppendLine("⚠ Production stopped (needs road, power, water and sewage)");
        }

        if (b.Type == BuildingType.Warehouse)
        {
            sb.AppendLine($"Capacity: {WarehouseLevels.Capacity(b.Level)} items {(b.Operational ? "" : "(inactive)")}");
            if (b.Level < WarehouseLevels.MaxLevel)
            {
                var n = b.Level + 1;
                sb.AppendLine();
                sb.AppendLine($"Next: Lv {n} → {WarehouseLevels.Capacity(n)} items");
                sb.AppendLine($"  Cost: ${WarehouseLevels.UpgradeCost(n):N0}");
                sb.AppendLine("  Items: see the list below");
                sb.AppendLine("  Special items are found when delivering products.");
            }
            else sb.AppendLine("⭐ Maximum level reached.");
        }

        if (b.Type == BuildingType.House)
        {
            if (b.Level > 0)
            {
                var happy = HappinessOf(b);
                sb.AppendLine($"{Happiness.Face(happy)} Happiness: {happy}/100 → taxes ×{Happiness.TaxMultiplier(happy):0.00}");
                sb.AppendLine("  " + string.Join(" · ", new[] { $"base {Happiness.Base}" }
                    .Concat(HappinessFactors(b).Select(f => $"{f.Label} {(f.Points >= 0 ? "+" : "−")}{Math.Abs(f.Points)}"))));
            }
            sb.AppendLine(b.PoliceCovered ? $"Police: ✔ ({b.PoliceDistance} road tiles)"
                : b.PoliceOverloaded ? "Police: ✘ stations nearby are full" : "Police: ✘ not covered");
            sb.AppendLine(b.FireCovered ? $"Fire: ✔ ({b.FireDistance} road tiles)"
                : b.FireOverloaded ? "Fire: ✘ stations nearby are full" : "Fire: ✘ not covered");
            sb.AppendLine(b.HealthCovered ? $"Health: ✔ ({b.HealthDistance} road tiles)"
                : b.HealthOverloaded ? "Health: ✘ hospitals nearby are full" : "Health: ✘ not covered");
            sb.AppendLine(b.EducationCovered ? $"School: ✔ ({b.EducationDistance} road tiles)"
                : b.EducationOverloaded ? "School: ✘ schools nearby are full" : "School: ✘ not covered");
            sb.AppendLine(b.PlazaNearby ? $"Plaza: ✔ ({b.PlazaDistance} road tiles)" : "Plaza: ✘ none nearby");
            sb.AppendLine($"Uses {HouseLevels.ServiceLoad(b.Level)} of a station's / hospital's capacity");
            if (IsSick(b))
                sb.AppendLine($"  🤒 Residents are sick: no taxes, no upgrades · recover in {FormatDuration(SickLeft(b))}");
            else if (!b.HealthCovered && b.Level > 0)
                sb.AppendLine(FireGraceActive
                    ? $"  🦠 No disease until day {FireGraceDays + 1} (new city)"
                    : $"  🦠 {DiseaseChancePerDay:P0} chance of disease per day, and it spreads from sick houses nearby");
            if (!b.FireCovered)
                sb.AppendLine(FireGraceActive
                    ? $"  🔥 No fires until day {FireGraceDays + 1} (new city)"
                    : $"  🔥 {FireChancePerDay:P0} chance of fire per day");
            sb.AppendLine();
            sb.AppendLine($"Residents: {b.Residents} / {HouseLevels.Residents[b.Level]}");
            sb.AppendLine($"Tax income: ${HouseIncome(b):N0}/day");
            if (CooldownLeft(b) > 0 && b.Level < HouseLevels.MaxLevel)
                sb.AppendLine($"⏳ Next upgrade in {FormatDuration(CooldownLeft(b))}");
            if (RequestWaitLeft(b) > 0 && b.Level < HouseLevels.MaxLevel)
                sb.AppendLine($"📝 New request arrives in {FormatDuration(RequestWaitLeft(b))}");

            if (b.Level < HouseLevels.MaxLevel)
            {
                var n = b.Level + 1;
                sb.AppendLine();
                sb.AppendLine($"Next: {HouseLevels.Names[n]} (Lv {n})");
                sb.AppendLine($"  {HouseLevels.Residents[n]} residents");
                sb.AppendLine(HouseLevels.UpgradeCost[n] > 0 ? $"  Cost: ${HouseLevels.UpgradeCost[n]:N0}" : "  Cost: free");
                sb.AppendLine(CooldownLeft(b) > 0 ? "  Items: chosen when residents settle in"
                    : RequestWaitLeft(b) > 0 ? "  Items: revealed when the new request arrives"
                    : b.UpgradeRequest.Count == 0 ? "  Items: none"
                    : "  Items: see the list below");
                if (HouseLevels.CooldownDays[n] > 0)
                    sb.AppendLine($"  Then waits {HouseLevels.CooldownDays[n]} day(s) before the next upgrade");
                if (n >= HouseLevels.HealthRequiredFrom) sb.AppendLine("  Requires hospital coverage");
                if (n >= HouseLevels.PoliceRequiredFrom) sb.AppendLine("  Requires police coverage");
                if (n >= HouseLevels.FireRequiredFrom) sb.AppendLine("  Requires fire coverage");
            }
        }

        return sb.ToString();
    }
}
