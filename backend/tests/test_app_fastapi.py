import importlib.util
import io
import json
import os
import sys
import types
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from types import SimpleNamespace
from typing import Any, cast
from unittest.mock import patch

import numpy as np
from fastapi.testclient import TestClient
from PIL import Image

# --- Stubs to keep CI light -------------------------------------------------
# Avoid libGL dependency in CI (opencv-python-headless may not be installed)
if "cv2" not in sys.modules:  # pragma: no cover
    cv2_stub = types.ModuleType("cv2")

    def _imdecode(buf: np.ndarray, flags: int):  # type: ignore[override]
        pil = Image.open(io.BytesIO(buf.tobytes())).convert("RGB")
        return np.asarray(pil)[:, :, ::-1]

    def _imencode(ext: str, img: np.ndarray):  # type: ignore[override]
        out = io.BytesIO()
        Image.fromarray(img).save(out, format="PNG")
        return True, np.frombuffer(out.getvalue(), dtype=np.uint8)

    cv2_any = cast(Any, cv2_stub)
    cv2_any.IMREAD_COLOR = 1
    cv2_any.imdecode = _imdecode
    cv2_any.imencode = _imencode
    sys.modules["cv2"] = cv2_stub

# The API checks CUDA at startup and in /health, even with a stub extractor.
if importlib.util.find_spec("torch") is None:
    torch_stub = types.ModuleType("torch")
    cast(Any, torch_stub).cuda = SimpleNamespace(is_available=lambda: False)
    sys.modules["torch"] = torch_stub

# Lightweight stub for DinoV2 (avoid torch/timm in unit tests)
if "backend.features" not in sys.modules:  # pragma: no cover
    features_stub = types.ModuleType("backend.features")

    class _StubFeatures:
        def __init__(self, *_, **__):
            self.device = "cpu"
            self.model_name = "stub"
            self.input_size = 448
            self.patch = 14

        def extract(self, image):  # type: ignore[no-untyped-def]
            emb = np.ones((3, 4), dtype=np.float32)
            return emb, (2, 2)

        def get_metadata(self):
            return {"model_name": "stub"}

    features_any = cast(Any, features_stub)
    features_any.DinoV2Features = _StubFeatures
    sys.modules["backend.features"] = features_stub

os.environ.setdefault("BDI_REQUIRE_CUDA", "0")

from backend import app as app_mod


def _png_bytes(color=(120, 80, 200)) -> bytes:
    buf = io.BytesIO()
    Image.new("RGB", (32, 24), color=color).save(buf, format="PNG")
    return buf.getvalue()


def _reset_backend_state(tmp_path, monkeypatch):
    # Ensure store points to temp dir and caches are clean between tests
    monkeypatch.setattr(app_mod, "MODELS_DIR", tmp_path)
    monkeypatch.setattr(app_mod, "store", app_mod.ModelStore(tmp_path))
    if hasattr(app_mod, "_MEM_CACHE"):
        app_mod._MEM_CACHE.clear()
    if hasattr(app_mod, "_CALIB_CACHE"):
        app_mod._CALIB_CACHE.clear()
    app_mod._RESIDENT.clear()


def test_resident_roi_tracks_replaced_or_deleted_artifacts(tmp_path, monkeypatch):
    _reset_backend_state(tmp_path, monkeypatch)
    paths = {kind: tmp_path / kind for kind in ("memory", "index", "calib")}
    for path in paths.values():
        path.write_text("1")
    calls = []

    def probe(*args):
        calls.append(args)
        result = {}
        for kind, path in paths.items():
            result[f"expected_{kind}_path"] = str(path)
            result[f"resolved_{kind}_path"] = str(path) if path.exists() else None
        return result

    monkeypatch.setattr(app_mod, "probe_artifacts", probe)
    monkeypatch.setattr(app_mod, "_get_patchcore_memory_cached", lambda *a, **k: (1, (1, 1), {}))
    monkeypatch.setattr(app_mod, "_get_calib_cached", lambda *a, **k: (
        {"threshold": int(paths["calib"].read_text())} if paths["calib"].exists() else None))
    args = ("Inspection", "inspection-1", "recipe", "model")
    assert app_mod._inspection_artifacts(*args)[2]["threshold"] == 1
    assert app_mod._inspection_artifacts(*args)[2]["threshold"] == 1
    assert len(calls) == 1
    paths["calib"].write_text("12")
    assert app_mod._inspection_artifacts(*args)[2]["threshold"] == 12
    paths["calib"].unlink()
    assert app_mod._inspection_artifacts(*args)[2] is None
    assert len(calls) == 3


def test_simultaneous_dataset_saves_keep_images_and_metadata(tmp_path):
    store = app_mod.ModelStore(tmp_path)
    images = [b"first image", b"second image", b"third image"]
    extensions = [".png", ".jpg", ".png"]

    def save(image, extension):
        path = store.save_dataset_image("Master", "Pattern", "ok", image, extension)
        store.save_dataset_meta("Master", "Pattern", "ok", path.name, {"filename": path.name})
        return path

    with patch("backend.storage.datetime") as clock:
        clock.now.return_value = datetime(2026, 1, 1)
        with ThreadPoolExecutor(max_workers=len(images)) as pool:
            paths = list(pool.map(save, images, extensions))

    assert len({path.stem for path in paths}) == len(images)
    assert [path.read_bytes() for path in paths] == images
    for path in paths:
        assert store.load_dataset_meta("Master", "Pattern", "ok", path.name) == {"filename": path.name}


