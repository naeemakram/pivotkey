@echo off
rem Builds the MSIX package (see Packaging\Package.ps1).
rem   Package.bat          build + sign with the local test certificate  -> Packaging\out\PivotKey_<ver>_neutral_test.msix
rem   Package.bat store    build unsigned for Partner Center upload       -> Packaging\out\PivotKey_<ver>_neutral.msix
rem   Package.bat trust    trust the test certificate (run as administrator, once)
cd /d "%~dp0"
set ARGS=
if /i "%1"=="store" set ARGS=-Store
if /i "%1"=="trust" set ARGS=-Trust
powershell -NoProfile -ExecutionPolicy Bypass -File "Packaging\Package.ps1" %ARGS%
if errorlevel 1 echo. & echo Packaging FAILED.
if not "%2"=="nopause" pause
