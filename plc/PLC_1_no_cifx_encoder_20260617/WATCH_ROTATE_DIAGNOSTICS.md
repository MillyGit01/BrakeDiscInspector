# Rotate diagnostics watch table

Use this table in TIA Portal to test the table rotation step by step.

## Manual command fields

Create or update a watch table with these variables first:

| Variable | Type | Action |
|---|---|---|
| `"DB_Diag_AutoCam1_360".ManualTestEnable` | Bool | Set `TRUE` to let this DB control manual rotate. |
| `"DB_Diag_AutoCam1_360".ManualTestRun` | Bool | Set `TRUE` to rotate, `FALSE` to stop. |
| `"DB_Diag_AutoCam1_360".ManualTestSpeedByte` | Byte | Start with `100` (`16#64` if displayed as hex). |
| `"DB_Diag_AutoCam1_360".ManualTestDefaultSpeed` | UInt | Start with `100`. |
| `"DB_Diag_AutoCam1_360".ManualTestAngleDeg` | UDInt | Start with `90`. Only relevant for angle/time logic. |
| `"DB_Diag_AutoCam1_360".ManualTestForceSinEncoder` | Bool | Keep `TRUE` while diagnosing manual movement. |
| `"DB_Diag_AutoCam1_360".ManualTestResetFaults` | Bool | Pulse `TRUE` briefly to reset drive/PLC faults. |

## Manual command feedback

Watch these variables while testing:

| Variable | Expected |
|---|---|
| `"DB_Diag_AutoCam1_360".ManualTestApplied` | `TRUE` when `ManualTestEnable=TRUE`. |
| `"DB_Diag_AutoCam1_360".ManualTestDiagCode` | `100` while applied, `101` when run rises, `102` when run falls. |
| `"DB_Diag_AutoCam1_360".ManualTestApplyCounter` | Should increment while `ManualTestEnable=TRUE`; proves diagnostic FC is running. |
| `"DB_Diag_AutoCam1_360".ManualTestRunRiseCounter` | Increments when `ManualTestRun` goes `FALSE -> TRUE`. |
| `"DB_Diag_AutoCam1_360".ManualTestRunFallCounter` | Increments when `ManualTestRun` goes `TRUE -> FALSE`. |
| `"DB_Diag_AutoCam1_360".ManualTestEffectiveRun` | Should follow `PC_PLC.GIRO`. |
| `"DB_Diag_AutoCam1_360".ManualTestEffectiveSpeedByte` | Should follow `PC_PLC.Velocidad`. |
| `"DB_Diag_AutoCam1_360".ManualTestEffectiveDefaultSpeed` | Should match `DB_Movimiento_Giro.Velocidad_Manual_Default`. |

## Existing movement diagnostics

Add these existing variables:

| Variable | Meaning |
|---|---|
| `"PC_PLC".GIRO` | Manual rotate command consumed by `01_Movimiento_Giro`. |
| `"PC_PLC".Velocidad` | HMI speed byte. |
| `"PC_PLC".GiroPinza` | HMI/manual angle command. |
| `"DB_Movimiento_Giro".SinEncoder` | Keep `TRUE` for timed manual test. |
| `"DB_Movimiento_Giro".Marcha` | Should become `TRUE` when movement logic starts. |
| `"DB_Movimiento_Giro".Velocidad_Pantalla` | Speed after HMI/manual selection. |
| `"DB_Movimiento_Giro".Velocidad_Consigna` | Final drive speed setpoint before Altivar block. |
| `"DB_Movimiento_Giro".Velocidad_Manual_Default` | Fallback manual speed. |
| `"reset"` | Global reset source. Modify `TRUE` briefly, then `FALSE`, to request a one-scan encoder reset pulse. |
| `"DB_Movimiento_Giro".Reset_Fallos` | Reset drive/PLC faults. |
| `"Encoder"` | HSC raw count as `DInt` at `%ID1000`. |
| `"DB_Movimiento_Giro".Posición_Actual` | Degrees computed in `FC_Diag_AutoCam1_360`, not in the old LAD conversion network. |
| `"DB_Alarmas".Error_Variador` | Drive fault flag. |
| `"DB_Alarmas".Warning_Variador` | Drive warning flag. |
| `"Control_Word"` | Output word to Altivar at `%QW108`. |
| `"Speed_Setpoint"` | Output speed setpoint at `%QW110`. |
| `"Status_Word"` | Input status word from Altivar at `%IW580`. |
| `"Actual_Speed"` | Input actual speed from Altivar at `%IW582`. |

## Test sequence

1. Set `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE`.
2. Set `"DB_Diag_AutoCam1_360".ManualTestSpeedByte = 100` (`16#64` if displayed as hex).
3. Set `"DB_Diag_AutoCam1_360".ManualTestDefaultSpeed = 100`.
4. Set `"DB_Diag_AutoCam1_360".ManualTestAngleDeg = 90`.
5. Set `"DB_Diag_AutoCam1_360".ManualTestForceSinEncoder = TRUE`.
6. Set `"DB_Diag_AutoCam1_360".ManualTestEnable = TRUE`.
7. Confirm `"DB_Diag_AutoCam1_360".ManualTestApplied = TRUE` and `ManualTestApplyCounter` increments.
8. Pulse `"DB_Diag_AutoCam1_360".ManualTestResetFaults = TRUE` for one scan/short moment, then back to `FALSE`.
9. Set `"DB_Diag_AutoCam1_360".ManualTestRun = TRUE`.
10. Confirm in order:
    - `"PC_PLC".GIRO = TRUE`
    - `"DB_Movimiento_Giro".Marcha = TRUE`
    - `"DB_Movimiento_Giro".Velocidad_Pantalla > 0`
    - `"DB_Movimiento_Giro".Velocidad_Consigna > 0`
    - `"Speed_Setpoint" > 0`
    - `"Control_Word"` changes to a run/enable value
11. Set `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE` to stop.
12. Set `"DB_Diag_AutoCam1_360".ManualTestEnable = FALSE` when the test is finished.

## Interpreting failures

| Symptom | Likely place to inspect |
|---|---|
| `ManualTestApplyCounter` does not increment | `FC_Diag_AutoCam1_360` is not being called or `DB_Diag_AutoCam1_360` was not downloaded with the new fields. |
| `ManualTestEffectiveRun` does not follow `ManualTestRun` | Manual test hook did not compile/download. |
| `PC_PLC.GIRO=TRUE` but `Marcha=FALSE` | Start network inside `01_Movimiento_Giro` is blocking movement. |
| `Marcha=TRUE` but `Velocidad_Pantalla=0` | `PC_PLC.Velocidad` is still zero or the speed selection network was not downloaded. |
| `Velocidad_Pantalla>0` but `Velocidad_Consigna=0` | Speed percentage conversion is blocking speed. |
| `Velocidad_Consigna>0` but `Speed_Setpoint=0` | Altivar call or output mapping is blocking. |
| `Speed_Setpoint>0` but motor does not move | Check ATV320 status word, fieldbus control, STO/safety, drive fault, power stage, direction/config. |
| `Error_Variador=TRUE` | Pulse reset and inspect ATV320 diagnostics/status word. |
