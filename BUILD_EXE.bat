@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
  echo .NET 8 SDK required: https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)
echo Building Network Manager Desktop for Windows x64...
dotnet publish "src\NetworkManagerDesktop\NetworkManagerDesktop.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o "publish"
if errorlevel 1 (
  echo BUILD FAILED. Copy the compiler error output.
  pause
  exit /b 1
)
if not exist "publish\NetworkManagerDesktop.exe" (
  echo ERROR: EXE not found.
  pause
  exit /b 2
)
echo.
echo SUCCESS: publish\NetworkManagerDesktop.exe
powershell.exe -NoProfile -Command "Get-FileHash -Algorithm SHA256 -LiteralPath 'publish\NetworkManagerDesktop.exe' | Select-Object -ExpandProperty Hash | Set-Content -Encoding ASCII 'publish\NetworkManagerDesktop.sha256.txt'"
echo EXE is unsigned. Smart App Control may block it.
if not defined CI pause
