# Opens the real window on made-up data and presses its buttons, like a person would. About 30 seconds.
param([Parameter(Mandatory)][string]$App, [Parameter(Mandatory)][string]$Data)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type 'using System; using System.Runtime.InteropServices; public static class K { [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr x); }'
$A = [Windows.Automation.AutomationElement]; $task = 'WhoDidThatE2E'; $script:bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; '{0} {1}' -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what }
function Get-Window { $c = New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $script:ui.Id); $A::RootElement.FindFirst('Children', $c) }
function Find-Item($name, $sec = 4) { $c = New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name); $end = (Get-Date).AddSeconds($sec); do { $w = Get-Window; if ($w) { $e = $w.FindFirst('Descendants', $c); if ($e) { return $e } }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $end) }
function Press($name) { $e = Find-Item $name; if (-not $e) { $script:bad++; "FAIL no button '$name'"; return }; $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 350 }
function Get-TaskOn { (Get-ScheduledTask $task).State -ne 'Disabled' }
schtasks /create /f /tn $task /sc once /st 23:59 /tr 'cmd /c exit' | Out-Null
try {
    $script:ui = Start-Process "$App\WhoDidThat.exe" "--data `"$Data`"" -PassThru
    Check 'first start shows the welcome page' (Find-Item 'Start watching' 10)
    Press 'Start watching'
    Check 'recorder was started' (Find-Item 'Updater took the screen' 8)
    Check 'recorder is running' (Get-Process WhoDidThatRecorder -EA 0 | ? Path -like "$App*")
    Press 'Stop the task'; Check 'task is stopped' (-not (Get-TaskOn))
    Press 'Turn it back on'; Check 'task is back on' (Get-TaskOn)
    Press 'Ignore it'; Check 'ignored program is gone' (-not (Find-Item 'Updater took the screen' 1))
    Press 'Your changes'; Check 'both changes are listed' ((Find-Item "Stopped the task $task") -and (Find-Item 'Ignored Updater'))
    Press 'Stop ignoring: Updater'; Press 'What happened'; Check 'ignored program is back' (Find-Item 'Updater took the screen')
    Press 'Is this verdict wrong? Remove it'; Check 'next incident is shown' (Find-Item 'cmd opened a black window and closed it')
    Press 'Bring it back'; Check 'verdict is back' (Find-Item 'Updater took the screen')
    foreach ($p in @('Timeline','Updater took the screen'), @('Suspects','Updater bothered you the most'), @('Settings','Clear the history')) { Press $p[0]; Check "page $($p[0])" (Find-Item $p[1]) }
    $ar = -join [char[]](0x627,0x644,0x639,0x631,0x628,0x64A,0x629)
    Press $ar; Check 'switches to Arabic' (-not (Find-Item 'Timeline' 1)); Press 'English'; Check 'and back' (Find-Item 'Timeline')
    # The question box blocks the call, so another process answers it.
    $yes = Start-Job { param($id) Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; $A=[Windows.Automation.AutomationElement]; $c=New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty,$id)),(New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty,'6'))); foreach($i in 1..60){ $b=$A::RootElement.FindFirst('Descendants',$c); if($b){ $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return 'yes' }; Start-Sleep -Milliseconds 250 } } -ArgumentList $script:ui.Id
    Start-Sleep 2; $e = (Get-Window).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Clear the history'))) | ? { $_.Current.ControlType.ProgrammaticName -like '*Button' }
    $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); $null = Wait-Job $yes -Timeout 20; Start-Sleep 1
    Press 'What happened'; Check 'history is cleared' (Find-Item 'All quiet')
    (Get-Window).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Check 'window closes' ($script:ui.WaitForExit(4000))
    foreach ($k in 0x11, 0x12, 0x57) { [K]::keybd_event($k, 0, 0, 0) }; foreach ($k in 0x57, 0x12, 0x11) { [K]::keybd_event($k, 0, 2, 0) }
    $end = (Get-Date).AddSeconds(8); do { Start-Sleep -Milliseconds 200; $n = Get-Process WhoDidThat -EA 0 | ? Path -like "$App*" } until ($n -or (Get-Date) -gt $end)
    if ($n) { $script:ui = $n }; Check 'Ctrl+Alt+W opens the window' ($n -and (Find-Item 'What happened' 8))
    Start-Sleep 3
}
finally {
    schtasks /delete /f /tn $task | Out-Null
    if ($script:ui -and -not $script:ui.HasExited) { $null = $script:ui.CloseMainWindow() }
    Start-Process "$App\WhoDidThatRecorder.exe" "--data `"$Data`" --stop" -Wait; Start-Sleep 1
}
"$($script:bad) failed"
