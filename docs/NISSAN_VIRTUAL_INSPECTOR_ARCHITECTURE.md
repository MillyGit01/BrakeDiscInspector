# NISSAN Virtual Inspector - Architecture Diagram

This diagram summarizes the current service architecture of the application:

![NISSAN Virtual Inspector architecture](NISSAN_VIRTUAL_INSPECTOR_ARCHITECTURE.svg)

## Main responsibilities

- **WPF GUI:** source of truth for ROI geometry, layouts, canonical ROI export, canvas visualization, batch inspection and communications orchestration.
- **FastAPI backend:** source of truth for datasets, model artifacts, calibration and inference.
- **AI pipeline:** PatchCore + DINOv2 embeddings, FAISS index, anomaly score, threshold and NG heatmap.
- **PLC layer:** Siemens S7-1200 via S7.NetPlus, DB150 PC-to-PLC, DB151 PLC-to-PC, plus Emulating mode.
- **Camera layer:** Folder provider for testing, FLIR Blackfly S through Spinnaker, and Cognex placeholder.
- **Persistence:** layout files, recipe folders, OK/NG datasets, model artifacts, appsettings and logs.

## Key boundaries

- The GUI crops and rotates ROIs; the backend never re-crops the original image.
- Backend inference decisions are authoritative unless a GUI threshold override is explicitly enabled.
- Inspection ROI geometry is locked after a dataset exists; master ROIs remain editable.
