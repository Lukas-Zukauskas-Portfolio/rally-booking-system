@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
    echo Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
    pause
    exit /b 1
)
echo Starting Rally at http://localhost:5180/ ...
echo The first run downloads the project's dependencies. Keep this window open.
set "OpenBrowser=true"
dotnet run --project src/Rally --launch-profile Rally
if errorlevel 1 pause
