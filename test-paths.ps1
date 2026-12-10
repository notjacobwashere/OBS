# Run with .NET 10 SDK on Windows, after applying the patch. Supply existing writable drive roots.
param([Parameter(Mandatory=$true)][string]$Repository, [string[]]$Roots = @($env:TEMP))
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $Repository).Path
foreach ($root in $Roots) {
    $base = (Resolve-Path -LiteralPath $root).Path
    foreach ($name in @('Controller overlay', 'Overlay Unicode Ω')) {
        $temp = Join-Path $base (('Flydigi-test-' + [guid]::NewGuid()) + '\' + $name)
        try {
            dotnet publish (Join-Path $repo 'tests\OverlayIntegration.Tests.csproj') -c Release -o $temp
            if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
            # Run from a different working directory than the executable/config.
            Push-Location $repo
            try {
                dotnet (Join-Path $temp 'OverlayIntegration.Tests.dll')
                if ($LASTEXITCODE -ne 0) { throw "Integration test failed at $temp" }
                Write-Host "PASS: $temp"
            } finally { Pop-Location }
        } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force } }
    }
}
