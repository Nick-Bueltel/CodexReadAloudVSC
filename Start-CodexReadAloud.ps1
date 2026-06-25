$ErrorActionPreference = "Stop"

$projectPath = Join-Path $PSScriptRoot "src\CodexReadAloud.App\CodexReadAloud.App.csproj"
$exePath = Join-Path $PSScriptRoot "src\CodexReadAloud.App\bin\Release\net8.0-windows\CodexReadAloud.App.exe"

$existing = Get-CimInstance Win32_Process |
    Where-Object {
        $_.ProcessId -ne $PID -and
        $_.Name -eq "CodexReadAloud.App.exe"
    } |
    Select-Object -First 1

if ($existing) {
    Write-Host "Codex Read Aloud app is already running as PID $($existing.ProcessId)."
    exit 0
}

$needsBuild = -not (Test-Path -LiteralPath $exePath)
if (-not $needsBuild) {
    $exe = Get-Item -LiteralPath $exePath
    $newerSource = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "src\CodexReadAloud.App") -Recurse -File |
        Where-Object { $_.LastWriteTimeUtc -gt $exe.LastWriteTimeUtc } |
        Select-Object -First 1
    $needsBuild = $null -ne $newerSource
}

if ($needsBuild) {
    dotnet build $projectPath -c Release | Out-Host
}

$process = Start-Process -FilePath $exePath -WindowStyle Hidden -PassThru

Write-Host "Started Codex Read Aloud app as PID $($process.Id)."
