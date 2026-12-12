@echo off
cd /d "%~dp0"
if not exist "bin\x86\CrossBrand" mkdir "bin\x86\CrossBrand"
"C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /platform:x86 /optimize+ /out:bin\x86\CrossBrand\CrossBrand.exe CrossBrand.cs AsusAuraSDK.cs MsiMysticLight.cs MysticDevices.cs /r:System.Xml.dll /r:System.Management.dll /r:Microsoft.CSharp.dll
exit /b %errorlevel%
