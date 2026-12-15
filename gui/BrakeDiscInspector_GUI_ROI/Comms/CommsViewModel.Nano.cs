using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using BrakeDiscInspector_GUI_ROI.Util;
using BrakeDiscInspector_GUI_ROI.Workflow;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed partial class CommsViewModel
    {
        private int _nanoRevision;
        public AsyncCommand DiscoverNanoCommand { get; }
        public AsyncCommand SelectNanoCommand { get; }
        public AsyncCommand PreviewNanoCommand { get; }
        public bool IsNanoCameraProvider => CameraProvider == Comms.CameraProviders.TeledyneNano;
        public string CameraSelectorLabel => IsNanoCameraProvider ? "Número de serie o IP" : "Serial number";
        public IReadOnlyList<NanoDevice> NanoDevices { get; private set; } = Array.Empty<NanoDevice>();
        public string NanoMessage { get; private set; } = string.Empty;
        public BitmapSource? NanoPreview { get; private set; }

        public string NanoExposureUs
        {
            get => SelectedCamera?.Nano?.ExposureUs ?? "";
            set
            {
                if (SelectedCamera == null || value == NanoExposureUs) return;
                SelectedCamera.Nano = (SelectedCamera.Nano ?? new NanoSettings()) with { ExposureUs = value };
                ClearNanoPreview();
                OnPropertyChanged();
            }
        }

        public string NanoGain
        {
            get => SelectedCamera?.Nano?.Gain ?? "";
            set
            {
                if (SelectedCamera == null || value == NanoGain) return;
                SelectedCamera.Nano = (SelectedCamera.Nano ?? new NanoSettings()) with { Gain = value };
                ClearNanoPreview();
                OnPropertyChanged();
            }
        }

        private void RefreshNanoEditor()
        {
            ClearNanoPreview();
            OnPropertyChanged(nameof(IsNanoCameraProvider));
            OnPropertyChanged(nameof(CameraSelectorLabel));
            OnPropertyChanged(nameof(NanoExposureUs));
            OnPropertyChanged(nameof(NanoGain));
        }

        private void ClearNanoPreview()
        {
            ++_nanoRevision;
            NanoPreview = null;
            OnPropertyChanged(nameof(NanoPreview));
            ShowNanoMessage("");
        }

        private void ShowNanoMessage(string message)
        {
            NanoMessage = message;
            OnPropertyChanged(nameof(NanoMessage));
        }

        private bool TryStartNanoAction()
        {
            if (!IsNanoCameraProvider) return false;
            lock (_cycleSync)
            {
                if (!_cycleInProgress && _cameraGate.Wait(0)) return true;
            }
            ShowNanoMessage("Cámara ocupada. Espera a que termine la operación.");
            return false;
        }

        private async Task DiscoverNanoAsync()
        {
            if (!TryStartNanoAction()) return;
            try
            {
                ShowNanoMessage("Buscando cámaras Nano…");
                NanoDevices = Array.Empty<NanoDevice>();
                OnPropertyChanged(nameof(NanoDevices));
                NanoDevices = await SpinnakerCameraClient.DiscoverNanoAsync();
                OnPropertyChanged(nameof(NanoDevices));
                ShowNanoMessage(NanoDevices.Count == 0
                    ? "Sin cámaras Nano. Comprueba la alimentación y el cable Ethernet."
                    : "Pulsa en la cámara que quieres usar.");
            }
            catch (Exception ex)
            {
                ShowNanoMessage(ex.Message);
                GuiLog.Error("[camera-nano] Discovery failed", ex);
            }
            finally { _cameraGate.Release(); }
        }

        // A setup capture uses only the selected camera. Never start an inspection or signal the PLC.
        internal async Task PreviewNanoAsync()
        {
            if (!TryStartNanoAction()) return;
            var revision = _nanoRevision;
            try
            {
                ClearNanoPreview();
                revision = _nanoRevision;
                ShowNanoMessage("Capturando…");
                EnsureCameraMatchesConfig();
                await ConnectCurrentCameraAsync(CancellationToken.None);
                if (_nanoRevision != revision) return;
                var frame = await _camera.AcquireForInspectionAsync(CancellationToken.None);
                if (_nanoRevision != revision) return;
                NanoPreview = frame.Pixels ?? new BitmapImage(new Uri(frame.FilePath, UriKind.Absolute));
                OnPropertyChanged(nameof(NanoPreview));
                ShowNanoMessage($"Vista previa · {NanoPreview.PixelWidth} × {NanoPreview.PixelHeight} px");
                await DisplayCaptureAsync(frame, CancellationToken.None);
            }
            catch (Exception ex)
            {
                if (_nanoRevision == revision) ShowNanoMessage(CameraStatus.Contains(ex.Message) ? "" : ex.Message);
                GuiLog.Error("[camera-nano] Preview failed", ex);
            }
            finally { _cameraGate.Release(); }
        }
    }
}
