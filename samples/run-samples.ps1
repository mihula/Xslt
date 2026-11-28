# Builds and runs the four sample hosts against the PACKED packages (no project references): docs/packaging.md, samples/README.md.
# Usage:  pwsh samples/run-samples.ps1 [-PackageDirectory <dir with the four .nupkg files>] [-Configuration Release]
# Without -PackageDirectory the script packs the solution itself (dotnet pack Xslt.slnx -p:IncludeToolFriends=false) into a temporary directory.
# Every sample exits with a non-zero code when its result differs from what it states and prints '<name> OK' last; this script fails when a build or a run fails
# or when that line is missing from the output (the smoke check). The samples build with TreatWarningsAsErrors (samples/Directory.Build.props).
param(
    [string]$PackageDirectory = '',
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$samples = $PSScriptRoot
$repo = Split-Path -Parent $samples

if (-not $PackageDirectory) {
    $PackageDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('xslt-samples-pack-' + [guid]::NewGuid().ToString('N'))
    Write-Host "packing into $PackageDirectory"
    dotnet pack (Join-Path $repo 'Xslt.slnx') -c $Configuration -p:IncludeToolFriends=false -o $PackageDirectory --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet pack failed' }
}

$packages = @(Get-ChildItem -Path $PackageDirectory -Filter 'Xslt.*.nupkg' | Where-Object { $_.Name -notlike '*.snupkg' })
if ($packages.Count -ne 4) { throw "expected the four Xslt.* packages in $PackageDirectory, found $($packages.Count)" }
$version = $packages[0].Name -replace '^Xslt\.[A-Za-z]+\.(.+)\.nupkg$', '$1'

# A feed and a package cache of their own: the packages of an earlier build with the same version must not be picked from the user cache.
$feed = Join-Path $samples '.feed'
$cache = Join-Path $samples '.packages'
foreach ($d in $feed, $cache) { if (Test-Path $d) { Remove-Item -Recurse -Force $d } }
New-Item -ItemType Directory -Path $feed | Out-Null
$packages | Copy-Item -Destination $feed
Write-Host "samples use package version $version from $feed"

$failed = @()
foreach ($name in 'XsltHost', 'XPathHost', 'SchemaHost', 'SchemaAwareHost') {
    $project = Join-Path $samples "$name/$name.csproj"
    Write-Host "=== $name"
    foreach ($d in 'bin', 'obj') { $p = Join-Path $samples "$name/$d"; if (Test-Path $p) { Remove-Item -Recurse -Force $p } }
    dotnet restore $project --packages $cache -p:XsltPackagesVersion=$version --nologo -v q
    if ($LASTEXITCODE -ne 0) { $failed += "$name (restore)"; continue }
    dotnet build $project -c $Configuration --no-restore -p:XsltPackagesVersion=$version -warnaserror --nologo -v q
    if ($LASTEXITCODE -ne 0) { $failed += "$name (build)"; continue }
    dotnet run --project $project -c $Configuration --no-build | Tee-Object -Variable output
    if ($LASTEXITCODE -ne 0) { $failed += "$name (run, exit code $LASTEXITCODE)"; continue }
    if (-not (@($output) -contains "$name OK")) { $failed += "$name (run, the line '$name OK' is missing from the output)" }
}

if ($failed.Count -gt 0) { Write-Host "FAILED: $($failed -join '; ')"; exit 1 }
Write-Host 'all samples passed'
