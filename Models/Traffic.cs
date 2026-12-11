using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyMetropolis.Models;

public enum IntersectionControl
{
    None,
    FourWayStop,
    TwoWayStop,
    TrafficLight
}

public enum Axis
{
    NorthSouth,
    EastWest
}

/// <summary>Side of an intersection a car comes from (its origin), as flags.</summary>
[Flags]
public enum Side
{
    None = 0,
    North = 1,
    South = 2,
    East = 4,
    West = 8
}

public enum LightColor
{
    Green,
    Yellow,
    Red
}

/// <summary>How traffic is controlled at one intersection (road tile with 3+ road neighbours).</summary>
public sealed class IntersectionSettings
{
    public const double AllRed = 1; // seconds both directions are red between phases

    public IntersectionControl Control { get; set; }

    /// <summary>For a 2-way stop: the road whose traffic has to stop.</summary>
    public Axis StopAxis { get; set; } = Axis.NorthSouth;

    public double GreenNS { get; set; } = 6;
    public double GreenEW { get; set; } = 6;
    public double Yellow { get; set; } = 2;

    /// <summary>Origins whose cars may not turn left here (any control type, also "none").</summary>
    public Side NoLeftFrom { get; set; }

    /// <summary>Side a car comes from, given its heading into the intersection (screen y grows southwards).</summary>
    public static Side OriginOf((int DX, int DY) heading) => heading switch
    {
        (0, 1) => Side.North,
        (0, -1) => Side.South,
        (1, 0) => Side.West,
        (-1, 0) => Side.East,
        _ => Side.None
    };

    /// <summary>Heading after a left turn (right-hand traffic, y down): east → north, north → west…</summary>
    public static (int DX, int DY) LeftOf((int DX, int DY) heading) => (heading.DY, -heading.DX);

    public bool LeftAllowedFrom(Side origin) => (NoLeftFrom & origin) == 0;

    public double Cycle => GreenNS + GreenEW + 2 * (Yellow + AllRed);

    public LightColor LightFor(Axis axis, double clock)
    {
        var t = clock % Cycle;
        var start = axis == Axis.NorthSouth ? 0 : GreenNS + Yellow + AllRed;
        var green = axis == Axis.NorthSouth ? GreenNS : GreenEW;
        var rel = t - start;
        if (rel >= 0 && rel < green) return LightColor.Green;
        if (rel >= green && rel < green + Yellow) return LightColor.Yellow;
        return LightColor.Red;
    }

    /// <summary>Seconds until the light of that axis changes colour.</summary>
    public double SecondsToChange(Axis axis, double clock)
    {
        var t = clock % Cycle;
        var start = axis == Axis.NorthSouth ? 0 : GreenNS + Yellow + AllRed;
        var green = axis == Axis.NorthSouth ? GreenNS : GreenEW;
        var rel = (t - start + Cycle) % Cycle;
        if (rel < green) return green - rel;
        if (rel < green + Yellow) return green + Yellow - rel;
        return Cycle - rel;
    }

    public bool HasStop(Axis approachAxis) =>
        Control == IntersectionControl.FourWayStop ||
        (Control == IntersectionControl.TwoWayStop && approachAxis == StopAxis);
}

/// <summary>
/// A vehicle travelling along a path of road tiles. It is on the segment Path[Seg] → Path[Seg+1];
/// T in [0,1) is the progress between the two tile centres (0.5 = the tile border).
/// </summary>
public sealed class Car
{
    public Car(List<(int X, int Y)> path, int colorIndex, bool isTruck)
    {
        Path = path;
        ColorIndex = colorIndex;
        IsTruck = isTruck;
    }

    public List<(int X, int Y)> Path { get; }
    public int ColorIndex { get; }
    public bool IsTruck { get; }
    public int Seg { get; set; }
    public double T { get; set; }
    public double Speed { get; set; }

    /// <summary>Intersections this car has been allowed into and has not left yet.</summary>
    public List<(int X, int Y)> Boxes { get; } = new();

    public (int X, int Y)? WaitingAt { get; set; }
    public double WaitStart { get; set; }
    public double Stuck { get; set; }

    /// <summary>Called when the car leaves the simulation (it arrived, or gave up when stuck).</summary>
    public Action? OnFinished { get; set; }

    public (int X, int Y) From => Path[Seg];
    public (int X, int Y) To => Path[Seg + 1];
    public (int X, int Y)? After => Seg + 2 < Path.Count ? Path[Seg + 2] : null;
}

