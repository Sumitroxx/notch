@echo off
rem Builds the finished app into dist\Blinkline, and the zip for a release next to it. Needs the free .NET 10 SDK.
rem   /app   only the folder, without the zip
setlocal EnableExtensions DisableDelayedExpansion
set "HERE=%~dp0"
set "OUT=%HERE%dist\Blinkline"
set DOTNET_NOLOGO=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1
where dotnet >nul 2>nul || (echo This needs the free .NET 10 SDK. In a terminal: winget install Microsoft.DotNet.SDK.10& exit /b 1)
echo Building Blinkline. This takes about a minute.
if exist "%HERE%dist\" rmdir /s /q "%HERE%dist"
dotnet publish "%HERE%App\App.csproj" -c Release -o "%OUT%\app" -v quiet || (echo The build failed.& exit /b 1)
copy /y "%HERE%uninstall.cmd" "%OUT%\app\" >nul && copy /y "%HERE%install.cmd" "%OUT%\" >nul && copy /y "%HERE%..\LICENSE" "%OUT%\app\LICENSE.txt" >nul && copy /y "%HERE%THIRD-PARTY.txt" "%OUT%\app\" >nul || (echo A file for the package is missing.& exit /b 1)
if /i "%~1"=="/app" exit /b 0
cd /d "%HERE%dist" && "%SystemRoot%\System32\tar.exe" -a -c -f Blinkline-windows-x64.zip Blinkline || (echo The zip failed.& exit /b 1)
"%SystemRoot%\System32\certutil.exe" -hashfile Blinkline-windows-x64.zip SHA256 | "%SystemRoot%\System32\findstr.exe" /r /c:"^[0-9a-f][0-9a-f]*$"
echo Done: "%HERE%dist\Blinkline-windows-x64.zip"
