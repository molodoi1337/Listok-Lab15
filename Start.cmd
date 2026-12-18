@echo off
cd /d "%~dp0"
if exist "Client\Listok.exe" goto portable
dotnet build Listok.slnx -c Release
if errorlevel 1 goto failed
start "Listok API" "Server\bin\Release\net10.0\Server.exe"
start "" "bin\Release\net10.0-windows\Listok.exe"
exit /b
:portable
start "Listok API" "Server\Server.exe"
start "" "Client\Listok.exe"
exit /b
:failed
echo Install .NET 10 SDK or use the Windows x64 release.
pause
