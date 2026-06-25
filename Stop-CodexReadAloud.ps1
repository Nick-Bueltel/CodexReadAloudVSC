$ErrorActionPreference = "Stop"

$pidPath = Join-Path $env:TEMP "codex-read-aloud.pid"
$stopped = $false

if (Test-Path -LiteralPath $pidPath) {
    $pidText = (Get-Content -LiteralPath $pidPath -Raw).Trim()
    if ($pidText -match "^\d+$") {
        $process = Get-Process -Id ([int]$pidText) -ErrorAction SilentlyContinue
        if ($process) {
            Stop-Process -Id $process.Id
            Write-Host "Stopped Codex read-aloud watcher PID $($process.Id)."
            $stopped = $true
        }
    }

    Remove-Item -LiteralPath $pidPath -ErrorAction SilentlyContinue
}

$matches = Get-CimInstance Win32_Process |
    Where-Object {
        $_.CommandLine -and
        $_.ProcessId -ne $PID -and
        (
            $_.Name -eq "CodexReadAloud.App.exe" -or
            ($_.CommandLine -like "*-File*" -and $_.CommandLine -like "*\CodexReadAloud.ps1*")
        )
    }

foreach ($match in $matches) {
    Stop-Process -Id $match.ProcessId -ErrorAction SilentlyContinue
    Write-Host "Stopped Codex Read Aloud PID $($match.ProcessId)."
    $stopped = $true
}

if (-not $stopped) {
    Write-Host "No Codex Read Aloud process was running."
}
