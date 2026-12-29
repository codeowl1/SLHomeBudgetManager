using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SLHomeBudgetManager.Views;

internal static class InputFocus
{
    public static bool TryFocus(TextBox? box, bool selectAll)
    {
        if (box is null || !box.IsEffectivelyVisible || box.Bounds.Width <= 0 || box.Bounds.Height <= 0)
        {
            return false;
        }

        box.Focus();
        if (!box.IsFocused)
        {
            return false;
        }

        if (selectAll)
        {
            box.SelectAll();
        }
        else
        {
            var length = box.Text?.Length ?? 0;
            box.CaretIndex = length;
            box.SelectionStart = length;
            box.SelectionEnd = length;
        }

        return box.IsFocused;
    }

    public static TextBox? FindFilterBox(Control root)
    {
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is TextBox box
                && box.Classes.Contains("search")
                && box.Watermark is string watermark
                && watermark.StartsWith("Filter", StringComparison.Ordinal)
                && box.IsEffectivelyVisible
                && box.Bounds.Height > 0)
            {
                return box;
            }
        }

        return null;
    }
}
