@echo off
rem Installs Blinkline for you alone, so it needs no administrator rights. Run it again to update.
rem In the downloaded package it copies the finished app. In the source code it builds the app on this PC first.
rem   /quiet     no waiting at the end        /nostart   doesn't open the app afterwards
setlocal EnableExtensions DisableDelayedExpansion
set "SYS=%SystemRoot%\System32"
set "PS=%SYS%\WindowsPowerShell\v1.0\powershell.exe"
set "HERE=%~dp0"
set "TO=%LOCALAPPDATA%\Programs\Blinkline"
set "MENU=%APPDATA%\Microsoft\Windows\Start Menu\Programs"
set "QUIET=" & set "START=yes"
for %%a in (%*) do (if /i "%%~a"=="/quiet" set "QUIET=yes") & (if /i "%%~a"=="/nostart" set "START=")

if /i not "%PROCESSOR_ARCHITECTURE%"=="AMD64" (echo Blinkline needs a 64-bit PC with an Intel or AMD processor.& goto bad)
for /f "tokens=3" %%b in ('%SYS%\reg.exe query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v CurrentBuildNumber') do set "BUILD=%%b"
if %BUILD% lss 19041 (echo Blinkline needs Windows 11, or Windows 10 version 2004 or later.& goto bad)

set "FROM=%HERE%app"
if exist "%FROM%\Blinkline.exe" goto copy
if not exist "%HERE%build.cmd" (echo The folder "app" is missing. Unpack the whole zip first, then run this again.& goto bad)
call "%HERE%build.cmd" /app || goto bad
set "FROM=%HERE%dist\Blinkline\app"

:copy
echo Installing Blinkline.
if exist "%TO%\" if not exist "%TO%\Blinkline.exe" (echo There is another folder at "%TO%". Nothing was changed.& goto bad)
if exist "%TO%.new\" rmdir /s /q "%TO%.new"
"%SYS%\robocopy.exe" "%FROM%" "%TO%.new" /e /r:2 /w:1 /njh /njs /ndl /nfl /np >nul
if errorlevel 8 (echo Copying failed. Is the disk full?& goto bad)
if not exist "%TO%.new\Blinkline.exe" (echo Copying failed.& goto bad)

rem A running Blinkline is asked to end. Its folder can be renamed as soon as it has.
"%TO%.new\Blinkline.exe" --quit
if not exist "%TO%\" goto place
if exist "%TO%.old\" rmdir /s /q "%TO%.old"
set /a N=0
:wait
ren "%TO%" Blinkline.old 2>nul && goto place
set /a N+=1
if %N% geq 15 (echo Blinkline is still open. Close it with the icon near the clock, then run this again.& goto bad)
"%SYS%\ping.exe" -n 2 127.0.0.1 >nul
goto wait
:place
ren "%TO%.new" Blinkline 2>nul && goto placed
if exist "%TO%.old\" ren "%TO%.old" Blinkline
echo The new version couldn't be put in place. The old one is still there.& goto bad
:placed
if exist "%TO%.old\" rmdir /s /q "%TO%.old"

rem The Start menu, and the list in Settings, Apps, where it can be removed.
set "BL_TO=%TO%" & set "BL_LINK=%MENU%\Blinkline.lnk"
if not exist "%MENU%\" mkdir "%MENU%"
"%PS%" -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $e=$env:BL_TO+'\Blinkline.exe'; $s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:BL_LINK); $s.TargetPath=$e; $s.WorkingDirectory=$env:BL_TO; $s.Description='Talk to your PC, and it does it'; $s.Save(); $k=New-Item -Force 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Blinkline'; $q=[string][char]34; $u=$q+$env:SystemRoot+'\System32\cmd.exe'+$q+' /d /s /c '+$q+$q+$env:BL_TO+'\uninstall.cmd'+$q; $v=(Get-Item $e).VersionInfo.ProductVersion; $kb=[int]((Get-ChildItem -Recurse -File $env:BL_TO | Measure-Object Length -Sum).Sum/1KB); @{DisplayName='Blinkline';DisplayVersion=$v;Publisher='Blinkline';DisplayIcon=$e;InstallLocation=$env:BL_TO;UninstallString=$u+$q;QuietUninstallString=$u+' /quiet'+$q;URLInfoAbout='https://github.com/Sumitroxx/blinkline'}.GetEnumerator() | ForEach-Object { $k.SetValue($_.Key,$_.Value) }; 'EstimatedSize','NoModify','NoRepair' | ForEach-Object { $k.SetValue($_,$(if($_ -eq 'EstimatedSize'){$kb}else{1}),'DWord') }"
if errorlevel 1 echo Blinkline is installed, but the Start menu entry is missing. Open it with "%TO%\Blinkline.exe"

echo Done. Look at the top of your screen.
if defined START start "" "%TO%\Blinkline.exe"
if not defined QUIET "%SYS%\ping.exe" -n 4 127.0.0.1 >nul
exit /b 0

:bad
if exist "%TO%.new\Blinkline.exe" rmdir /s /q "%TO%.new"
if not defined QUIET pause
exit /b 1
