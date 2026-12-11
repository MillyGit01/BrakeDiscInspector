using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace BrakeDiscInspector_GUI_ROI.Views;

public partial class DashboardRail : UserControl
{
    public DashboardRail() => InitializeComponent();

    internal void SelectRoute(string route)
    {
        foreach (var item in MenuItems.Children)
            if (item is ToggleButton button)
                button.IsChecked = Equals(button.Tag, route);
    }
}
