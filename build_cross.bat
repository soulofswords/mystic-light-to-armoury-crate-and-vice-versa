@echo off
cd /d "%~dp0"
if not exist "bin\x86\CrossBrand" mkdir "bin\x86\CrossBrand"
"C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /platform:x86 /optimize+ /out:bin\x86\CrossBrand\CrossBrand.exe CrossBrand.cs AsusAuraSDK.cs MsiMysticLight.cs MysticDevices.cs MsiSdk.cs AuraSetup.cs /r:System.IO.Compression.dll /r:System.Net.Http.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Management.dll /r:Microsoft.CSharp.dll
if errorlevel 1 exit /b 1
set "CSC=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
"%CSC%" /nologo /target:winexe /platform:x86 /optimize+ /main:MSI_ASUS_RGB_Bridge.TrayWorker /out:bin\x86\CrossBrand\LightingWorker.exe TrayWorker.cs CrossBrand.cs AsusAuraSDK.cs MsiMysticLight.cs MysticDevices.cs MsiSdk.cs AuraSetup.cs /r:System.IO.Compression.dll /r:System.Net.Http.dll Properties\AssemblyInfo.cs /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Management.dll /r:Microsoft.CSharp.dll || exit /b 1
"%CSC%" /nologo /target:winexe /platform:x86 /optimize+ /out:"RGB Bridge.exe" Tray.cs Updates.cs MsiSdk.cs AuraSetup.cs /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll Properties\AssemblyInfo.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll
exit /b %errorlevel%
