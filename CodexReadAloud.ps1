param(
    [string]$CodexHome = (Join-Path $env:USERPROFILE ".codex"),
    [switch]$IncludeCommentary,
    [switch]$DryRun,
    [switch]$SpeakExistingLatest,
    [int]$PollMilliseconds = 750,
    [int]$Rate = 1,
    [int]$Volume = 100
)

$ErrorActionPreference = "Stop"

$sessionsRoot = Join-Path $CodexHome "sessions"
if (-not (Test-Path -LiteralPath $sessionsRoot)) {
    throw "Codex sessions folder not found: $sessionsRoot"
}

Add-Type -AssemblyName System.Speech
$speaker = $null
if (-not $DryRun) {
    $speaker = [System.Speech.Synthesis.SpeechSynthesizer]::new()
    $speaker.Rate = $Rate
    $speaker.Volume = $Volume
}

$seen = [System.Collections.Generic.HashSet[string]]::new()
$offsets = @{}
$bufferByFile = @{}
$logPath = Join-Path $env:TEMP "codex-read-aloud.log"

function Get-LatestSessionFile {
    Get-ChildItem -LiteralPath $sessionsRoot -Recurse -File -Filter "*.jsonl" |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1
}

function Get-AssistantText {
    param([string]$Line)

    try {
        $record = $Line | ConvertFrom-Json
    }
    catch {
        return $null
    }

    if ($record.type -ne "response_item") {
        return $null
    }

    $payload = $record.payload
    if ($payload.type -ne "message" -or $payload.role -ne "assistant") {
        return $null
    }

    $phase = [string]$payload.phase
    $isFinal = $phase -eq "final_answer" -or $phase -eq "final"
    if ($IncludeCommentary) {
        if (-not $isFinal -and $phase -ne "commentary") {
            return $null
        }
    }
    elseif (-not $isFinal) {
        return $null
    }

    $parts = @()
    foreach ($item in @($payload.content)) {
        if ($item.type -eq "output_text" -and -not [string]::IsNullOrWhiteSpace($item.text)) {
            $parts += [string]$item.text
        }
    }

    $text = ($parts -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($text)) {
        return $null
    }

    $id = [string]$payload.id
    if ([string]::IsNullOrWhiteSpace($id)) {
        $id = "$($record.timestamp):$($text.GetHashCode())"
    }

    [pscustomobject]@{
        Id = $id
        Phase = $phase
        Text = $text
    }
}

function Read-NewLines {
    param([System.IO.FileInfo]$File)

    $path = $File.FullName
    if (-not $offsets.ContainsKey($path)) {
        if ($SpeakExistingLatest) {
            $offsets[$path] = 0L
        }
        else {
            $offsets[$path] = $File.Length
            $bufferByFile[$path] = ""
            return @()
        }
        $bufferByFile[$path] = ""
    }

    if ($File.Length -lt $offsets[$path]) {
        $offsets[$path] = 0L
        $bufferByFile[$path] = ""
    }

    if ($File.Length -eq $offsets[$path]) {
        return @()
    }

    $stream = [System.IO.FileStream]::new(
        $path,
        [System.IO.FileMode]::Open,
        [System.IO.FileAccess]::Read,
        [System.IO.FileShare]::ReadWrite
    )

    try {
        $stream.Seek([int64]$offsets[$path], [System.IO.SeekOrigin]::Begin) | Out-Null
        $reader = [System.IO.StreamReader]::new($stream, [System.Text.Encoding]::UTF8, $true, 4096, $true)
        try {
            $chunk = $reader.ReadToEnd()
            $offsets[$path] = $stream.Position
        }
        finally {
            $reader.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }

    if ([string]::IsNullOrEmpty($chunk)) {
        return @()
    }

    $combined = $bufferByFile[$path] + $chunk
    $lines = $combined -split "`r?`n"
    if ($combined.EndsWith("`n")) {
        $bufferByFile[$path] = ""
        return $lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    }

    $bufferByFile[$path] = $lines[-1]
    if ($lines.Count -le 1) {
        return @()
    }

    return $lines[0..($lines.Count - 2)] | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
}

function Speak-Text {
    param([string]$Text)

    if ($DryRun) {
        Write-Host ""
        Write-Host "----- Codex read-aloud candidate -----"
        Write-Host $Text
        Write-Host "--------------------------------------"
        return
    }

    Add-Content -LiteralPath $logPath -Encoding UTF8 -Value "$(Get-Date -Format o) speaking $($Text.Length) chars"

    $speaker.SpeakAsyncCancelAll()
    try {
        $speaker.SpeakAsync($Text) | Out-Null
    }
    catch {
        Add-Content -LiteralPath $logPath -Encoding UTF8 -Value "$(Get-Date -Format o) speech error: $_"
        throw
    }
}

Write-Host "Watching Codex session output under $sessionsRoot"
Write-Host "Mode: $(if ($DryRun) { "dry run" } else { "speech" }); phases: $(if ($IncludeCommentary) { "final_answer/final + commentary" } else { "final_answer/final only" })"
Write-Host "Log: $logPath"
Write-Host "Press Ctrl+C to stop."

while ($true) {
    $latest = Get-LatestSessionFile
    if ($null -ne $latest) {
        foreach ($line in Read-NewLines -File $latest) {
            $message = Get-AssistantText -Line $line
            if ($null -eq $message) {
                continue
            }

            if ($seen.Add($message.Id)) {
                Speak-Text -Text $message.Text
            }
        }
    }

    Start-Sleep -Milliseconds $PollMilliseconds
}
