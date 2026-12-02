using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TinyMetropolis.Controls;

/// <summary>One bar group of the chart.</summary>
public sealed record FinanceDay(string Label, long Income, long Expenses)
{
    public long Net => Income - Expenses;
}

/// <summary>Daily income (up, green) and expenses (down, red) with the net result as a line.</summary>
public sealed class FinanceChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<FinanceDay>?> DaysProperty =
        AvaloniaProperty.Register<FinanceChart, IReadOnlyList<FinanceDay>?>(nameof(Days));

    static FinanceChart() => AffectsRender<FinanceChart>(DaysProperty);

    public IReadOnlyList<FinanceDay>? Days
    {
        get => GetValue(DaysProperty);
        set => SetValue(DaysProperty, value);
    }

    private static readonly IBrush IncomeBrush = new SolidColorBrush(Color.FromRgb(80, 190, 110));
    private static readonly IBrush ExpenseBrush = new SolidColorBrush(Color.FromRgb(220, 95, 80));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.FromRgb(154, 163, 173));
    private static readonly IPen AxisPen = new Pen(new SolidColorBrush(Color.FromRgb(90, 98, 108)), 1);
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen NetPen = new Pen(new SolidColorBrush(Color.FromRgb(240, 200, 80)), 2);

    private static FormattedText Text(string s, double size = 10) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, TextBrush);

    private static string Short(long v)
    {
        var a = Math.Abs(v);
        var sign = v < 0 ? "-" : "";
        return a >= 1_000_000 ? $"{sign}${a / 1_000_000.0:0.#}M" : a >= 1_000 ? $"{sign}${a / 1000.0:0.#}k" : $"{sign}${a}";
    }

    public override void Render(DrawingContext ctx)
    {
        var days = Days;
        var bounds = new Rect(Bounds.Size);
        if (days == null || days.Count == 0)
        {
            var t = Text("No finished days yet — come back tomorrow.", 13);
            ctx.DrawText(t, new Point((bounds.Width - t.Width) / 2, (bounds.Height - t.Height) / 2));
            return;
        }

        const double left = 52, right = 8, top = 10, bottom = 22;
        var plot = new Rect(left, top, Math.Max(10, bounds.Width - left - right), Math.Max(10, bounds.Height - top - bottom));

        var maxUp = Math.Max(1, days.Max(d => d.Income));
        var maxDown = Math.Max(1, days.Max(d => d.Expenses));
        var total = (double)(maxUp + maxDown);
        var zeroY = plot.Top + plot.Height * maxUp / total;
        double Y(long v) => zeroY - v / total * plot.Height;

        // Grid lines and labels: top, zero, bottom.
        foreach (var (value, y) in new[] { (0L, zeroY), (maxUp, plot.Top), (-maxDown, plot.Bottom) })
        {
            ctx.DrawLine(value == 0 ? AxisPen : GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            // Skip a label that would overlap the zero label.
            if (value != 0 && Math.Abs(y - zeroY) < 14) continue;
            var label = Text(Short(value));
            ctx.DrawText(label, new Point(plot.Left - label.Width - 6, y - label.Height / 2));
        }

        var slot = plot.Width / days.Count;
        var barW = Math.Max(2, slot * 0.7);
        var points = new List<Point>();
        for (var i = 0; i < days.Count; i++)
        {
            var d = days[i];
            var x = plot.Left + i * slot + (slot - barW) / 2;
            if (d.Income > 0) ctx.FillRectangle(IncomeBrush, new Rect(x, Y(d.Income), barW, zeroY - Y(d.Income)));
            if (d.Expenses > 0) ctx.FillRectangle(ExpenseBrush, new Rect(x, zeroY, barW, Y(-d.Expenses) - zeroY));
            points.Add(new Point(x + barW / 2, Math.Clamp(Y(d.Net), plot.Top, plot.Bottom)));

            // Label every few days so they don't overlap.
            var every = Math.Max(1, (int)Math.Ceiling(40 / slot));
            if (i % every == 0 || i == days.Count - 1)
            {
                var label = Text(d.Label, 9);
                ctx.DrawText(label, new Point(x + barW / 2 - label.Width / 2, plot.Bottom + 4));
            }
        }

        for (var i = 1; i < points.Count; i++) ctx.DrawLine(NetPen, points[i - 1], points[i]);
        foreach (var p in points) ctx.DrawEllipse(NetPen.Brush, null, p, 2.5, 2.5);
    }
}
