@{
    RootModule        = 'PSCommonUtils.psm1'
    ModuleVersion     = '0.0.1'
    CompatiblePSEditions = @('Core')
    GUID              = '00000000-0000-0000-0000-000000000000'
    Author            = 'Ryan'
    PowerShellVersion = '7.0'
    CompanyName       = 'Unknown'
    Copyright         = '(c) Ryan. All rights reserved.'
    Description       = 'PSCommonUtils'

    NestedModules     = @('PSCommonUtils.dll')

    # FormatsToProcess  = @(
    #     '.\PSCommonUtils.Format.ps1xml'
    # )

    FunctionsToExport = @(
        'Invoke-Ffmpeg'
        'Invoke-Ffplay'
        'Invoke-Ffprobe'
    )
    CmdletsToExport   = @(
        'Compress-VideoForDiscord'
        'Export-VideoClip'
        'Export-YouTubeAudio'
        'Get-PSCommandPipelineParameter'
        'Get-PSProfile'
        'Get-VideoFrameInfo'
        'Get-VideoInfo'
        'Initialize-PSCommonUtils'
        'Invoke-CliTool'
        'Invoke-StemSeparation'
        'Invoke-VSCode'
        'New-AlbumArtMusicVideo'
        'New-Shim'
        'New-Uri'
    )
    VariablesToExport = @()
    AliasesToExport   = @(
        'ffmpeg'
        'ffplay'
        'ffprobe'
        'code'
        'code-insiders'
        'profile'
        'shim'
    )

    PrivateData       = @{
        PSData = @{
        }
    }
}
