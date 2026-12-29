using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SLHomeBudgetManager.Views;

public partial class HistoryView : UserControl
{
    private int _filterFocusAttempts;
    private bool _filterFocusCompleted;

    public HistoryView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DataContextChanged += OnDataContextChanged;
    }

    public void ApplyAutofocus()
    {
        ScheduleFilterFocus();
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        ScheduleFilterFocus();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        ScheduleFilterFocus();
    }

    private void ScheduleFilterFocus()
    {
        _filterFocusCompleted = false;
        _filterFocusAttempts = 0;
        Dispatcher.UIThread.Post(TryFocusFilter, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(TryFocusFilter, DispatcherPriority.Background);
    }

    private void TryFocusFilter()
    {
        if (_filterFocusCompleted)
        {
            return;
        }

        var filter = InputFocus.FindFilterBox(this);
        if (filter is null)
        {
            _filterFocusAttempts++;
            if (_filterFocusAttempts < 8)
            {
                Dispatcher.UIThread.Post(TryFocusFilter, DispatcherPriority.Background);
                return;
            }

            _filterFocusCompleted = true;
            return;
        }

        if (InputFocus.TryFocus(filter, selectAll: false))
        {
            _filterFocusCompleted = true;
            return;
        }

        _filterFocusAttempts++;
        if (_filterFocusAttempts < 8)
        {
            Dispatcher.UIThread.Post(TryFocusFilter, DispatcherPriority.Background);
        }
    }
}
