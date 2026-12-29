#requires -Version 7.2
param([switch]$PortableOnly)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$root=(Get-Location).Path
$version=(Get-Content release/version.txt -Raw).Trim()
if ($version -cnotmatch '^\d+\.\d+\.\d+(-beta\.[1-9]\d*)?$') {throw 'Bad version'}
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") {throw 'Tag and release/version.txt must match'}
$numeric=($version -split '-')[0]+'.0'
if ((Get-Item DiskCheck.App.exe).VersionInfo.FileVersion -ne $numeric) {throw 'Check AssemblyFileVersion'}
if ((Get-FileHash vendor/smartmontools/bin/smartctl.exe).Hash -ne 'B5DB94E5082C042BE44994B7A4FA8F7B5C8E713B2AB1C9A560D8F7A7995EA27D') {throw 'smartctl mismatch'}
$dist="$root\dist"
$portable="$root\build\Portable"
$payload="$portable\versions\$version"
New-Item -ItemType Directory -Path $dist,$payload | Out-Null
Copy-Item DiskCheck.exe $portable
[IO.File]::WriteAllText("$portable\current.txt",$version)
Copy-Item DiskCheck.App.exe,Readme.txt $payload
Copy-Item vendor/smartmontools $payload -Recurse
$files=[ordered]@{}
foreach($item in Get-ChildItem -LiteralPath $payload -File -Recurse | Sort-Object FullName){
    $name=[IO.Path]::GetRelativePath($payload,$item.FullName).Replace('\','/')
    $files[$name]=(Get-FileHash -LiteralPath $item.FullName).Hash
}
$zip="$dist\DiskCheck-Package.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($payload,$zip)
$data=[ordered]@{
    repository='Sunkist228/DiskCheck'
    version=$version
    notes=(Get-Content release/notes.txt -Raw).Trim()
    size=(Get-Item $zip).Length
    hash=(Get-FileHash $zip).Hash
    files=$files
}
$bytes=[Text.Encoding]::UTF8.GetBytes(($data | ConvertTo-Json -Compress -Depth 6))
[IO.File]::WriteAllBytes("$dist\update.json",$bytes)
$rsa=[Security.Cryptography.RSA]::Create()
try {
    $count=0
    $rsa.ImportPkcs8PrivateKey([Convert]::FromBase64String($env:DISKCHECK_SIGNING_KEY),[ref]$count)
    if($rsa.ToXmlString($false) -cne (Get-Content release/public.xml -Raw).Trim()){throw 'Unexpected signing key'}
    $signature=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$dist\update.sig",$signature)
} finally {
    $rsa.Dispose()
    $env:DISKCHECK_SIGNING_KEY=$null
}
Copy-Item "$dist\update.json","$dist\update.sig" $payload
[IO.Compression.ZipFile]::CreateFromDirectory($portable,"$dist\DiskCheck-Portable.zip")
if ($PortableOnly) { return }
$compiler=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
& $compiler /Qp "/DMyVersion=$version" "/DNumericVersion=$numeric" release/DiskCheck.iss
if ($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
Get-ChildItem $dist -File | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash -LiteralPath $_.FullName).Hash)  $($_.Name)"
} | Set-Content "$dist\SHA256SUMS.txt" -Encoding ascii
