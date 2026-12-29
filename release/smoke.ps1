$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$dir=Join-Path $env:RUNNER_TEMP ("DiskCheck-"+[guid]::NewGuid().ToString("N"))
$version=(Get-Content release/version.txt -Raw).Trim()
function Test-Launcher([string]$Path,[int]$Expected) {
    $result=Start-Process -FilePath "$Path\DiskCheck.exe" -ArgumentList '--verify' -PassThru -Wait -WindowStyle Hidden
    if($result.ExitCode -ne $Expected){throw "Unexpected launcher result $($result.ExitCode), expected $Expected"}
}
Expand-Archive dist/DiskCheck-Portable.zip "$dir\Portable"
Test-Launcher "$dir\Portable" 0
Add-Content -LiteralPath "$dir\Portable\versions\$version\Readme.txt" -Value 'changed'
Test-Launcher "$dir\Portable" 1
Write-Host 'Portable passed. Changed payload refused.'
$installer=Start-Process -FilePath 'dist\DiskCheck-Setup.exe' -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=""$dir\Installed""" -Wait -PassThru -WindowStyle Hidden
if($installer.ExitCode -ne 0){throw 'Setup failed'}
Test-Launcher "$dir\Installed" 0
$uninstall=Start-Process -FilePath "$dir\Installed\unins000.exe" -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru -WindowStyle Hidden
if($uninstall.ExitCode -ne 0 -or (Test-Path "$dir\Installed\DiskCheck.exe")){throw 'Uninstall failed'}
Write-Host 'Setup, signed launch probe and uninstall passed.'
