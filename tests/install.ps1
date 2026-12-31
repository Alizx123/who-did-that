# Installs, updates, breaks an update on purpose, removes and installs again, on this PC. One admin prompt, about a minute.
# Your history and settings are kept. It ends with the program installed.
#   build.ps1 -Version 0.4.0 -Out <a> ; build.ps1 -Version 0.4.1 -Out <b> ; install.ps1 <a> <b> <empty folder for notes>
param([Parameter(Mandatory)][string]$Old, [Parameter(Mandatory)][string]$New, [Parameter(Mandatory)][string]$Notes, [switch]$AsAdmin)
$target = "$env:ProgramFiles\Who Did That"; $data = "$env:ProgramData\WhoDidThat"; $key = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WhoDidThat'; $script:bad = 0
function Wait-File($name, $sec = 90) { $end = (Get-Date).AddSeconds($sec); while (-not (Test-Path "$Notes\$name")) { if ((Get-Date) -gt $end) { throw "waited too long for $name" }; Start-Sleep -Milliseconds 200 } }
if ($AsAdmin) {
    function Step($n, $exe, $arg) { $p = Start-Process $exe $arg -PassThru; if (-not $p.WaitForExit(60000)) { $p.Kill() }; Set-Content "$Notes\$n.tmp" $p.ExitCode; Rename-Item "$Notes\$n.tmp" $n }
    try {
        Step 1 "$Old\WhoDidThat-Setup.exe" '/silent'; Wait-File 1ok
        Step 2 "$New\WhoDidThat-Setup.exe" '/silent /open'; Wait-File 2ok
        $lock = [IO.File]::Open("$target\WhoDidThat.deps.json", 'Open', 'Read', 'Read'); try { Step 3 "$Old\WhoDidThat-Setup.exe" '/silent' } finally { $lock.Dispose() }; Wait-File 3ok
        Step 4 "$target\uninstall.exe" '/silent'; Wait-File 4ok
        Step 5 "$Old\WhoDidThat-Setup.exe" '/silent'
    } catch { $_ | Out-File "$Notes\admin-error.txt" }
    return
}
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; '{0} {1}' -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what }
function Get-Code($n) { Wait-File $n; (Get-Content "$Notes\$n").Trim() }
function Get-Running($name) { (Get-Process $name -EA 0 | Measure-Object).Count }
function Test-Running { $end = (Get-Date).AddSeconds(8); do { Start-Sleep -Milliseconds 300; $p = Get-Running WhoDidThatRecorder } until ($p -or (Get-Date) -gt $end); if ($p) { Start-Sleep 2 }; (Get-Running WhoDidThatRecorder) -eq 1 } # and it stays
function Get-History { & "$target\WhoDidThatRecorder.exe" --health | Out-String }
$bytes = (Get-Item "$data\history.db").Length
Start-Process powershell "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" `"$Old`" `"$New`" `"$Notes`" -AsAdmin" -Verb RunAs -WindowStyle Hidden
try {
    Check 'install works' ((Get-Code 1) -eq '0')
    Check 'recorder runs' (Test-Running)
    Check 'listed in Windows with its version' ((Get-ItemProperty $key).DisplayVersion -eq '0.4.0')
    Check 'in the Start menu' (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Who Did That.lnk")
    Check 'start entry of the uninstalled copy is gone' (-not (Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -EA 0).WhoDidThat)
    Check 'history came along' ((Get-Item "$data\history.db").Length -ge $bytes)
    $can = $false; try { [IO.File]::WriteAllText("$data\x.txt", 'x'); $can = $true } catch { }; Check 'a normal user cannot write the history folder' (-not $can)
    $can = $false; try { [IO.File]::OpenWrite("$data\history.db").Dispose(); $can = $true } catch { }; Check 'or the history' (-not $can)
    $can = $false; try { [IO.File]::WriteAllText("$target\x.txt", 'x'); $can = $true } catch { }; Check 'or the program folder' (-not $can)
    $s = New-Object -ComObject Schedule.Service; $s.Connect(); $t = $s.GetFolder('\').GetTask('Who Did That')
    Check 'task runs it as admin at sign-in' ($t.Xml -match 'HighestAvailable' -and $t.Xml -match 'LogonTrigger')
    $can = $false; try { $t.Enabled = $false; $can = $true } catch { }; Check 'a normal user cannot change the task' (-not $can)
    # The window, with normal rights, talks to the recorder, with admin rights.
    $h = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($data.ToLowerInvariant())); $n = 'WhoDidThat-' + (-join ($h[0..7] | % { $_.ToString('X2') }))
    foreach ($x in 'changed', 'stop') { $e = $null; $ok = [Threading.EventWaitHandle]::TryOpenExisting("$n-$x", [Security.AccessControl.EventWaitHandleRights]::Modify, [ref]$e); Check "the window can reach the recorder ($x)" $ok }
    $m = $null; Check 'and sees that it runs' ([Threading.Mutex]::TryOpenExisting($n, [Security.AccessControl.MutexRights]::Synchronize, [ref]$m)); if ($m) { $m.Dispose() }
    if ($e) { [void]$e.Set(); Start-Sleep 3; Check 'stops when asked' ((Get-Running WhoDidThatRecorder) -eq 0); [void]$t.Run($null); Check 'and starts again without a prompt' (Test-Running) }
    New-Item "$Notes\1ok" | Out-Null

    Check 'update works' ((Get-Code 2) -eq '0')
    Check 'new version is listed' ((Get-ItemProperty $key).DisplayVersion -eq '0.4.1'); Check 'recorder runs after it' (Test-Running)
    $end = (Get-Date).AddSeconds(10); do { Start-Sleep -Milliseconds 300; $w = Get-Running WhoDidThat } until ($w -or (Get-Date) -gt $end)
    $owner = if ($w) { (Get-Process WhoDidThat | select -First 1).Path }; Check 'window opens again, with normal rights' ($owner -like "$target*")
    Check 'nothing left behind' (-not (Test-Path "$target.old") -and -not (Test-Path "$target.new")); New-Item "$Notes\2ok" | Out-Null

    Check 'a broken update says so' ((Get-Code 3) -eq '1')
    Check 'and the version before it stays' ((Get-Item "$target\WhoDidThat.dll").VersionInfo.ProductVersion -eq '0.4.1' -and (Get-ItemProperty $key).DisplayVersion -eq '0.4.1'); Check 'and runs' (Test-Running); New-Item "$Notes\3ok" | Out-Null

    Check 'removal works' ((Get-Code 4) -eq '0'); Start-Sleep 5
    Check 'program folder is gone' (-not (Test-Path $target)); Check 'nothing is running' ((Get-Running WhoDidThatRecorder) + (Get-Running WhoDidThat) -eq 0)
    $left = $true; try { [void]$s.GetFolder('\').GetTask('Who Did That') } catch { $left = $false }; Check 'task, shortcut and Windows entry are gone' (-not $left -and -not (Test-Path $key) -and -not (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Who Did That.lnk"))
    Check 'history is kept' ((Get-Item "$data\history.db").Length -ge $bytes); New-Item "$Notes\4ok" | Out-Null

    Check 'installs again' ((Get-Code 5) -eq '0' -and (Test-Running)); Get-History
}
catch { $script:bad++; "FAIL $_" }
if (Test-Path "$Notes\admin-error.txt") { Get-Content "$Notes\admin-error.txt" }
"$($script:bad) failed"
