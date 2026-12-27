param([switch]$LocalOnly, [switch]$NoBrowser)
$ErrorActionPreference = 'Stop'
$root = 'E:\OldMU\PvPWatcher'
if ($PSScriptRoot -ne "$root\app" -or !(Test-Path -LiteralPath "$root\postgres\PG_VERSION")) {
    throw 'Watcher needs the database on E:'
}
$pg = 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe'
& $pg status -D "$root\postgres" *> $null
if ($LASTEXITCODE -ne 0) {
    & $pg start -D "$root\postgres" -l "$root\logs\postgres.log" -w
    if ($LASTEXITCODE -ne 0) { throw 'Watcher PostgreSQL startup failed' }
}
$url = 'http://127.0.0.1:17862'
function Test-WatcherPanel {
    try {
        $response = Invoke-RestMethod "$url/data" -TimeoutSec 4
        return ($null -ne $response.status)
    } catch {
        return $false
    }
}
if (!(Test-WatcherPanel)) {
    $arguments = @('-B', 'watcher.py')
    if ($LocalOnly) { $arguments += '--local' }
    $python = (Get-Command python.exe).Source
    $process = Start-Process -FilePath $python -WorkingDirectory $PSScriptRoot -ArgumentList $arguments -WindowStyle Hidden -PassThru
    for ($attempt = 0; $attempt -lt 10; $attempt++) {
        Start-Sleep -Milliseconds 500
        if ($process.HasExited) { throw 'Watcher receiver exited' }
        if (Test-WatcherPanel) { break }
    }
}
if (!(Test-WatcherPanel)) { throw 'Local panel unavailable' }
try {
    $sim = 'D:\Projects\mu\deploy\oldmu\watcher'
    $ready = $false
    try {
        $ready = $null -ne (Invoke-RestMethod 'http://127.0.0.1:17863/state' -TimeoutSec 2).options
    } catch { $ready = $false }
    if (!$ready -and (Test-Path -LiteralPath "$sim\simulator.py")) {
        Start-Process -FilePath (Get-Command python.exe).Source -WorkingDirectory $sim -ArgumentList '-B','simulator.py' -WindowStyle Hidden
    }
} catch { Write-Warning "PvP Simulator unavailable. Watcher is still running." }
if (!$NoBrowser) { Start-Process $url }
Write-Output $url
