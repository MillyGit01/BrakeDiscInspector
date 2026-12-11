using System;
using System.Windows;
using System.Windows.Controls;

namespace BrakeDiscInspector_GUI_ROI.Views;

/// <summary>Stacks editor sections when the available width cannot hold the full row.</summary>
public sealed class DashboardEditorGrid : Grid
{
    public double MinimumRowWidth { get; set; }

    private bool _stacked;

    protected override Size MeasureOverride(Size constraint)
    {
        _stacked = constraint.Width < MinimumRowWidth;
        if (!_stacked) return base.MeasureOverride(constraint);

        var available = new Size(constraint.Width, double.PositiveInfinity);
        double width = 0, height = 0;
        foreach (UIElement editor in InternalChildren)
        {
            editor.Measure(available);
            width = Math.Max(width, editor.DesiredSize.Width);
            height += editor.DesiredSize.Height;
        }
        return new Size(Math.Min(width, constraint.Width), height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (!_stacked) return base.ArrangeOverride(size);
        double top = 0;
        foreach (UIElement editor in InternalChildren)
        {
            var height = editor.DesiredSize.Height;
            editor.Arrange(new Rect(0, top, size.Width, height));
            top += height;
        }
        return size;
    }
}
