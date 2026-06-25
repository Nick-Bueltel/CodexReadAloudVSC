# Codex Read Aloud

Small Windows tray app that watches local Codex session logs and reads completed Codex replies aloud with Windows text-to-speech.

It watches:

```powershell
$env:USERPROFILE\.codex\sessions
```

By default it reads only completed assistant responses, not progress updates.

Press `Ctrl+Alt+F12` while VS Code or Visual Studio is focused to toggle read-aloud for the active Codex project.

Other global hotkeys:

- `Ctrl+Alt+F11`: replay the last Codex message. If the active window matches a known project, it replays that project's last message; otherwise it replays the last message seen globally.
- `Ctrl+Alt+F10`: toggle visible progress/commentary updates before the final response.
- `Ctrl+Shift+Alt+S`: stop the current spoken message and clear queued speech.
- `Ctrl+Shift+Alt+R`: read the currently selected text and restore the clipboard afterward.

Use the tray menu's `Options...` item to configure these keyboard chords. Click a hotkey field, press the chord you want, and save.

The app maps Codex sessions to projects by the `cwd` stored in each session log. If several projects have Codex threads active, each project can be enabled, muted, and assigned a different Windows voice.

Speech is serialized through one app-wide queue, so active projects cannot talk over each other. The Status window shows whether the app is speaking and how many messages are queued.

## Start

From this folder:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Start-CodexReadAloud.ps1
```

Or double-click:

```text
Start Codex Read Aloud.cmd
```

The tray icon opens a Status window on double-click.

## Stop

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Stop-CodexReadAloud.ps1
```

Or double-click:

```text
Stop Codex Read Aloud.cmd
```

## Include Progress Updates

Open the tray icon's Status window to enable progress updates, skip code blocks, change per-project voices, test speech, replay the last message, and see pending messages.

## Code Blocks

Use the tray menu or Status window to toggle `Skip code blocks`. It is enabled by default. When enabled, fenced Markdown blocks are removed before speech and replaced with a short "Code block skipped" note.

## Active Project Hotkey

`Ctrl+Alt+F12` toggles the active project. Matching is based on the active window title containing the project folder name or full path.

`Ctrl+Alt+F10` toggles progress updates. This reads the visible commentary/progress messages Codex sends while working; it does not expose private hidden reasoning.

When a project is muted, the app keeps the most recent 5 messages pending for that project. When you enable it again, those pending messages are read in order.

## Per-Project Voices

Open the tray icon's Status window and use the Voice column. The app automatically picks a stable voice per project when Windows has multiple SAPI voices installed.

## Natural Voices With NaturalVoiceSAPIAdapter

The app uses SAPI voices. To make Microsoft natural voices available in the app's Voice dropdown, install NaturalVoiceSAPIAdapter.

Bundled installer zip in this repo:

```text
vendor\NaturalVoiceSAPIAdapter\NaturalVoiceSAPIAdapter_v0.2.7_x86_x64.zip
```

Setup:

1. Extract `NaturalVoiceSAPIAdapter_v0.2.7_x86_x64.zip` to a stable folder. Do not move or rename that folder after installing unless you uninstall/reinstall the adapter.
2. Run `Installer.exe` from the extracted folder.
3. Approve administrator permission when prompted.
4. Install the 64-bit adapter at minimum. Installing both 32-bit and 64-bit is fine.
5. In the installer, enable Microsoft Edge online voices. Azure voices are optional and require an Azure Speech key.
6. Close the installer to apply settings.
7. Restart Codex Read Aloud.
8. Open the tray icon's Status window and choose a natural voice in the Voice column.

Working voice tested here:

```text
Microsoft Ava Online (Natural) - English (United States)
```

Notes:

- The online Ava voice needs internet access and can have a little latency.
- The locally installed `Microsoft Ava (Natural HD) - English (United States)` appeared in SAPI, but failed playback here with `EMBEDDED_TTS_ERROR_INVALID_LICENSE`. Use `Microsoft Ava Online (Natural) - English (United States)` unless the local package is fixed.
- If the natural voices do not appear, reopen the NaturalVoiceSAPIAdapter installer and confirm the 64-bit adapter and Edge online voices are enabled.
- The original downloaded copy on this machine was `C:\Users\Nicko\Downloads\NaturalVoiceSAPIAdapter_v0.2.7_x86_x64.zip`.
- You can verify what SAPI voices are visible with:

```powershell
$voice = New-Object -ComObject SAPI.SpVoice
$tokens = $voice.GetVoices()
for ($i = 0; $i -lt $tokens.Count; $i++) {
    $tokens.Item($i).GetDescription()
}
```

## Test Windows Speech

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-CodexSpeech.ps1
```

## Start Automatically With Windows

Install a Startup folder shortcut:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-StartupShortcut.ps1
```

Remove it:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Remove-StartupShortcut.ps1
```

## Troubleshooting

The legacy PowerShell watcher writes speech attempts to:

```powershell
$env:TEMP\codex-read-aloud.log
```

The tray app stores settings here:

```powershell
$env:APPDATA\CodexReadAloud\settings.json
```
