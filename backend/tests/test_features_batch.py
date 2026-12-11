import importlib.util
from pathlib import Path
from unittest.mock import patch

import numpy as np
import pytest


@pytest.fixture
def make_extractor(monkeypatch):
    # The API tests install a stub under backend.features in a lightweight CI run.
    # Load the real implementation privately when the vision dependencies are available.
    torch = pytest.importorskip("torch")
    nn = pytest.importorskip("torch.nn")
    timm = pytest.importorskip("timm")
    spec = importlib.util.spec_from_file_location(
        "vision_batch_test_features", Path(__file__).resolve().parents[1] / "features.py"
    )
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)

    class Model(nn.Module):
        def __init__(self):
            super().__init__()
            self.pos_embed = nn.Parameter(torch.arange(15.0).reshape(1, 5, 3))
            self.forward_count = 0

        def tokens(self, x):
            self.forward_count += 1
            x = nn.functional.avg_pool2d(x, 2).flatten(2).transpose(1, 2)
            return x + self.pos_embed[:, 1:]

        def forward_features(self, x):
            return {"x_norm_patchtokens": self.tokens(x)}

        def get_intermediate_layers(self, x, indices):
            tokens = self.tokens(x)
            return tuple(tokens + index for index in indices)

    monkeypatch.setattr(timm, "create_model", lambda *args, **kwargs: Model())
    return lambda **options: module.DinoV2Features(device="cpu", patch_size=2, **options)


@pytest.mark.parametrize("out_indices", [[], [0, 1]])
@pytest.mark.parametrize("pool", ["none", "mean"])
def test_batch_preserves_every_roi_and_runs_one_forward(make_extractor, out_indices, pool):
    extractor = make_extractor(input_size=8, out_indices=out_indices, pool=pool)
    images = [np.full((6, 8, 3), 27, np.uint8), np.full((8, 5, 3), 201, np.uint8)]
    singles = [extractor.extract(img) for img in images]
    cached = extractor.model.pos_embed
    extractor.model.forward_count = 0
    with patch.object(extractor, "_prepare_input_size", wraps=extractor._prepare_input_size) as prepare:
        batch = extractor.extract_batch(images)

    assert prepare.call_count == extractor.model.forward_count == 1
    assert extractor.model.pos_embed is cached
    assert len(batch) == 2
    assert not np.array_equal(batch[0][0], batch[1][0])
    for (tokens, grid), (reference, expected_grid) in zip(batch, singles, strict=True):
        assert grid == expected_grid == (4, 4)
        assert tokens.shape[0] == (1 if pool == "mean" else 16)
        np.testing.assert_array_equal(tokens, reference)


def test_grid_cache_rebuilds_from_original_for_new_shape_and_dtype(make_extractor):
    extractor = make_extractor(input_size=0, dynamic_input=True, out_indices=[])
    landscape = np.zeros((4, 6, 3), dtype=np.uint8)
    portrait = np.zeros((6, 4, 3), dtype=np.uint8)
    batch = extractor.extract_batch([landscape, portrait, landscape])
    assert [grid for _, grid in batch] == [(2, 3), (3, 2), (2, 3)]
    np.testing.assert_array_equal(batch[0][0], batch[2][0])
    assert extractor.model.forward_count == 3

    extractor.model.double()
    extractor.extract(landscape)
    expected = make_extractor(input_size=0, dynamic_input=True, out_indices=[])
    expected.model.double()
    expected.extract(landscape)
    np.testing.assert_array_equal(extractor.model.pos_embed.numpy(), expected.model.pos_embed.numpy())
