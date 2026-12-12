@echo off
cd /d "%~dp0"
echo Choose Rainbow or Steady in MSI Center - Mystic Light and click Apply.
echo Leave this window open. Type q and press Enter to release the GPU.
echo The Aura scan can show SONiX DDR errors before it finds the GPU.
"bin\x86\Release\MSI_ASUS_RGB_Bridge.exe" -d 1
if errorlevel 1 pause
