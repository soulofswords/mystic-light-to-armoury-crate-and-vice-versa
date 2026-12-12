@echo off
cd /d "%~dp0"
"bin\x86\CrossBrand\CrossBrand.exe" all
if errorlevel 1 pause
