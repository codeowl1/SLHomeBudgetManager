using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SLHomeBudgetManager.Models;

namespace SLHomeBudgetManager.Controls;

public sealed class TrendChartSeries
{
    public TrendChartSeries(string name, string colorHex, IReadOnlyList<TrendChartPoint> points)
    {
        Name = name;
        ColorHex = colorHex;
        Points = points;
    }

    public string Name { get; }

    public string ColorHex { get; }

    public IReadOnlyList<TrendChartPoint> Points { get; }
}

public sealed class TrendChartPoint
{
    public TrendChartPoint(int year, decimal amount)
    {
        Year = year;
        Amount = amount;
    }

    public int Year { get; }

    public decimal Amount { get; }
}

public sealed class TrendChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<TrendChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<TrendChart, IReadOnlyList<TrendChartSeries>?>(nameof(Series));

    private static readonly IBrush PlotBackground = Brush.Parse("#FFFCF8");
    private static readonly IBrush GridBrush = Brush.Parse("#E4DDD0");
    private static readonly IBrush AxisBrush = Brush.Parse("#8A8175");
    private static readonly IBrush LabelBrush = Brush.Parse("#5C6B73");
    private static readonly IBrush TooltipBackground = Brush.Parse("#1C2830");
    private static readonly IBrush TooltipForeground = Brush.Parse("#F7F4EE");
    private static readonly Typeface LabelTypeface = new("Inter, Segoe UI, sans-serif");

    private Point? _hoverPoint;
    private string _tooltipText = string.Empty;

    static TrendChart()
    {
        AffectsRender<TrendChart>(SeriesProperty);
        AffectsMeasure<TrendChart>(SeriesProperty);
    }

    public TrendChart()
    {
        MinHeight = 280;
        ClipToBounds = true;
        PointerMoved += OnPointerMoved;
        PointerExited += OnPointerExited;
    }

    public IReadOnlyList<TrendChartSeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(PlotBackground, bounds);

        var series = VisibleSeries();
        if (series.Count == 0)
        {
            DrawCentered(context, bounds, "No series selected");
            return;
        }

        if (!TryGetScale(series, out var years, out var minAmount, out var maxAmount))
        {
            DrawCentered(context, bounds, "Add another year to draw a trend");
            return;
        }

        const double left = 92;
        const double right = 64;
        const double top = 28;
        const double bottom = 42;
        var plot = new Rect(
            left,
            top,
            Math.Max(10, bounds.Width - left - right),
            Math.Max(10, bounds.Height - top - bottom));

        DrawGrid(context, plot, minAmount, maxAmount);
        DrawYearLabels(context, plot, years);

        var drawPointLabels = series.Count <= 3;
        for (var s = 0; s < series.Count; s++)
        {
            DrawSeries(context, bounds, plot, series[s], years, minAmount, maxAmount, drawPointLabels, s);
        }

        if (_hoverPoint is not null && !string.IsNullOrWhiteSpace(_tooltipText))
        {
            DrawTooltip(context, bounds, _hoverPoint.Value, _tooltipText);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var series = VisibleSeries();
        if (!TryGetScale(series, out var years, out var minAmount, out var maxAmount))
        {
            ClearHover();
            return;
        }

        var bounds = new Rect(Bounds.Size);
        const double left = 92;
        const double right = 64;
        const double top = 28;
        const double bottom = 42;
        var plot = new Rect(
            left,
            top,
            Math.Max(10, bounds.Width - left - right),
            Math.Max(10, bounds.Height - top - bottom));

        var pointer = e.GetPosition(this);
        TrendChartSeries? bestSeries = null;
        TrendChartPoint? bestPoint = null;
        var bestDistance = 22d;

        for (var s = 0; s < series.Count; s++)
        {
            var current = series[s];
            for (var i = 0; i < current.Points.Count; i++)
            {
                var point = current.Points[i];
                var mapped = MapPoint(plot, years, point, minAmount, maxAmount);
                var dx = mapped.X - pointer.X;
                var dy = mapped.Y - pointer.Y;
                var distance = Math.Sqrt((dx * dx) + (dy * dy));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestSeries = current;
                    bestPoint = point;
                }
            }
        }

        if (bestSeries is null || bestPoint is null)
        {
            ClearHover();
            return;
        }

        _hoverPoint = pointer;
        _tooltipText = bestSeries.Name + " · " + bestPoint.Year + " · " + MoneyMath.Format(bestPoint.Amount);
        InvalidateVisual();
    }

    private void OnPointerExited(object? sender, PointerEventArgs e) => ClearHover();

    private void ClearHover()
    {
        if (_hoverPoint is null && string.IsNullOrEmpty(_tooltipText))
        {
            return;
        }

        _hoverPoint = null;
        _tooltipText = string.Empty;
        InvalidateVisual();
    }

    private List<TrendChartSeries> VisibleSeries()
    {
        var visible = new List<TrendChartSeries>();
        var series = Series;
        if (series is null)
        {
            return visible;
        }

        for (var i = 0; i < series.Count; i++)
        {
            if (series[i].Points.Count > 0)
            {
                visible.Add(series[i]);
            }
        }

        return visible;
    }

    private static bool TryGetScale(
        List<TrendChartSeries> series,
        out List<int> years,
        out decimal minAmount,
        out decimal maxAmount)
    {
        years = [];
        minAmount = 0m;
        maxAmount = 0m;
        if (series.Count == 0)
        {
            return false;
        }

        var yearSet = new SortedSet<int>();
        var hasValue = false;
        for (var s = 0; s < series.Count; s++)
        {
            var points = series[s].Points;
            for (var i = 0; i < points.Count; i++)
            {
                yearSet.Add(points[i].Year);
                if (!hasValue)
                {
                    minAmount = points[i].Amount;
                    maxAmount = points[i].Amount;
                    hasValue = true;
                }
                else
                {
                    if (points[i].Amount < minAmount)
                    {
                        minAmount = points[i].Amount;
                    }

                    if (points[i].Amount > maxAmount)
                    {
                        maxAmount = points[i].Amount;
                    }
                }
            }
        }

        if (!hasValue || yearSet.Count == 0)
        {
            return false;
        }

        foreach (var year in yearSet)
        {
            years.Add(year);
        }

        var dataMin = minAmount;
        if (minAmount == maxAmount)
        {
            var pad = minAmount == 0m ? 1m : Math.Abs(minAmount) * 0.1m;
            minAmount -= pad;
            maxAmount += pad;
        }
        else
        {
            var pad = (maxAmount - minAmount) * 0.12m;
            minAmount -= pad;
            maxAmount += pad;
        }

        if (dataMin >= 0m)
        {
            if (dataMin <= maxAmount * 0.35m || minAmount < 0m)
            {
                minAmount = 0m;
            }
        }

        return true;
    }

    private static void DrawGrid(DrawingContext context, Rect plot, decimal minAmount, decimal maxAmount)
    {
        var pen = new Pen(GridBrush, 1);
        var axisPen = new Pen(AxisBrush, 1.2);
        context.DrawLine(axisPen, plot.BottomLeft, plot.BottomRight);
        context.DrawLine(axisPen, plot.BottomLeft, plot.TopLeft);

        const int ticks = 4;
        for (var i = 0; i <= ticks; i++)
        {
            var t = i / (double)ticks;
            var y = plot.Bottom - (plot.Height * t);
            context.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
            var amount = minAmount + ((maxAmount - minAmount) * (decimal)t);
            var label = FormatAxisAmount(amount);
            var text = CreateText(label, 11, LabelBrush);
            context.DrawText(text, new Point(plot.Left - text.Width - 8, y - (text.Height / 2)));
        }
    }

    private static void DrawYearLabels(DrawingContext context, Rect plot, List<int> years)
    {
        for (var i = 0; i < years.Count; i++)
        {
            var x = MapX(plot, years, years[i]);
            var text = CreateText(years[i].ToString(CultureInfo.InvariantCulture), 12, LabelBrush);
            context.DrawText(text, new Point(x - (text.Width / 2), plot.Bottom + 10));
        }
    }

    private static void DrawSeries(
        DrawingContext context,
        Rect bounds,
        Rect plot,
        TrendChartSeries series,
        List<int> years,
        decimal minAmount,
        decimal maxAmount,
        bool drawPointLabels,
        int seriesIndex)
    {
        if (series.Points.Count == 0)
        {
            return;
        }

        var brush = Brush.Parse(series.ColorHex);
        var pen = new Pen(brush, 2.4);
        Point? previous = null;
        for (var i = 0; i < series.Points.Count; i++)
        {
            var mapped = MapPoint(plot, years, series.Points[i], minAmount, maxAmount);
            if (previous is not null)
            {
                context.DrawLine(pen, previous.Value, mapped);
            }

            context.DrawEllipse(brush, null, mapped, 4.2, 4.2);
            context.DrawEllipse(PlotBackground, new Pen(brush, 1.6), mapped, 2.2, 2.2);

            if (drawPointLabels)
            {
                var valueText = CreateText(MoneyMath.Format(series.Points[i].Amount), 10, brush);
                var placeBelow = seriesIndex % 2 == 1;
                var labelY = placeBelow
                    ? mapped.Y + 8 + ((seriesIndex / 2) * 12)
                    : mapped.Y - valueText.Height - 6 - ((seriesIndex / 2) * 12);
                if (labelY < plot.Top)
                {
                    labelY = mapped.Y + 8;
                }

                if (labelY + valueText.Height > plot.Bottom)
                {
                    labelY = mapped.Y - valueText.Height - 6;
                }

                double labelX;
                if (i == 0)
                {
                    labelX = mapped.X + 8;
                }
                else if (i == series.Points.Count - 1)
                {
                    labelX = mapped.X - valueText.Width - 8;
                }
                else
                {
                    labelX = mapped.X - (valueText.Width / 2);
                }

                if (labelX < 6)
                {
                    labelX = 6;
                }

                if (labelX + valueText.Width > bounds.Width - 6)
                {
                    labelX = bounds.Width - 6 - valueText.Width;
                }

                if (labelX < plot.Left + 4 && i == 0)
                {
                    labelX = plot.Left + 4;
                }

                context.DrawText(valueText, new Point(labelX, labelY));
            }

            previous = mapped;
        }
    }

    private static void DrawTooltip(DrawingContext context, Rect bounds, Point pointer, string text)
    {
        var formatted = CreateText(text, 12, TooltipForeground);
        var width = formatted.Width + 16;
        var height = formatted.Height + 10;
        var x = pointer.X + 12;
        var y = pointer.Y - height - 10;
        if (x + width > bounds.Width - 8)
        {
            x = pointer.X - width - 12;
        }

        if (y < 8)
        {
            y = pointer.Y + 12;
        }

        var rect = new Rect(x, y, width, height);
        context.FillRectangle(TooltipBackground, rect, 8);
        context.DrawText(formatted, new Point(x + 8, y + 5));
    }

    private static Point MapPoint(
        Rect plot,
        List<int> years,
        TrendChartPoint point,
        decimal minAmount,
        decimal maxAmount)
    {
        var x = MapX(plot, years, point.Year);
        var range = maxAmount - minAmount;
        var t = range == 0m ? 0.5 : (double)((point.Amount - minAmount) / range);
        var y = plot.Bottom - (plot.Height * t);
        return new Point(x, y);
    }

    private static double MapX(Rect plot, List<int> years, int year)
    {
        if (years.Count == 1)
        {
            return plot.Left + (plot.Width / 2);
        }

        var index = 0;
        for (var i = 0; i < years.Count; i++)
        {
            if (years[i] == year)
            {
                index = i;
                break;
            }
        }

        return plot.Left + (plot.Width * index / (years.Count - 1));
    }

    private static void DrawCentered(DrawingContext context, Rect bounds, string message)
    {
        var text = CreateText(message, 13, LabelBrush);
        context.DrawText(
            text,
            new Point((bounds.Width - text.Width) / 2, (bounds.Height - text.Height) / 2));
    }

    private static FormattedText CreateText(string text, double size, IBrush brush)
        => new(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            LabelTypeface,
            size,
            brush);

    private static string FormatAxisAmount(decimal amount)
    {
        var absolute = Math.Abs(amount);
        if (absolute >= 1000m)
        {
            return (amount / 1000m).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        }

        return amount.ToString("0", CultureInfo.InvariantCulture);
    }
}
