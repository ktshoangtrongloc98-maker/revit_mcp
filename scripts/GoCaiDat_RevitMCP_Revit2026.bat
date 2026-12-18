@echo off
chcp 65001 >nul
title Go cai dat HTL TOOL - AI Bridge (Revit MCP) cho Revit 2026

set "SCRIPT_DIR=%~dp0"
set "PS_SCRIPT=%SCRIPT_DIR%Install_RevitMCP.ps1"
if not exist "%PS_SCRIPT%" set "PS_SCRIPT=%SCRIPT_DIR%Install_RevitMCP_Revit2026.ps1"

powershell -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%" -RevitVersion 2026 -Uninstall
echo.
pause
exit /b 0
