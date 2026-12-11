import threading
from types import SimpleNamespace

import numpy as np

from backend import patchcore


def test_block_search_preserves_roi_and_patch_order_with_bounded_threads(monkeypatch):
    sizes = [256, 512, 1024, 256, 768, 1024]
    calls = []
    lock = threading.Lock()

    class Index:
        def __init__(self, value):
            self.value = value

        def search(self, queries, k):
            with lock:
                calls.append((self.value, len(queries), threading.get_ident()))
            distances = (queries[:, :1] + self.value) ** 2
            return distances, None

    monkeypatch.setattr(patchcore, "faiss", SimpleNamespace(IndexFlatL2=Index, omp_set_num_threads=lambda _: None))
    rng = np.random.default_rng(42)
    pairs = [(patchcore.PatchCoreMemory(np.ones((1, 3)), Index(i)), rng.random((size, 3)))
             for i, size in enumerate(sizes)]
    expected = [memory.knn_min_dist(query) for memory, query in pairs]
    calls.clear()
    results = patchcore.search_inspection_blocks(pairs)
    for result, baseline in zip(results, expected, strict=True):
        np.testing.assert_array_equal(result, baseline)
    assert sorted((roi, count) for roi, count, _ in calls) == [
        (i, size // 4) for i, size in enumerate(sizes) for _ in range(4)]
    assert len({thread for _, _, thread in calls}) <= 8

    memory, query = pairs[0]
    memory._faiss_gpu_res = object()
    assert patchcore.search_inspection_blocks([(memory, query)]) == [None]
    memory._faiss_gpu_res = None
    assert patchcore.search_inspection_blocks([(memory, query[:25])]) == [None]
