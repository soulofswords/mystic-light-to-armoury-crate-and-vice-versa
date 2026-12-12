@echo off
cd /d "%~dp0"
"bin\x86\CrossBrand\CrossBrand.exe" msi-to-aura
if errorlevel 1 pause
