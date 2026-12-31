# Builds the installer: release\WhoDidThat-Setup.exe. About a minute.
#   .\build.ps1                      the version in Directory.Build.props
#   .\build.ps1 -Version 1.0.1       another one
param([string]$Version, [string]$Out = "$PSScriptRoot\release")
$ErrorActionPreference = 'Stop'
if (-not $Version) { $Version = ([xml](Get-Content "$PSScriptRoot\Directory.Build.props")).Project.PropertyGroup.Version }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3, not '$Version'" }
$work = Join-Path ([IO.Path]::GetTempPath()) ("wdt-build-" + [guid]::NewGuid().ToString('N')); $files = "$work\files"
function Invoke-Dotnet { & dotnet @args; if ($LASTEXITCODE) { throw "dotnet $($args[0]) $($args[1]) failed" } }
try {
    # Both programs share one folder and one copy of .NET, so people have nothing else to install.
    foreach ($p in 'Recorder', 'Ui') { Invoke-Dotnet publish "$PSScriptRoot\src\$p" -c Release -r win-x64 --self-contained true -o $files -v q --nologo "-p:Version=$Version" "-p:DebugType=none" "-p:SatelliteResourceLanguages=en" }
    Invoke-Dotnet publish "$PSScriptRoot\src\Setup" -c Release -o "$work\un" -v q --nologo "-p:Version=$Version"
    Copy-Item "$work\un\uninstall.exe" $files
    if (Test-Path "$PSScriptRoot\LICENSE") { Copy-Item "$PSScriptRoot\LICENSE" "$files\LICENSE.txt" }
    Copy-Item "$PSScriptRoot\src\Ui\Fonts\*.txt" $files
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($files, "$work\payload.zip", 'Optimal', $false)
    Invoke-Dotnet publish "$PSScriptRoot\src\Setup" -c Release -o "$work\setup" -v q --nologo "-p:Version=$Version" "-p:Payload=$work\payload.zip"
    New-Item -ItemType Directory -Force $Out | Out-Null
    Copy-Item "$work\setup\WhoDidThat-Setup.exe" $Out -Force
    $f = Get-Item "$Out\WhoDidThat-Setup.exe"
    '{0} {1}: {2:0} MB, {3:0} MB installed, sha256 {4}' -f $f.Name, $Version, ($f.Length / 1MB), ((Get-ChildItem $files -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), (Get-FileHash $f).Hash.ToLower()
}
finally { if (Test-Path $work) { Remove-Item -Recurse -Force $work } }
