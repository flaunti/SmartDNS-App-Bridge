param([ValidateSet('Start','Stop','Diagnose','Test')][string]$Mode = 'Start')
$appRoot = Split-Path -Parent $PSScriptRoot
$ErrorActionPreference = 'Stop'
try {
    if (-not [Environment]::Is64BitOperatingSystem -or -not [Environment]::Is64BitProcess) {
        throw 'Use Windows x64 and 64-bit PowerShell.'
    }
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    $admin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $admin -and $Mode -in @('Start','Stop')) {
        $child = Start-Process -FilePath "$PSHOME\powershell.exe" -Verb RunAs -Wait -PassThru `
            -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"{0}"' -f $PSCommandPath),'-Mode',$Mode)
        exit $child.ExitCode
    }
    Set-Location -LiteralPath $appRoot
    $python = Join-Path $appRoot 'runtime\python.exe'
    if (-not (Test-Path -LiteralPath $python)) { throw 'Extract the entire ZIP before launching.' }
    $env:PYTHONDONTWRITEBYTECODE = '1'
    $env:PYTHONIOENCODING = 'utf-8'
    if ($Mode -eq 'Test') {
        & $python -X utf8 -m unittest discover -s engine/tests -v
    } elseif ($Mode -eq 'Stop') {
        & $python -X utf8 (Join-Path $appRoot 'engine\bridge.py') --stop
    } elseif ($Mode -eq 'Diagnose') {
        & $python -X utf8 (Join-Path $appRoot 'engine\bridge.py') --check
        if ($LASTEXITCODE -ne 0) { throw 'Invalid configuration.' }
        Write-Host "`nTarget applications and zapret (no command lines or tokens):"
        Get-CimInstance Win32_Process | Where-Object { $_.Name -in @('ChatGPT.exe','codex.exe','codex-windows-sandbox-service.exe','winws.exe','winws2.exe') } |
            Select-Object ProcessId, Name, ExecutablePath | Format-Table -AutoSize
        & $python -X utf8 (Join-Path $appRoot 'engine\bridge.py') --diagnose
        Write-Host "`nLast bridge log lines:"
        $log = Join-Path $appRoot 'logs\bridge.log'
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 35 }
    } else {
        & $python -X utf8 (Join-Path $appRoot 'engine\bridge.py')
    }
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 0 }
} catch {
    Write-Host $_ -ForegroundColor Red
    $code = 1
}
Write-Host "`nExit code: $code"
Read-Host 'Press Enter to close'
exit $code
