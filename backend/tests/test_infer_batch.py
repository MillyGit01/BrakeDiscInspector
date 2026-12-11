import json
import threading

import numpy as np
import pytest
from fastapi.testclient import TestClient

from .test_app_fastapi import _png_bytes, _reset_backend_state, app_mod


@pytest.fixture
def api(tmp_path, monkeypatch):
    _reset_backend_state(tmp_path, monkeypatch)
    calls = []
    events = []

    class Extractor:
        def extract(self, image):
            return np.array([[float(image[0, 0, 2])]]), (1, 1)

        def extract_batch(self, images):
            calls.append(len(images))
            return [self.extract(image) for image in images]

    class Engine:
        def __init__(self, extractor, memory, grid, **kwargs):
            self.extractor = extractor
            self.memory = memory

        def run(self, img, *, precomputed=None, threshold, shape, **params):
            features, grid = precomputed if precomputed is not None else self.extractor.extract(img)
            score = features.item() + self.memory + shape["offset"]
            return {
                "score": score, "token_shape": grid, "regions": [{"bbox": [1, 2, 3, 4]}],
                "heatmap_u8": np.full((2, 2), int(score), np.uint8), "timings_ms": {"encode": 0},
            }

    monkeypatch.setattr(app_mod, "_extractor", Extractor())
    monkeypatch.setattr(app_mod, "InferenceEngine", Engine)
    monkeypatch.setattr(app_mod, "diag_event", lambda event, **data: events.append((event, data)))
    def probe(*args):
        result = {"memory_exists": True, "index_exists": True}
        for kind in ("memory", "index", "calib"):
            result[f"expected_{kind}_path"] = str(tmp_path / kind)
        return result

    monkeypatch.setattr(app_mod, "probe_artifacts", probe)
    monkeypatch.setattr(app_mod, "_get_patchcore_memory_cached",
                        lambda *args, model_key, **kwargs: (int(model_key[-1]), (1, 1), {}))
    monkeypatch.setattr(app_mod, "_get_calib_cached",
                        lambda *args, model_key, **kwargs: {"threshold": 70.0 * int(model_key[-1])})
    return TestClient(app_mod.app), calls, events


def test_batch_matches_individual_with_shared_forward_and_distinct_models(api):
    client, calls, events = api
    fields = {"role_id": "Inspection", "recipe_id": "recipe-a", "mm_per_px": "0.2"}
    # Different crops, shapes and model routing keys catch accidental reuse of the first ROI.
    specs = [{"roi_id": f"roi-{i}", "model_key": f"model-{i}", "shape": {"offset": i}} for i in [3, 1, 2]]
    photos = [_png_bytes((100+i, 48, 73)) for i in range(len(specs))]
    individual = []
    for spec, photo in zip(specs, photos):
        response = client.post("/infer", data={**fields, **spec, "shape": json.dumps(spec["shape"])},
                               files={"image": ("roi.png", photo, "image/png")})
        assert response.status_code == 200, response.text
        individual.append(response.json())
    events.clear()
    result = client.post("/infer_batch", data={**fields, "items": json.dumps(specs)},
                         files=[("images", ("roi.png", photo, "image/png")) for photo in photos])
    assert result.status_code == 200, result.text
    items = result.json()["results"]
    assert len(items) == 3 and calls == [2, 1]
    for spec, one, grouped in zip(specs, individual, items):
        assert grouped.pop("roi_id") == spec["roi_id"]
        grouped.pop("request_id")
        one.pop("request_id")
        assert grouped == one
    per_roi = [data for event, data in events if event == "infer.response"]
    assert [r["roi_id"] for r in per_roi] == [s["roi_id"] for s in specs]
    assert all(r["batch_request_id"] == result.json()["request_id"] for r in per_roi)
    assert sum(event == "infer_batch.response" for event, _ in events) == 1


@pytest.mark.parametrize("threshold, expected_status", [(100.0, 200), (None, 400)])
def test_resident_batch_overlaps_forward_but_uses_current_calibration(api, monkeypatch, threshold, expected_status):
    client, _, events = api
    roi = "model-1"
    key = app_mod._cache_key("recipe-a", roi, "Inspection", roi)
    monkeypatch.setitem(app_mod._RESIDENT, key, object())
    monkeypatch.setattr(app_mod, "_GPU_NAME", "NVIDIA T600")
    started = threading.Event()
    validated = threading.Event()
    extract = app_mod._extractor.extract_batch

    def slow_forward(images):
        started.set()
        assert validated.wait(3)
        return extract(images)

    def verify(*_args):
        assert started.wait(3)
        validated.set()
        return ({"index_exists": True, "memory_exists": True}, (1, (1, 1), {}), {"threshold": threshold})

    monkeypatch.setattr(app_mod._extractor, "extract_batch", slow_forward)
    monkeypatch.setattr(app_mod, "_inspection_artifacts", verify)
    specs = [{"roi_id": roi, "shape": {"offset": 1}}]
    result = client.post("/infer_batch", data={"role_id": "Inspection", "recipe_id": "recipe-a",
                         "mm_per_px": "0.2", "items": json.dumps(specs)},
                         files=[("images", ("roi.png", _png_bytes(), "image/png"))])
    assert result.status_code == expected_status, result.text
    if threshold is None:
        assert result.json()["error"] == "calibration_missing"
        assert not any(event == "infer.response" for event, _ in events)
    else:
        assert result.json()["results"][0]["threshold"] == threshold


def test_bad_batch_reports_error_and_allows_sequential_retry(api, monkeypatch):
    client, _, events = api
    fields = {"role_id": "Inspection", "recipe_id": "recipe-a", "mm_per_px": "0.2"}
    png = _png_bytes()
    files = [("images", ("roi.png", png, "image/png"))] * 2
    specs = [{"roi_id": "model-1", "shape": {"offset": 1}}, {"roi_id": "model-2", "shape": {"offset": 2}}]
    mismatch = client.post("/infer_batch", data={**fields, "items": json.dumps(specs[:1])}, files=files)
    assert mismatch.status_code == 422

    def oom(_images):
        raise RuntimeError("CUDA out of memory")

    monkeypatch.setattr(app_mod._extractor, "extract_batch", oom)
    response = client.post("/infer_batch", data={**fields, "items": json.dumps(specs)}, files=files)
    assert response.status_code == 503
    assert not any(event == "infer.response" for event, _ in events)
    retry = client.post("/infer", data={**fields, **specs[0], "shape": '{"offset": 1}'},
                        files={"image": ("roi.png", png, "image/png")})
    assert retry.status_code == 200, retry.text
