using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TinyMetropolis.Models;
using TinyMetropolis.Models.Factories;
using TinyMetropolis.ViewModels;

namespace TinyMetropolis.Controls;

/// <summary>Draws the city map and turns mouse input into tile actions.</summary>
public sealed class CityView : Control
{
    private const double T = 28; // tile size in pixels

    private static readonly IBrush Grass = new SolidColorBrush(Color.FromRgb(96, 148, 72));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(28, 0, 0, 0)), 1);
    private static readonly IBrush RoadBrush = new SolidColorBrush(Color.FromRgb(70, 70, 76));
    private static readonly IBrush RoadDisconnected = new SolidColorBrush(Color.FromRgb(120, 60, 60));
    private static readonly IBrush HighwayBrush = new SolidColorBrush(Color.FromRgb(40, 40, 46));
    private static readonly IPen LanePen = new Pen(new SolidColorBrush(Color.FromArgb(170, 240, 220, 120)), 1.5);
    private static readonly IPen OutlinePen = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 1);
    private static readonly IPen SelectPen = new Pen(Brushes.White, 3);
    private static readonly IPen CoveredPen = new Pen(Brushes.LimeGreen, 3);
    private static readonly IPen UncoveredPen = new Pen(Brushes.Red, 3);
    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(120, 40, 40, 40));
    private static readonly IBrush WindowDark = new SolidColorBrush(Color.FromRgb(40, 50, 70));
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    private MainWindowViewModel? _vm;
    private (int X, int Y)? _hover;
    private (int X, int Y)? _lastDragTile;

    // Right-button drag: grab the map and move it.
    private Point? _panStart;
    private Vector _panStartOffset;
    private bool _panning;
    private ScrollViewer? _scroller;

    // Hold the left click on a construction (Select tool) to lift it and drag it to another place.
    private static readonly TimeSpan HoldDelay = TimeSpan.FromMilliseconds(450);
    private const double HoldSlop = 6; // pixels the mouse may wander before the hold is dropped
    private DispatcherTimer? _holdTimer;
    private Point _holdPoint;
    private (int X, int Y) _holdTile;
    private bool _holdDragging;

    // Road preview cache: PlanRoad searches the whole map, so don't repeat it every frame.
    private ((int X, int Y) Start, (int X, int Y) End, int Version)? _roadKey;
    private List<(int X, int Y)>? _roadPath;

    public CityView()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public void Attach(MainWindowViewModel vm)
    {
        if (_vm != null) _vm.RedrawRequested -= InvalidateVisual;
        _vm = vm;
        _vm.RedrawRequested += InvalidateVisual;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(City.Width * T, City.Height * T);

    // ------------------------------------------------------------------- input

    private static (int X, int Y) TileAt(Point p) => ((int)Math.Floor(p.X / T), (int)Math.Floor(p.Y / T));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsRightButtonPressed && Scroller is { } sv)
        {
            // Pan on drag; a plain right-click (no movement) still cancels the tool on release.
            _panStart = e.GetPosition(sv);
            _panStartOffset = sv.Offset;
            _panning = false;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed) return;
        var tile = TileAt(e.GetPosition(this));
        if (!City.InBounds(tile.X, tile.Y)) return;
        var wasMoving = _vm.MovingBuilding != null;
        _vm.HandleTileAction(tile.X, tile.Y, false);
        _lastDragTile = tile;
        if (!wasMoving && _vm.SelectedTool.Kind == ToolKind.Select && _vm.City.At(tile.X, tile.Y) != null)
            StartHold(e.GetPosition(this), tile);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void StartHold(Point point, (int X, int Y) tile)
    {
        _holdPoint = point;
        _holdTile = tile;
        _holdTimer ??= new DispatcherTimer { Interval = HoldDelay };
        _holdTimer.Tick -= OnHoldElapsed;
        _holdTimer.Tick += OnHoldElapsed;
        _holdTimer.Stop();
        _holdTimer.Start();
    }

    private void StopHold() => _holdTimer?.Stop();

    private void OnHoldElapsed(object? sender, EventArgs e)
    {
        StopHold();
        if (_vm == null || !_vm.TryStartHoldMove(_holdTile.X, _holdTile.Y)) return;
        _holdDragging = true;
        Cursor = new Cursor(StandardCursorType.DragMove);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm == null) return;
        if (_panStart is { } panStart && Scroller is { } sv)
        {
            var delta = e.GetPosition(sv) - panStart;
            if (!_panning && Math.Abs(delta.X) + Math.Abs(delta.Y) > 4)
            {
                _panning = true;
                Cursor = new Cursor(StandardCursorType.SizeAll);
            }

            if (_panning) sv.Offset = _panStartOffset - delta;
            return;
        }

        var tile = TileAt(e.GetPosition(this));
        _hover = City.InBounds(tile.X, tile.Y) ? tile : null;
        if (_holdTimer is { IsEnabled: true })
        {
            var d = e.GetPosition(this) - _holdPoint;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > HoldSlop) StopHold(); // moving early = a normal click, not a hold
        }

        var dragTool = _vm.SelectedTool.Kind == ToolKind.Bulldoze;
        if (dragTool && _lastDragTile is { } last && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            // Walk tile by tile (horizontal first, then vertical) so roads stay continuous.
            var (cx, cy) = last;
            while ((cx, cy) != tile)
            {
                if (cx != tile.X) cx += Math.Sign(tile.X - cx);
                else cy += Math.Sign(tile.Y - cy);
                if (City.InBounds(cx, cy)) _vm.HandleTileAction(cx, cy, true);
            }

            _lastDragTile = tile;
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panStart != null && e.InitialPressMouseButton == MouseButton.Right)
        {
            if (!_panning) _vm?.CancelTool();
            _panStart = null;
            _panning = false;
            Cursor = null;
        }

        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            StopHold();
            if (_holdDragging)
            {
                _holdDragging = false;
                Cursor = null;
                var tile = TileAt(e.GetPosition(this));
                if (City.InBounds(tile.X, tile.Y)) _vm?.PlaceMoving(tile.X, tile.Y, true);
                else _vm?.CancelMove();
            }

            _vm?.EndTileStroke();
        }
        _lastDragTile = null;
        e.Pointer.Capture(null);
    }

    /// <summary>The drag was interrupted (e.g. another window took the mouse): a lifted construction goes back.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        StopHold();
        if (!_holdDragging) return;
        _holdDragging = false;
        Cursor = null;
        _vm?.CancelMove();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    // --------------------------------------------------------------- rendering

    public override void Render(DrawingContext ctx)
    {
        if (_vm == null) return;
        var city = _vm.City;
        var overlay = _vm.EffectiveOverlay;
        var focus = _vm.StationFocus;
        if (focus != null && overlay != OverlayOf(focus.Station.Type))
            focus = null; // another overlay was forced by the active tool

        // Only the part of the (big) map inside the window is drawn.
        var view = VisibleArea();
        ctx.FillRectangle(Grass, view);
        var x0 = Math.Max(0, (int)(view.Left / T));
        var x1 = Math.Min(City.Width, (int)Math.Ceiling(view.Right / T));
        var y0 = Math.Max(0, (int)(view.Top / T));
        var y1 = Math.Min(City.Height, (int)Math.Ceiling(view.Bottom / T));
        for (var x = x0; x <= x1; x++) ctx.DrawLine(GridPen, new Point(x * T, y0 * T), new Point(x * T, y1 * T));
        for (var y = y0; y <= y1; y++) ctx.DrawLine(GridPen, new Point(x0 * T, y * T), new Point(x1 * T, y * T));
        DrawLand(ctx, city, view);

        var margin = view.Inflate(2 * T); // badges and stars stick out of the footprint a little
        foreach (var b in city.Buildings)
        {
            if (!Footprint(b).Intersects(margin)) continue;
            if (b.Type == BuildingType.Road) DrawRoad(ctx, city, b, overlay, focus);
            else DrawBuilding(ctx, city, b, overlay, focus);
        }

        if (_vm.SelectedBuilding is { } sel && city.Buildings.Contains(sel))
            ctx.DrawRectangle(null, SelectPen, Footprint(sel).Deflate(1));

        DrawCars(ctx, city);
        DrawFires(ctx, city);
        DrawUpgradeEffects(ctx, city);
        DrawGhost(ctx, city);
    }

    private ScrollViewer? Scroller
    {
        get
        {
            if (_scroller != null) return _scroller;
            _scroller = this.FindAncestorOfType<ScrollViewer>();
            // Culled drawing: redraw when the map is scrolled so new areas appear.
            if (_scroller != null) _scroller.ScrollChanged += (_, _) => InvalidateVisual();
            return _scroller;
        }
    }

    private Rect VisibleArea()
    {
        var full = new Rect(0, 0, City.Width * T, City.Height * T);
        if (Scroller is not { } sv || sv.Viewport.Width <= 0) return full;
        return new Rect(sv.Offset.X, sv.Offset.Y, sv.Viewport.Width, sv.Viewport.Height).Intersect(full);
    }

    private static Rect Footprint(Building b) => new(b.X * T, b.Y * T, b.Width * T, b.Height * T);

    private static void DrawRoad(DrawingContext ctx, City city, Building b, OverlayMode overlay, StationFocus? focus)
    {
        var r = Footprint(b);
        ctx.FillRectangle(b.IsHighway ? HighwayBrush : b.Connected ? RoadBrush : RoadDisconnected, r);

        // Selected station: bright where it reaches (distance from it), faint where only others reach.
        if (focus != null && Service(city, overlay) is { } fs)
        {
            if (focus.Coverage.TryGetValue((b.X, b.Y), out var d))
            {
                var range = Math.Max(1, focus.Station.ServiceRange);
                var alpha = (byte)(120 + 120 * (1 - d / (double)(range + 1)));
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(alpha, fs.Tint.R, fs.Tint.G, fs.Tint.B)), r);
                if (r.Width > 20) DrawText(ctx, d.ToString(), r.Center, 9, Brushes.White);
            }
            else if (fs.Dist[b.X, b.Y] != City.Unreached)
            {
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(55, fs.Tint.R, fs.Tint.G, fs.Tint.B)), r);
            }
        }
        // Overlay: tint by road distance from the nearest station.
        else if (Service(city, overlay) is { } s)
        {
            var range = city.MaxServiceRange(s.Station);
            var d = s.Dist[b.X, b.Y];
            if (d != City.Unreached)
            {
                // Stronger tint where more coverage is left.
                var alpha = (byte)(90 + 140 * ((s.Reach[b.X, b.Y] + 1) / (double)(range + 1)));
                var c = Color.FromArgb(alpha, s.Tint.R, s.Tint.G, s.Tint.B);
                ctx.FillRectangle(new SolidColorBrush(c), r);
                if (r.Width > 20) DrawText(ctx, d.ToString(), r.Center, 9, Brushes.White);
            }
        }

        // Lane markings toward neighbouring roads.
        var center = r.Center;
        void Lane(int dx, int dy)
        {
            if (city.IsRoad(b.X + dx, b.Y + dy))
                ctx.DrawLine(LanePen, center, new Point(center.X + dx * T / 2, center.Y + dy * T / 2));
        }

        Lane(1, 0);
        Lane(-1, 0);
        Lane(0, 1);
        Lane(0, -1);

        if (city.ControlAt(b.X, b.Y) is { } control)
            DrawIntersectionControl(ctx, city, b, control);
        if (city.TurnBansAt(b.X, b.Y) is { } bans)
            DrawNoLeftSigns(ctx, city, b, bans);
    }

    private static readonly IPen NoLeftRing = new Pen(new SolidColorBrush(Color.FromRgb(210, 30, 30)), 1.2);
    private static readonly IPen NoLeftArrow = new Pen(Brushes.Black, 1);

    /// <summary>A small "no left turn" sign in the near-right corner of each banned approach.</summary>
    private static void DrawNoLeftSigns(DrawingContext ctx, City city, Building b, IntersectionSettings s)
    {
        var center = Footprint(b).Center;
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            if (!city.IsRoad(b.X + dx, b.Y + dy)) continue;
            var heading = (-dx, -dy);
            if (s.LeftAllowedFrom(IntersectionSettings.OriginOf(heading))) continue;
            var h = new Vector(-dx, -dy);
            var right = new Vector(dy, -dx);
            var p = new Point(center.X + dx * T / 2, center.Y + dy * T / 2) + right * (T * 0.4) + h * (T * 0.3);

            ctx.DrawEllipse(Brushes.White, NoLeftRing, p, 3.6, 3.6);
            // Arrow: up the approach, then to the driver's left.
            var left = -right;
            var bottom = p - h * 2.2;
            var bend = p + h * 0.8;
            var tip = bend + left * 2;
            ctx.DrawLine(NoLeftArrow, bottom, bend);
            ctx.DrawLine(NoLeftArrow, bend, tip);
            ctx.DrawLine(NoLeftArrow, tip, tip - left * 1 + h * 1);
            ctx.DrawLine(NoLeftArrow, tip, tip - left * 1 - h * 1);
            ctx.DrawLine(NoLeftRing, p + new Vector(-2.5, -2.5), p + new Vector(2.5, 2.5));
        }
    }

    private static readonly IBrush StopRed = new SolidColorBrush(Color.FromRgb(210, 30, 30));
    private static readonly IPen StopLinePen = new Pen(Brushes.White, 1.5);
    private static readonly IBrush LightOff = new SolidColorBrush(Color.FromRgb(25, 25, 25));

    /// <summary>Draws stop signs / traffic lights at each approach of an intersection.</summary>
    private static void DrawIntersectionControl(DrawingContext ctx, City city, Building b, IntersectionSettings s)
    {
        var center = Footprint(b).Center;
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            if (!city.IsRoad(b.X + dx, b.Y + dy)) continue;
            // Cars come from the neighbour (dx,dy) heading (-dx,-dy); their lane is on their right.
            var hx = -dx;
            var hy = -dy;
            var right = new Vector(-hy, hx);
            var edge = new Point(center.X + dx * T / 2, center.Y + dy * T / 2);
            var axis = TrafficSim.AxisOf((hx, hy));
            var post = edge + right * (T * 0.42);

            if (s.Control == IntersectionControl.TrafficLight)
            {
                var color = s.LightFor(axis, city.Traffic.Clock) switch
                {
                    LightColor.Green => Brushes.LimeGreen,
                    LightColor.Yellow => Brushes.Gold,
                    _ => Brushes.Red
                };
                ctx.DrawEllipse(LightOff, null, post, 4.2, 4.2);
                ctx.DrawEllipse(color, null, post, 3, 3);
                ctx.DrawLine(StopLinePen, edge, edge + right * (T * 0.36));
            }
            else if (s.HasStop(axis))
            {
                ctx.DrawLine(StopLinePen, edge, edge + right * (T * 0.36));
                var octagon = new StreamGeometry();
                using (var g = octagon.Open())
                {
                    for (var i = 0; i < 8; i++)
                    {
                        var a = Math.PI / 8 + i * Math.PI / 4;
                        var p = new Point(post.X + Math.Cos(a) * 3.8, post.Y + Math.Sin(a) * 3.8);
                        if (i == 0) g.BeginFigure(p, true);
                        else g.LineTo(p);
                    }

                    g.EndFigure(true);
                }

                ctx.DrawGeometry(StopRed, new Pen(Brushes.White, 0.8), octagon);
            }
        }
    }

    // -------------------------------------------------------------------- cars

    private static readonly IBrush[] CarColors =
    {
        new SolidColorBrush(Color.FromRgb(220, 60, 60)),
        new SolidColorBrush(Color.FromRgb(60, 120, 220)),
        new SolidColorBrush(Color.FromRgb(240, 240, 240)),
        new SolidColorBrush(Color.FromRgb(240, 200, 50)),
        new SolidColorBrush(Color.FromRgb(50, 50, 55)),
        new SolidColorBrush(Color.FromRgb(70, 170, 90)),
        new SolidColorBrush(Color.FromRgb(160, 160, 170)),
        new SolidColorBrush(Color.FromRgb(240, 130, 40)),
    };

    private static readonly IBrush TruckBody = new SolidColorBrush(Color.FromRgb(200, 160, 90));
    private static readonly IBrush TruckCab = new SolidColorBrush(Color.FromRgb(60, 90, 160));
    private static readonly IBrush CarGlass = new SolidColorBrush(Color.FromArgb(200, 30, 40, 60));
    private static readonly IBrush BrakeLight = new SolidColorBrush(Color.FromRgb(255, 40, 40));
    private static readonly IPen CarOutline = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 0.6);

    private static void DrawCars(DrawingContext ctx, City city)
    {
        foreach (var car in city.Traffic.Cars)
        {
            var (x, y, angle) = TrafficSim.Pose(car);
            var m = Matrix.CreateRotation(angle) * Matrix.CreateTranslation(x * T, y * T);
            using (ctx.PushTransform(m))
            {
                var len = car.IsTruck ? T * 0.46 : T * 0.32;
                var wid = car.IsTruck ? T * 0.22 : T * 0.18;
                var body = new Rect(-len / 2, -wid / 2, len, wid);
                if (car.IsTruck)
                {
                    ctx.DrawRectangle(TruckBody, CarOutline, new Rect(body.X, body.Y, len * 0.68, wid), 1, 1);
                    ctx.DrawRectangle(TruckCab, CarOutline, new Rect(body.X + len * 0.72, body.Y, len * 0.28, wid), 1, 1);
                }
                else
                {
                    ctx.DrawRectangle(CarColors[car.ColorIndex % CarColors.Length], CarOutline, body, 1.5, 1.5);
                    ctx.FillRectangle(CarGlass, new Rect(len * 0.08, -wid / 2 + 1, len * 0.16, wid - 2));
                }

                if (car.Speed < 0.15)
                {
                    ctx.FillRectangle(BrakeLight, new Rect(-len / 2 - 0.5, -wid / 2 + 0.5, 1.5, 1.5));
                    ctx.FillRectangle(BrakeLight, new Rect(-len / 2 - 0.5, wid / 2 - 2, 1.5, 1.5));
                }
            }
        }
    }

    /// <summary>The coverage overlay that belongs to a station type.</summary>
    private static OverlayMode OverlayOf(BuildingType station)
        => Services.ForStation(station)?.Overlay ?? OverlayMode.None;

    /// <summary>Coverage grids, station type and tint of a service overlay (null for other overlays).</summary>
    private static (int[,] Dist, int[,] Reach, BuildingType Station, Color Tint)? Service(City city, OverlayMode overlay) =>
        Services.ForOverlay(overlay) is { } s
            ? (city.ServiceDistance(s.Kind), city.ServiceReach(s.Kind), s.Station, Color.FromUInt32(0xFF000000 | s.Tint))
            : null;

    private static void DrawHospital(DrawingContext ctx, Rect r)
    {
        ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(235, 240, 240)), OutlinePen, r);
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(40, 170, 150)), new Rect(r.X, r.Y + 6, r.Width, 4));
        // Red cross
        var c = r.Center;
        var red = new SolidColorBrush(Color.FromRgb(220, 40, 40));
        ctx.FillRectangle(red, new Rect(c.X - 3, c.Y - 10, 6, 18));
        ctx.FillRectangle(red, new Rect(c.X - 9, c.Y - 4, 18, 6));
        ctx.FillRectangle(WindowDark, new Rect(c.X - 7, r.Bottom - 8, 14, 8));
    }
    private static readonly IPen OtherStationPen = new Pen(Brushes.Gold, 3);

    private static void DrawBuilding(DrawingContext ctx, City city, Building b, OverlayMode overlay, StationFocus? focus)
    {
        var r = Footprint(b).Deflate(3);
        switch (b.Type)
        {
            case BuildingType.House: DrawHouse(ctx, b, r); break;
            case var _ when b.Factory is { } f: DrawFactory(ctx, r, b.Type, f.Label); break;
            case BuildingType.Warehouse: DrawWarehouse(ctx, r); break;
            case BuildingType.Ruin: DrawRuin(ctx, r); break;
            case BuildingType.PowerPlant: DrawPowerPlant(ctx, r); break;
            case BuildingType.WaterPump: DrawWaterPump(ctx, r); break;
            case BuildingType.PoliceStation:
                DrawService(ctx, r, Color.FromRgb(50, 80, 200), "POLICE");
                break;
            case BuildingType.FireStation:
                DrawService(ctx, r, Color.FromRgb(200, 45, 35), "FIRE");
                break;
            case BuildingType.Hospital: DrawHospital(ctx, r); break;
            case BuildingType.School:
                DrawService(ctx, r, Color.FromRgb(215, 160, 30), "SCHOOL");
                break;
            case BuildingType.SewagePlant: DrawSewagePlant(ctx, r); break;
            case BuildingType.Plaza: DrawPlaza(ctx, r); break;
        }

        if (!b.Operational)
            ctx.FillRectangle(Shade, r);

        // Sick residents: sickly green tint (the 🤒 badge is drawn with the problem badges).
        if (b.Type == BuildingType.House && city.IsSick(b))
            ctx.FillRectangle(SickTint, r);

        // Upgraded facilities show one gold star per upgrade.
        if (FacilityLevels.IsUpgradable(b.Type) && b.Level > 1)
        {
            var stars = new string('★', b.Level - 1);
            var pos = b.Width == 1
                ? new Point(r.Center.X, r.Top - 4)
                : new Point(r.Left + 4 + stars.Length * 4, r.Top + 6);
            DrawText(ctx, stars, pos, b.Width == 1 ? 8 : 10, Brushes.Gold, StarBackground);
        }

        // Queue slots: one 4x4 px square each, in rows from the bottom-left corner
        // (grey = free, blue = waiting its turn, gold = producing, green = ready).
        if (b.Factory is { } factory)
        {
            const double size = 4, gap = 1;
            var perRow = Math.Max(1, (int)((r.Width - 4) / (size + gap)));
            for (var i = 0; i < factory.QueueSize; i++)
            {
                var slot = i < factory.Queue.Count ? factory.Queue[i] : null;
                var brush = (slot == null ? SlotState.Free : factory.StateOf(slot)) switch
                {
                    SlotState.Ready => SlotReady,
                    SlotState.Producing => b.Operational ? SlotProducing : SlotStopped,
                    SlotState.Waiting => SlotWaiting,
                    _ => SlotFree
                };
                var x = r.X + 2 + i % perRow * (size + gap);
                var y = r.Bottom - 2 - size - i / perRow * (size + gap);
                ctx.DrawRectangle(brush, SlotPen, new Rect(x, y, size, size));
            }
        }

        // Upgrade cooldown: just an hourglass until the house can evolve again.
        if (b.Type == BuildingType.House && city.CooldownLeft(b) > 0 && b.Level < HouseLevels.MaxLevel)
            DrawText(ctx, "⏳", new Point(r.Right - 8, r.Bottom - 8), 10, Brushes.White);

        // Evolution arrow: green = upgrade now, amber = items ready but something else blocks it,
        // grey = the list of items is ready but the warehouse doesn't have them all yet.
        if (city.HasUpgradeItems(b))
            DrawUpgradeBadge(ctx, new Point(r.Left + 8, r.Top + 8), city.CheckUpgrade(b) == null ? UpgradeReady : UpgradeBlocked);
        else if (city.WaitingForUpgradeItems(b))
            DrawUpgradeBadge(ctx, new Point(r.Left + 8, r.Top + 8), UpgradeWaiting);

        // Warehouse fill: green, amber from 75%, red from 95% (full = deliveries stop).
        if (b.Type == BuildingType.Warehouse && b.Operational && city.WarehouseCapacity > 0)
        {
            var fill = Math.Clamp(city.StoredItems / (double)city.WarehouseCapacity, 0, 1);
            var bar = new Rect(r.X + 3, r.Bottom - 7, r.Width - 6, 5);
            ctx.FillRectangle(Brushes.Black, bar.Inflate(1));
            ctx.FillRectangle(fill >= 0.95 ? StockFull : fill >= 0.75 ? StockHigh : StockOk,
                new Rect(bar.X, bar.Y, bar.Width * fill, bar.Height));
        }

        // The daily order truck waiting at the warehouse (above the fill bar).
        if (b.Type == BuildingType.Warehouse && city.OrderTruckParked)
        {
            var c = new Point(r.Right - 8, r.Bottom - 18);
            ctx.DrawEllipse(Brushes.Gold, OutlinePen, c, 9, 9);
            DrawText(ctx, "🚚", c, 11, Brushes.Black);
        }

        // Badge with the number of ready products (orange when every slot is waiting to be sent).
        if (b.Factory is { ReadyCount: > 0 } f2)
        {
            var c = new Point(r.Left + 7, r.Top + 7);
            ctx.DrawEllipse(!f2.HasFreeSpace && !f2.IsProducing ? Brushes.OrangeRed : Brushes.LimeGreen, OutlinePen, c, 8, 8);
            DrawText(ctx, f2.ReadyCount.ToString(), c, 10, Brushes.Black);
        }

        // Overlays
        if (overlay == OverlayMode.Utilities && (b.PowerUse > 0 || b.WaterUse > 0 || b.SewageUse > 0))
            ctx.DrawRectangle(null, b.Operational ? CoveredPen : UncoveredPen, r);
        // Happiness overlay: red (unhappy) → green (happy) frame and the score.
        if (b.Type == BuildingType.House && overlay == OverlayMode.Happiness && b.Level > 0)
        {
            var h = city.HappinessOf(b);
            var c = h >= 50
                ? Color.FromRgb((byte)(240 - (h - 50) * 3.6), 210, 60)
                : Color.FromRgb(240, (byte)(60 + h * 3), 60);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)), new Pen(new SolidColorBrush(c), 3), r);
            DrawText(ctx, h.ToString(), r.Center, 11, Brushes.White, StarBackground);
        }

        if (b.Type == BuildingType.House && Services.ForOverlay(overlay) is { } service)
        {
            var covered = b.IsCovered(service.Kind);
            // With a station selected: green = protected by it, gold = only by other stations, red = not protected.
            var pen = focus == null ? (covered ? CoveredPen : UncoveredPen)
                : focus.Houses.Contains(b) ? CoveredPen
                : covered ? OtherStationPen : UncoveredPen;
            ctx.DrawRectangle(null, pen, r);
        }

        // Problem badges (top-right corner).
        var bx = r.Right - 6;
        var by = r.Top + 6;
        void Badge(string text, IBrush brush)
        {
            ctx.DrawEllipse(brush, OutlinePen, new Point(bx, by), 7, 7);
            DrawText(ctx, text, new Point(bx, by), 9, Brushes.Black);
            bx -= 15;
        }

        if (b.Type == BuildingType.Ruin)
        {
            // Ruins need nothing.
        }
        else if (!b.Connected) Badge("R", Brushes.OrangeRed);
        else
        {
            if (b.PowerUse > 0 && !b.Powered) Badge("⚡", Brushes.Gold);
            if (b.WaterUse > 0 && !b.Watered) Badge("W", Brushes.DeepSkyBlue);
            else if (b.SewageUse > 0 && !b.Sewered) Badge("S", Brushes.Tan);
        }

        if (b.Type == BuildingType.House && city.IsSick(b)) Badge("🤒", SickBadge);
    }

    private static readonly IBrush SickTint = new SolidColorBrush(Color.FromArgb(80, 120, 220, 60));
    private static readonly IBrush SickBadge = new SolidColorBrush(Color.FromRgb(150, 230, 90));

    private static readonly IBrush UpgradeReady = new SolidColorBrush(Color.FromRgb(40, 200, 70));
    private static readonly IBrush UpgradeBlocked = new SolidColorBrush(Color.FromRgb(235, 170, 40));
    private static readonly IBrush StockOk = new SolidColorBrush(Color.FromRgb(70, 200, 90));
    private static readonly IBrush StockHigh = new SolidColorBrush(Color.FromRgb(235, 170, 40));
    private static readonly IBrush StockFull = new SolidColorBrush(Color.FromRgb(255, 77, 61));
    private static readonly IBrush UpgradeWaiting = new SolidColorBrush(Color.FromRgb(120, 130, 145));

    private static void DrawUpgradeBadge(DrawingContext ctx, Point c, IBrush fill)
    {
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), null, new Point(c.X + 1, c.Y + 1.5), 8.5, 8.5);
        ctx.DrawEllipse(fill, new Pen(Brushes.White, 1.5), c, 8, 8);

        var arrow = new StreamGeometry();
        using (var g = arrow.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - 5), true);
            g.LineTo(new Point(c.X + 4.5, c.Y));
            g.LineTo(new Point(c.X + 1.8, c.Y));
            g.LineTo(new Point(c.X + 1.8, c.Y + 4.5));
            g.LineTo(new Point(c.X - 1.8, c.Y + 4.5));
            g.LineTo(new Point(c.X - 1.8, c.Y));
            g.LineTo(new Point(c.X - 4.5, c.Y));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(Brushes.White, null, arrow);
    }

    private static void DrawHouse(DrawingContext ctx, Building b, Rect r)
    {
        HouseArt.Draw(ctx, b.Level, r, b.Id);
        DrawText(ctx, b.Level.ToString(), new Point(r.Left + 6, r.Bottom - 6), 9, Brushes.White, Brushes.Black);
    }

    // ----------------------------------------------------------- upgrade effect

    private static readonly TimeSpan FxDuration = TimeSpan.FromSeconds(1.4);
    private readonly Dictionary<Building, int> _knownLevels = new();
    private readonly Dictionary<Building, DateTime> _upgradeFx = new();

    /// <summary>Detects houses whose level went up since the last frame and plays a celebration.</summary>
    private void DrawUpgradeEffects(DrawingContext ctx, City city)
    {
        var now = DateTime.UtcNow;
        foreach (var b in city.Buildings)
        {
            if (!b.IsUpgradable) continue;
            if (_knownLevels.TryGetValue(b, out var known) && b.Level > known)
                _upgradeFx[b] = now;
            _knownLevels[b] = b.Level;
        }

        // Forget demolished houses (and everything from a previous game after loading).
        if (_knownLevels.Count > city.Buildings.Count)
        {
            var alive = city.Buildings.ToHashSet();
            foreach (var gone in _knownLevels.Keys.Where(k => !alive.Contains(k)).ToList())
            {
                _knownLevels.Remove(gone);
                _upgradeFx.Remove(gone);
            }
        }

        foreach (var (b, start) in _upgradeFx.ToList())
        {
            var t = (now - start).TotalSeconds / FxDuration.TotalSeconds;
            if (t >= 1)
            {
                _upgradeFx.Remove(b);
                continue;
            }

            var r = Footprint(b);
            var c = r.Center;
            var alpha = (byte)(255 * (1 - t));

            // Expanding golden ring.
            var ring = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 255, 215, 80)), 3 * (1 - t) + 1);
            ctx.DrawEllipse(null, ring, c, r.Width * (0.3 + t * 0.6), r.Height * (0.3 + t * 0.6));

            // Sparkles flying outward.
            var spark = new SolidColorBrush(Color.FromArgb(alpha, 255, 250, 200));
            for (var i = 0; i < 8; i++)
            {
                var a = i * Math.PI / 4 + t;
                var d = r.Width * (0.2 + t * 0.7);
                ctx.DrawEllipse(spark, null, new Point(c.X + Math.Cos(a) * d, c.Y + Math.Sin(a) * d), 2.2, 2.2);
            }

            // "Level up" label rising above the house.
            var name = b.Type switch
            {
                BuildingType.House => HouseLevels.Names[b.Level],
                BuildingType.Warehouse => $"{b.Def.Name} Lv {b.Level}", // no level names (no maximum level)
                _ => $"{FacilityLevels.Names[b.Level]} {b.Def.Name}"
            };
            DrawText(ctx, $"★ {name}!", new Point(c.X, r.Top - 6 - t * 18), 12,
                new SolidColorBrush(Color.FromArgb(alpha, 255, 230, 120)),
                new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.7), 0, 0, 0)));
        }

        // Keep animating until all effects finish (even when the game is paused).
        if (_upgradeFx.Count > 0)
            TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
    }

    /// <summary>Scrolls the map so that the given tile is in the middle of the window.</summary>
    public void FocusOn(int x, int y) =>
        // Posted: right after a city opens the window may not be laid out yet.
        Dispatcher.UIThread.Post(() =>
        {
            if (Scroller is not { } sv) return;
            sv.Offset = new Vector(
                Math.Clamp((x + 0.5) * T - sv.Viewport.Width / 2, 0, Math.Max(0, sv.Extent.Width - sv.Viewport.Width)),
                Math.Clamp((y + 0.5) * T - sv.Viewport.Height / 2, 0, Math.Max(0, sv.Extent.Height - sv.Viewport.Height)));
        }, DispatcherPriority.Background);

    // ------------------------------------------------------------------- fires

    private static readonly IBrush FlameOuter = new SolidColorBrush(Color.FromRgb(240, 90, 30));
    private static readonly IBrush FlameInner = new SolidColorBrush(Color.FromRgb(255, 220, 80));

    private void DrawFires(DrawingContext ctx, City city)
    {
        var t = Environment.TickCount64 / 1000.0;
        var any = false;
        foreach (var b in city.Buildings)
        {
            var left = b.BurningUntil - city.Time;
            if (left <= 0) continue;
            any = true;
            var fade = Math.Clamp(left / 0.12, 0, 1); // flames die down at the end
            var r = Footprint(b).Deflate(2);

            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb((byte)(90 * fade), 0, 0, 0)), r);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(70 * fade), 255, 120, 30)), null,
                r.Center, r.Width * 0.6, r.Height * 0.5);

            // Smoke rising.
            for (var i = 0; i < 5; i++)
            {
                var p = (t * 0.45 + i * 0.2) % 1;
                var c = new Point(r.Center.X + Math.Sin(p * 6 + i) * 6, r.Top + r.Height * 0.35 - p * r.Height * 1.1);
                var alpha = (byte)((1 - p) * 140 * fade);
                ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 70, 70, 70)), null, c, 4 + p * 9, 4 + p * 9);
            }

            // Flickering flames.
            for (var i = 0; i < 5; i++)
            {
                var x = r.X + r.Width * (0.14 + 0.18 * i);
                var baseY = r.Bottom - r.Height * 0.18 - i % 2 * 5;
                var h = r.Height * (0.38 + 0.16 * Math.Sin(t * 9 + i * 1.7)) * fade;
                var w = r.Width * 0.16;
                var sway = Math.Sin(t * 6 + i) * 3;
                DrawFlame(ctx, FlameOuter, x, baseY, w, h, sway);
                DrawFlame(ctx, FlameInner, x, baseY, w * 0.55, h * 0.55, sway * 0.6);
            }
        }

        if (any) TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
    }

    private static void DrawFlame(DrawingContext ctx, IBrush brush, double x, double baseY, double w, double h, double sway)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(x - w / 2, baseY), true);
            g.QuadraticBezierTo(new Point(x - w * 0.6, baseY - h * 0.55), new Point(x + sway, baseY - h));
            g.QuadraticBezierTo(new Point(x + w * 0.6, baseY - h * 0.55), new Point(x + w / 2, baseY));
            g.QuadraticBezierTo(new Point(x, baseY + w * 0.6), new Point(x - w / 2, baseY));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(brush, null, geo);
    }

    private static void DrawRuin(DrawingContext ctx, Rect r)
    {
        var ash = new SolidColorBrush(Color.FromRgb(70, 58, 48));
        var wall = new SolidColorBrush(Color.FromRgb(95, 88, 82));
        var soot = new SolidColorBrush(Color.FromRgb(35, 30, 28));
        var outline = new Pen(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), 1);

        // Scorched ground.
        ctx.DrawEllipse(ash, null, new Point(r.Center.X, r.Center.Y + 4), r.Width * 0.5, r.Height * 0.42);
        ctx.DrawEllipse(soot, null, new Point(r.Center.X + 3, r.Center.Y + 6), r.Width * 0.3, r.Height * 0.22);

        // Broken walls.
        var w1 = new StreamGeometry();
        using (var g = w1.Open())
        {
            g.BeginFigure(new Point(r.X + 10, r.Bottom - 10), true);
            g.LineTo(new Point(r.X + 10, r.Y + 22));
            g.LineTo(new Point(r.X + 14, r.Y + 17));
            g.LineTo(new Point(r.X + 17, r.Y + 25));
            g.LineTo(new Point(r.X + 21, r.Y + 21));
            g.LineTo(new Point(r.X + 23, r.Bottom - 10));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(wall, outline, w1);
        var w2 = new StreamGeometry();
        using (var g = w2.Open())
        {
            g.BeginFigure(new Point(r.Right - 18, r.Bottom - 9), true);
            g.LineTo(new Point(r.Right - 18, r.Y + 28));
            g.LineTo(new Point(r.Right - 13, r.Y + 31));
            g.LineTo(new Point(r.Right - 9, r.Y + 26));
            g.LineTo(new Point(r.Right - 9, r.Bottom - 9));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(wall, outline, w2);

        // Charred beams and rubble.
        var beam = new Pen(soot, 2.5);
        ctx.DrawLine(beam, new Point(r.X + 16, r.Y + 30), new Point(r.Right - 12, r.Bottom - 14));
        ctx.DrawLine(beam, new Point(r.X + 22, r.Bottom - 8), new Point(r.Right - 16, r.Y + 24));
        var rubble = new SolidColorBrush(Color.FromRgb(130, 120, 110));
        foreach (var (dx, dy) in new[] { (12, 40), (28, 42), (36, 38), (20, 34), (32, 30), (40, 44) })
            ctx.FillRectangle(rubble, new Rect(r.X + dx, r.Y + dy, 3, 2));
    }

    private static void DrawWarehouse(DrawingContext ctx, Rect r)
    {
        var body = new Rect(r.X, r.Y + r.Height * 0.25, r.Width, r.Height * 0.75);
        var roof = new StreamGeometry();
        using (var g = roof.Open())
        {
            g.BeginFigure(new Point(body.Left - 2, body.Top), true);
            g.LineTo(new Point(body.Left + 6, r.Top));
            g.LineTo(new Point(body.Right - 6, r.Top));
            g.LineTo(new Point(body.Right + 2, body.Top));
            g.EndFigure(true);
        }

        ctx.DrawRectangle(new SolidColorBrush(BuildingColors.For(BuildingType.Warehouse)), OutlinePen, body);
        ctx.DrawGeometry(new SolidColorBrush(Color.FromRgb(110, 85, 60)), OutlinePen, roof);
        var door = new Rect(body.Center.X - 12, body.Bottom - 20, 24, 20);
        ctx.FillRectangle(WindowDark, door);
        for (var i = 1; i < 5; i++)
            ctx.DrawLine(OutlinePen, new Point(door.Left, door.Top + i * 4), new Point(door.Right, door.Top + i * 4));
        DrawText(ctx, "STORE", new Point(body.Center.X, body.Top + 8), 9, Brushes.White);
    }

    private static void DrawFactory(DrawingContext ctx, Rect r, BuildingType type, string label)
    {
        var body = new Rect(r.X, r.Y + r.Height * 0.4, r.Width, r.Height * 0.6);
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(110, 110, 120)), new Rect(r.Right - 12, r.Y, 8, r.Height * 0.5));
        var roof = new StreamGeometry();
        using (var g = roof.Open())
        {
            g.BeginFigure(new Point(body.Left, body.Bottom), true);
            g.LineTo(new Point(body.Left, body.Top));
            var teeth = 3;
            var tw = body.Width / teeth;
            for (var i = 0; i < teeth; i++)
            {
                g.LineTo(new Point(body.Left + i * tw + tw, body.Top - 8));
                g.LineTo(new Point(body.Left + i * tw + tw, body.Top));
            }

            g.LineTo(new Point(body.Right, body.Bottom));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(new SolidColorBrush(BuildingColors.For(type)), OutlinePen, roof);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(160, 220, 220, 220)), null, new Point(r.Right - 8, r.Y + 2), 6, 4);
        DrawText(ctx, label, new Point(body.Center.X, body.Center.Y + 4), 10, Brushes.White);
    }

    private static void DrawPowerPlant(DrawingContext ctx, Rect r)
    {
        ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(120, 115, 100)), OutlinePen, r);
        var tower = new SolidColorBrush(Color.FromRgb(210, 205, 195));
        ctx.DrawEllipse(tower, OutlinePen, new Point(r.X + r.Width * 0.3, r.Y + r.Height * 0.35), r.Width * 0.2, r.Height * 0.2);
        ctx.DrawEllipse(tower, OutlinePen, new Point(r.X + r.Width * 0.7, r.Y + r.Height * 0.35), r.Width * 0.2, r.Height * 0.2);
        ctx.FillRectangle(Brushes.Gold, new Rect(r.X, r.Bottom - 16, r.Width, 16));
        DrawText(ctx, "⚡ POWER", new Point(r.Center.X, r.Bottom - 8), 9, Brushes.Black);
    }

    private static void DrawPlaza(DrawingContext ctx, Rect r)
    {
        ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(90, 170, 80)), OutlinePen, r);
        // Paths crossing to a fountain in the middle, trees in the corners.
        var path = new SolidColorBrush(Color.FromRgb(215, 200, 160));
        ctx.FillRectangle(path, new Rect(r.Center.X - 3, r.Y, 6, r.Height));
        ctx.FillRectangle(path, new Rect(r.X, r.Center.Y - 3, r.Width, 6));
        ctx.DrawEllipse(path, null, r.Center, 9, 9);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(80, 160, 230)), OutlinePen, r.Center, 6, 6);
        var tree = new SolidColorBrush(Color.FromRgb(40, 120, 50));
        foreach (var (fx, fy) in new[] { (0.22, 0.22), (0.78, 0.22), (0.22, 0.78), (0.78, 0.78) })
            ctx.DrawEllipse(tree, null, new Point(r.X + r.Width * fx, r.Y + r.Height * fy), 5, 5);
    }

    private static void DrawSewagePlant(DrawingContext ctx, Rect r)
    {
        ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(110, 95, 70)), OutlinePen, r);
        // Two round settling tanks.
        var tank = new SolidColorBrush(Color.FromRgb(120, 140, 90));
        var rad = r.Width * 0.2;
        ctx.DrawEllipse(tank, OutlinePen, new Point(r.X + r.Width * 0.3, r.Y + r.Height * 0.35), rad, rad);
        ctx.DrawEllipse(tank, OutlinePen, new Point(r.X + r.Width * 0.7, r.Y + r.Height * 0.35), rad, rad);
        DrawText(ctx, "SEWAGE", new Point(r.Center.X, r.Bottom - 9), 8, Brushes.White);
    }

    private static void DrawWaterPump(DrawingContext ctx, Rect r)
    {
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(50, 140, 225)), OutlinePen, r.Center, r.Width / 2, r.Height / 2);
        DrawText(ctx, "W", r.Center, 12, Brushes.White);
    }

    private static readonly IBrush SlotFree = new SolidColorBrush(Color.FromRgb(70, 74, 80));
    private static readonly IBrush SlotWaiting = new SolidColorBrush(Color.FromRgb(90, 150, 210));
    private static readonly IBrush SlotProducing = new SolidColorBrush(Color.FromRgb(240, 200, 60));
    private static readonly IBrush SlotStopped = Brushes.DarkGray;
    private static readonly IBrush SlotReady = new SolidColorBrush(Color.FromRgb(60, 210, 90));
    private static readonly IPen SlotPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), 0.6);
    private static readonly IBrush StarBackground = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0));

    private static void DrawService(DrawingContext ctx, Rect r, Color color, string label)
    {
        ctx.DrawRectangle(new SolidColorBrush(color), OutlinePen, r);
        ctx.FillRectangle(Brushes.White, new Rect(r.X, r.Y + 6, r.Width, 4));
        ctx.FillRectangle(WindowDark, new Rect(r.Center.X - 9, r.Bottom - 14, 18, 14));
        DrawText(ctx, label, new Point(r.Center.X, r.Y + r.Height * 0.42), 9, Brushes.White);
    }

    private static readonly IBrush NotOwnedShade = new SolidColorBrush(Color.FromArgb(150, 15, 25, 15));
    private static readonly IBrush BuyableShade = new SolidColorBrush(Color.FromArgb(60, 240, 200, 80));
    private static readonly Pen BuyablePen = new(new SolidColorBrush(Color.FromArgb(200, 240, 200, 80)), 1.5, DashStyle.Dash);
    private static readonly Pen LandEdgePen = new(new SolidColorBrush(Color.FromArgb(220, 240, 200, 80)), 2);

    private static Rect PlotRect(int px, int py) =>
        new(px * LandRules.PlotSize * T, py * LandRules.PlotSize * T, LandRules.PlotSize * T, LandRules.PlotSize * T);

    /// <summary>Land the city doesn't own is shaded, with a line along the border; with the Expand tool, plots that can be bought are marked.</summary>
    private void DrawLand(DrawingContext ctx, City city, Rect view)
    {
        var expanding = _vm?.SelectedTool.Kind == ToolKind.Expand;
        var size = LandRules.PlotSize * T;
        var px0 = Math.Max(0, (int)(view.Left / size));
        var px1 = Math.Min(LandRules.PlotsX - 1, (int)(view.Right / size));
        var py0 = Math.Max(0, (int)(view.Top / size));
        var py1 = Math.Min(LandRules.PlotsY - 1, (int)(view.Bottom / size));
        for (var px = px0; px <= px1; px++)
        for (var py = py0; py <= py1; py++)
        {
            var r = PlotRect(px, py);
            if (!city.IsPlotOwned(px, py))
            {
                ctx.FillRectangle(NotOwnedShade, r);
                var nextToCity = city.IsPlotOwned(px - 1, py) || city.IsPlotOwned(px + 1, py) ||
                                 city.IsPlotOwned(px, py - 1) || city.IsPlotOwned(px, py + 1);
                if (expanding && nextToCity)
                {
                    ctx.FillRectangle(BuyableShade, r);
                    ctx.DrawRectangle(null, BuyablePen, r.Deflate(2));
                }

                continue;
            }

            // Border of the city's land.
            if (City.PlotInBounds(px - 1, py) && !city.IsPlotOwned(px - 1, py)) ctx.DrawLine(LandEdgePen, r.TopLeft, r.BottomLeft);
            if (City.PlotInBounds(px + 1, py) && !city.IsPlotOwned(px + 1, py)) ctx.DrawLine(LandEdgePen, r.TopRight, r.BottomRight);
            if (City.PlotInBounds(px, py - 1) && !city.IsPlotOwned(px, py - 1)) ctx.DrawLine(LandEdgePen, r.TopLeft, r.TopRight);
            if (City.PlotInBounds(px, py + 1) && !city.IsPlotOwned(px, py + 1)) ctx.DrawLine(LandEdgePen, r.BottomLeft, r.BottomRight);
        }
    }

    private void DrawGhost(DrawingContext ctx, City city)
    {
        if (_vm == null || _hover is not { } h) return;
        var tool = _vm.SelectedTool;

        if (_vm.PendingExpansion is { } pending)
        {
            // Waiting for the confirmation dialog: keep the chosen plot marked.
            var chosen = PlotRect(pending.PX, pending.PY);
            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(90, 80, 255, 80)), chosen);
            ctx.DrawRectangle(null, new Pen(Brushes.Gold, 3), chosen);
            return;
        }

        if (tool.Kind == ToolKind.Expand)
        {
            var (px, py) = City.PlotOf(h.X, h.Y);
            var plot = PlotRect(px, py);
            var expandError = city.CheckExpand(px, py);
            ctx.FillRectangle(new SolidColorBrush(expandError == null ? Color.FromArgb(90, 80, 255, 80) : Color.FromArgb(90, 255, 60, 60)), plot);
            ctx.DrawRectangle(null, new Pen(Brushes.White, 2), plot);
            DrawHint(ctx, expandError ?? $"Buy this land ({LandRules.PlotCostText}) — click", new Rect(h.X * T, h.Y * T, T, T));
            return;
        }

        if (_vm.MovingBuilding != null)
        {
            DrawMoveGhost(ctx, city, h);
            return;
        }

        if (tool.Kind == ToolKind.Bulldoze)
        {
            if (city.At(h.X, h.Y) is { } target)
            {
                var ok = city.CheckDemolish(target) == null;
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(110, 255, 0, 0)), Footprint(target));
                if (!ok) DrawHint(ctx, city.CheckDemolish(target)!, Footprint(target));
            }

            return;
        }

        if (tool.BuildType == BuildingType.Road)
        {
            DrawRoadGhost(ctx, city, h);
            return;
        }

        if (tool.BuildType is not { } type)
        {
            ctx.DrawRectangle(null, new Pen(Brushes.White, 1), new Rect(h.X * T, h.Y * T, T, T));
            return;
        }

        var def = Defs.Get(type);
        var rect = new Rect(h.X * T, h.Y * T, def.Width * T, def.Height * T);
        var error = city.CheckPlacement(type, h.X, h.Y);
        var fill = error == null ? Color.FromArgb(120, 80, 255, 80) : Color.FromArgb(120, 255, 60, 60);
        ctx.FillRectangle(new SolidColorBrush(fill), rect);
        ctx.DrawRectangle(null, new Pen(Brushes.White, 1.5), rect);

        // Show where the road requirement can be satisfied.
        if (error != null) DrawHint(ctx, error, rect);
    }

    private static readonly Pen MoveFromPen = new(Brushes.Gold, 2, DashStyle.Dash);

    /// <summary>A construction in hand: its old place (dashed) and where it would go, green or red with the reason.</summary>
    private void DrawMoveGhost(DrawingContext ctx, City city, (int X, int Y) hover)
    {
        if (_vm!.MovingBuilding is not { } moving || !city.Buildings.Contains(moving)) return;

        ctx.DrawRectangle(null, MoveFromPen, Footprint(moving).Deflate(1));
        var (x, y) = _vm.MoveTarget(hover.X, hover.Y);
        var rect = new Rect(x * T, y * T, moving.Width * T, moving.Height * T);
        var same = x == moving.X && y == moving.Y;
        var error = same ? null : city.CheckMove(moving, x, y);
        ctx.FillRectangle(new SolidColorBrush(error == null ? Color.FromArgb(120, 80, 255, 80) : Color.FromArgb(120, 255, 60, 60)), rect);
        ctx.DrawRectangle(null, new Pen(Brushes.White, 1.5), rect);
        var verb = _holdDragging ? "Release" : "Click";
        DrawHint(ctx, same ? $"{verb} to put it back · Esc cancels" : error ?? $"{verb} to move here (free) · Esc cancels", rect);
    }

    /// <summary>Two-click road preview: start marker, planned route, cost or problem.</summary>
    private void DrawRoadGhost(DrawingContext ctx, City city, (int X, int Y) hover)
    {
        var hoverRect = new Rect(hover.X * T, hover.Y * T, T, T);
        if (_vm!.RoadStart is not { } start)
        {
            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(110, 80, 255, 80)), hoverRect);
            ctx.DrawRectangle(null, new Pen(Brushes.White, 1.5), hoverRect);
            DrawHint(ctx, "Click the FIRST tile of the road", hoverRect);
            return;
        }

        var key = (start, hover, city.Version);
        if (_roadKey != key)
        {
            _roadPath = city.PlanRoad(start, hover);
            _roadKey = key;
        }

        var path = _roadPath;
        var error = city.CheckRoadPath(path);
        var fill = new SolidColorBrush(error == null ? Color.FromArgb(130, 80, 255, 80) : Color.FromArgb(130, 255, 60, 60));
        var existing = new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), 1, DashStyle.Dash);
        if (path != null)
        {
            foreach (var p in path)
            {
                var rect = new Rect(p.X * T, p.Y * T, T, T);
                if (city.IsRoad(p.X, p.Y)) ctx.DrawRectangle(null, existing, rect.Deflate(2));
                else ctx.FillRectangle(fill, rect);
            }
        }

        var startRect = new Rect(start.X * T, start.Y * T, T, T);
        ctx.DrawRectangle(null, new Pen(Brushes.Yellow, 2.5), startRect.Deflate(1));
        ctx.DrawRectangle(null, new Pen(Brushes.White, 1.5), hoverRect);

        var tiles = path == null ? 0 : city.NewRoadTiles(path);
        var text = error ?? $"{tiles} tile(s) · ${tiles * Defs.Get(BuildingType.Road).Cost:N0} — click to build";
        DrawHint(ctx, text, hoverRect);
    }

    private static void DrawHint(DrawingContext ctx, string text, Rect anchor)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Bold, 11, Brushes.White);
        var x = Math.Max(2, Math.Min(anchor.X, City.Width * T - ft.Width - 10));
        var y = anchor.Bottom + 4;
        if (y + ft.Height + 4 > City.Height * T) y = anchor.Top - ft.Height - 8;
        ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(220, 30, 30, 30)), new Rect(x - 4, y - 2, ft.Width + 8, ft.Height + 4));
        ctx.DrawText(ft, new Point(x, y));
    }

    // The map redraws ~30 times per second while cars drive: reuse text layouts.
    private static readonly Dictionary<(string, double, IBrush), FormattedText> TextCache = new();

    private static void DrawText(DrawingContext ctx, string text, Point center, double size, IBrush brush, IBrush? background = null)
    {
        var key = (text, size, brush);
        if (!TextCache.TryGetValue(key, out var ft))
        {
            ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Bold, size, brush);
            if (TextCache.Count > 2000) TextCache.Clear(); // brushes created per frame (effects) must not pile up
            TextCache[key] = ft;
        }

        var origin = new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2);
        if (background != null)
            ctx.FillRectangle(background, new Rect(origin.X - 2, origin.Y, ft.Width + 4, ft.Height));
        ctx.DrawText(ft, origin);
    }
}
