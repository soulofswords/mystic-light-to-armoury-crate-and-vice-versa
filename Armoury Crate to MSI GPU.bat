@echo off
cd /d "%~dp0"
"bin\x86\CrossBrand\CrossBrand.exe" gpu
if errorlevel 1 pause
