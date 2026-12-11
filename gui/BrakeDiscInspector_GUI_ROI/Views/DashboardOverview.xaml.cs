using System.Windows;
using System.Windows.Controls;
using BrakeDiscInspector_GUI_ROI.Comms;

namespace BrakeDiscInspector_GUI_ROI.Views;

public partial class DashboardOverview : UserControl
{
    public static readonly DependencyProperty EquipmentProperty = DependencyProperty.Register(
        nameof(Equipment), typeof(CommsViewModel), typeof(DashboardOverview));

    public CommsViewModel? Equipment
    {
        get => (CommsViewModel?)GetValue(EquipmentProperty);
        set => SetValue(EquipmentProperty, value);
    }

    public DashboardOverview() => InitializeComponent();
}
