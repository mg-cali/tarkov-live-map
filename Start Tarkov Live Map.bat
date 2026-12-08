@echo off
setlocal
cd /d "%~dp0"
title Tarkov Live Map

where dotnet >nul 2>&1
if errorlevel 1 (
  echo .NET SDK not found. Install .NET 8 or newer from:
  echo https://dotnet.microsoft.com/download
  pause
  exit /b 1
)

echo Building Tarkov Live Map...
dotnet build "src\TarkovLiveMap\TarkovLiveMap.csproj" -c Release --nologo -v q
if errorlevel 1 (
  echo.
  echo Build failed.
  pause
  exit /b 1
)

echo Starting...
dotnet run --project "src\TarkovLiveMap\TarkovLiveMap.csproj" -c Release --no-build
if errorlevel 1 (
  echo.
  echo Launch failed. If Windows asked you to install .NET, install the
  echo ".NET Desktop Runtime" and "ASP.NET Core Runtime" for .NET 8 or 10:
  echo https://dotnet.microsoft.com/download
  pause
  exit /b 1
)
exit /b 0
