using System.Collections.Specialized;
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
    private string? _scrollCategoryId;
    private string? _scrollSearchText;
    private double _preservedScrollOffset;
    private double? _pendingScrollOffset;
    private double? _pendingListTop;
    private int _scrollRestoreAttempts;
    private bool _restoringScroll;
    private string? _pendingRevealItemId;

    public CategoryDetailView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        DataContextChanged += OnDataContextChanged;
        if (ListScrollViewer is not null)
        {
            ListScrollViewer.ScrollChanged += OnListScrollChanged;
        }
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

    public double ListScrollOffset => ListScrollViewer?.Offset.Y ?? 0;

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
        _preservedScrollOffset = offsetY;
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
            _viewModel.VisibleSections.CollectionChanged -= OnVisibleRowsChanged;
            _viewModel.VisibleLines.CollectionChanged -= OnVisibleRowsChanged;
            _viewModel.PropertyChanged -= OnCategoryPropertyChanged;
        }

        _viewModel = viewModel;
        if (_viewModel is not null)
        {
            _viewModel.Editor.PropertyChanged += OnEditorPropertyChanged;
            _viewModel.Manager.PropertyChanged += OnManagerPropertyChanged;
            _viewModel.VisibleSections.CollectionChanged += OnVisibleRowsChanged;
            _viewModel.VisibleLines.CollectionChanged += OnVisibleRowsChanged;
            _viewModel.PropertyChanged += OnCategoryPropertyChanged;
            if (!string.Equals(_scrollCategoryId, _viewModel.CategoryId, StringComparison.Ordinal))
            {
                _scrollCategoryId = _viewModel.CategoryId;
                _scrollSearchText = _viewModel.SearchText;
                _preservedScrollOffset = 0;
            }
            else
            {
                ScheduleScrollRestore(_preservedScrollOffset, compensateListShift: false);
            }
        }
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen))
        {
            CaptureListAnchor();
            ScheduleScrollRestore(_preservedScrollOffset, compensateListShift: true);
        }

        if (e.PropertyName is nameof(ItemEditorViewModel.IsOpen)
            or nameof(ItemEditorViewModel.IsEditing)
            or nameof(ItemEditorViewModel.OpenGeneration)
            or nameof(ItemEditorViewModel.ItemId))
        {
            ScheduleInputFocus();
        }

        if (e.PropertyName is nameof(ItemEditorViewModel.ItemId)
            && _viewModel?.Editor.IsEditing == true
            && !string.IsNullOrWhiteSpace(_viewModel.Editor.ItemId))
        {
            _pendingRevealItemId = _viewModel.Editor.ItemId;
            ScheduleRevealEditedItem();
        }
    }

    private void OnCategoryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CategoryDetailViewModel.SearchText) && _viewModel is not null)
        {
            _scrollSearchText = _viewModel.SearchText;
            _preservedScrollOffset = 0;
        }
    }

    private void OnVisibleRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        if (!string.Equals(_scrollSearchText, _viewModel.SearchText, StringComparison.Ordinal))
        {
            _scrollSearchText = _viewModel.SearchText;
            _preservedScrollOffset = 0;
            return;
        }

        if (_pendingListTop is not null)
        {
            ScheduleScrollRestore(_preservedScrollOffset, compensateListShift: true);
            return;
        }

        ScheduleScrollRestore(_preservedScrollOffset, compensateListShift: false);
    }

    private void OnListScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_restoringScroll || ListScrollViewer is null)
        {
            return;
        }

        _preservedScrollOffset = ListScrollViewer.Offset.Y;
    }

    private void CaptureListAnchor()
    {
        if (ListScrollViewer is null)
        {
            return;
        }

        _preservedScrollOffset = ListScrollViewer.Offset.Y;
        _pendingScrollOffset = ListScrollViewer.Offset.Y;
        _pendingListTop = ListScrollViewer.TranslatePoint(new Point(0, 0), this)?.Y;
    }

    private void ScheduleScrollRestore(double offset, bool compensateListShift)
    {
        if (!compensateListShift)
        {
            _pendingScrollOffset = offset;
            _pendingListTop = null;
        }

        _scrollRestoreAttempts = 0;
        Dispatcher.UIThread.Post(RestoreListScroll, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(RestoreListScroll, DispatcherPriority.Background);
    }

    private void RestoreListScroll()
    {
        var scrollViewer = ListScrollViewer;
        if (scrollViewer is null || _pendingScrollOffset is null)
        {
            return;
        }

        var target = _pendingScrollOffset.Value;
        if (_pendingListTop is double previousTop)
        {
            var currentTop = scrollViewer.TranslatePoint(new Point(0, 0), this)?.Y;
            if (currentTop is double top)
            {
                target += top - previousTop;
            }
        }

        var maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        if (target < 0)
        {
            target = 0;
        }
        else if (target > maxY)
        {
            target = maxY;
        }

        _restoringScroll = true;
        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, target);
        _preservedScrollOffset = target;
        _restoringScroll = false;

        _scrollRestoreAttempts++;
        if (_scrollRestoreAttempts < 8)
        {
            Dispatcher.UIThread.Post(RestoreListScroll, DispatcherPriority.Background);
            return;
        }

        _pendingScrollOffset = null;
        _pendingListTop = null;
        if (_pendingRevealItemId is not null)
        {
            RevealEditedItem();
        }
    }

    private void ScheduleRevealEditedItem()
    {
        Dispatcher.UIThread.Post(RevealEditedItem, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(RevealEditedItem, DispatcherPriority.Background);
    }

    private void RevealEditedItem()
    {
        if (_pendingRevealItemId is null || ListScrollViewer is null)
        {
            return;
        }

        var row = FindItemRow(_pendingRevealItemId);
        if (row is null)
        {
            return;
        }

        var position = row.TranslatePoint(new Point(0, 0), ListScrollViewer);
        if (position is null)
        {
            return;
        }

        var top = position.Value.Y;
        var bottom = top + row.Bounds.Height;
        var viewport = ListScrollViewer.Viewport.Height;
        var offset = ListScrollViewer.Offset.Y;
        if (top < 0)
        {
            ScrollItemList(offset + top);
        }
        else if (bottom > viewport)
        {
            ScrollItemList(offset + (bottom - viewport));
        }

        _pendingRevealItemId = null;
        _preservedScrollOffset = ListScrollViewer.Offset.Y;
    }

    private Border? FindItemRow(string itemId)
    {
        foreach (var visual in this.GetVisualDescendants())
        {
            if (visual is Border border
                && border.Classes.Contains("item-row")
                && border.Tag is string id
                && string.Equals(id, itemId, StringComparison.Ordinal))
            {
                return border;
            }
        }

        return null;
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
