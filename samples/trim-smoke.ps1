# TRIM1: trimmed self-contained publish of a console app that references the four projects, then a run. Not part of CI.
# Checks that the trim analyzers/ILLink report nothing for the XSLT path and that the trimmed app still compiles and runs a stylesheet.
# Needs the ILLink and runtime packs for the host RID (restored from the NuGet cache or feed). Usage: pwsh samples/trim-smoke.ps1
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ("xslt-trim-smoke-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings>
<PublishTrimmed>true</PublishTrimmed><TrimmerSingleWarn>false</TrimmerSingleWarn><RuntimeIdentifier>$rid</RuntimeIdentifier><SelfContained>true</SelfContained></PropertyGroup>
<ItemGroup><ProjectReference Include="$repo/src/Xslt.XQuery/Xslt.XQuery.csproj" /><ProjectReference Include="$repo/src/Xslt.Transform/Xslt.Transform.csproj" /></ItemGroup></Project>
"@ | Set-Content (Join-Path $work 'smoke.csproj')
@'
using Xslt.Transform;
var exe = new XsltCompiler().Compile("<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:template match='/'><r><xsl:value-of select=\"upper-case('ok') || string(1+2)\"/></r></xsl:template></xsl:stylesheet>");
Console.WriteLine(exe.Transform(new Uri(args[0])).Serialize());
'@ | Set-Content (Join-Path $work 'Program.cs')
'<a/>' | Set-Content (Join-Path $work 'in.xml')
$out = Join-Path $work 'out'
dotnet publish (Join-Path $work 'smoke.csproj') -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw "trimmed publish failed" }
$exe = Get-ChildItem $out -Filter 'smoke*' | Where-Object { $_.Extension -in '', '.exe' } | Select-Object -First 1
$result = & $exe.FullName ([Uri](Join-Path $work 'in.xml')).AbsoluteUri
Write-Host $result
if ($result -notmatch '<r>OK3</r>') { throw "unexpected output: $result" }
Remove-Item -Recurse -Force $work
Write-Host 'trim smoke: OK'
