# Run from a Windows checkout after applying standalone-sync.patch.
param([Parameter(Mandatory=$true)][string]$Repository, [Parameter(Mandatory=$true)][string]$OutputZip)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $Repository).Path
$out = [IO.Path]::GetFullPath($OutputZip)
if (Test-Path -LiteralPath $out) { throw 'Output ZIP already exists.' }
$temp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$publish = Join-Path $temp 'publish'
$stage = Join-Path $temp 'controller'
try {
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    dotnet publish (Join-Path $repo 'helper-source\FlydigiObsLink.csproj') -c Release -r win-x64 --self-contained true -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Helper build failed.' }
    $executable = Join-Path $publish 'Flydigi OBS Link.exe'
    if (-not (Test-Path -LiteralPath $executable)) { throw 'Published executable was not produced.' }
    Copy-Item -LiteralPath $executable -Destination (Join-Path $repo 'Flydigi OBS Link.exe') -Force
    Copy-Item -LiteralPath $executable -Destination $stage
    foreach ($name in @('loader','cf-fonts','index.html','SETUP.txt','flydigi-obs-startup.lua','FlydigiOBSLink.config.json')) {
        Copy-Item -LiteralPath (Join-Path $repo $name) -Destination $stage -Recurse
    }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $out
    Write-Host "Created $out with the freshly built helper and updated the repository executable."
} finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force } }
