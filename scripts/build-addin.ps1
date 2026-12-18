param(
    [string]$RevitVersion = "2026",
    [string]$Version = "1.0.0",
    [switch]$All,
    [string]$Configuration = "Release",
    [switch]$PackageZip
)

$ErrorActionPreference = "Stop"
$cleanVersion = $Version.TrimStart("v")
$assemblyVersion = ($cleanVersion -split "-")[0]
if ($assemblyVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    $assemblyVersion = "1.0.0"
}

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$csproj = Join-Path $repoRoot "packages\revit-addin\RevitMCP.Addin.csproj"
$manifest = Join-Path $repoRoot "packages\revit-addin\manifests\RevitMCP.addin"
$guideFile = Join-Path $PSScriptRoot "HUONG_DAN_CAI_DAT.txt"
$distRoot = Join-Path $repoRoot "dist"

$versions = if ($All) { @("2022", "2023", "2024", "2025", "2026") } else { @($RevitVersion) }

foreach ($ver in $versions) {
    Write-Host "=== Building RevitMCP.Addin v$cleanVersion for Autodesk Revit $ver ($Configuration) ===" -ForegroundColor Cyan
    dotnet build $csproj -c $Configuration -p:RevitVersion=$ver -p:Version=$assemblyVersion
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for Revit $ver"
    }

    if ($PackageZip) {
        $binDir = Join-Path $repoRoot "packages\revit-addin\bin\$Configuration\R$ver"
        $stageDir = Join-Path $distRoot "RevitMCP_Revit${ver}_Setup_v${cleanVersion}"
        $stageSub = Join-Path $stageDir "RevitMCP"

        if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
        New-Item -ItemType Directory -Force -Path $stageSub | Out-Null

        Copy-Item -Force $manifest (Join-Path $stageDir "RevitMCP.addin")
        Copy-Item -Force (Join-Path $binDir "*") $stageSub -Recurse
        if (Test-Path $guideFile) {
            Copy-Item -Force $guideFile (Join-Path $stageDir "HUONG_DAN_CAI_DAT.txt")
        }

        Copy-Item -Force (Join-Path $PSScriptRoot "Install_RevitMCP_Revit2026.ps1") (Join-Path $stageDir "Install_RevitMCP.ps1")
        if ($ver -eq "2026") {
            Copy-Item -Force (Join-Path $PSScriptRoot "CaiDat_RevitMCP_Revit2026.bat") $stageDir
            Copy-Item -Force (Join-Path $PSScriptRoot "GoCaiDat_RevitMCP_Revit2026.bat") $stageDir
        }

        $zipPath = Join-Path $distRoot "RevitMCP_Revit${ver}_Setup_v${cleanVersion}.zip"
        if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
        Compress-Archive -Path $stageDir -DestinationPath $zipPath -Force
        Write-Host "[OK] Packaged: $zipPath" -ForegroundColor Green
    }
}

Write-Host "Build completed successfully (v$cleanVersion)." -ForegroundColor Green
