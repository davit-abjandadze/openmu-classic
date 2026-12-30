<#
.SYNOPSIS
    Copies the backups of the Old MU server to this computer.

.DESCRIPTION
    The server writes a database dump every 6 hours into deploy/oldmu/backups, on its own disk.
    This script keeps a second copy on another machine:

    * every database dump which isn't copied yet (the size is compared with the server),
    * every archive of the Olympiad files (heroes, rankings, handed out rewards), which the server
      writes next to the dumps,
    * a fresh archive of the website data (docker volume oldmu_website-data: donation orders and
      settings, registrations, keys), but not the photos and videos of the support chats: they can take
      2 GB, and every run would copy them again.

    Copies older than -KeepDays are deleted. Each run appends a line to backup.log in the target folder.
    It's meant to run from the Windows task scheduler, see README.md.

.EXAMPLE
    .\Pull-OldMuBackups.ps1 -Target D:\OldMuBackups
#>
param(
    [string] $Server = 'admini@192.168.0.114',
    [string] $KeyFile = (Join-Path $env:USERPROFILE '.ssh\claudent_ed25519'),
    [string] $Target = 'D:\OldMuBackups',
    [int] $KeepDays = 60
)

$ErrorActionPreference = 'Stop'
$ssh = Join-Path $env:SystemRoot 'System32\OpenSSH\ssh.exe'
$scp = Join-Path $env:SystemRoot 'System32\OpenSSH\scp.exe'
$sshOptions = @('-i', $KeyFile, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=20')
$remoteBackups = 'openmu/deploy/oldmu/backups'
$remoteWebsiteArchive = 'openmu/website-data-for-pc.tgz'
$dbTarget = Join-Path $Target 'db'
$websiteTarget = Join-Path $Target 'website-data'
$olympiadTarget = Join-Path $Target 'olympiad'
$log = Join-Path $Target 'backup.log'

function Write-BackupLog([string] $Message) {
    Add-Content -Path $log -Value ("{0} {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message) -Encoding UTF8
}

function Invoke-Remote([string] $Command) {
    $output = & $ssh @sshOptions $Server $Command
    if ($LASTEXITCODE -ne 0) {
        throw "ssh failed with exit code $LASTEXITCODE`: $Command"
    }

    return $output
}

function Copy-FromServer([string] $RemotePath, [string] $LocalPath) {
    $partial = "$LocalPath.part"
    & $scp @sshOptions -q -p "$($Server):$RemotePath" $partial
    if ($LASTEXITCODE -ne 0) {
        Remove-Item -Path $partial -Force -ErrorAction SilentlyContinue
        throw "scp failed with exit code $LASTEXITCODE`: $RemotePath"
    }

    return $partial
}

function Get-NameDate([string] $Name) {
    # The names contain the UTC time of the backup: openmu-20261201-091520.dump, website-data-20261201-091520.tgz
    if ($Name -match '-(\d{8})-(\d{6})\.') {
        return [datetime]::ParseExact($Matches[1] + $Matches[2], 'yyyyMMddHHmmss', [Globalization.CultureInfo]::InvariantCulture)
    }

    return $null
}

New-Item -ItemType Directory -Force -Path $dbTarget, $websiteTarget, $olympiadTarget | Out-Null

try {
    # 1. Database dumps: "name size" of each dump on the server.
    $copied = 0
    $remoteDumps = Invoke-Remote "cd $remoteBackups && stat -c '%n %s' openmu-*.dump"
    $newest = $null
    foreach ($line in $remoteDumps) {
        $name, $size = $line -split ' '
        if ($name -notmatch '^openmu-\d{8}-\d{6}\.dump$') {
            continue
        }

        $date = Get-NameDate $name
        if ($null -eq $newest -or $date -gt $newest) {
            $newest = $date
        }

        $local = Join-Path $dbTarget $name
        if ((Test-Path $local) -and (Get-Item $local).Length -eq [long]$size) {
            continue
        }

        $partial = Copy-FromServer "$remoteBackups/$name" $local
        if ((Get-Item $partial).Length -ne [long]$size) {
            Remove-Item -Path $partial -Force
            throw "the copy of $name has the wrong size"
        }

        Move-Item -Path $partial -Destination $local -Force
        $copied++
    }

    # 1b. Olympiad archives, written by the server's backup next to the dumps.
    $olympiadCopied = 0
    $remoteArchives = Invoke-Remote "cd $remoteBackups && stat -c '%n %s' olympiad-*.tgz 2>/dev/null || true"
    foreach ($line in $remoteArchives) {
        $name, $size = $line -split ' '
        if ($name -notmatch '^olympiad-\d{8}-\d{6}\.tgz$') {
            continue
        }

        $local = Join-Path $olympiadTarget $name
        if ((Test-Path $local) -and (Get-Item $local).Length -eq [long]$size) {
            continue
        }

        $partial = Copy-FromServer "$remoteBackups/$name" $local
        if ((Get-Item $partial).Length -ne [long]$size) {
            Remove-Item -Path $partial -Force
            throw "the copy of $name has the wrong size"
        }

        Move-Item -Path $partial -Destination $local -Force
        $olympiadCopied++
    }

    # 2. Website data: an archive of the volume, written on the server and copied.
    $stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
    Invoke-Remote "docker run --rm --network none -v oldmu_website-data:/d:ro alpine tar czf - -C /d --exclude=support-files . > $remoteWebsiteArchive && test -s $remoteWebsiteArchive" | Out-Null
    $websiteLocal = Join-Path $websiteTarget "website-data-$stamp.tgz"
    $partial = Copy-FromServer $remoteWebsiteArchive $websiteLocal
    Move-Item -Path $partial -Destination $websiteLocal -Force
    Invoke-Remote "rm -f $remoteWebsiteArchive" | Out-Null

    # 3. Old copies.
    $limit = (Get-Date).ToUniversalTime().AddDays(-$KeepDays)
    $removed = 0
    foreach ($file in Get-ChildItem -Path $dbTarget, $websiteTarget, $olympiadTarget -File) {
        $date = Get-NameDate $file.Name
        if ($null -ne $date -and $date -lt $limit) {
            Remove-Item -Path $file.FullName -Force
            $removed++
        }
    }

    $message = "OK: $copied new database dumps, $olympiadCopied new Olympiad archives, website data $((Get-Item $websiteLocal).Length) bytes, $removed old copies removed"
    if ($null -eq $newest -or $newest -lt (Get-Date).ToUniversalTime().AddHours(-12)) {
        $message += "; WARNING: the newest dump on the server is from $newest UTC, the server backup may have stopped"
    }

    Write-BackupLog $message
}
catch {
    Write-BackupLog "FAILED: $($_.Exception.Message)"
    exit 1
}
