Get-ChildItem -Path "$PSScriptRoot\Filters\*.ps1" -File |
    ForEach-Object { . $_.FullName }
