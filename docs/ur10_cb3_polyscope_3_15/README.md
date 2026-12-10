# UR10 CB3 PolyScope 3.15 - NVI Cell Program

This package contains the URScript files used by the robot program. Robot
movements and fixed waypoints must still be created and taught in PolyScope.

## PROFINET register map

PLC to robot:

| Register | Meaning |
| --- | --- |
| Input Boolean 0 | `plc_go_picking` |
| Input Boolean 1 | `plc_go_table` |
| Input Boolean 2 | `plc_clear_table` |
| Input Boolean 3 | `plc_gotable_pic` |
| Input Boolean 4 | `plc_go_return` |
| Input Boolean 5 | `plc_reset` |
| Input Integer 0 | `plc_part_number` (14 or 15) |

Robot to PLC:

| Register | Meaning |
| --- | --- |
| Output Boolean 0 | `robot_at_pickup` |
| Output Boolean 1 | `robot_at_table` |
| Output Boolean 2 | `robot_clear_tab` |
| Output Boolean 3 | `robot_at_t_pick` |
| Output Boolean 4 | `robot_at_retrun` |
| Output Boolean 5 | `robot_fault` |
| Output Boolean 6 | `robot_busy` |
| Output Integer 0 | `robot_act_part` |

## Files

The files in `usb_scripts` contain statements for PolyScope `Script` nodes in
`File` mode. File names are kept below 15 characters before the extension.

The robot does not operate the gripper valve directly. The PLC controls the
valve on `%Q0.4` after receiving the robot position acknowledgements.

## PolyScope program tree

```text
Robot Program
  InitOutputs.script
  Loop
    If read_input_boolean_register(0)
      PickStart.script
      If read_input_integer_register(0) == 14
        MoveJ Pick14_App
        MoveL Pick14
      If read_input_integer_register(0) == 15
        MoveJ Pick15_App
        MoveL Pick15
      PickDone.script
      Wait not read_input_boolean_register(0)
      PickReset.script

    If read_input_boolean_register(1)
      TableStart.script
      MoveJ Table_App
      MoveL Table_Place
      TableDone.script
      Wait not read_input_boolean_register(1)
      TableReset.script

    If read_input_boolean_register(2)
      ClearStart.script
      MoveL Table_App
      MoveJ Table_Clear
      ClearDone.script
      Wait not read_input_boolean_register(2)
      ClearReset.script

    If read_input_boolean_register(3)
      TblPickStart.script
      MoveJ Table_App
      MoveL Table_Place
      TblPickDone.script
      Wait not read_input_boolean_register(3)
      TblPickReset.script

    If read_input_boolean_register(4)
      ReturnStart.script
      MoveL Table_App
      If read_input_integer_register(0) == 14
        MoveJ Return14_App
        MoveL Return14
      If read_input_integer_register(0) == 15
        MoveJ Return15_App
        MoveL Return15
      ReturnDone.script
      Wait not read_input_boolean_register(4)
      ReturnReset.script

    If read_input_boolean_register(5)
      ResetAll.script
      Wait not read_input_boolean_register(5)
```

