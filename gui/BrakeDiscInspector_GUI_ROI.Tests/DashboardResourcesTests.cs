using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BrakeDiscInspector_GUI_ROI.Services;
using Xunit;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class DashboardResourcesTests
{
    [StaFact]
    public void SwitchingPalettesPreservesTheControlsAndRestoresClassicResources()
    {
        var host = new Grid();
        var editor = new TextBox { Text = "edición pendiente" };
        host.Children.Add(editor);
        var original = new ResourceDictionary { ["UI.Brush.Surface"] = Brushes.Gold };
        host.Resources.MergedDictionaries.Add(original);
        editor.SetResourceReference(Control.BackgroundProperty, "UI.Brush.Surface");

        DashboardResources.Apply(host, true, true);
        var dark = ((SolidColorBrush)editor.Background).Color;
        DashboardResources.Apply(host, true, false);
        var light = ((SolidColorBrush)editor.Background).Color;
        Assert.NotEqual(dark, light);
        Assert.Equal(2, host.Resources.MergedDictionaries.Count);

        DashboardResources.Apply(host, false, false);
        Assert.Same(original, Assert.Single(host.Resources.MergedDictionaries));
        Assert.Same(Brushes.Gold, editor.Background);
        Assert.Same(editor, host.Children[0]);
        Assert.Equal("edición pendiente", editor.Text);
    }
}
