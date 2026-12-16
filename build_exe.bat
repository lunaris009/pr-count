@echo off
setlocal
cd /d "%~dp0"
echo === Fortnite PR Tracker - Windows 11 x64 ===
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 8 SDK nie jest zainstalowany.
  echo Pobierz: https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)
dotnet publish FortnitePRTracker\FortnitePRTracker.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if errorlevel 1 (
  echo Budowanie nie powiodlo sie.
  pause
  exit /b 1
)
echo.
echo Gotowe. EXE znajdziesz w:
echo FortnitePRTracker\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\FortnitePRTracker.exe
pause
