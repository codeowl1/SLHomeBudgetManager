using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SLHomeBudgetManager.Models;
using SLHomeBudgetManager.ViewModels;

namespace SLHomeBudgetManager.Views;

public partial class CategoryDetailView : UserControl
{
    private DispatcherTimer? _pulseTimer;
    private CategoryDetailViewModel? _viewModel;
    private string? _focusedSubcategoryId;
    private int _pulseTicks;
    private int _focusAttempts;
    private bool _focusCompleted;
    private int _inputFocusAttempts;
    private bool _inputFocusCompleted;

    public CategoryDetailView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        DataContextChanged += OnDataContextChanged;
    }

    public bool ScrollSubcategoryIntoView(string subcategoryId)
    {
        var header = FindSubcategoryHeader(subcategoryId);
        if (header is null)
        {
            return false;
        }

        ScrollHeaderIntoView(header);
        return true;
    }

    public void ScrollItemList(double offsetY)
    {
        var scrollViewer = ListScrollViewer;
        if (scrollViewer is null)
        {
            return;
        }

        var maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        if (offsetY < 0)
        {
            offsetY = 0;
        }
        else if (offsetY > maxY)
        {
            offsetY = maxY;
        }

        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, offsetY);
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

    public void ApplyAutofocus()
    {
        ScheduleInputFocus();
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        BindViewModel(DataContext as CategoryDetailViewModel);
        ScheduleFocus();
        ScheduleInputFocus();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        StopPulse(clearHighlight: true);
        BindViewModel(null);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        BindViewModel(DataContext as CategoryDetailViewModel);
        _focusCompleted = false;
        _focusAttempts = 0;
        ScheduleFocus();
        ScheduleInputFocus();
    }

    private void BindViewModel(CategoryDetailViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.Editor.PropertyChanged -= OnEditorPropertyChanged;
            _viewModel.Manager.PropertyChanged -= OnManagerPropertyChanged;
        }

        _viewModel = viewModel;
        if (_viewModel is not null)
        {
            _viewModel.Editor.PropertyChanged += OnEditorPropertyChanged;
            _viewModel.Manager.PropertyChanged += OnManagerPropertyChanged;
        }
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen)
            or nameof(ItemEditorViewModel.IsEditing)
            or nameof(ItemEditorViewModel.OpenGeneration)
            or nameof(ItemEditorViewModel.ItemId))
        {
            ScheduleInputFocus();
        }
    }

    private void OnManagerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsAddFormOpen)
            or nameof(SubcategoryManagerViewModel.AddFormGeneration))
        {
            ScheduleInputFocus();
            return;
        }

        if (e.PropertyName is nameof(SubcategoryManagerViewModel.IsOpen)
            && _viewModel is not null
            && !_viewModel.Manager.IsOpen)
        {
            ScheduleInputFocus();
        }
    }

    private void ScheduleInputFocus()
    {
        _inputFocusCompleted = false;
        _inputFocusAttempts = 0;
        Dispatcher.UIThread.Post(TryFocusInput, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(TryFocusInput, DispatcherPriority.Background);
    }

    private void TryFocusInput()
    {
        if (_inputFocusCompleted || DataContext is not CategoryDetailViewModel viewModel)
        {
            return;
        }

        TextBox? target;
        var selectAll = false;
        if (viewModel.Editor.IsOpen)
        {
            if (viewModel.Editor.IsEditing)
            {
                target = EditorAmountBox;
                selectAll = true;
            }
            else
            {
                target = EditorNameBox;
            }
        }
        else if (viewModel.Manager.IsAddFormOpen)
        {
            target = NewSubcategoryNameBox;
        }
        else if (viewModel.Manager.IsOpen || viewModel.IsSelectMode)
        {
            _inputFocusCompleted = true;
            return;
        }
        else
        {
            target = FilterBox;
        }

        if (InputFocus.TryFocus(target, selectAll))
        {
            _inputFocusCompleted = true;
            return;
        }

        _inputFocusAttempts++;
        if (_inputFocusAttempts < 8)
        {
            Dispatcher.UIThread.Post(TryFocusInput, DispatcherPriority.Background);
        }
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
        ApplyHeaderHighlight(subcategoryId, highlighted: holdHighlight);
        viewModel.SetPulseHighlight(subcategoryId, highlighted: holdHighlight);

        if (holdHighlight)
        {
            return;
        }

        _pulseTicks = 0;
        _pulseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(220)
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
        // Two pulses: normal → darker → normal → darker → normal.
        var highlighted = _pulseTicks == 1 || _pulseTicks == 3;
        ApplyHeaderHighlight(_focusedSubcategoryId, highlighted);
        viewModel.SetPulseHighlight(_focusedSubcategoryId, highlighted);

        if (_pulseTicks >= 4)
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
                header.Background = highlighted ? section.PulseBrush : section.FillBrush;
                header.BorderBrush = Brushes.Transparent;
                header.BorderThickness = new Thickness(0);
                return;
            }
        }

        header.Background = highlighted && header.Background is not null
            ? ColourMath.DarkenBrush(header.Background)
            : header.Background;
        header.BorderBrush = Brushes.Transparent;
        header.BorderThickness = new Thickness(0);
    }
}
