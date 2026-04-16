# Dot-source filter wrappers (Invoke-Ffmpeg, Invoke-Ffplay, Invoke-Ffprobe)
Get-ChildItem -Path "$PSScriptRoot\Filters\*.ps1" -File |
    ForEach-Object { . $_.FullName }

# ── Managed binary injection ──────────────────────────────────────────────────
#
# If Initialize-PSCommonUtils has been run, binaries live in the managed bin dir.
# Prepend it to the session PATH so hardcoded invocations ("ffprobe", "ffmpeg")
# resolve to our binaries without requiring a system-wide PATH change.
# PSDefaultParameterValues covers cmdlets that accept explicit -FfmpegPath etc. params.
#
$script:ManagedBin = Join-Path $env:LOCALAPPDATA 'PSCommonUtils\bin'

if (Test-Path (Join-Path $script:ManagedBin 'ffmpeg.exe')) {
    if ($env:PATH -notlike "*$script:ManagedBin*") {
        $env:PATH = "$script:ManagedBin;$env:PATH"
    }

    $PSDefaultParameterValues['*:FfmpegPath'] = Join-Path $script:ManagedBin 'ffmpeg.exe'
    $PSDefaultParameterValues['*:FfplayPath'] = Join-Path $script:ManagedBin 'ffplay.exe'
}

if (Test-Path (Join-Path $script:ManagedBin 'yt-dlp.exe')) {
    $PSDefaultParameterValues['*:YtdlpPath'] = Join-Path $script:ManagedBin 'yt-dlp.exe'
}

if (Test-Path (Join-Path $script:ManagedBin 'audio-separator.exe')) {
    $PSDefaultParameterValues['*:AudioSeparatorPath'] = Join-Path $script:ManagedBin 'audio-separator.exe'
}