/// <summary>Microscopic traffic simulation running on the city's road tiles.</summary>
public sealed class TrafficSim
{
    public const double MaxSpeed = 1.6;      // tiles per second
    public const double LaneOffset = 0.2;    // tiles from the road centre (right-hand traffic)
    private const double Accel = 3;          // tiles/s²
    private const double Gap = 0.42;         // minimum distance between cars, in tiles
    private const double StopT = 0.4;        // stop line, just before the intersection tile border
    private const double StopDuration = 0.7; // full stop at stop signs, seconds
    private const double MaxStuck = 25;      // safety valve against gridlock
    private const double Step = 0.05;        // simulation sub-step
    private const double SpawnInterval = 0.35;
    private const int MaxCars = 160;
    private const double CrossTime = 0.8;    // seconds to get from the stop line to clear of the box

    private readonly City _city;
    private readonly Random _rng = new();
    private readonly List<Car> _cars = new();
    private double _spawnTimer;

    // Rebuilt every sub-step.
    private readonly Dictionary<((int, int), (int, int)), List<Car>> _bySegment = new();
    private readonly Dictionary<(int, int), List<Car>> _byBox = new();

    public TrafficSim(City city)
    {
        _city = city;
    }

    public IReadOnlyList<Car> Cars => _cars;

    /// <summary>Traffic clock in seconds (drives the traffic lights).</summary>
    public double Clock { get; private set; }

    /// <summary>0..1: average speed relative to free flow.</summary>
    public double FlowRatio => _cars.Count == 0 ? 1 : _cars.Average(c => c.Speed) / MaxSpeed;

    public int TargetCars
    {
        get
        {
            var workplaces = _city.Buildings.Count(b => b.Type is not (BuildingType.Road or BuildingType.House or BuildingType.Ruin) && b.Operational);
            var houses = _city.Buildings.Count(b => b.Type == BuildingType.House && b.Operational);
            return houses == 0 ? 0 : Math.Min(MaxCars, 2 + _city.Population / 10 + workplaces);
        }
    }

    public void Clear()
    {
        _cars.Clear();
        _spawnTimer = 0;
    }

    public int WaitingAt((int X, int Y) tile) => _cars.Count(c => c.WaitingAt == tile);

    /// <summary>Removes cars whose route uses a road that no longer exists.</summary>
    public void ValidateRoutes()
    {
        _cars.RemoveAll(c => c.Path.Skip(c.Seg).Any(p => !_city.IsRoad(p.X, p.Y)));
    }

    public void Update(double seconds)
    {
        while (seconds > 1e-9)
        {
            var dt = Math.Min(Step, seconds);
            StepSim(dt);
            seconds -= dt;
        }
    }

    // ----------------------------------------------------------------- spawning

    private (int X, int Y)? RandomRoadNextTo(Building b)
    {
        var roads = City.Perimeter(b).Where(p => _city.IsRoad(p.X, p.Y) && _city.RoadConnected[p.X, p.Y]).ToList();
        return roads.Count == 0 ? null : roads[_rng.Next(roads.Count)];
    }

    private (int X, int Y)? HighwayEnd()
    {
        var h = _city.Buildings.Where(b => b.IsHighway).OrderBy(b => b.X).FirstOrDefault();
        return h == null ? null : (h.X, h.Y);
    }

    private void TrySpawnTrip()
    {
        var houses = _city.Buildings.Where(b => b.Type == BuildingType.House && b.Operational).ToList();
        if (houses.Count == 0) return;
        var places = _city.Buildings.Where(b => b.Type is not (BuildingType.Road or BuildingType.Ruin) && b.Connected).ToList();

        var start = RandomRoadNextTo(houses[_rng.Next(houses.Count)]);
        var roll = _rng.NextDouble();
        var end = roll < 0.25 ? HighwayEnd() : RandomRoadNextTo(places[_rng.Next(places.Count)]);
        if (start == null || end == null) return;
        if (_rng.NextDouble() < 0.5) (start, end) = (end, start); // trips back home

        Spawn(start.Value, end.Value, false);
    }

    /// <summary>Sends a delivery truck between two constructions (e.g. factory → warehouse).</summary>
    public void SpawnTruck(Building from, Building to)
    {
        var start = RandomRoadNextTo(from);
        var end = RandomRoadNextTo(to);
        if (start != null && end != null) Spawn(start.Value, end.Value, true);
    }

