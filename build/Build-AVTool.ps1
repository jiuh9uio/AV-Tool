<#
.SYNOPSIS
  Erzeugt dist\AVTool.xlsm unter Windows mit installiertem Microsoft Excel (Alternative zu build_xlsm.py).

.DESCRIPTION
  Oeffnet dist\AVTool_Basis.xlsx (Datentabellen und Stammdaten), importiert saemtliche VBA-Module aus src\vba,
  legt das Formular frmHost an, kompiliert das Projekt und speichert als XLSM.
  Vorteil gegenueber der ohne Excel erzeugten Datei: frmHost ist bereits enthalten (keine Ersteinrichtung auf dem
  Tablet noetig) und das Projekt wurde vom Excel-Compiler geprueft.

  Voraussetzung: Excel-Option "Zugriff auf das VBA-Projektobjektmodell vertrauen"
  (Datei > Optionen > Trust Center > Einstellungen > Makroeinstellungen) - oder Schalter -EnableVbomAccess,
  der die Option fuer die Dauer des Builds im Benutzerprofil setzt und danach zuruecksetzt.

.PARAMETER RunTests
  Fuehrt nach dem Build die VBA-Tests (modTests.RunAllTests) in einer KOPIE aus und schreibt
  dist\Testprotokoll_Excel.txt.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File build\Build-AVTool.ps1 -EnableVbomAccess -RunTests
#>
param(
    [switch]$EnableVbomAccess,
    [switch]$RunTests
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src  = Join-Path $root 'src\vba'
$base = Join-Path $root 'dist\AVTool_Basis.xlsx'
$out  = Join-Path $root 'dist\AVTool.xlsm'
if (-not (Test-Path $base)) { throw "Basisdatei fehlt: $base (zuerst 'python build\build_xlsm.py' ausfuehren oder das Repository vollstaendig auschecken)." }

$regPath = $null; $oldValue = $null
if ($EnableVbomAccess) {
    foreach ($ver in '16.0','15.0','14.0') {
        $p = "HKCU:\Software\Microsoft\Office\$ver\Excel\Security"
        if (Test-Path $p) { $regPath = $p; break }
    }
    if ($regPath) {
        $oldValue = (Get-ItemProperty -Path $regPath -Name AccessVBOM -ErrorAction SilentlyContinue).AccessVBOM
        Set-ItemProperty -Path $regPath -Name AccessVBOM -Value 1 -Type DWord
    }
}

$excel = New-Object -ComObject Excel.Application
$excel.Visible = $false
$excel.DisplayAlerts = $false
$excel.EnableEvents = $false
try {
    $wb = $excel.Workbooks.Open($base)
    try { $proj = $wb.VBProject; $null = $proj.VBComponents.Count }
    catch { throw "Kein Zugriff auf das VBA-Projekt. Bitte 'Zugriff auf das VBA-Projektobjektmodell vertrauen' aktivieren oder -EnableVbomAccess verwenden." }

    function Set-Code($comp, [string]$code) {
        $cm = $comp.CodeModule
        if ($cm.CountOfLines -gt 0) { $cm.DeleteLines(1, $cm.CountOfLines) }
        $cm.AddFromString($code)
    }

    Get-ChildItem $src -Include *.bas,*.cls -Recurse | Sort-Object Name | ForEach-Object {
        $name = $_.BaseName
        $code = Get-Content -Raw -Encoding UTF8 $_.FullName
        if ($name -eq 'ThisWorkbook') {
            Set-Code $proj.VBComponents.Item($wb.CodeName) $code
        } else {
            $type = if ($_.Extension -eq '.cls') { 2 } else { 1 }     # 2 = Klassenmodul, 1 = Standardmodul
            $comp = $proj.VBComponents.Add($type)
            $comp.Name = $name
            Set-Code $comp $code
        }
        Write-Host "importiert: $name"
    }

    # Formular frmHost (Quelltext stammt aus modInstall.HostCode - eine einzige Quelle)
    $tmp = Join-Path $env:TEMP ("AVTool_build_" + [guid]::NewGuid().ToString('N') + '.xlsm')
    $wb.SaveAs($tmp, 52)
    $hostCode = $excel.Run("'" + $wb.Name + "'!modInstall.HostCode")
    $form = $proj.VBComponents.Add(3)
    $form.Name = 'frmHost'
    Set-Code $form $hostCode
    $excel.Run("'" + $wb.Name + "'!modInstall.AddStartButton")

    # Kompilieren (Menue Debuggen > Kompilieren, Steuerelement-ID 578)
    $excel.VBE.MainWindow.Visible = $false
    $btn = $excel.VBE.CommandBars.FindControl(1, 578)
    if ($btn -and $btn.Enabled) { $btn.Execute() }
    $compiled = ($btn -and -not $btn.Enabled)
    if ($compiled) { Write-Host 'Kompilierung erfolgreich.' -ForegroundColor Green }
    else { Write-Warning 'Das Projekt konnte nicht kompiliert werden (oder der Status ist nicht ermittelbar). Bitte im VBA-Editor "Debuggen > Kompilieren" ausfuehren.' }

    if (Test-Path $out) { Remove-Item $out -Force }
    $wb.SaveAs($out, 52)
    $wb.Close($false)
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    Write-Host "Erstellt: $out"

    if ($RunTests) {
        $copy = Join-Path $root 'dist\AVTool_Testkopie.xlsm'
        Copy-Item $out $copy -Force
        $wb = $excel.Workbooks.Open($copy)
        $result = $excel.Run("'" + $wb.Name + "'!modTests.RunAllTests")
        $wb.Close($false)
        Remove-Item $copy -Force
        $log = Join-Path $root 'dist\Testprotokoll_Excel.txt'
        Set-Content -Path $log -Value $result -Encoding UTF8
        Write-Host ($result -split "`n")[0]
        Write-Host "Testprotokoll: $log"
    }
}
finally {
    $excel.Quit()
    [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($excel)
    if ($regPath) {
        if ($null -eq $oldValue) { Remove-ItemProperty -Path $regPath -Name AccessVBOM -ErrorAction SilentlyContinue }
        else { Set-ItemProperty -Path $regPath -Name AccessVBOM -Value $oldValue -Type DWord }
    }
}
