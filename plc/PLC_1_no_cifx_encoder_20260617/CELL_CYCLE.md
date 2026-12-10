# Robot/Table/Camera Cell Cycle

This export adds a first commissioning layer for the complete cell sequence.

## Added blocks

- `Program blocks/DB_CellCycle.xml`: cycle state, robot handshake bits, gripper settings, and short diagnostics.
- `Program blocks/FC_CellCycle.scl`: top-level cell sequencer.
- `Watch and force tables/CellCycle_Diag.*`: short watch list for the first tests.

## Existing blocks touched

- `Program blocks/Main.xml`: calls `FC_CellCycle` once per scan.
- `Program blocks/Instancias/FB_AutoCam1_360.scl`: automatic vision rotation changed to 90 degrees at speed 100.
- `Program blocks/DB_Movimiento_Giro.xml`: `PulsosPorVuelta` start value set to 2048.0 and `SinEncoder` start value set to FALSE.
- `PLC tags/Entradas.xml`: `EV_pinza_abrir` moved to `%Q4.0`.

## Cycle summary

1. Robot goes to pickup with the gripper released/closed for insertion.
2. Air is removed so the spring grips the part by the internal diameter.
3. Robot moves to the table.
4. Air is applied so the part is released on the table.
5. Robot clears the camera/table area.
6. AutoCam1 takes 4 pictures with 90 degree table moves between shots.
7. Robot moves back to pick the part from the table.
8. Air is removed so the spring grips the part.
9. Robot returns the part.
10. Air is applied to release the part.

## Robot PROFINET mapping

The robot handshakes are not mapped yet. Use these DB bits as the planned interface:

- PLC to robot:
  - `DB_CellCycle.RobotCmdGoPickup`
  - `DB_CellCycle.RobotCmdGoTable`
  - `DB_CellCycle.RobotCmdClearTable`
  - `DB_CellCycle.RobotCmdGoTablePick`
  - `DB_CellCycle.RobotCmdGoReturn`
- Robot to PLC:
  - `DB_CellCycle.RobotAtPickup`
  - `DB_CellCycle.RobotAtTable`
  - `DB_CellCycle.RobotClearTable`
  - `DB_CellCycle.RobotAtTablePick`
  - `DB_CellCycle.RobotAtReturn`
  - `DB_CellCycle.RobotFault`

For the first test, keep `DB_CellCycle.SimulateRobot = TRUE`. The sequence will auto-advance through robot wait states by timer.

## Safety commissioning note

Keep `DB_CellCycle.EnableGripperOutput = FALSE` for the first dry run. Set it to `TRUE` only when it is safe for `%Q4.0` to actuate the ROHM gripper valve.

## TIA V20 source-based import

If the `Import` option is not visible on `Program blocks`, use SCL sources instead:

1. Open `PLC_1 > External source files`.
2. Add `Program blocks/DB_CellCycle.scl`.
3. Right-click `DB_CellCycle.scl` and run `Generate blocks from source`.
4. Add `Program blocks/FC_CellCycle.scl`.
5. Right-click `FC_CellCycle.scl` and run `Generate blocks from source`.
6. Confirm that `DB_CellCycle` and `FC_CellCycle` appear under `Program blocks`.
7. Open `Main` / `OB1`, add a new network, insert a block call to `FC_CellCycle`, then compile.

If `Main` shows `The referenced block "FC_CellCycle" no longer exists or has the wrong version`, the SCL source was not generated as a PLC block yet, or `Main` was imported before the block existed. Generate `FC_CellCycle` and compile `Main` again. If TIA still keeps the stale call, open `Main` network 5, delete the missing call, insert a normal call to `FC_CellCycle`, then compile.
