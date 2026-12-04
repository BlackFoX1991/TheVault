@echo off
setlocal

REM ===========================================================================
REM  Builds self-contained x64 (64-bit) Release builds of TheVault into the
REM  dist_release folder. Each app gets its own folder with a bundled .NET 10
REM  runtime, so it runs on a machine without .NET installed.
REM
REM  Only x64 is produced on purpose: the LZMA2 compression dependency
REM  (FastLZMA2Net) ships an x64-only managed assembly (PE32+/AMD64), so a
REM  32-bit build would fail to load it at runtime.
REM
REM  The CLI and GUI are published into separate folders rather than one shared
REM  folder, because merging two self-contained publishes lets the second one
REM  overwrite the first app's runtimeconfig/apphost and break it.
REM
REM  Output:
REM    dist_release\x64\TheVault\TheVault.exe          (CLI)
REM    dist_release\x64\TheVault.Wpf\TheVault.Wpf.exe  (WPF GUI)
REM ===========================================================================

set "CONFIG=Release"
set "RID=win-x64"
set "OUTROOT=%~dp0dist_release"
set "OUTBASE=%OUTROOT%\x64"
set "CLI=%~dp0TheVault\TheVault.csproj"
set "GUI=%~dp0TheVault.Wpf\TheVault.Wpf.csproj"

REM Shared publish flags:
REM  --self-contained true                       bundle the .NET runtime
REM  -p:PlatformTarget=x64                        match the repo-wide x64 default
REM  -p:DebugType=none                            do not ship .pdb files
REM  -p:ErrorOnDuplicatePublishOutputFiles=false  the GUI references the CLI exe;
REM                                               tolerate its duplicate apphost
set "FLAGS=--self-contained true -p:PlatformTarget=x64 -p:DebugType=none -p:ErrorOnDuplicatePublishOutputFiles=false --nologo"

echo ===========================================================================
echo  Building TheVault distribution  (%CONFIG%, self-contained, %RID%)
echo ===========================================================================

where dotnet >nul 2>nul
if errorlevel 1 (
    echo ERROR: the .NET SDK ^(dotnet^) was not found on PATH.
    exit /b 1
)

if exist "%OUTROOT%" (
    echo Removing previous "%OUTROOT%" ...
    rmdir /s /q "%OUTROOT%"
)

echo.
echo --- Publishing CLI  (TheVault.exe) ---
dotnet publish "%CLI%" -c %CONFIG% -r %RID% -o "%OUTBASE%\TheVault" %FLAGS%
if errorlevel 1 goto :failed

echo.
echo --- Publishing WPF GUI  (TheVault.Wpf.exe) ---
dotnet publish "%GUI%" -c %CONFIG% -r %RID% -o "%OUTBASE%\TheVault.Wpf" %FLAGS%
if errorlevel 1 goto :failed

echo.
echo ===========================================================================
echo  Done.  64-bit build in: %OUTBASE%
echo    TheVault\TheVault.exe           (CLI)
echo    TheVault.Wpf\TheVault.Wpf.exe   (WPF GUI)
echo ===========================================================================
exit /b 0

:failed
echo.
echo ***************************************************************************
echo  BUILD FAILED - see the messages above.
echo ***************************************************************************
exit /b 1
