# Phase 0 game test. Watches, steals focus from the game 3 times, then waits while you Alt+Tab.
# Use a game WITHOUT anti-cheat. It refuses to steal when it sees a known one running, but it can't know them all.
param([int]$Steals = 3, [int]$Calm = 25, [int]$AltTabSeconds = 60, [switch]$Fake)
$bin = 'bin\Debug\net10.0-windows'
$T = "$PSScriptRoot\tools\Troublemaker\$bin\Troublemaker.exe"; $P = "$PSScriptRoot\tools\Probe\$bin\Probe.exe"
$c = Start-Process $T -ArgumentList 'anticheat 0' -Wait -PassThru
if ($c.ExitCode -eq 3) { 'An anti-cheat is running. Close that game (or its launcher) first. Nothing was started.'; exit 3 }
$d = "$PSScriptRoot\runs\game-$(Get-Date -Format 'yyyyMMdd-HHmmss')"; New-Item -ItemType Directory -Force $d | Out-Null
$w = Start-Process $P -ArgumentList "watch 1800 `"$d\events.jsonl`"" -WindowStyle Hidden -PassThru
try {
    Start-Sleep 1
    if ($Fake) { Start-Process $T -ArgumentList 'fakegame 20'; Start-Sleep 2; Start-Process $T -ArgumentList 'alttab 2' -Wait }
    'Ready. Open your game in full screen and play. Waiting up to 10 minutes...'
    $r = Start-Process $T -ArgumentList "game $Steals `"$d\truth.jsonl`" $Calm" -Wait -PassThru
    if ($r.ExitCode -eq 3) { 'An anti-cheat started. The test stopped.' }
    elseif ($r.ExitCode -eq 2) { 'No full-screen game stayed in front long enough. The test stopped.' }
    else {
        [Console]::Beep(900, 200); [Console]::Beep(900, 200)
        "2 beeps: now Alt+Tab out of the game and back, 5 times. You have $AltTabSeconds seconds."
        Start-Sleep $AltTabSeconds
        1..3 | ForEach-Object { [Console]::Beep(1200, 150) }
        '3 beeps: finished.'
    }
}
finally { Stop-Process -Id $w.Id -ErrorAction SilentlyContinue }
if ((Test-Path "$d\truth.jsonl") -and (Test-Path "$d\events.jsonl")) { & $P score "$d\truth.jsonl" "$d\events.jsonl" | Tee-Object "$d\score.txt" }
"Saved in $d"
