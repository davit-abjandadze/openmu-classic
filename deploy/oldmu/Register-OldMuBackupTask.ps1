<#
.SYNOPSIS
    Sets up the copy of the Old MU backups on this computer: copies Pull-OldMuBackups.ps1 into the target folder
    and registers the scheduled task "Old MU backup to D", which runs it four times a day.

.DESCRIPTION
    The task runs 30 minutes after each backup of the server (01:15, 07:15, 13:15 and 19:15 Tbilisi time),
    while the user is logged on, without a window. A run which was missed, because the computer was off,
    is done as soon as it's on again. Running it again replaces the task and the copied script.

    Remove it with:  Unregister-ScheduledTask -TaskName 'Old MU backup to D'

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Register-OldMuBackupTask.ps1
#>
param(
    [string] $Target = 'D:\OldMuBackups',
    [string[]] $Times = @('01:45', '07:45', '13:45', '19:45')
)

$ErrorActionPreference = 'Stop'
$taskName = 'Old MU backup to D'

New-Item -ItemType Directory -Force -Path $Target | Out-Null
$script = Join-Path $Target 'Pull-OldMuBackups.ps1'
Copy-Item -Path (Join-Path $PSScriptRoot 'Pull-OldMuBackups.ps1') -Destination $script -Force

# A console window would pop up and could take the focus from a game, so the script is started by wscript, hidden.
$launcher = Join-Path $Target 'Run-Hidden.vbs'
$vbs = @(
    "' Starts the Old MU backup script without a window (for the task scheduler), so that it",
    "' doesn't take the focus from a game. The exit code of the script is passed on.",
    "WScript.Quit CreateObject(""WScript.Shell"").Run(""powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File """"$script"""""", 0, True)"
)
Set-Content -Path $launcher -Value $vbs -Encoding ASCII

$action = New-ScheduledTaskAction -Execute 'wscript.exe' -Argument "`"$launcher`"" -WorkingDirectory $Target
$triggers = $Times | ForEach-Object { New-ScheduledTaskTrigger -Daily -At $_ }
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -RunOnlyIfNetworkAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 30)
$principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
$description = "Copies the database dumps and the website data of the Old MU server to $Target. Script: deploy/oldmu/Pull-OldMuBackups.ps1 of the repository."
Register-ScheduledTask -TaskName $taskName -Description $description -Action $action -Trigger $triggers -Settings $settings -Principal $principal -Force | Out-Null

$info = Get-ScheduledTaskInfo -TaskName $taskName
Write-Host "Registered '$taskName'. Next run: $($info.NextRunTime). Log: $(Join-Path $Target 'backup.log')"
