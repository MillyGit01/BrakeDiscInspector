using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BrakeDiscInspector_GUI_ROI.Services;
using Wpf.Ui.Controls;

namespace BrakeDiscInspector_GUI_ROI;

public partial class MainWindow
{
    private bool _dashboardMode;
    private bool _dashboardDark;
    private string _dashboardRoute = "Overview";

    private void InitializeDashboard()
    {
        var preferences = DashboardPreferences.Load();
        _dashboardDark = preferences.Dark;
        var enabled = preferences.Dashboard;
        foreach (var argument in Environment.GetCommandLineArgs())
        {
            if (argument.Equals("--classic", StringComparison.OrdinalIgnoreCase)) enabled = false;
            if (argument.Equals("--dashboard", StringComparison.OrdinalIgnoreCase)) enabled = true;
        }

        SetDashboardMode(enabled);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.D || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift)) return;
            e.Handled = true;
            if (!e.IsRepeat) ToggleDashboard_Click(this, new RoutedEventArgs());
        };
    }

    private void ToggleDashboard_Click(object sender, RoutedEventArgs e)
    {
        SetDashboardMode(!_dashboardMode);
        SaveDashboardPreferences();
        if (_dashboardMode) ClassicModeButton.Focus();
        else DashboardModeButton.Focus();
    }

    private void SetDashboardMode(bool enabled)
    {
        // Keep the live canvas and every original panel in the same WPF namescope.
        _dashboardMode = enabled;
        GuiSetupPopup.IsOpen = false;
        DashboardResources.Apply(RootGrid, enabled, _dashboardDark);
        OnPropertyChanged(nameof(ThumbnailFolderDisplay));
        if (enabled) RootGrid.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "Dashboard.Brush.Canvas");
        else RootGrid.ClearValue(System.Windows.Controls.Panel.BackgroundProperty);
        var classic = enabled ? Visibility.Collapsed : Visibility.Visible;
        ClassicBrand.Visibility = ClassicNavigation.Visibility = TopBarRightBorder.Visibility = classic;
        DashboardRail.Visibility = DashboardHeader.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        if (enabled && _dashboardRoute != "Overview" && RouteText(SelectedLeftNavKey) is not null)
            _dashboardRoute = SelectedLeftNavKey;
        RefreshDashboardShell();
    }

    private void SaveDashboardPreferences() => new DashboardPreferences(_dashboardMode, _dashboardDark).Save();

    private void DashboardTheme_Click(object sender, RoutedEventArgs e)
    {
        _dashboardDark = !_dashboardDark;
        DashboardResources.Apply(RootGrid, _dashboardMode, _dashboardDark);
        RefreshDashboardShell();
        SaveDashboardPreferences();
    }

    private void DashboardCompact_Click(object sender, RoutedEventArgs e) => IsCompactModeEnabled = !IsCompactModeEnabled;

    private void DashboardNavigation_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is ButtonBase { Tag: string route })
            ActivateDashboardRoute(route);
    }

    private static (string Group, string Title)? RouteText(string key) => key switch
    {
        "Overview" => ("OPERACIÓN", "Resumen de inspección"),
        "BatchInspection" => ("OPERACIÓN", "Inspección por lotes"),
        "LayoutSetup" => ("RECETA Y MODELOS", "Recetas"),
        "MasterRois" => ("RECETA Y MODELOS", "Másteres"),
        "MasterAdvanced" => ("RECETA Y MODELOS", "Ajuste de máster"),
        "InspectionRois" => ("RECETA Y MODELOS", "Inspección ROI"),
        "InspectionDataset" => ("RECETA Y MODELOS", "Datos y modelos"),
        "Comms" => ("EQUIPO", "Comunicaciones"),
        _ => null
    };

    private void ActivateDashboardRoute(string route)
    {
        if (!_dashboardMode || RouteText(route) is null) return;
        _dashboardRoute = route;
        if (_isPanelCollapsed) SetPanelCollapsed(false, updateSettings: false);
        switch (route)
        {
            case "LayoutSetup":
                ActivateLayoutSetupPanel();
                break;
            case "BatchInspection":
                NavBatchInspection_Click(this, new RoutedEventArgs());
                break;
            case "Comms":
                NavComms_Click(this, new RoutedEventArgs());
                break;
            case "MasterRois":
            case "MasterAdvanced":
            case "InspectionRois":
            case "InspectionDataset":
                ShowSidePanel(SidePanelMode.RoiManagement);
                RoiNavSubmenu.Visibility = Visibility.Visible;
                if (route is "MasterRois" or "MasterAdvanced")
                    RoiManagementSelectMaster_Click(this, new RoutedEventArgs());
                else
                    RoiManagementSelectInspection_Click(this, new RoutedEventArgs());
                if (route == "MasterAdvanced") SetMasterAdvancedOpen(true);
                if (route == "InspectionDataset") SetInspectionDatasetView(true);
                SetSelectedLeftNav(route);
                break;
        }
        RefreshDashboardShell();
    }

    private void RefreshDashboardShell()
    {
        bool home = _dashboardMode && _dashboardRoute == "Overview";
        DashboardHome.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        SidePanelHost.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        SidePanelTitle.Visibility = _dashboardMode || string.IsNullOrEmpty(SidePanelTitle.Text)
            ? Visibility.Collapsed : Visibility.Visible;
        if (!_dashboardMode) return;
        var label = RouteText(_dashboardRoute)!.Value;
        DashboardSection.Text = label.Group;
        DashboardPage.Text = label.Title;
        DashboardRail.SelectRoute(_dashboardRoute);
        DashboardThemeText.Text = _dashboardDark ? "Tema claro" : "Tema oscuro";
        DashboardThemeIcon.Symbol = _dashboardDark ? SymbolRegular.WeatherSunny24 : SymbolRegular.WeatherMoon24;
    }
}
