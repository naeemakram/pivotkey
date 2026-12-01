@echo off
rem Builds PivotKey.exe with the C# compiler that ships with Windows (.NET Framework 4).
rem The WinRT references (WinMetadata + facades) are only used by the MSIX build's StartupTask code path.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Could not find csc.exe from .NET Framework 4.
    pause
    exit /b 1
)
set WINMD=%WINDIR%\System32\WinMetadata
if exist "%WINDIR%\Sysnative\WinMetadata" set WINMD=%WINDIR%\Sysnative\WinMetadata
"%CSC%" /nologo /target:winexe /optimize+ /out:PivotKey.exe ^
    /win32icon:PivotKey.ico /resource:PivotKey.ico,PivotKey.ico ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
    /r:System.Runtime.dll ^
    /r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.ApplicationModel.winmd" ^
    PivotKey.cs
if errorlevel 1 (
    echo.
    echo Build FAILED.
) else (
    echo.
    echo Built PivotKey.exe
)
if not "%1"=="nopause" pause
