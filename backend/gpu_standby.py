"""Keep the lab T600 responsive between acquisitions while an inspector is polling."""
from __future__ import annotations

import logging
import threading
import time
from collections.abc import Callable, Iterator
from contextlib import contextmanager

log = logging.getLogger(__name__)


class InspectionGpuStandby:
    # The GUI polls /health every two seconds. A missed poll should not cool the device.
    _lease_seconds = 8.0
    _interval_seconds = 0.45
    _steps_per_pulse = 6

    def __init__(self) -> None:
        self._changed = threading.Condition()
        self._lease_end = 0.0
        self._next_pulse = 0.0
        self._foreground = 0
        self._stopping = False
        self._failed = False
        self._thread = threading.Thread(target=self._run, name="inspection-gpu-standby", daemon=True)

    def start(self) -> None:
        self._thread.start()

    def close(self) -> None:
        with self._changed:
            self._stopping = True
            self._changed.notify_all()
        self._thread.join()

    def renew(self) -> None:
        with self._changed:
            self._lease_end = time.monotonic() + self._lease_seconds
            self._changed.notify()

    @property
    def status(self) -> str:
        with self._changed:
            if self._failed:
                return "unavailable"
            return "armed" if time.monotonic() < self._lease_end else "idle"

    @contextmanager
    def foreground(self) -> Iterator[None]:
        with self._changed:
            self._foreground += 1
        try:
            yield
        finally:
            with self._changed:
                self._foreground -= 1
                self._next_pulse = time.monotonic() + self._interval_seconds
                self._changed.notify()

    def _wait_for_pulse(self) -> bool:
        with self._changed:
            while not self._stopping:
                now = time.monotonic()
                if self._foreground or now >= self._lease_end:
                    self._changed.wait()
                elif now < self._next_pulse:
                    self._changed.wait(timeout=min(self._next_pulse, self._lease_end) - now)
                else:
                    return True
            return False

    @staticmethod
    def _make_pulse_step() -> Callable[[], None]:
        # Only synthetic, persistent FP32 buffers. Synchronize this stream alone so
        # at most one short multiply can overlap an arriving inspection request.
        import torch

        stream = torch.cuda.Stream()
        with torch.cuda.stream(stream):
            operand = torch.full((2048, 2048), 0.125, dtype=torch.float32, device="cuda")
            result = torch.empty_like(operand)

        def step() -> None:
            with torch.cuda.stream(stream):
                torch.mm(operand, operand, out=result)
                stream.synchronize()

        return step

    def _run(self) -> None:
        step = None
        try:
            while self._wait_for_pulse():
                if step is None:
                    step = self._make_pulse_step()
                for _ in range(self._steps_per_pulse):
                    with self._changed:
                        if self._stopping or self._foreground or time.monotonic() >= self._lease_end:
                            break
                    step()
                with self._changed:
                    self._next_pulse = time.monotonic() + self._interval_seconds
        except Exception:
            # Standby is optional. Leave the inference service available on failure.
            with self._changed:
                self._failed = True
            log.exception("T600 inspection standby stopped")
