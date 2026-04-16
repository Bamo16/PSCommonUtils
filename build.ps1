param(
    [Parameter(Position = 0)]
    [ValidateSet('Build', 'Deploy', 'Clean')]
    $Task = 'Build',

    [ValidateSet('Debug', 'Release')]
    $Configuration = 'Debug'
)

$ModuleName = 'PSCommonUtils'
$ProjectDir = $PSScriptRoot

# --- Configuration ---
[xml]$csproj = Get-Content (Join-Path $ProjectDir "$ModuleName.csproj")
$TargetFramework = $csproj.Project.PropertyGroup.TargetFramework
$UserModuleDir = Join-Path $env:USERPROFILE "Documents\PowerShell\Modules\$ModuleName"
$OutDir = Join-Path $ProjectDir "bin\$Configuration\$TargetFramework"

# --- Tasks ---

if ($Task -eq 'Build')
{
    Write-Host "Building $ModuleName ($Configuration)..." -ForegroundColor Cyan
    dotnet build "$ProjectDir\$ModuleName.csproj" -c $Configuration
}

if ($Task -eq 'Deploy')
{
    Write-Host "Deploying to $UserModuleDir..." -ForegroundColor Cyan

    # 1. Unload module to release file locks
    if (Get-Module $ModuleName)
    {
        Write-Host 'Unloading existing module...' -ForegroundColor Gray
        Remove-Module $ModuleName -Force -ErrorAction SilentlyContinue
    }

    # 2. Ensure directory exists
    if (!(Test-Path $UserModuleDir))
    {
        New-Item -ItemType Directory -Path $UserModuleDir -Force | Out-Null
    }

    # 3. Copy module DLL and all dependency DLLs
    $DllFiles = Get-ChildItem -Path $OutDir -Filter '*.dll' -File
    foreach ($Dll in $DllFiles)
    {
        Copy-Item -Path $Dll.FullName -Destination $UserModuleDir -Force
        Write-Host "  Copied $($Dll.Name)" -ForegroundColor Gray
    }

    # 4. Copy manifest, script modules, and any format/type files
    $SupportFiles = Get-ChildItem -Path "$ProjectDir\*" -Include '*.psd1', '*.psm1', '*.Format.ps1xml', '*.Types.ps1xml' -File
    foreach ($File in $SupportFiles)
    {
        Copy-Item -Path $File.FullName -Destination $UserModuleDir -Force
        Write-Host "  Copied $($File.Name)" -ForegroundColor Gray
    }

    # 5. Copy script directories (Filters, etc.)
    foreach ($Dir in 'Filters')
    {
        $SourceDir = Join-Path $ProjectDir $Dir
        if (Test-Path $SourceDir)
        {
            Copy-Item -Path $SourceDir -Destination $UserModuleDir -Recurse -Force
            Write-Host "  Copied $Dir/" -ForegroundColor Gray
        }
    }

    # 6. Clean up manifest (ensure RootModule points to just the DLL name)
    $ManifestPath = Join-Path $UserModuleDir "$ModuleName.psd1"
    $Content = Get-Content $ManifestPath
    $Content = $Content -replace 'RootModule\s*=\s*[''"].*?[''"]', "RootModule = '$ModuleName.dll'"
    $Content | Set-Content $ManifestPath -Force

    Write-Host 'Deployment complete!' -ForegroundColor Green
}

if ($Task -eq 'Clean')
{
    Write-Host 'Cleaning build artifacts...' -ForegroundColor Yellow
    $Targets = (Join-Path $ProjectDir 'bin'), (Join-Path $ProjectDir 'obj')
    foreach ($T in $Targets) { if (Test-Path $T) { Remove-Item $T -Recurse -Force } }
}
