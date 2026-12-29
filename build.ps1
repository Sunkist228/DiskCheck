param([switch]$Tests)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 $csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
 $opts=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/r:System.Web.Extensions.dll','/r:System.Management.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll')
 $opts+=@('/r:System.IO.Compression.dll','/resource:release\public.xml,diskcheck.public','/resource:release\version.txt,diskcheck.version')
 if($Tests) {
   & $csc @opts /target:exe /define:TEST /win32icon:disk.ico /main:Check /out:Check.exe src\*.cs shared\*.cs launcher\*.cs tests\*.cs
   if($LASTEXITCODE -ne 0){throw 'Compile error'}
   & .\Check.exe
 } else {
   & $csc @opts /target:winexe /win32manifest:app.manifest /win32icon:disk.ico /main:App /out:DiskCheck.App.exe src\*.cs shared\*.cs
   if($LASTEXITCODE -ne 0){throw 'Compile error'}
   & $csc @opts /target:winexe /win32manifest:app.manifest /win32icon:disk.ico /main:Start /out:DiskCheck.exe launcher\*.cs shared\*.cs
 }
 if($LASTEXITCODE -ne 0){throw 'Build or test failure'}
} finally {Pop-Location}


