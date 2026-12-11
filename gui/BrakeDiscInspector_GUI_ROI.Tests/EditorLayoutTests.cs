using System.Windows;
using System.Windows.Controls;
using BrakeDiscInspector_GUI_ROI.Views;
using Xunit;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class EditorLayoutTests
{
    [StaFact]
    public void PairedEditorsStayInsideThePaneWhenItNarrowsAndWidensAgain()
    {
        var pane = new DashboardEditorGrid { MinimumRowWidth = 480 };
        pane.ColumnDefinitions.Add(new ColumnDefinition());
        pane.ColumnDefinitions.Add(new ColumnDefinition());
        var first = new TextBox { Text = "Máster 1", Height = 32 };
        var second = new TextBox { Text = "Máster 2", Height = 32 };
        Grid.SetColumn(second, 1);
        pane.Children.Add(first);
        pane.Children.Add(second);

        Point Arrange(double width)
        {
            pane.Measure(new Size(width, double.PositiveInfinity));
            pane.Arrange(new Rect(0, 0, width, pane.DesiredSize.Height));
            return second.TranslatePoint(new Point(), pane);
        }

        var wide = Arrange(500);
        Assert.Equal(250, wide.X);
        Assert.Equal(0, wide.Y);
        var narrow = Arrange(320);
        Assert.Equal(0, narrow.X);
        Assert.Equal(first.ActualHeight, narrow.Y);
        Assert.Equal(320, second.ActualWidth);
        Assert.Equal(wide, Arrange(500));
    }
}
