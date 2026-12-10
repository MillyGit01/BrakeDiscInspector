param(
    [string]$ProgramBlocksPath = "C:\Users\corre\Desktop\Proyectos\Cuarto Vision\Programa_PLC\Workspace_1\PLC_1\Program blocks"
)

$ErrorActionPreference = "Stop"

$fbPath = Join-Path $ProgramBlocksPath "Instancias\FB_AutoCam1_360.scl"
$cyclePath = Join-Path $ProgramBlocksPath "FC_CellCycle.scl"

foreach ($path in @($fbPath, $cyclePath)) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Required PLC source was not found: $path"
    }
}

$timestamp = Get-Date -Format "yyyyMMdd_HHmmss"
Copy-Item -LiteralPath $fbPath -Destination "$fbPath.$timestamp.bak"
Copy-Item -LiteralPath $cyclePath -Destination "$cyclePath.$timestamp.bak"

function Replace-Required {
    param(
        [string]$Text,
        [string]$Old,
        [string]$New,
        [string]$Description
    )

    if (-not $Text.Contains($Old)) {
        throw "Could not apply '$Description'. The expected source text was not found."
    }

    return $Text.Replace($Old, $New)
}

$fb = (Get-Content -LiteralPath $fbPath -Raw).Replace("`r`n", "`n")

if (-not $fb.Contains("MoveTargetPulses : DInt;")) {
    $fb = Replace-Required $fb `
        "       MoveTravelDeg : Real;" `
        "       MoveTravelDeg : Real;`n       MoveTargetPulses : DInt;`n       MovePulseError : DInt;" `
        "add exact-position variables"
}

if ($fb.Contains("C_MovePulseTolerance : DInt := 0;")) {
    $fb = $fb.Replace(
        "C_MovePulseTolerance : DInt := 0;",
        "C_MovePulseTolerance : DInt := 1;"
    )
} elseif ($fb.Contains("C_MovePulseTolerance : DInt := 4;")) {
    $fb = $fb.Replace(
        "C_MovePulseTolerance : DInt := 4;",
        "C_MovePulseTolerance : DInt := 1;"
    )
} elseif (-not $fb.Contains("C_MovePulseTolerance : DInt := 1;")) {
    $fb = Replace-Required $fb `
        "       C_MoveToleranceDeg : Real := 0.2;" `
        "       C_MoveToleranceDeg : Real := 0.2;`n       C_MovePulseTolerance : DInt := 1;" `
        "add 0.05-degree pulse validation"
}

# FinishedOK must remain latched until the next start, not disappear after one PLC scan.
$fb = $fb.Replace(
    "`t#PulseTrigger1 := FALSE;`n`t#FinishedOK := FALSE;",
    "`t#PulseTrigger1 := FALSE;"
)

if (-not $fb.Contains("#MoveTargetPulses := REAL_TO_DINT")) {
    $travelLine = [regex]::Match(
        $fb,
        '(?m)^\s*#MoveTravelDeg := ABS\(.*\);$'
    )
    if (-not $travelLine.Success) {
        throw "Could not find the MoveTravelDeg calculation."
    }

    $pulseCalculation = (
        "`n`t#MoveTargetPulses := REAL_TO_DINT(`"DB_Movimiento_Giro`".PulsosPorVuelta / 4.0);" +
        "`n`t#MovePulseError := ABS(`"DB_Movimiento_Giro`".UltimoDeltaPulsos - #MoveTargetPulses);"
    )
    $fb = $fb.Insert($travelLine.Index + $travelLine.Length, $pulseCalculation)
}

if (-not $fb.Contains("AND (#MovePulseError <= #C_MovePulseTolerance) THEN")) {
    $fb = Replace-Required $fb `
        "                    AND (#MoveTravelDeg >= (UINT_TO_REAL(#C_AutoAngle) - #C_MoveToleranceDeg)) THEN" `
        "                    AND (#MovePulseError <= #C_MovePulseTolerance) THEN" `
        "require the exact encoder position before the next photo"
}

$cycle = (Get-Content -LiteralPath $cyclePath -Raw).Replace("`r`n", "`n")
if (-not $cycle.Contains('OR ("DB_CellCycle".State = UINT#95)),')) {
    $cycle = Replace-Required $cycle `
        '	                        IN := "DB_CellCycle".Active AND ("DB_CellCycle".State = UINT#90),' `
        ('	                        IN := "DB_CellCycle".Active' + "`n" +
         '	                        AND (("DB_CellCycle".State = UINT#90)' + "`n" +
         '	                        OR ("DB_CellCycle".State = UINT#95)),' ) `
        "monitor both vision completion and the final origin return"
}

if (-not $cycle.Contains("ErrorCode := UINT#295;")) {
    $old = @'
	                "PC_PLC".RESERVA4 := FALSE;
	                "DB_CellCycle".State := UINT#100;
	            END_IF;
'@
    $new = @'
	                "PC_PLC".RESERVA4 := FALSE;
	                "DB_CellCycle".State := UINT#100;
	            ELSIF "DB_CellCycle".T_Vision.Q THEN
	                "PC_PLC".RESERVA4 := FALSE;
	                "DB_CellCycle".Error := TRUE;
	                "DB_CellCycle".ErrorCode := UINT#295;
	                "DB_CellCycle".Active := FALSE;
	                "DB_CellCycle".State := UINT#900;
	            END_IF;
'@
    $cycle = Replace-Required $cycle $old $new "add final-origin timeout diagnostics"
}

Set-Content -LiteralPath $fbPath -Value $fb.Replace("`n", "`r`n") -Encoding UTF8
Set-Content -LiteralPath $cyclePath -Value $cycle.Replace("`n", "`r`n") -Encoding UTF8

Write-Host "PLC sequence update applied."
Write-Host "Backups:"
Write-Host "  $fbPath.$timestamp.bak"
Write-Host "  $cyclePath.$timestamp.bak"
Write-Host ""
Write-Host "Next: generate FB_AutoCam1_360 from source, compile FC_CellCycle and Main, then download software."
