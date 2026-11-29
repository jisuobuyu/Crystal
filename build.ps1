#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds the whole repository and runs the tests.

.DESCRIPTION
    The one command that answers "does this checkout compile?". It builds the solution and then
    runs the test project, so a failure is a non-zero exit rather than a line of output someone has
    to read.

    PatcherWebSite is deliberately not in the solution. It is a legacy ASP.NET "Web Site" folder
    holding the launcher's landing page — no C#, nothing to compile — and the old project type is
    the one thing `dotnet build` cannot handle. The folder is still in the repository; remove it
    from the build, not from disk.

.PARAMETER Configuration
    Debug or Release. Defaults to Release.

.PARAMETER SkipTests
    Build only. Useful when iterating on something that the tests do not cover.

.EXAMPLE
    ./build.ps1

.EXAMPLE
    ./build.ps1 -Configuration Debug -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$solution = Join-Path $root 'Legend of Mir.sln'
$tests = Join-Path $root 'Tests/Crystal.Tests/Crystal.Tests.csproj'

function Invoke-Step {
    param([string] $What, [scriptblock] $Action)

    Write-Host "== $What" -ForegroundColor Cyan

    & $Action

    $code = $LASTEXITCODE

    if ($code -ne 0) {
        # Normalised to 1 so the caller gets a plain failure whatever dotnet reported.
        Write-Host "== $What failed (dotnet exit $code)" -ForegroundColor Red
        exit 1
    }
}

Invoke-Step "build $Configuration" {
    dotnet build $solution -c $Configuration --nologo
}

if ($SkipTests) {
    Write-Host "== tests skipped" -ForegroundColor Yellow
    exit 0
}

Invoke-Step 'test' {
    dotnet test $tests -c $Configuration --nologo
}

Write-Host '== ok' -ForegroundColor Green
