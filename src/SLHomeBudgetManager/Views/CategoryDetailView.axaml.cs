using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Views;

public partial class CategoryDetailView : UserControl
{
    private DispatcherTimer? _pulseTimer;
    private string? _focusedSubcategoryId;
    private int _pulseTicks;
    private int _focusAttempts;
    private bool _focusCompleted;

    public CategoryDetailView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        DataContextChanged += OnDataContextChanged;
    }

    public bool FocusSubcategoryHeader(bool holdHighlight = false)
    {
        if (DataContext is not CategoryDetailViewModel viewModel
            || string.IsNullOrWhiteSpace(viewModel.FocusSubcategoryId))
        {
            return false;
        }

        viewModel.ClearSearchFilter();
        var header = FindSubcategoryHeader(viewModel.FocusSubcategoryId);
        if (header is null || ListScrollViewer is null || ListScrollViewer.Viewport.Height <= 0)
        {
            return false;
        }

        ScrollHeaderIntoView(header);
        StartPulse(viewModel, viewModel.FocusSubcategoryId, holdHighlight);
        _focusCompleted = true;
        Dispatcher.UIThread.Post(() =>
        {
            var refreshed = FindSubcategoryHeader(viewModel.FocusSubcategoryId);
            if (refreshed is not null)
            {
                ScrollHeaderIntoView(refreshed);
            }
        }, DispatcherPriority.Background);
        return true;
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        ScheduleFocus();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        StopPulse(clearHighlight: true);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        _focusCompleted = false;
        _focusAttempts = 0;
        ScheduleFocus();
    }

    private void ScheduleFocus()
    {
        Dispatcher.UIThread.Post(TryFocusSubcategory, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(TryFocusSubcategory, DispatcherPriority.Background);
    }

    private void TryFocusSubcategory()
    {
        if (_focusCompleted)
        {
            return;
        }

        if (FocusSubcategoryHeader())
        {
            return;
        }

        _focusAttempts++;
        if (_focusAttempts < 8)
        {
            Dispatcher.UIThread.Post(TryFocusSubcategory, DispatcherPriority.Background);
        }
    }

    private Border? FindSubcategoryHeader(string subcategoryId)
    {
        foreach (var visual in this.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("subcategory-header")
                && border.Tag is string id
                && string.Equals(id, subcategoryId, StringComparison.Ordinal))
            {
                return border;
            }
        }

        return null;
    }

    private void ScrollHeaderIntoView(Border header)
    {
        var scrollViewer = ListScrollViewer;
        if (scrollViewer is null)
        {
            header.BringIntoView();
            return;
        }

        var position = header.TranslatePoint(new Point(0, 0), scrollViewer);
        if (position is null)
        {
            header.BringIntoView();
            return;
        }

        var targetY = scrollViewer.Offset.Y + position.Value.Y;
        var maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        if (targetY < 0)
        {
            targetY = 0;
        }
        else if (targetY > maxY)
        {
            targetY = maxY;
        }

        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, targetY);
    }

    private void StartPulse(CategoryDetailViewModel viewModel, string subcategoryId, bool holdHighlight)
    {
        StopPulse(clearHighlight: true);
        _focusedSubcategoryId = subcategoryId;
        ApplyHeaderHighlight(subcategoryId, highlighted: true);
        viewModel.SetPulseHighlight(subcategoryId, highlighted: true);

        if (holdHighlight)
        {
            return;
        }

        _pulseTicks = 0;
        _pulseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(180)
        };
        _pulseTimer.Tick += OnPulseTick;
        _pulseTimer.Start();
    }

    private void OnPulseTick(object? sender, EventArgs e)
    {
        if (DataContext is not CategoryDetailViewModel viewModel || _focusedSubcategoryId is null)
        {
            StopPulse(clearHighlight: true);
            return;
        }

        _pulseTicks++;
        var highlighted = _pulseTicks % 2 == 0;
        ApplyHeaderHighlight(_focusedSubcategoryId, highlighted);
        viewModel.SetPulseHighlight(_focusedSubcategoryId, highlighted);

        // 3 on/off cycles = 6 ticks after the initial highlight.
        if (_pulseTicks >= 6)
        {
            StopPulse(clearHighlight: true);
        }
    }

    private void StopPulse(bool clearHighlight)
    {
        if (_pulseTimer is not null)
        {
            _pulseTimer.Tick -= OnPulseTick;
            _pulseTimer.Stop();
            _pulseTimer = null;
        }

        if (clearHighlight && DataContext is CategoryDetailViewModel viewModel)
        {
            if (_focusedSubcategoryId is not null)
            {
                ApplyHeaderHighlight(_focusedSubcategoryId, highlighted: false);
            }

            viewModel.SetPulseHighlight(null, highlighted: false);
        }
    }

    private void ApplyHeaderHighlight(string subcategoryId, bool highlighted)
    {
        var header = FindSubcategoryHeader(subcategoryId);
        if (header is null)
        {
            return;
        }

        if (DataContext is CategoryDetailViewModel viewModel)
        {
            var section = viewModel.FindVisibleSection(subcategoryId);
            if (section is not null)
            {
                header.Background = highlighted ? PulseFillBrush : section.FillBrush;
                header.BorderBrush = highlighted ? PulseBorderBrush : Brushes.Transparent;
                header.BorderThickness = highlighted ? new Thickness(2) : new Thickness(0);
                return;
            }
        }

        header.Background = highlighted ? PulseFillBrush : header.Background;
        header.BorderBrush = highlighted ? PulseBorderBrush : Brushes.Transparent;
        header.BorderThickness = highlighted ? new Thickness(2) : new Thickness(0);
    }

    private static readonly IBrush PulseFillBrush = Brush.Parse("#F6E7A8");
    private static readonly IBrush PulseBorderBrush = Brush.Parse("#D97706");
}
