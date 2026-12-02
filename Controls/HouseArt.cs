using Avalonia;
using Avalonia.Media;

namespace TinyMetropolis.Controls;

/// <summary>
/// Hand-drawn look of each house level:
/// 1 Shack → 2 Cottage → 3 Townhouse → 4 Apartment → 5 Tower.
/// </summary>
public static class HouseArt
{
    private static readonly IPen Outline = new Pen(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), 1);
    private static readonly IPen ThinDark = new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 0.8);
    private static readonly IBrush Shadow = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly IBrush Glass = new SolidColorBrush(Color.FromRgb(170, 215, 240));
    private static readonly IBrush GlassDark = new SolidColorBrush(Color.FromRgb(45, 60, 85));
    private static readonly IBrush LitWindow = new SolidColorBrush(Color.FromRgb(255, 225, 120));
    private static readonly IBrush Bush = new SolidColorBrush(Color.FromRgb(55, 115, 45));
    private static readonly IBrush BushLight = new SolidColorBrush(Color.FromRgb(85, 150, 60));
    private static readonly IBrush DoorBrown = new SolidColorBrush(Color.FromRgb(100, 60, 35));

    public static void Draw(DrawingContext ctx, int level, Rect r, int seed)
    {
        switch (level)
        {
            case 0: Lot(ctx, r); break;
            case 1: Shack(ctx, r); break;
            case 2: Cottage(ctx, r); break;
            case 3: Townhouse(ctx, r); break;
            case 4: Apartment(ctx, r, seed); break;
            default: Tower(ctx, r, seed); break;
        }
    }

    /// <summary>Level 0: an empty, fenced plot of dirt with a "for sale" sign.</summary>
    private static void Lot(DrawingContext ctx, Rect r)
    {
        var plot = r.Deflate(r.Width * 0.08);
        ctx.DrawRectangle(B(150, 120, 80), null, plot);
        var furrow = new Pen(B(125, 98, 62), 1.2);
        for (var i = 1; i < 5; i++)
        {
            var y = plot.Top + plot.Height * i / 5;
            ctx.DrawLine(furrow, new Point(plot.Left + 3, y), new Point(plot.Right - 3, y));
        }

        ctx.DrawRectangle(null, new Pen(B(235, 225, 200), 1.5, new DashStyle(new double[] { 2, 2 }, 0)), plot);
        // Sign
        var post = new Point(plot.Left + plot.Width * 0.72, plot.Top + plot.Height * 0.62);
        ctx.DrawLine(new Pen(DoorBrown, 2), post, new Point(post.X, post.Y - plot.Height * 0.32));
        var sign = new Rect(post.X - plot.Width * 0.17, post.Y - plot.Height * 0.42, plot.Width * 0.34, plot.Height * 0.18);
        ctx.DrawRectangle(B(245, 240, 225), Outline, sign);
        ctx.DrawLine(new Pen(B(200, 60, 50), 1.5), new Point(sign.Left + 3, sign.Center.Y), new Point(sign.Right - 3, sign.Center.Y));
    }

    private static IBrush B(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

    private static void Poly(DrawingContext ctx, IBrush fill, IPen? pen, params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(pts[0], true);
            for (var i = 1; i < pts.Length; i++) g.LineTo(pts[i]);
            g.EndFigure(true);
        }

        ctx.DrawGeometry(fill, pen, geo);
    }

    private static void Tree(DrawingContext ctx, Point p, double size)
    {
        ctx.DrawEllipse(Shadow, null, new Point(p.X + 2, p.Y + 2), size, size * 0.8);
        ctx.DrawEllipse(Bush, Outline, p, size, size);
        ctx.DrawEllipse(BushLight, null, new Point(p.X - size * 0.3, p.Y - size * 0.3), size * 0.45, size * 0.45);
    }

    private static void FramedWindow(DrawingContext ctx, Rect w)
    {
        ctx.DrawRectangle(Glass, Outline, w);
        ctx.DrawLine(ThinDark, new Point(w.Center.X, w.Top), new Point(w.Center.X, w.Bottom));
        ctx.DrawLine(ThinDark, new Point(w.Left, w.Center.Y), new Point(w.Right, w.Center.Y));
    }

    /// <summary>Deterministic "random" per building so lit windows don't flicker.</summary>
    private static bool Lit(int seed, int i) => ((seed * 7919 + i * 104729) & 7) < 3;

    // ------------------------------------------------------------------ level 1

    private static void Shack(DrawingContext ctx, Rect r)
    {
        // Dirt yard and a broken fence.
        ctx.DrawEllipse(B(140, 115, 70), null, new Point(r.Center.X, r.Bottom - 8), r.Width * 0.45, 9);
        var fence = new Pen(B(120, 90, 55), 1.5);
        for (var x = r.Left + 2; x < r.Left + 16; x += 4)
            ctx.DrawLine(fence, new Point(x, r.Bottom - 2), new Point(x, r.Bottom - 9));
        ctx.DrawLine(fence, new Point(r.Left + 1, r.Bottom - 6), new Point(r.Left + 15, r.Bottom - 6));

        // Small plank hut with a lean-to tin roof.
        var body = new Rect(r.X + 14, r.Y + 22, 24, 18);
        ctx.DrawRectangle(B(160, 120, 80), Outline, body);
        for (var x = body.Left + 4; x < body.Right; x += 4)
            ctx.DrawLine(ThinDark, new Point(x, body.Top), new Point(x, body.Bottom));
        ctx.FillRectangle(DoorBrown, new Rect(body.X + 4, body.Bottom - 11, 7, 11));
        ctx.FillRectangle(GlassDark, new Rect(body.Right - 9, body.Top + 4, 5, 5));

        Poly(ctx, B(150, 100, 75), Outline,
            new Point(body.Left - 3, body.Top + 3),
            new Point(body.Right + 3, body.Top - 7),
            new Point(body.Right + 3, body.Top - 2),
            new Point(body.Left - 3, body.Top + 7));

        Tree(ctx, new Point(r.Right - 5, r.Bottom - 6), 4);
    }

    // ------------------------------------------------------------------ level 2

    private static void Cottage(DrawingContext ctx, Rect r)
    {
        // Lawn with a path to the door.
        ctx.FillRectangle(B(110, 170, 80), new Rect(r.X, r.Y + 10, r.Width, r.Height - 10));
        var body = new Rect(r.X + 8, r.Y + 20, 34, 24);
        ctx.FillRectangle(B(200, 190, 160), new Rect(body.Center.X - 3, body.Bottom, 6, r.Bottom - body.Bottom));

        ctx.DrawRectangle(B(245, 232, 200), Outline, body);
        // Chimney behind the roof.
        ctx.DrawRectangle(B(150, 70, 55), Outline, new Rect(body.Right - 10, r.Y + 6, 5, 12));
        Poly(ctx, B(190, 60, 50), Outline,
            new Point(body.Left - 4, body.Top + 1),
            new Point(body.Center.X, r.Y + 3),
            new Point(body.Right + 4, body.Top + 1));

        FramedWindow(ctx, new Rect(body.X + 4, body.Y + 6, 8, 8));
        FramedWindow(ctx, new Rect(body.Right - 12, body.Y + 6, 8, 8));
        ctx.DrawRectangle(DoorBrown, Outline, new Rect(body.Center.X - 3.5, body.Bottom - 12, 7, 12));

        Tree(ctx, new Point(r.Left + 4, r.Bottom - 5), 4);
        Tree(ctx, new Point(r.Right - 4, r.Bottom - 5), 3.5);
    }

    // ------------------------------------------------------------------ level 3

    private static void Townhouse(DrawingContext ctx, Rect r)
    {
        ctx.FillRectangle(B(110, 170, 80), r);
        var body = new Rect(r.X + 3, r.Y + 13, r.Width - 6, r.Height - 17);
        ctx.FillRectangle(Shadow, new Rect(body.X + 3, body.Y + 3, body.Width, body.Height));
        ctx.DrawRectangle(B(230, 170, 125), Outline, body);

        // Slate hip roof.
        Poly(ctx, B(75, 85, 105), Outline,
            new Point(body.Left - 2, body.Top + 1),
            new Point(body.Left + 9, r.Y + 1),
            new Point(body.Right - 9, r.Y + 1),
            new Point(body.Right + 2, body.Top + 1));
        ctx.DrawRectangle(B(220, 220, 225), Outline, new Rect(body.Center.X - 4, r.Y + 4, 8, 6)); // dormer

        // Two floors of windows with a balcony between them.
        for (var i = 0; i < 3; i++)
        {
            var x = body.X + 4 + i * (body.Width - 14) / 2;
            FramedWindow(ctx, new Rect(x, body.Y + 4, 7, 7));
            if (i != 1) FramedWindow(ctx, new Rect(x, body.Y + 17, 7, 7));
        }

        ctx.DrawLine(new Pen(B(90, 70, 60), 1.5), new Point(body.Left, body.Y + 14), new Point(body.Right, body.Y + 14));
        ctx.DrawRectangle(B(60, 90, 140), Outline, new Rect(body.Center.X - 4, body.Bottom - 12, 8, 12));
        ctx.FillRectangle(B(190, 190, 190), new Rect(body.Center.X - 6, body.Bottom, 12, 2));

        // Hedge along the front.
        ctx.FillRectangle(Bush, new Rect(r.X + 1, r.Bottom - 3, 14, 3));
        ctx.FillRectangle(Bush, new Rect(r.Right - 15, r.Bottom - 3, 14, 3));
    }

    // ------------------------------------------------------------------ level 4

    private static void Apartment(DrawingContext ctx, Rect r, int seed)
    {
        var body = new Rect(r.X + 2, r.Y + 4, r.Width - 6, r.Height - 6);
        ctx.FillRectangle(Shadow, new Rect(body.X + 4, body.Y + 4, body.Width, body.Height));
        ctx.DrawRectangle(B(170, 85, 65), Outline, body);

        // Flat roof with parapet and AC units.
        ctx.FillRectangle(B(115, 60, 50), new Rect(body.X, body.Y, body.Width, 5));
        ctx.DrawRectangle(B(170, 170, 175), Outline, new Rect(body.X + 4, body.Y - 3, 7, 5));
        ctx.DrawRectangle(B(170, 170, 175), Outline, new Rect(body.Right - 12, body.Y - 2, 6, 4));

        // 4 floors × 4 windows, some lit.
        const int cols = 4, rows = 4;
        var cw = (body.Width - 4) / cols;
        var ch = (body.Height - 18) / rows;
        var n = 0;
        for (var j = 0; j < rows; j++)
        for (var i = 0; i < cols; i++, n++)
        {
            var w = new Rect(body.X + 2 + i * cw + 2, body.Y + 7 + j * ch + 1.5, cw - 4, ch - 3);
            ctx.DrawRectangle(Lit(seed, n) ? LitWindow : Glass, ThinDark, w);
        }

        // Entrance with a green awning.
        var door = new Rect(body.Center.X - 5, body.Bottom - 9, 10, 9);
        ctx.FillRectangle(GlassDark, door);
        Poly(ctx, B(40, 140, 80), Outline,
            new Point(door.Left - 3, door.Top),
            new Point(door.Right + 3, door.Top),
            new Point(door.Right + 1, door.Top - 3),
            new Point(door.Left - 1, door.Top - 3));
    }

    // ------------------------------------------------------------------ level 5

    private static void Tower(DrawingContext ctx, Rect r, int seed)
    {
        const double depth = 7; // fake 3D: side face width

        var front = new Rect(r.X + 1, r.Y + 9, r.Width - depth - 3, r.Height - 9);

        // Long shadow on the grass.
        Poly(ctx, Shadow, null,
            new Point(front.Right, front.Bottom),
            new Point(front.Right + depth + 4, front.Bottom + 2),
            new Point(front.Right + depth + 4, front.Top + 6),
            new Point(front.Right + depth, front.Top - depth + 2));

        // Side and top faces.
        Poly(ctx, B(35, 65, 110), Outline,
            front.TopRight, new Point(front.Right + depth, front.Top - depth),
            new Point(front.Right + depth, front.Bottom - depth), front.BottomRight);
        Poly(ctx, B(150, 170, 190), Outline,
            front.TopLeft, new Point(front.Left + depth, front.Top - depth),
            new Point(front.Right + depth, front.Top - depth), front.TopRight);

        // Glass front with a gradient.
        var glass = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromRgb(120, 185, 235), 0),
                new GradientStop(Color.FromRgb(45, 95, 160), 1)
            }
        };
        ctx.DrawRectangle(glass, Outline, front);

        // Floors: thin bands with scattered lit windows.
        var floors = 8;
        var fh = (front.Height - 4) / floors;
        var n = 0;
        for (var j = 0; j < floors; j++)
        {
            var y = front.Y + 2 + j * fh;
            ctx.DrawLine(ThinDark, new Point(front.Left, y), new Point(front.Right, y));
            for (var i = 0; i < 5; i++, n++)
                if (Lit(seed, n))
                    ctx.FillRectangle(LitWindow, new Rect(front.X + 2 + i * (front.Width - 4) / 5, y + 1, (front.Width - 4) / 5 - 1.5, fh - 2));
        }

        // Golden crown and antenna with a red light.
        ctx.FillRectangle(B(220, 180, 70), new Rect(front.X, front.Y, front.Width, 2.5));
        var top = new Point(front.Center.X + depth / 2, front.Top - depth / 2);
        ctx.DrawLine(new Pen(B(200, 200, 200), 1.2), top, new Point(top.X, r.Y - 4));
        ctx.DrawEllipse(Brushes.Red, null, new Point(top.X, r.Y - 4), 1.8, 1.8);
    }
}
