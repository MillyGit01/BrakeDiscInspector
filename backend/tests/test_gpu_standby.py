import threading
import time

from backend.gpu_standby import InspectionGpuStandby


def test_standby_requires_a_live_inspector_and_yields_to_requests(monkeypatch):
    standby = InspectionGpuStandby()
    pulse = threading.Event()
    monkeypatch.setattr(standby, "_make_pulse_step", lambda: pulse.set)
    monkeypatch.setattr(standby, "_lease_seconds", 0.3)
    monkeypatch.setattr(standby, "_interval_seconds", 0.01)
    standby.start()
    try:
        assert standby.status == "idle"
        assert not pulse.wait(0.03)
        with standby.foreground():
            with standby.foreground():
                standby.renew()
                assert standby.status == "armed"
            assert not pulse.wait(0.04)
        assert pulse.wait(1)
        deadline = time.monotonic() + 2
        while standby.status == "armed" and time.monotonic() < deadline:
            time.sleep(0.01)
        assert standby.status == "idle"
        pulse.clear()
        assert not pulse.wait(0.04)
        standby.renew()
        assert pulse.wait(1)
    finally:
        standby.close()


def test_standby_interrupts_burst_when_inspection_arrives(monkeypatch):
    standby = InspectionGpuStandby()
    first_step = threading.Event()
    finish_step = threading.Event()
    second_step = threading.Event()

    def step():
        if first_step.is_set():
            second_step.set()
        else:
            first_step.set()
            finish_step.wait(timeout=2)

    monkeypatch.setattr(standby, "_make_pulse_step", lambda: step)
    monkeypatch.setattr(standby, "_interval_seconds", 0.01)
    standby.start()
    try:
        standby.renew()
        assert first_step.wait(1)
        with standby.foreground():
            finish_step.set()
            assert not second_step.wait(0.05)
        assert second_step.wait(1)
    finally:
        finish_step.set()
        standby.close()
