using System;
using System.Windows;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public partial class CommsSetupWindow : Window
    {
        public CommsSetupWindow(CommsViewModel viewModel, CommsSetupSection section)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException(nameof(viewModel));
            }

            SetupSection = section;
            SetupTitle = BuildTitle(section);
            SetupSubtitle = BuildSubtitle(section);

            InitializeComponent();
            DataContext = viewModel;
        }

        public CommsSetupSection SetupSection { get; }

        public string SetupTitle { get; }

        public string SetupSubtitle { get; }

        public bool ShowPlcSetup => SetupSection == CommsSetupSection.Plc;

        public bool ShowCameraSetup => SetupSection == CommsSetupSection.Camera;

        public bool ShowCycleSetup => SetupSection == CommsSetupSection.Cycle;

        private static string BuildTitle(CommsSetupSection section)
        {
            return section switch
            {
                CommsSetupSection.Plc => "PLC Setup",
                CommsSetupSection.Camera => "Camera Setup",
                CommsSetupSection.Cycle => "Cycle Setup",
                _ => "Comms Setup"
            };
        }

        private static string BuildSubtitle(CommsSetupSection section)
        {
            return section switch
            {
                CommsSetupSection.Plc => "Connection parameters, IO monitor and simulation toggles.",
                CommsSetupSection.Camera => "Camera provider, alias, serial number and capture folders.",
                CommsSetupSection.Cycle => "Automatic inspection behavior and manual acquisition actions.",
                _ => "Communication settings."
            };
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
