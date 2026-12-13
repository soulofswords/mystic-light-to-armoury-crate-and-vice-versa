@echo off
cd /d "%~dp0"
set "testexe=%TEMP%\bridge-test-%RANDOM%.exe"
"C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /platform:x86 /out:"%testexe%" /main:Regression Tray.cs Updates.cs /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll TrayWorker.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll CrossBrand.cs MysticDevices.cs MsiSdk.cs AuraSetup.cs Regression.cs AsusAuraSDK.cs MsiMysticLight.cs SyncCoordinator.cs /r:System.Management.dll /r:Microsoft.CSharp.dll || exit /b 1
"%testexe%"
exit /b %errorlevel%
