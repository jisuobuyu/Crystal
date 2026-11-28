# One-click launcher: starts the local server if needed, waits until it listens
# on 7000, then starts the client. Safe to run while either process is already up.
#
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File deploy/launch-local.ps1

param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

$serverDir = Join-Path $Root 'Build\Server\Release'
$clientDir = Join-Path $Root 'Build\Client\Release'
$serverExe = Join-Path $serverDir 'Server.exe'
$clientExe = Join-Path $clientDir 'Client.exe'
$port = 7000
$logFile = Join-Path $env:TEMP 'crystal-launch.log'

function Write-Log([string]$message) {
    try {
        Add-Content -LiteralPath $logFile -Value ("[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $message)
    } catch { }
}

function Test-ServerPort {
    return [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
}

function Show-Error([string]$message) {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show($message, 'Legend of Mir 2', 'OK', 'Warning') | Out-Null
}

Write-Log 'launcher started'

if (-not (Test-Path -LiteralPath $serverExe)) {
    Show-Error "Server.exe not found: $serverExe"
    Write-Log "missing $serverExe"
    exit 1
}
if (-not (Test-Path -LiteralPath $clientExe)) {
    Show-Error "Client.exe not found: $clientExe"
    Write-Log "missing $clientExe"
    exit 1
}

if (Test-ServerPort) {
    Write-Log 'server already listening'
} else {
    if (-not (Get-Process Server -ErrorAction SilentlyContinue)) {
        Write-Log 'starting server'
        Start-Process -FilePath $serverExe -WorkingDirectory $serverDir -WindowStyle Minimized
    } else {
        Write-Log 'server process found, waiting for port'
    }

    $deadline = (Get-Date).AddSeconds(180)
    while (-not (Test-ServerPort)) {
        if ((Get-Date) -gt $deadline) {
            $detail = 'The server did not start listening on port ' + $port + ' within 3 minutes.' + [Environment]::NewLine + 'Check ' + $serverDir + '\Logs\Server for details.'
            Write-Log 'server did not start listening within 180s'
            Show-Error $detail
            exit 1
        }
        Start-Sleep -Seconds 2
    }
    Write-Log 'server is listening'
}

if (Get-Process Client -ErrorAction SilentlyContinue) {
    Write-Log 'client already running, nothing to do'
    exit 0
}

Write-Log 'starting client'
Start-Process -FilePath $clientExe -WorkingDirectory $clientDir
Write-Log 'launcher done'
