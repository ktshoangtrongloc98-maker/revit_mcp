@echo off
chcp 65001 >nul
title Cai dat HTL TOOL - AI Bridge (Revit MCP) cho Revit 2026

echo ==============================================================
echo   CAI DAT HTL TOOL - AI BRIDGE (REVIT MCP) [REVIT 2026]
echo   Ket noi Antigravity, Claude, ChatGPT, Cursor vao Revit 2026
echo ==============================================================
echo.

set "SCRIPT_DIR=%~dp0"
set "PS_SCRIPT=%SCRIPT_DIR%Install_RevitMCP.ps1"
if not exist "%PS_SCRIPT%" set "PS_SCRIPT=%SCRIPT_DIR%Install_RevitMCP_Revit2026.ps1"

if not exist "%PS_SCRIPT%" (
    echo [LOI] Khong tim thay file PowerShell cai dat!
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%" -RevitVersion 2026
if errorlevel 1 (
    echo.
    echo [LOI] Cai dat that bai. Hay dong Autodesk Revit 2026 va thu lai!
    pause
    exit /b 1
)

echo.
pause
exit /b 0
