# Turning_Diag watch table

This folder contains a copy/paste-ready watch table for TIA Portal V20:

- `Turning_Diag.watch.txt`: one variable per line, fastest to paste into a TIA watch table.
- `Turning_Diag.csv`: same variables with type, access, initial test value, and comments.

The table is designed to diagnose rotation in three layers:

1. Manual diagnostic command into `PC_PLC`.
2. Movement logic in `DB_Movimiento_Giro` and `01_Movimiento_Giro`.
3. Encoder/HSC and Altivar command/status.

## Create the table in TIA Portal

1. Open the project in TIA Portal.
2. Go to `PLC_1 > Watch and force tables`.
3. Create a new watch table named `Turning_Diag`.
4. Open `Turning_Diag.watch.txt`.
5. Copy all lines.
6. Paste them into the first column of the TIA watch table.
7. If TIA does not accept `"Encder".BUSY` or `"Encder".STATUS`, add them manually from `Program blocks > System blocks > Program resources > Encder (DB1001)`.
8. Compile and download the modified blocks before testing.

## Before the test

Use a safe mechanical setup. Keep clear of the rotating table and make sure the drive can be stopped quickly.

Confirm first:

- `"DB_Diag_AutoCam1_360".ManualTestEnable = FALSE`
- `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE`
- `"DB_Diag_AutoCam1_360".ManualTestApplied = FALSE`
- `"DB_Alarmas".Error_Variador = FALSE`

If `ManualTest...` variables do not exist online, `DB_Diag_AutoCam1_360` was not downloaded with the new diagnostic fields.

## Check that the encoder works

1. Put the PLC online and enable monitoring in `Turning_Diag`.
2. Write down these initial values:
   - `"Encoder"`
   - `%ID1000` with display format `DEC` or `Hex`
   - `%IB4`, `%I4.0`, `%I4.1`, `%I4.2`, `%I4.3`
   - `"DB_Movimiento_Giro".Posición_Actual`
   - `"Encder".STATUS`
3. If the table cannot be moved by hand, run the manual rotate test at low speed (`ManualTestSpeedByte = 16#0A` or `16#14`) and watch the encoder rows while it turns.
4. Watch `%ID1000`, `%IB4`, `%I4.0`, `%I4.1`, `%I4.2`, `%I4.3`, and `"Encoder"`.

Expected result:

- `%ID1000` changes when the encoder shaft/table moves.
- `"DB_Movimiento_Giro".Posición_Actual` changes in the same test.
- `"Encder".STATUS` remains stable, normally `0`.

Reset check:

1. Do not force `"DB_Movimiento_Giro".Reset_Encoder`; it is written by the program.
2. Set `"reset" = TRUE` for a short moment.
3. Set `"reset" = FALSE`.
4. Alternatively, set `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE`, wait, then set it to `TRUE` again. The rising edge also creates the reset pulse.
5. Check that `%ID1000` returns near `0`.
6. Check that `"DB_Movimiento_Giro".Posición_Actual` returns near `0` after the encoder tag type/conversion is corrected.

Interpretation:

| Symptom | Likely cause |
|---|---|
| `%ID1000` changes and `"Encoder"` stays `0.0` | The HSC may be counting, but the `Encoder` tag is probably declared with the wrong data type. Check it as `DInt`/raw double word instead of `Real`. |
| `%ID1000` changes and `"Posición_Actual"` changes | Encoder, HSC, and conversion are alive. |
| `%ID1000` changes but `"Posición_Actual"` does not | Confirm that `FC_Diag_AutoCam1_360` was imported/downloaded; it computes `DINT_TO_REAL(Encoder) / PulsosPorVuelta * 360.0`. |
| `%I4.0` / `%I4.1` toggle but `%ID1000` stays `0` | Physical signals arrive, but the HSC hardware assignment/count mode is wrong. |
| `%I4.0` / `%I4.1` never toggle | Check encoder 5 V supply, A/B wiring, common 0 V, SB 1221 DI wiring, and encoder output type. |
| `%ID1000` never changes and `%I4.x` cannot be confirmed | Check HSC hardware assignment and physical input diagnostics in TIA. |
| `"Encder".STATUS` is nonzero | Inspect HSC/CTRL_HSC diagnostics in TIA. |
| Reset does not bring count near zero | Check that `Reset_Encoder` is wired to `CTRL_HSC.CV` and `NEW_CV = 0`, then download hardware/software again. |

## Manual rotate test

Start with the encoder bypassed by timed mode, so we can prove whether the motor/drive path works before tuning encoder positioning.

1. Set `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE`.
2. Set `"DB_Diag_AutoCam1_360".ManualTestSpeedByte = 100` (`16#64` if the table is displayed in hex).
3. Set `"DB_Diag_AutoCam1_360".ManualTestDefaultSpeed = 100`.
4. Set `"DB_Diag_AutoCam1_360".ManualTestAngleDeg = 90`.
5. Set `"DB_Diag_AutoCam1_360".ManualTestForceSinEncoder = TRUE`.
6. Set `"DB_Diag_AutoCam1_360".ManualTestEnable = TRUE`.
7. Confirm:
   - `"DB_Diag_AutoCam1_360".ManualTestApplied = TRUE`
   - `"DB_Diag_AutoCam1_360".ManualTestApplyCounter` increments
   - `"PC_PLC".Velocidad = 100` (`16#64` if the table is displayed in hex)
   - `"DB_Movimiento_Giro".Velocidad_Manual_Default = 100`
8. Pulse `"DB_Diag_AutoCam1_360".ManualTestResetFaults = TRUE` briefly, then return it to `FALSE`.
9. Set `"DB_Diag_AutoCam1_360".ManualTestRun = TRUE`.
10. Watch the chain in this order:
    - `"PC_PLC".GIRO = TRUE`
    - `"DB_Diag_AutoCam1_360".CntPcGiroRise` increments
    - `"DB_Movimiento_Giro".Marcha = TRUE`
    - `"DB_Diag_AutoCam1_360".Cnt_MarchaRise` increments
    - `"DB_Movimiento_Giro".Velocidad_Pantalla > 0`
    - `"DB_Movimiento_Giro".Velocidad_Consigna > 0`
    - `"Speed_Setpoint" > 0`
    - `"Control_Word"` changes
    - `"Status_Word"` changes or indicates enabled drive state
    - `"Actual_Speed"` changes if the drive/motor moves
11. Stop by setting `"DB_Diag_AutoCam1_360".ManualTestRun = FALSE`.
12. When finished, set `"DB_Diag_AutoCam1_360".ManualTestEnable = FALSE`.

## What to send back

If it still does not rotate, send a screenshot or copied values of these fields while `ManualTestRun = TRUE`:

- `"DB_Diag_AutoCam1_360".ManualTestApplyCounter`
- `"PC_PLC".GIRO`
- `"DB_Movimiento_Giro".Marcha`
- `"DB_Movimiento_Giro".Velocidad_Pantalla`
- `"DB_Movimiento_Giro".Velocidad_Consigna`
- `"Speed_Setpoint"`
- `"Control_Word"`
- `"Status_Word"`
- `"Actual_Speed"`
- `"DB_Alarmas".Error_Variador`
- `"DB_Alarmas".Warning_Variador`
- `"Encoder"`
- `%ID1000`
- `%IB4`
- `%I4.0`, `%I4.1`, `%I4.2`, `%I4.3`
- `"Encder".STATUS`

Those values identify whether the fault is in the manual command, movement logic, Altivar command/status, or encoder/HSC path.
