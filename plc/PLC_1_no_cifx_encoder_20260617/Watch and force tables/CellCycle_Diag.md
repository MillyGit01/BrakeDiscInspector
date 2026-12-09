# CellCycle_Diag

Short diagnostic list for the first robot/table/camera cycle test.

## First test without robot mapping

1. Add `DB_CellCycle.scl` under `External source files` and run `Generate blocks from source`.
2. Add `FC_CellCycle.scl` under `External source files` and run `Generate blocks from source`.
3. Confirm that `DB_CellCycle` and `FC_CellCycle` exist under `Program blocks`.
4. Open `Main` / `OB1`, add a new network, insert a normal call to `FC_CellCycle`, then compile.
5. Keep `"DB_CellCycle".SimulateRobot = TRUE`.
6. Keep `"DB_CellCycle".EnableGripperOutput = FALSE` for the first dry run.
7. Pulse `"DB_CellCycle".ResetCycle = TRUE`, then back to `FALSE`.
8. Pulse `"DB_CellCycle".StartCycle = TRUE`, then back to `FALSE`.
9. Watch `State`, `VisionActive`, `VisionShotIndex`, `EncoderDeg`, `Done`, and `Error`.

When the dry run is correct, set `EnableGripperOutput = TRUE` to let the cycle drive `EV_pinza_abrir` at `%Q4.0`.

## State map

| State | Meaning |
|---:|---|
| 0 | Idle |
| 10 | Robot go to pickup, gripper released/closed for insertion |
| 30 | Grip by spring at pickup |
| 40 | Robot go to table/place position |
| 60 | Release part on table |
| 70 | Robot clear table/camera area |
| 80 | Pulse AutoCam1 360 start |
| 90 | Wait AutoCam1 360 finished |
| 100 | Robot go to table pick position |
| 110 | Grip by spring from table |
| 120 | Robot return part |
| 130 | Release final part |
| 140 | Done |
| 900 | Error |

## Error codes

| Code | Meaning |
|---:|---|
| 10 | Robot fault input active |
| 110 | Timeout waiting pickup |
| 140 | Timeout waiting table/place |
| 170 | Timeout waiting clear-table |
| 200 | Timeout waiting table-pick |
| 220 | Timeout waiting return |
| 290 | AutoCam1 360 reported error |
| 291 | AutoCam1 360 timeout |

## Gripper logic

The ROHM gripper is assumed to grip by spring on an internal diameter:

- `GripperReleaseCmd = FALSE`: air off, spring grips.
- `GripperReleaseCmd = TRUE`: air on, gripper closes/retracts and releases.

The physical output is `EV_pinza_abrir` at `%Q4.0`. The cycle writes it only when `EnableGripperOutput = TRUE`.
