# Checks the output of `dotnet pack Xslt.slnx -c Release -p:IncludeToolFriends=false` (docs/packaging.md, "What is checked").
# Runs on Windows and Linux (PowerShell 7). Usage: pwsh tools/ci/check-packages.ps1 -Directory <pack output> [-RequireSourceLink]
#   -RequireSourceLink  also demands the repository element in the nuspec and the source link map in the symbol packages (CI builds, see packaging.md).
param(
    [Parameter(Mandatory = $true)][string]$Directory,
    [switch]$RequireSourceLink
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$ids = 'Xslt.XPath', 'Xslt.Schema', 'Xslt.XQuery', 'Xslt.Transform'
$failures = New-Object System.Collections.Generic.List[string]
function Fail([string]$message) { $script:failures.Add($message); Write-Host "FAIL: $message" }

function Open-Zip([string]$path) { [System.IO.Compression.ZipFile]::OpenRead($path) }
function Read-Entry($zip, [string]$name, [switch]$Binary) {
    $e = $zip.GetEntry($name)
    if ($null -eq $e) { return $null }
    $ms = New-Object System.IO.MemoryStream
    $s = $e.Open(); $s.CopyTo($ms); $s.Dispose()
    $bytes = $ms.ToArray()
    if ($Binary) { return [System.Text.Encoding]::Latin1.GetString($bytes) }
    return [System.Text.Encoding]::UTF8.GetString($bytes)
}

# exactly four packages and four symbol packages, one of each per id
$nupkgs = @(Get-ChildItem -Path $Directory -Filter '*.nupkg' | Where-Object { $_.Name -notlike '*.snupkg' })
$snupkgs = @(Get-ChildItem -Path $Directory -Filter '*.snupkg')
if ($nupkgs.Count -ne 4) { Fail "expected 4 .nupkg files, found $($nupkgs.Count)" }
if ($snupkgs.Count -ne 4) { Fail "expected 4 .snupkg files, found $($snupkgs.Count)" }

foreach ($id in $ids) {
    $pkg = @($nupkgs | Where-Object { $_.Name -match "^$([regex]::Escape($id))\.\d" })
    $sym = @($snupkgs | Where-Object { $_.Name -match "^$([regex]::Escape($id))\.\d" })
    if ($pkg.Count -ne 1) { Fail "$id : expected one .nupkg, found $($pkg.Count)"; continue }
    if ($sym.Count -ne 1) { Fail "$id : expected one .snupkg, found $($sym.Count)"; continue }

    $zip = Open-Zip $pkg[0].FullName
    try {
        # the tool friend assemblies (InternalsVisibleTo for the conformance tools) must not ship
        $dll = Read-Entry $zip "lib/net10.0/$id.dll" -Binary
        if ($null -eq $dll) { Fail "$id : lib/net10.0/$id.dll is missing" }
        elseif ([regex]::IsMatch($dll, 'Qt3Runner|Benchmarks|SecurityFuzz|XsltRunner[^.]')) { Fail "$id : a tool friend assembly name is in $id.dll" }
        # XML documentation, readme, license and notices are packed
        foreach ($entry in "lib/net10.0/$id.xml", 'README.md', 'EULA.md', 'THIRD-PARTY-NOTICES.md') {
            if ($null -eq $zip.GetEntry($entry)) { Fail "$id : $entry is missing from the package" }
        }
        $nuspec = Read-Entry $zip "$id.nuspec"
        # exact dependencies between the four packages
        $expected = switch ($id) {
            'Xslt.XPath' { @() }
            'Xslt.Schema' { @('Xslt.XPath') }
            'Xslt.XQuery' { @('Xslt.XPath') }
            'Xslt.Transform' { @('Xslt.XPath', 'Xslt.Schema') }
        }
        $found = @([regex]::Matches($nuspec, '<dependency id="([^"]+)" version="([^"]*)"'))
        foreach ($dep in $expected) {
            $m = $found | Where-Object { $_.Groups[1].Value -eq $dep }
            if (-not $m) { Fail "$id : dependency on $dep is missing" }
            elseif ($m.Groups[2].Value -notmatch '^\[[^\]]+\]$') { Fail "$id : dependency on $dep is not an exact range: $($m.Groups[2].Value)" }
        }
        foreach ($m in $found) { if ($expected -notcontains $m.Groups[1].Value) { Fail "$id : unexpected dependency $($m.Groups[1].Value) (SourceLink must be PrivateAssets=All)" } }
        if ($RequireSourceLink -and $nuspec -notmatch '<repository type="git" url="[^"]+"[^>]* commit="[0-9a-f]{40}"') { Fail "$id : the nuspec has no repository element with a commit" }
    }
    finally { $zip.Dispose() }

    $zip = Open-Zip $sym[0].FullName
    try {
        $pdb = Read-Entry $zip "lib/net10.0/$id.pdb" -Binary
        if ($null -eq $pdb) { Fail "$id : the symbol package has no pdb" }
        elseif ($RequireSourceLink -and -not $pdb.Contains('raw.githubusercontent.com')) { Fail "$id : the pdb has no source link map" }
    }
    finally { $zip.Dispose() }
}

if ($failures.Count -gt 0) { Write-Host "$($failures.Count) package check(s) failed"; exit 1 }
Write-Host "package checks passed ($($nupkgs.Count) packages, $($snupkgs.Count) symbol packages)"
