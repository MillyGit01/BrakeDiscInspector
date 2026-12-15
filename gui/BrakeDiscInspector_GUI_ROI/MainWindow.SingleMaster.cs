using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using BrakeDiscInspector_GUI_ROI.Util;
using OpenCvSharp;
using SWPoint = System.Windows.Point;

namespace BrakeDiscInspector_GUI_ROI;

public partial class MainWindow
{
    private int _masterRevision;

    private void SingleMasterSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_layout == null) return;
        if (_editingM1 || _editingM2 || _isDrawing || ViewModel?.IsBusy == true || ViewModel?.IsLayoutPersistenceLocked == true)
        {
            SingleMasterSwitch.IsChecked = _layout.SingleMaster;
            Snack("Finaliza la edición o inspección antes de cambiar de modo.");
            return;
        }
        _layout.SingleMaster = SingleMasterSwitch.IsChecked == true;
        ResetAnalysisMarks();
        RefreshMasterReference();
        TryPersistLayout();
        RedrawAllRois();
        UpdateRoiHud();
        if (!IsLayoutAutosaveEnabled()) Snack("Guarda la receta para conservar el modo seleccionado.");
    }

    private void RefreshMasterReference()
    {
        _masterRevision++;
        _mastersSeededForImage = false;
        ClearLastAcceptedAnchors("master-edit");
        InitializeFixedMastersBaseline("master-edit");
        _workflowViewModel?.SetMasterLayout(_layout);
        UpdateLayoutLoadedState(_layout, _currentLayoutFilePath);
        UpdateWizardState();
    }

    private async Task<bool> AnalyzeSingleMasterAsync(CancellationToken ct)
    {
        var layout = _layout;
        var frame = bgrFrame;
        var vm = _workflowViewModel;
        var revision = _masterRevision;
        bool Fail(string message)
        {
            _lastInspectionRepositioned = false;
            _lastDetectionAccepted = false;
            ResetAnalysisMarks();
            UpdateGlobalBadge(DiskStatusBadgeState.Error);
            Snack(message);
            GuiLog.Warn("[single-master] " + message);
            return false;
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            var missing = MasterRequirements.Missing(layout);
            if (missing.Length != 0) return Fail("Pendiente de configurar · " + missing);
            if (vm == null || frame == null || frame.Empty()) return Fail("Carga una imagen antes de analizar M1.");
            var options = GetEffectiveAnalyzeOptions();
            if (!options.UseLocalMatcher) return Fail("Activa el reconocimiento local en Ajuste fino.");
            using var gray = frame.Channels() == 1 ? frame.Clone() : frame.CvtColor(ColorConversionCodes.BGR2GRAY);
            var match = await vm.MatchSingleAsync(gray, layout, options, ct);
            ct.ThrowIfCancellationRequested();
            if (revision != _masterRevision || !ReferenceEquals(layout, _layout) ||
                !ReferenceEquals(frame, bgrFrame) || !layout.SingleMaster) return false;
            if (match == null) return Fail("No se pudo leer el patrón M1.");
            LogPatternSummary("M1", options.FeatureM1, options.ThrM1, match,
                match.Center.HasValue && match.Score >= options.ThrM1);
            if (match.Center is not { } center || !double.IsFinite(center.X) ||
                !double.IsFinite(center.Y) || match.Score < options.ThrM1)
                return Fail($"M1 no detectado · Puntuación {match.Score} · Umbral {options.ThrM1}");

            var detected = new SWPoint(center.X, center.Y);
            if (CollectSavedInspectionRois().Count > 0 &&
                !ApplyPlacementForAnchors(GetCurrentImageKey(), detected, default, "single-master"))
                return Fail("M1 detectado. Falta la referencia de las ROI de inspección.");
            EnterAnalysisView();
            _lastDetectionAccepted = true;
            _lastM1CenterPx = new OpenCvSharp.Point((int)Math.Round(center.X), (int)Math.Round(center.Y));
            _lastM2CenterPx = _lastMidCenterPx = null;
            RedrawOverlay();
            RedrawAnalysisCrosses();
            UpdateHeatmapOverlayLayoutAndClip();
            UpdateGlobalBadge((bool?)null);
            _state = MasterState.Ready;
            UpdateWizardState();
            Snack($"M1 detectado · Puntuación {match.Score} · Umbral {options.ThrM1}");
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            GuiLog.Error("[single-master] Analysis failed", ex);
            return Fail("Error al analizar M1 · " + ex.Message);
        }
    }
}