    /// <summary>
    /// The daily order truck: from the highway entrance to the warehouse, or back. Returns false when it
    /// can't drive there (no road path); <paramref name="onArrived"/> runs when it gets there.
    /// </summary>
    public bool SpawnHighwayTruck(Building warehouse, bool toWarehouse, Action? onArrived = null)
    {
        var road = RandomRoadNextTo(warehouse);
        var highway = HighwayEnd();
        if (road == null || highway == null) return false;
        var car = toWarehouse ? Spawn(highway.Value, road.Value, true) : Spawn(road.Value, highway.Value, true);
        if (car == null) return false;
        car.OnFinished = onArrived;
        return true;
    }

    private Car? Spawn((int X, int Y) start, (int X, int Y) end, bool truck)
    {
        if (start == end) return null;
        // Trucks carry deliveries: if the turn bans leave no legal route, they ignore them.
        var path = FindPath(start, end) ?? (truck ? FindPath(start, end, obeyTurnBans: false) : null);
        if (path == null || path.Count < 2) return null;

        // Don't spawn on top of another car.
        if (_cars.Any(c => (c.From == path[0] && c.T < Gap) || (c.To == path[0] && c.T > 1 - Gap)))
            return null;

        var car = new Car(path, _rng.Next(1000), truck);
        _cars.Add(car);
        return car;
    }

    /// <summary>
    /// Shortest road route, searched over (tile, previous tile) so it can obey the "no left turn"
    /// settings of intersections. Cars never make U-turns. With <paramref name="obeyTurnBans"/> off
    /// it ignores the bans (used as a fallback for delivery trucks, which must always get through).
    /// </summary>
    private List<(int X, int Y)>? FindPath((int X, int Y) start, (int X, int Y) end, bool obeyTurnBans = true)
    {
        var prev = new Dictionary<((int X, int Y) Tile, (int X, int Y) From), ((int X, int Y) Tile, (int X, int Y) From)>();
        var queue = new Queue<((int X, int Y) Tile, (int X, int Y) From)>();
        var first = (start, start);
        queue.Enqueue(first);
        prev[first] = first;
        ((int X, int Y) Tile, (int X, int Y) From)? found = null;
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            if (cur.Tile == end)
            {
                found = cur;
                break;
            }

            foreach (var n in City.Perimeter(cur.Tile.X, cur.Tile.Y, 1, 1))
            {
                if (n == cur.From || !_city.IsRoad(n.X, n.Y) || !_city.RoadConnected[n.X, n.Y]) continue;
                if (obeyTurnBans && cur.From != cur.Tile && _city.IsTurnBanned(cur.From, cur.Tile, n)) continue;
                var next = (n, cur.Tile);
                if (!prev.TryAdd(next, cur)) continue;
                queue.Enqueue(next);
            }
        }

        if (found is not { } state) return null;
        var path = new List<(int X, int Y)> { state.Tile };
        while (state != first)
        {
            state = prev[state];
            path.Add(state.Tile);
        }

