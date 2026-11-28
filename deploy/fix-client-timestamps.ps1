# Restores the exact 100ns timestamps from the patch list onto downloaded files.
# The launcher compares both file length and last-write time (see
# Client/Forms/AMain.cs -> GetFileInformation), so without this step it would
# re-download files whose timestamps do not match exactly.
#
# Usage: pwsh -File deploy/fix-client-timestamps.ps1 [-Manifest <path>]

param(
    [string]$Manifest = (Join-Path $env:TEMP 'crystal-client-times.json')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Manifest)) {
    throw "Manifest not found: $Manifest (run deploy/download-client-data.mjs first)"
}

$items = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
Write-Output "Applying $($items.Count) timestamps..."

$fixed = 0
$missing = 0
foreach ($item in $items) {
    if (-not (Test-Path -LiteralPath $item.p)) {
        Write-Warning "Missing: $($item.p)"
        $missing++
        continue
    }
    [IO.File]::SetLastWriteTime($item.p, [DateTime]::FromBinary([int64]$item.t))
    $fixed++
}

$mismatch = 0
foreach ($item in $items) {
    if (-not (Test-Path -LiteralPath $item.p)) { continue }
    $expected = [DateTime]::FromBinary([int64]$item.t).Ticks
    $actual = [IO.FileInfo]::new($item.p).LastWriteTime.Ticks
    if ($expected -ne $actual) {
        $mismatch++
        if ($mismatch -le 5) { Write-Warning "Timestamp mismatch: $($item.p)" }
    }
}

Write-Output "Fixed: $fixed, missing: $missing, mismatched: $mismatch"
if ($mismatch -gt 0 -or $missing -gt 0) { exit 1 }
Write-Output 'All client files match the patch list.'
