<#
    Launched by the "Compress for Discord" right-click entry (see Install-ContextMenu.ps1).
    Kept separate from the registry command so the invocation logic can be edited without
    re-running the installer.
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Path
)

$Host.UI.RawUI.WindowTitle = "Compress for Discord - $(Split-Path -Leaf $Path)"

Import-Module PSCommonUtils -Force -ErrorAction Stop

try
{
    Compress-VideoForDiscord -LiteralPath $Path -Force
}
catch
{
    Write-Host ''
    Write-Host 'Compress-VideoForDiscord failed:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
}

Write-Host ''
Read-Host 'Press Enter to close'
