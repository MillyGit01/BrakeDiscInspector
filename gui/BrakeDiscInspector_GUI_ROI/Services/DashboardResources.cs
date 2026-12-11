using System;
using System.Linq;
using System.Windows;

namespace BrakeDiscInspector_GUI_ROI.Services;

/// <summary>Installs the dashboard's appearance only under the supplied visual root.</summary>
internal static class DashboardResources
{
    private sealed class DashboardDictionary : ResourceDictionary
    {
        internal bool IsDark { get; private set; }

        internal DashboardDictionary(bool dark)
        {
            MergedDictionaries.Add(Load(dark ? "DashboardDark" : "DashboardLight"));
            MergedDictionaries.Add(Load("DashboardControls"));
            IsDark = dark;
        }

        internal void ChangePalette(bool dark)
        {
            if (IsDark == dark) return;
            // Keep the templates alive while the dynamic brushes change.
            MergedDictionaries[0] = Load(dark ? "DashboardDark" : "DashboardLight");
            IsDark = dark;
        }
    }

    public static void Apply(FrameworkElement scope, bool enabled, bool dark)
    {
        var dictionaries = scope.Resources.MergedDictionaries;
        var dashboard = dictionaries.OfType<DashboardDictionary>().FirstOrDefault();
        if (!enabled)
        {
            if (dashboard != null) dictionaries.Remove(dashboard);
            return;
        }

        if (dashboard == null) dictionaries.Add(new DashboardDictionary(dark));
        else dashboard.ChangePalette(dark);
    }

    private static ResourceDictionary Load(string dictionary)
    {
        var assembly = typeof(DashboardResources).Assembly.GetName().Name;
        var uri = new Uri($"/{assembly};component/Styles/{dictionary}.xaml", UriKind.Relative);
        return new ResourceDictionary { Source = uri };
    }
}
