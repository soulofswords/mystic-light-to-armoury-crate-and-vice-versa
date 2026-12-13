@echo off
REM MSI-ASUS RGB Bridge Build Script (x86 .NET Framework 4.8)
cd /d "%~dp0"

REM Create output directory
if not exist "bin\x86\Release" mkdir "bin\x86\Release"

REM Compile using Roslyn C# compiler
"C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe" ^
    /target:exe ^
    /out:bin\x86\Release\MSI_ASUS_RGB_Bridge.exe ^
    /platform:x86 ^
    /define:TRACE ^
    /optimize+ ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Data.dll ^
    /reference:System.Windows.Forms.dll ^
    /reference:System.Xml.dll ^
    /reference:System.Management.dll ^
    /reference:Microsoft.CSharp.dll ^
    /reference:System.IO.Compression.dll ^
    /reference:System.Net.Http.dll ^
    AuraSetup.cs ^
    Program.cs ^
    BridgeEngine.cs ^
    AsusAuraSDK.cs ^
    MsiMysticLight.cs ^
    SyncCoordinator.cs ^
    Properties\AssemblyInfo.cs

if %ERRORLEVEL% EQU 0 (
    echo BUILD SUCCESSFUL: bin\x86\Release\MSI_ASUS_RGB_Bridge.exe
) else (
    echo BUILD FAILED
    exit /b 1
)
