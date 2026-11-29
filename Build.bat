@echo off
rem Builds DisplayRotator.exe with the C# compiler that ships with Windows (.NET Framework 4).
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Could not find csc.exe from .NET Framework 4.
    pause
    exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /out:DisplayRotator.exe ^
    /win32icon:DisplayRotator.ico /resource:DisplayRotator.ico,DisplayRotator.ico ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
    DisplayRotator.cs
if errorlevel 1 (
    echo.
    echo Build FAILED.
) else (
    echo.
    echo Built DisplayRotator.exe
)
pause
