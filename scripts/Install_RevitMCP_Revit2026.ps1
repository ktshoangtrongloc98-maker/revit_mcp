param(
    [string]$RevitVersion = "2026",
    [switch]$AllUsers,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path

if ($AllUsers) {
    $targetRoot = Join-Path $env:ProgramData "Autodesk\Revit\Addins\$RevitVersion"
} else {
    $targetRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
}

$targetAddin = Join-Path $targetRoot "RevitMCP.addin"
$targetSubDir = Join-Path $targetRoot "RevitMCP"

if ($Uninstall) {
    if (Test-Path $targetAddin) { Remove-Item -Force $targetAddin }
    if (Test-Path $targetSubDir) { Remove-Item -Recurse -Force $targetSubDir }
    Write-Host "Da go cai dat HTL TOOL - Revit MCP Bridge khoi $targetRoot" -ForegroundColor Green
    exit 0
}

# Resolve source files either from packaged Setup ZIP or from local build output
$srcAddin = Join-Path $scriptDir "RevitMCP.addin"
$srcBinDir = Join-Path $scriptDir "RevitMCP"

if (-not (Test-Path $srcAddin)) {
    $repoRoot = Resolve-Path (Join-Path $scriptDir "..")
    $srcAddin = Join-Path $repoRoot "packages\revit-addin\manifests\RevitMCP.addin"
    $srcBinDir = Join-Path $repoRoot "packages\revit-addin\bin\Release\R$RevitVersion"
}

$srcMainDll = Join-Path $srcBinDir "RevitMCP.Addin.dll"
if (-not (Test-Path $srcAddin) -or -not (Test-Path $srcMainDll)) {
    Write-Error "Khong tim thay RevitMCP.addin hoac RevitMCP.Addin.dll. Hay chay scripts\build-addin.ps1 -RevitVersion $RevitVersion truoc (hoac giai nen day du file Setup ZIP)."
    exit 1
}

New-Item -ItemType Directory -Force -Path $targetRoot | Out-Null
if (Test-Path $targetSubDir) {
    Remove-Item -Recurse -Force $targetSubDir
}
New-Item -ItemType Directory -Force -Path $targetSubDir | Out-Null

Copy-Item -Force $srcAddin $targetAddin
Copy-Item -Force (Join-Path $srcBinDir "*") $targetSubDir -Recurse

# Unblock files downloaded from GitHub/Google Drive (Windows Mark-of-the-Web)
Unblock-File -Path $targetAddin -ErrorAction SilentlyContinue
Get-ChildItem -Path $targetSubDir -Recurse -File | ForEach-Object {
    Unblock-File -Path $_.FullName -ErrorAction SilentlyContinue
}

Write-Host "==============================================================" -ForegroundColor Cyan
Write-Host "  CAI DAT THANH CONG HTL TOOL - AI BRIDGE (REVIT MCP) $RevitVersion!" -ForegroundColor Green
Write-Host "==============================================================" -ForegroundColor Cyan
Write-Host "Manifest : $targetAddin"
Write-Host "Add-in   : $targetSubDir"
Write-Host ""
Write-Host "Huong dan tiep theo:" -ForegroundColor Yellow
Write-Host "  1. Mo Autodesk Revit $RevitVersion -> chon 'Always Load' khi duoc hoi."
Write-Host "  2. Mo tab Ribbon 'HTL TOOL' -> nhom 'AI Bridge (MCP)' (cung tab voi 'Ramp Doc')."
Write-Host "  3. Cau noi TCP tu dong chay tai 127.0.0.1:48884."
