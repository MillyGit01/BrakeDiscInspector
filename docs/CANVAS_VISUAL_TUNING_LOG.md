# Canvas Visual Tuning Log

## 2026-07-04

Scope: visual-only tuning for the main canvas overlays.

Files changed:
- `gui/BrakeDiscInspector_GUI_ROI/MainWindow.xaml`
- `gui/BrakeDiscInspector_GUI_ROI/MainWindow.xaml.cs`

Changes:
- Added local canvas overlay resources in `MainWindow.xaml`:
  - `CanvasOverlayPanelBrush`
  - `CanvasOverlayBorderBrush`
  - `CanvasOverlayButtonBrush`
  - `CanvasOverlayButtonHoverBrush`
  - `CanvasOverlayButtonPressedBrush`
  - `CanvasOverlayInkBrush`
  - `CanvasOverlayTrackBrush`
  - `CanvasOverlayTrackFillBrush`
  - `CanvasOverlayIconButtonStyle`
  - `CanvasOverlaySliderStyle`
- Replaced zoom HUD buttons from the global `IconOnlyButtonStyle` to the local `CanvasOverlayIconButtonStyle`.
- Replaced heatmap sliders with `CanvasOverlaySliderStyle` to remove the heavy blue slider thumb border.
- Made the object visibility HUD more compact:
  - Panel padding: `12` to `8`
  - Panel corner radius: `8` to `6`
  - Panel scale: `0.9375` to `0.9`
  - Row font: `12` to `10.5`
  - Row padding: `8,5,8,5` to `6,3,6,3`
  - Row border: `1.5` to `1`
  - Row width: `180..240` to `156..190`
  - Toggle size: `46x24` to `36x18`
  - Toggle knob: `18x18` to `12x12`
- Kept the change local to canvas overlays. ROI geometry, adorner classes, backend calls, and ROI export were not modified.

Revert notes:
- To restore the previous zoom look, switch the five zoom HUD buttons back to `IconOnlyButtonStyle`.
- To restore the previous sliders, remove `Style="{StaticResource CanvasOverlaySliderStyle}"` from `HeatmapScaleSlider` and `HeatmapOpacitySlider`.
- To restore the previous object visibility HUD, revert the compact sizing changes in `UpdateRoiHud`, `CreateHudVisibilityRow`, `CreateHudVisibilityToggle`, and `HudVisibilityToggleTemplate`.