        path.Reverse();
        return path;
    }

    // --------------------------------------------------------------- simulation

    private static (int DX, int DY) Dir((int X, int Y) a, (int X, int Y) b) => (b.X - a.X, b.Y - a.Y);

    public static Axis AxisOf((int DX, int DY) d) => d.DX == 0 ? Axis.NorthSouth : Axis.EastWest;

    /// <summary>
    /// How a car crosses <paramref name="box"/>: its heading in and its heading out (null when its
    /// route ends on the box tile, or it spawned there).
    /// </summary>
    private static ((int DX, int DY) In, (int DX, int DY)? Out)? MovementOf(Car o, (int X, int Y) box)
    {
        if (o.To == box) return (Dir(o.From, box), o.After is { } a ? Dir(box, a) : null);
        if (o.From == box && o.Seg > 0) return (Dir(o.Path[o.Seg - 1], box), Dir(box, o.To));
        return null;
    }

    private static bool IsRightTurn((int DX, int DY) i, (int DX, int DY) o) => o == (-i.DY, i.DX);

    /// <summary>
    /// Whether two movements through the same intersection cross or merge (right-hand traffic).
    /// Same origin: no (car following handles it). Same exit: yes. Right turns hug the corner and
    /// only conflict by merging. Opposite origins: only when one turns left. Perpendicular: yes.
    /// </summary>
    private static bool Conflicts(((int DX, int DY) In, (int DX, int DY)? Out) a,
                                  ((int DX, int DY) In, (int DX, int DY)? Out) b)
    {
        if (a.In == b.In) return false;
        if (a.Out is not { } ao || b.Out is not { } bo) return true; // unknown path: be safe
        if (ao == bo) return true;
        if (IsRightTurn(a.In, ao) || IsRightTurn(b.In, bo)) return false;
        var opposite = a.In == (-b.In.DX, -b.In.DY);
        if (!opposite) return true;
        // Opposite straights pass side by side; any left turn crosses the other's path (two opposite
        // lefts both curve through the tile centre).
        return ao == IntersectionSettings.LeftOf(a.In) || bo == IntersectionSettings.LeftOf(b.In);
    }

    private List<Car> CarsOn((int, int) from, (int, int) to) =>
        _bySegment.TryGetValue((from, to), out var list) ? list : EmptyCars;

    private static readonly List<Car> EmptyCars = new();

    private void StepSim(double dt)
    {
        Clock += dt;

        _spawnTimer += dt;
        while (_spawnTimer >= SpawnInterval)
        {
            _spawnTimer -= SpawnInterval;
            if (_cars.Count < TargetCars) TrySpawnTrip();
        }

        _bySegment.Clear();
        _byBox.Clear();
        foreach (var c in _cars)
        {
            if (!_bySegment.TryGetValue((c.From, c.To), out var list))
                _bySegment[(c.From, c.To)] = list = new List<Car>();
            list.Add(c);
            foreach (var b in c.Boxes) AddToBox(b, c);
        }

        var finished = new List<Car>();
        foreach (var car in _cars)
        {
            car.Speed = Math.Min(MaxSpeed, car.Speed + Accel * dt);
            var advance = car.Speed * dt;
            var limit = double.MaxValue;

            // Car following: same segment, then the next one.
            foreach (var o in CarsOn(car.From, car.To))
                if (o != car && o.T > car.T)
                    limit = Math.Min(limit, o.T - Gap);
            if (car.After is { } after)
                foreach (var o in CarsOn(car.To, after))
                    limit = Math.Min(limit, 1 + o.T - Gap);

            // Intersection rules at the stop line.
            var box = car.To;
            if (_city.IsIntersection(box.X, box.Y) && !car.Boxes.Contains(box))
            {
                if (car.T > StopT + 1e-6)
                {
                    car.Boxes.Add(box); // spawned past the line
                    AddToBox(box, car);
                }
                else
                {
                    var settings = _city.ControlAt(box.X, box.Y);
                    var axis = AxisOf(Dir(car.From, box));
                    var mustStop = settings?.HasStop(axis) ?? false;
                    var atLine = car.T >= StopT - 1e-6;
                    if (atLine && car.WaitingAt != box)
                    {
                        car.WaitingAt = box;
                        car.WaitStart = Clock;
                    }

                    if (car.T + advance > StopT - 1e-9)
                    {
                        if ((!mustStop || atLine) && CanEnter(car, box, settings))
                        {
                            car.Boxes.Add(box);
                            car.WaitingAt = null;
                            AddToBox(box, car);
                        }
                        else limit = Math.Min(limit, StopT);
                    }
                }
            }

            var newT = Math.Max(car.T, Math.Min(car.T + advance, limit));
            var moved = newT - car.T;
            if (moved < advance) car.Speed = moved / dt;
            car.Stuck = moved < 1e-4 ? car.Stuck + dt : 0;
            car.T = newT;

            if (car.T >= 1)
            {
                if (car.Seg + 2 >= car.Path.Count)
                {
                    finished.Add(car);
                    continue;
                }

                car.Seg++;
                car.T -= 1;
            }

            car.Boxes.RemoveAll(b => !(b == car.To || (b == car.From && car.T < 0.5)));
            if (car.Stuck > MaxStuck) finished.Add(car);
        }

        foreach (var c in finished)
        {
            _cars.Remove(c);
            c.OnFinished?.Invoke();
        }
    }

    private void AddToBox((int, int) box, Car car)
    {
        if (!_byBox.TryGetValue(box, out var list)) _byBox[box] = list = new List<Car>();
        if (!list.Contains(car)) list.Add(car);
    }

    private bool CanEnter(Car car, (int X, int Y) box, IntersectionSettings? s)
    {
        var inside = _byBox.TryGetValue(box, out var list) ? list.Where(o => o != car).ToList() : EmptyCars;

        // Don't block the box: only enter when there is room to stop past it on the exit road.
        if (!HasRoomAfter(car, box, inside)) return false;

        var approach = Dir(car.From, box);
        var axis = AxisOf(approach);
        // Cars already inside whose movement crosses or merges with ours.
        var mine = MovementOf(car, box)!.Value;
        var conflict = inside.Any(o => MovementOf(o, box) is not { } m || Conflicts(mine, m));

        switch (s?.Control ?? IntersectionControl.None)
        {
            case IntersectionControl.TrafficLight:
                return s!.LightFor(axis, Clock) == LightColor.Green && !conflict;

            case IntersectionControl.FourWayStop:
            {
                if (Clock - car.WaitStart < StopDuration || inside.Count > 0) return false;
                var first = _cars.Where(o => o.WaitingAt == box).MinBy(o => o.WaitStart);
                return first == car;
            }

            case IntersectionControl.TwoWayStop when axis == s!.StopAxis:
            {
                if (Clock - car.WaitStart < StopDuration || inside.Count > 0) return false;
                // Yield to anyone coming on the main road.
                return !_cars.Any(o => o != car && o.To == box && !o.Boxes.Contains(box) &&
                                       AxisOf(Dir(o.From, box)) != s.StopAxis);
            }

            default:
                return !conflict;
        }
    }

    /// <summary>
    /// True when the car, once through <paramref name="box"/>, can stop completely past it on the
    /// road it joins: the rearmost car ahead on that road (this segment or the next one of the route)
    /// minus one <see cref="Gap"/> per car already in the box heading the same way must leave room
    /// for this car's whole body beyond the tile border (T = 0.5 on the segment box → exit).
    /// </summary>
    private bool HasRoomAfter(Car car, (int X, int Y) box, List<Car> inside)
    {
        if (car.After is not { } exit) return true;

        // Cars ahead, as positions along box → exit (1 = the exit tile's centre), front first.
        var ahead = CarsOn(box, exit).Where(o => o != car).Select(o => (Pos: o.T, o.Speed)).ToList();
        if (car.Seg + 3 < car.Path.Count)
            ahead.AddRange(CarsOn(exit, car.Path[car.Seg + 3]).Select(o => (Pos: 1 + o.T, o.Speed)));
        if (ahead.Count == 0) return true;
        ahead.Sort((a, b) => b.Pos.CompareTo(a.Pos));

        // Where they will be by the time this car has crossed the box: moving cars move on, but no
        // car passes the one in front of it.
        var rear = double.MaxValue;
        foreach (var (pos, speed) in ahead)
            rear = Math.Min(pos + speed * CrossTime, rear - Gap);

        // Cars already allowed into the box and still before it, leaving by the same exit.
        var queued = inside.Count(o => o.To == box && o.After == exit);

        var clearT = 0.5 + (car.IsTruck ? 0.25 : 0.18); // half the body past the tile border
        return rear - Gap * (queued + 1) >= clearT;
    }

    // ---------------------------------------------------------------- geometry

    /// <summary>Position (in tile units) and heading (radians) of a car, with smooth turns.</summary>
    public static (double X, double Y, double Angle) Pose(Car c)
    {
        (int X, int Y)? prev, next;
        (int X, int Y) cur;
        double u;
        if (c.T < 0.5)
        {
            prev = c.Seg > 0 ? c.Path[c.Seg - 1] : null;
            cur = c.From;
            next = c.To;
            u = 0.5 + c.T;
        }
        else
        {
            prev = c.From;
            cur = c.To;
            next = c.After;
            u = c.T - 0.5;
        }

        var dirIn = prev is { } p ? Dir(p, cur) : Dir(cur, next!.Value);
        var dirOut = next is { } n ? Dir(cur, n) : dirIn;
        var cx = cur.X + 0.5;
        var cy = cur.Y + 0.5;
        (double X, double Y) Off((int DX, int DY) d) => (-d.DY * LaneOffset, d.DX * LaneOffset);

        var oi = Off(dirIn);
        var oo = Off(dirOut);
        var pe = (X: cx - dirIn.DX * 0.5 + oi.X, Y: cy - dirIn.DY * 0.5 + oi.Y);
        var px = (X: cx + dirOut.DX * 0.5 + oo.X, Y: cy + dirOut.DY * 0.5 + oo.Y);
        var ctrl = dirIn == dirOut
            ? (X: (pe.X + px.X) / 2, Y: (pe.Y + px.Y) / 2)
            : (X: cx + oi.X + oo.X, Y: cy + oi.Y + oo.Y);

        var a = 1 - u;
        var x = a * a * pe.X + 2 * u * a * ctrl.X + u * u * px.X;
        var y = a * a * pe.Y + 2 * u * a * ctrl.Y + u * u * px.Y;
        var tx = 2 * a * (ctrl.X - pe.X) + 2 * u * (px.X - ctrl.X);
        var ty = 2 * a * (ctrl.Y - pe.Y) + 2 * u * (px.Y - ctrl.Y);
        return (x, y, Math.Atan2(ty, tx));
    }
}