def test_fit_ok_persists_memory(tmp_path, monkeypatch):
    client = TestClient(app_mod.app)

    class DummyExtractor:
        def extract(self, image):
            emb = np.ones((3, 4), dtype=np.float32)
            return emb, (2, 2)

    monkeypatch.setattr(app_mod, "_extractor", DummyExtractor())

    def fake_build(embeddings, coreset_rate=0.02, seed=0):
        return SimpleNamespace(emb=np.ones((2, embeddings.shape[1]), dtype=np.float32), index=None)

    monkeypatch.setattr(app_mod.PatchCoreMemory, "build", staticmethod(fake_build))

    _reset_backend_state(tmp_path, monkeypatch)

    for _ in range(10):
        app_mod.store.save_dataset_image("Master", "Pattern", "ok", _png_bytes(), ".png", recipe_id="default")

    data = {
        "role_id": "Master",
        "roi_id": "Pattern",
        "mm_per_px": "0.25",
        "memory_fit": "false",
        "use_dataset": "true",
    }

    resp = client.post("/fit_ok", data=data)
    assert resp.status_code == 200, resp.text
    payload = resp.json()
    assert payload["n_embeddings"] == 30
    assert payload["coreset_size"] == 2
    assert payload["token_shape"] == [2, 2]

    mem_path = app_mod.store.resolve_memory_path_existing("Master", "Pattern", recipe_id="default", model_key="Pattern")
    assert mem_path is not None and mem_path.exists(), "memory file should be saved"


def test_fit_ok_requires_min_ok_samples(tmp_path, monkeypatch):
    client = TestClient(app_mod.app)

    class DummyExtractor:
        def extract(self, image):
            emb = np.ones((3, 4), dtype=np.float32)
            return emb, (2, 2)

    monkeypatch.setattr(app_mod, "_extractor", DummyExtractor())

    _reset_backend_state(tmp_path, monkeypatch)

    for _ in range(9):
        app_mod.store.save_dataset_image("Master", "Pattern", "ok", _png_bytes(), ".png", recipe_id="default")

    data = {
        "role_id": "Master",
        "roi_id": "Pattern",
        "mm_per_px": "0.25",
        "memory_fit": "false",
        "use_dataset": "true",
    }

    resp = client.post("/fit_ok", data=data)
    assert resp.status_code == 400, resp.text
    payload = resp.json()
    assert "Insufficient OK samples" in payload.get("error", "")


def test_fit_ok_mm_per_px_mismatch_returns_conflict(tmp_path, monkeypatch):
    client = TestClient(app_mod.app)
    _reset_backend_state(tmp_path, monkeypatch)

    meta = json.dumps({"mm_per_px": 0.2})
    data = {"role_id": "Master", "roi_id": "Pattern", "metas": meta}
    files = [("images", ("sample.png", _png_bytes(), "image/png"))]
    resp = client.post("/datasets/ok/upload", data=data, files=files)
    assert resp.status_code == 200, resp.text

    fit_data = {
        "role_id": "Master",
        "roi_id": "Pattern",
        "mm_per_px": "0.25",
        "use_dataset": "true",
    }
    resp = client.post("/fit_ok", data=fit_data)
    assert resp.status_code == 409, resp.text
    body = resp.json()
    detail = body.get("detail", {})
    assert "mm_per_px mismatch" in detail.get("error", "")


def test_calibrate_ng_persists_file(tmp_path, monkeypatch):
    client = TestClient(app_mod.app)
    _reset_backend_state(tmp_path, monkeypatch)

    payload = {
        "role_id": "Master",
        "roi_id": "Pattern",
        "mm_per_px": 0.2,
        "ok_scores": [10.0, 11.0, 13.0],
        "ng_scores": [22.0],
        "score_percentile": 99,
        "area_mm2_thr": 1.0,
    }

    resp = client.post("/calibrate_ng", json=payload)
    assert resp.status_code == 200, resp.text
    body = resp.json()
    assert "threshold" in body and isinstance(body["threshold"], float)

    calib_path = app_mod.store.resolve_calib_path_existing("Master", "Pattern", recipe_id="default", model_key="Pattern")
    assert calib_path is not None and calib_path.exists(), "calibration file should be created"


def test_calibrate_ng_accepts_null_ng_scores(tmp_path, monkeypatch):
    client = TestClient(app_mod.app)
    _reset_backend_state(tmp_path, monkeypatch)

    payload = {
        "role_id": "Master",
        "roi_id": "Pattern",
        "mm_per_px": 0.2,
        "ok_scores": [10.0, 11.0, 13.0],
        "ng_scores": None,  # <-- regression: GUI can send null
        "score_percentile": 99,
        "area_mm2_thr": 1.0,
    }

    resp = client.post("/calibrate_ng", json=payload)
    assert resp.status_code == 200, resp.text
    body = resp.json()
    assert "threshold" in body and isinstance(body["threshold"], float)


def test_reject_last_recipe_header_health():
    client = TestClient(app_mod.app)
    r = client.get("/health", headers={"X-Recipe-Id": "last"})
    assert r.status_code == 400
    body = r.json()
    assert "detail" in body
    assert "error" in body["detail"]
    assert "reserved" in body["detail"]["error"].lower()


def test_reject_last_recipe_payload_calibrate_ng():
    client = TestClient(app_mod.app)
    payload = {"recipe_id": "last", "reason": "test"}
    r = client.post("/calibrate_ng", json=payload)
    assert r.status_code == 400
    body = r.json()
    # calibrate_ng uses JSONResponse for bad_request path
    # depending on whether exception is raised before entering try, it may be detail-based.
    if "detail" in body:
        assert "reserved" in body["detail"]["error"].lower()
    else:
        assert "reserved" in body["error"].lower()
