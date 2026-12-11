from __future__ import annotations

from collections.abc import Sequence
from concurrent.futures import ThreadPoolExecutor
from typing import Any

import numpy as np

try:
    import faiss
except (ImportError, OSError, RuntimeError, ValueError):
    faiss = None


def _init_search_worker() -> None:
    # Each worker searches a different slice. Avoid an additional OpenMP team per slice.
    faiss.omp_set_num_threads(1)


_BLOCKS_PER_ROI = 4
_SEARCH_POOL = ThreadPoolExecutor(max_workers=8, initializer=_init_search_worker, thread_name_prefix="patchcore")


def _flat_l2_distances(index, normalized: np.ndarray) -> np.ndarray:
    distances, _ = index.search(normalized, 1)
    return np.sqrt(np.maximum(distances[:, 0], 0.0))


def has_faiss() -> bool:
    return faiss is not None


NearestNeighbors = None  # type: ignore[assignment]
_HAS_SKLEARN = False
_SKLEARN_IMPORT_ATTEMPTED = False


def _get_sklearn_neighbors():
    global NearestNeighbors, _HAS_SKLEARN, _SKLEARN_IMPORT_ATTEMPTED
    if _SKLEARN_IMPORT_ATTEMPTED:
        return NearestNeighbors
    _SKLEARN_IMPORT_ATTEMPTED = True
    try:
        from sklearn.neighbors import NearestNeighbors as SklearnNearestNeighbors
    except (ImportError, OSError, RuntimeError, ValueError):
        _HAS_SKLEARN = False
        return None
    NearestNeighbors = SklearnNearestNeighbors
    _HAS_SKLEARN = True
    return NearestNeighbors


def l2_normalize(x: np.ndarray, eps: float = 1e-8) -> np.ndarray:
    n = np.linalg.norm(x, axis=1, keepdims=True) + eps
    return x / n


def kcenter_greedy(E: np.ndarray, m: int, seed: int = 0) -> np.ndarray:
    """Coreset k-center greedy sobre embeddings ya normalizados."""
    rng = np.random.default_rng(seed)
    n = E.shape[0]
    if m >= n:
        return np.arange(n, dtype=np.int64)
    c0 = int(rng.integers(0, n))
    centers = [c0]
    d = np.linalg.norm(E - E[c0], axis=1)
    for _ in range(1, m):
        i = int(np.argmax(d))
        centers.append(i)
        di = np.linalg.norm(E - E[i], axis=1)
        d = np.minimum(d, di)
    return np.array(centers, dtype=np.int64)


class PatchCoreMemory:
    def __init__(self, embeddings: np.ndarray, index=None, coreset_rate: float | None = None):
        self.emb = embeddings.astype(np.float32, copy=False)
        self.index = index
        self.nn = None
        self.coreset_rate = coreset_rate
        self._faiss_gpu_res: Any | None = None
        if index is None:
            if faiss is not None:

                index = faiss.IndexFlatL2(self.emb.shape[1])
                index.add(self.emb)
                self.index = index
            else:
                nn_cls = _get_sklearn_neighbors()
                if nn_cls is not None:
                    self.nn = nn_cls(n_neighbors=1, algorithm="auto", metric="euclidean")
                    self.nn.fit(self.emb)
                else:
                    raise RuntimeError("PatchCoreMemory not fitted: missing kNN index (FAISS/sklearn).")

    @staticmethod
    def build(embeddings: np.ndarray, coreset_rate: float = 0.02, seed: int = 0) -> PatchCoreMemory:
        E = l2_normalize(embeddings.astype(np.float32, copy=False))
        n = E.shape[0]
        m = max(1, int(np.ceil(n * coreset_rate)))
        idx = kcenter_greedy(E, m, seed=seed)
        C = E[idx]
        if faiss is not None:
            index = faiss.IndexFlatL2(C.shape[1])
            index.add(C)
            return PatchCoreMemory(C, index=index, coreset_rate=coreset_rate)
        else:
            return PatchCoreMemory(C, index=None, coreset_rate=coreset_rate)

    def knn_min_dist(self, query: np.ndarray) -> np.ndarray:
        Q = l2_normalize(query.astype(np.float32, copy=False))
        if self.index is None and self.nn is None:
            raise RuntimeError("PatchCoreMemory not fitted: missing kNN index (FAISS/sklearn).")
        if self.index is not None:
            return _flat_l2_distances(self.index, Q)
        else:
            assert self.nn is not None
            d, _ = self.nn.kneighbors(Q, n_neighbors=1, return_distance=True)
            return d[:, 0]


def search_inspection_blocks(queries: Sequence[tuple[PatchCoreMemory, np.ndarray]]) -> list[np.ndarray | None]:
    """Queue all eligible CPU searches before waiting. None selects the original search for that ROI."""
    pending = []
    try:
        for memory, query in queries:
            # Keep short or irregular grids on their existing FAISS kernel. Equal 64-row-aligned
            # blocks avoid changing BLAS tail handling on the inspection grids validated here.
            if (faiss is None or not isinstance(memory, PatchCoreMemory)
                    or type(memory.index) is not faiss.IndexFlatL2 or memory._faiss_gpu_res is not None
                    or len(query) == 0 or len(query) % (_BLOCKS_PER_ROI * 64)):
                pending.append([])
                continue
            normalized = l2_normalize(query.astype(np.float32, copy=False))
            blocks = []
            pending.append(blocks)
            for block in np.split(normalized, _BLOCKS_PER_ROI):
                blocks.append(_SEARCH_POOL.submit(_flat_l2_distances, memory.index, block))
        return [np.concatenate([job.result() for job in blocks]) if blocks else None for blocks in pending]
    finally:
        for blocks in pending:
            for job in blocks:
                job.cancel()
