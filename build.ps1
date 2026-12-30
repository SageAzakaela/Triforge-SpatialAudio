param(
    [Parameter(Mandatory=$true)][string]$TriforgeDir,
    [string]$Dotnet = 'dotnet',
    [string]$Output = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
$gameDir = (Resolve-Path -LiteralPath $TriforgeDir).Path
foreach ($name in @('README.md','LICENSE.txt','CHANGELOG.md','VALIDATION.md')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $PSScriptRoot 'Package')
}
& $Dotnet build (Join-Path $PSScriptRoot 'src/SpatialAudio.csproj') -c Release "-p:TriforgeDir=$gameDir" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& $Dotnet run --project (Join-Path $PSScriptRoot 'tests/Tests.csproj') -c Release "-p:TriforgeDir=$gameDir" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Checks failed' }
New-Item -ItemType Directory -Path $Output -Force | Out-Null
$build = Join-Path $PSScriptRoot 'src/bin/Release/net9.0'
$assets = Join-Path $PSScriptRoot 'Package'
$package = Join-Path ([IO.Path]::GetFullPath($Output)) 'SpatialAudio-0.5.0.tfmod'
$report = Join-Path ([IO.Path]::GetFullPath($Output)) 'pack-report.json'
$arguments = @('--pack', ('"' + $build + '"'), '--pack-assets', ('"' + $assets + '"'), '--pack-out', ('"' + $package + '"'), '--pack-report', ('"' + $report + '"'))
$process = Start-Process -FilePath (Join-Path $gameDir 'Triforge.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "Packaging failed; read $report" }
$zip = [IO.Compression.ZipFile]::OpenRead($package)
try {
    $sounds = @($zip.Entries | Where-Object { $_.FullName -like 'Content/Footsteps/*.wav' })
    if ($sounds.Count -ne 48 -or $null -eq $zip.GetEntry('CREDITS.txt') -or $null -eq $zip.GetEntry('surfaces.json')) { throw 'Package is missing its sounds or credits' }
} finally { $zip.Dispose() }
Write-Output $package
