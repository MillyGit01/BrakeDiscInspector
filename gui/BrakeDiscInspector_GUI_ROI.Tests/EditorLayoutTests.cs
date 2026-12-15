using System.Windows;
using System.Windows.Controls;
using BrakeDiscInspector_GUI_ROI.Views;
using Xunit;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class EditorLayoutTests
{
    [Theory]
    [InlineData(1920, 1004)]
    [InlineData(1440, 707)]
    [InlineData(1280, 648)]
    [InlineData(1024, 720)]
    [InlineData(2560, 1340)]
    public void CompactLayoutKeepsTheReferenceWorkspaceAndUsesBothAxes(double width, double height)
    {
        double scale = MainWindow.CompactLayoutScale(width, height);
        Assert.InRange(scale, double.Epsilon, 1);
        Assert.True(1920 * scale <= width + 0.001 && 1004 * scale <= height + 0.001);
        Assert.True(scale == 1 || Math.Abs(1920 * scale - width) < 0.001 || Math.Abs(1004 * scale - height) < 0.001);
    }

    [Fact]
    public void CompactLayoutIgnoresUnmeasuredWindowAndDoesNotUpscale()
    {
        Assert.Equal(1d, MainWindow.CompactLayoutScale(0, 0));
        Assert.Equal(1d, MainWindow.CompactLayoutScale(double.NaN, 720));
        Assert.Equal(1d, MainWindow.CompactLayoutScale(3840, 2160));
    }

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
