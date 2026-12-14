<#
    Installs (or removes, with -Uninstall) a "Compress for Discord" entry on the right-click
    menu of common video files.

    Registers under SystemFileAssociations\<ext>\shell for each extension below — this is
    Microsoft's documented merge point specifically for verbs that must keep showing regardless
    of which app owns the extension. Two earlier attempts didn't survive contact with this
    machine's actual setup:
      - SystemFileAssociations\video\shell (the generic "video" kind): merged correctly into the
        registry's HKCR view but Explorer never rendered it.
      - Plain <ext>\shell\CompressForDiscord: rendered fine for extensions with no user-chosen
        default app, but Explorer silently drops it for any extension that has a "UserChoice"
        default (e.g. .mp4 was set to open in mpv) — confirmed 2026-10-21.
    Per-user (HKCU), no admin rights required.
#>
param(
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

$Extensions = '.mp4', '.mov', '.mkv', '.avi', '.webm', '.wmv', '.m4v', '.flv', '.mpg', '.mpeg', '.ts', '.3gp'
$ScriptPath = Join-Path $PSScriptRoot 'Invoke-CompressForDiscordContextMenu.ps1'

# Earlier registration shapes (no longer used) — clean them up if present from a previous install.
$LegacyKeyPaths = @('HKCU:\Software\Classes\SystemFileAssociations\video\shell\CompressForDiscord')
foreach ($ext in $Extensions)
{
    $LegacyKeyPaths += "HKCU:\Software\Classes\$ext\shell\CompressForDiscord"
}

if ($Uninstall)
{
    $removed = 0
    foreach ($ext in $Extensions)
    {
        $keyPath = "HKCU:\Software\Classes\SystemFileAssociations\$ext\shell\CompressForDiscord"
        if (Test-Path $keyPath)
        {
            Remove-Item -Path $keyPath -Recurse -Force
            $removed++
        }
    }
    foreach ($legacyPath in $LegacyKeyPaths)
    {
        if (Test-Path $legacyPath)
        {
            Remove-Item -Path $legacyPath -Recurse -Force
            $removed++
        }
    }

    if ($removed -gt 0)
    {
        Write-Host "Removed the `"Compress for Discord`" context menu entry ($removed location(s))." -ForegroundColor Green
    }
    else
    {
        Write-Host 'Context menu entry was not installed.' -ForegroundColor Yellow
    }
    return
}

if (!(Test-Path $ScriptPath))
{
    throw "Wrapper script not found: $ScriptPath"
}

foreach ($legacyPath in $LegacyKeyPaths)
{
    if (Test-Path $legacyPath)
    {
        Remove-Item -Path $legacyPath -Recurse -Force
    }
}

# PSCommonUtils targets PowerShell 7+ (Core); Windows PowerShell 5.1's "powershell.exe" can't load
# it. Prefer the standalone MSI/winget install; otherwise use the Store install's app-execution
# alias, never the package's own path under Program Files\WindowsApps, which carries the version
# number and breaks on every update. (The MSI install was replaced by the Store one on
# 2026-12-11, which left the menu entry pointing at a missing pwsh.exe and Explorer showing
# "Select an app to open this file" instead.) Re-run this script after switching installs.
$PwshPath = "$env:ProgramFiles\PowerShell\7\pwsh.exe"
if (!(Test-Path $PwshPath))
{
    $PwshPath = "$env:LOCALAPPDATA\Microsoft\WindowsApps\pwsh.exe"
    if (!(Test-Path $PwshPath))
    {
        throw 'pwsh.exe (PowerShell 7+) was not found. Install it before setting up this context menu entry.'
    }
}

$command = "`"$PwshPath`" -NoLogo -NoProfile -ExecutionPolicy Bypass -File `"$ScriptPath`" `"%1`""
$iconPath = "$env:SystemRoot\System32\zipfldr.dll,0"

foreach ($ext in $Extensions)
{
    $keyPath = "HKCU:\Software\Classes\SystemFileAssociations\$ext\shell\CompressForDiscord"
    $commandPath = "$keyPath\command"

    New-Item -Path $keyPath -Force | Out-Null
    Set-ItemProperty -Path $keyPath -Name '(Default)' -Value 'Compress for Discord'
    Set-ItemProperty -Path $keyPath -Name 'Icon' -Value $iconPath

    New-Item -Path $commandPath -Force | Out-Null
    Set-ItemProperty -Path $commandPath -Name '(Default)' -Value $command
}

Write-Host "Installed on $($Extensions.Count) extensions: $($Extensions -join ', ')" -ForegroundColor Green
Write-Host 'Right-click a video file and look for "Compress for Discord".' -ForegroundColor Green
