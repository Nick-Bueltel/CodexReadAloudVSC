$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Speech
$speaker = [System.Speech.Synthesis.SpeechSynthesizer]::new()
$speaker.Rate = 1
$speaker.Volume = 100
$speaker.Speak("Codex read aloud is installed and Windows speech is working.")
