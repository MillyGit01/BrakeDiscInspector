# PLC_1 no-CIFX + encoder notes

This export variant removes the active PLC logic dependency on the old CIFX camera I/O tags and routes the camera handshake through the existing DB150/DB151 map used by BrakeDiscInspector.

## Main changes

- Camera trigger Cam1 now writes `PLC_PC.TriggerAck_Cam1_obsolete` because that member maps to `DB151.DBX1.0`, the bit currently decoded by the GUI as `StartInspection`.
- Camera completion Cam1 now reads `PC_PLC.Trigger2`, the GUI bit `DB150.DBX1.1` written when BDI finishes inspection.
- Camera result/error for the AutoCam1 FB now uses `PC_PLC.ALARMA` instead of the removed CIFX acquisition-error input.
- Cam2 completion is redirected to `PC_PLC."ESTACION 2 FINALIZADO"` and Cam2 trigger to `PLC_PC.TriggerAck_Cam2`.
- `Cortex_Ready` alarm logic is neutralized with `AlwaysFALSE` / `AlwaysTRUE` so the removed CIFX/Cortex path does not raise a permanent camera communication alarm.
- Encoder raw value is now a `DInt` tag at `%ID1000`.
- `FC_Diag_AutoCam1_360` owns the position conversion to avoid editing the imported LAD network:
  `Posición_Actual = DINT_TO_REAL(Encoder) / PulsosPorVuelta * 360.0`.
- The old LAD network `Conversión de pulsos en Grados` in `01_Movimiento_Giro` is intentionally empty; keep it that way while commissioning.
- Manual rotate `PC_PLC.GIRO` bypasses the encoder target-position comparison. Automatic rotate from `FB_AutoCam1_360_DB.CmdGiro` still uses `Posición_Actual <= Angulo_Objetivo`.
- Manual rotate now applies `DB_Movimiento_Giro.Velocidad_Manual_Default` when `PC_PLC.GIRO` is active, AutoCam1 is not active, and the GUI/HMI speed is zero. This fixes the GUI `RotateCommand` path where BDI writes the boolean DB150 bytes but does not write the old speed byte.
- `DB_Diag_AutoCam1_360` now includes rotate diagnostics:
  `PcGiroCommand`, `ManualSpeedFallbackActive`, `RotateNoSpeed`, `CntPcGiroRise`, `CntPcGiroFall`, `CntManualSpeedFallbackRise`.
- Added manual commissioning fields inside the existing `DB_Diag_AutoCam1_360` (`DB8`). When `ManualTestEnable = TRUE`, `FC_Diag_AutoCam1_360` copies:
  `ManualTestRun -> PC_PLC.GIRO`, `ManualTestSpeedByte -> PC_PLC.Velocidad`, `ManualTestAngleDeg -> PC_PLC.GiroPinza`, `ManualTestResetFaults -> DB_Movimiento_Giro.Reset_Fallos`, and optionally keeps `DB_Movimiento_Giro.SinEncoder = TRUE`.
- Added `WATCH_ROTATE_DIAGNOSTICS.md` with a step-by-step TIA watch table for manual movement diagnosis.
- Added `Watch and force tables/Turning_Diag.*` with copy/paste variables for TIA Portal and a focused encoder/turning commissioning guide.
- Added `FC_CellCycle` + `DB_CellCycle` as a first robot/table/camera cycle layer. See `CELL_CYCLE.md`.
- Moved `EV_pinza_abrir` to `%Q4.0` for the ROHM gripper release valve.
- AutoCam1 automatic rotation now uses 90 degrees at speed 100 for commissioning.

## Values to validate in TIA

- Set `DB_Movimiento_Giro.PulsosPorVuelta = 2048.0` for the SICK DBS60E 2048 ppr encoder, unless the table mechanics require a measured ratio correction.
- Set `DB_Movimiento_Giro.Velocidad_Manual_Default` to a safe manual test speed. It defaults to `100`, matching the existing slow speed value.
- Set `DB_Movimiento_Giro.SinEncoder = false` when the encoder is validated.
- Confirm in a watch table that `%ID1000` / `Encoder` increments in the expected direction before enabling automatic rotation.
- For `RotateCommand` testing, watch:
  `PC_PLC.GIRO`, `DB_Diag_AutoCam1_360.PcGiroCommand`, `DB_Movimiento_Giro.Marcha`, `DB_Movimiento_Giro.Velocidad_Pantalla`, `DB_Movimiento_Giro.Velocidad_Consigna`, `Speed_Setpoint`, `Control_Word`, `Status_Word`, `DB_Alarmas.Error_Variador`, and `DB_Alarmas.Warning_Variador`.
- For direct TIA manual testing, use `DB_Diag_AutoCam1_360`:
  set `ManualTestEnable=TRUE`, `ManualTestForceSinEncoder=TRUE`, `ManualTestSpeedByte=100`, `ManualTestDefaultSpeed=100`, then toggle `ManualTestRun`.
  Stop by setting `ManualTestRun=FALSE` before disabling `ManualTestEnable`.
- Remove the physical `cifxrepns` device from Devices & Networks manually if it still exists in the TIA hardware configuration.
