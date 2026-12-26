@echo off
rem Removes Blinkline. Your notes, reminders and settings stay, unless you say that they should go too.
rem   /quiet     no questions, and everything of yours stays
setlocal EnableExtensions DisableDelayedExpansion
set "SYS=%SystemRoot%\System32"
rem It can't delete the folder it runs from, so it goes on from a copy. (goto) ends this file first, because it will be gone.
if /i "%~1"=="/copy" goto go
copy /y "%~f0" "%TEMP%\blinkline-uninstall.cmd" >nul || exit /b 1
(goto) 2>nul & "%SYS%\cmd.exe" /d /s /c ""%TEMP%\blinkline-uninstall.cmd" /copy %*"
:go
cd /d "%TEMP%"
set "TO=%LOCALAPPDATA%\Programs\Blinkline"
set "QUIET=" & set "ALL="
for %%a in (%*) do if /i "%%~a"=="/quiet" set "QUIET=yes"
if not defined QUIET echo This removes Blinkline from this PC.
if not defined QUIET set /p "ALL=Delete your notes, reminders, settings and the speech model too? Type yes, or just press Enter to keep them: "

if exist "%TO%\Blinkline.exe" "%TO%\Blinkline.exe" --quit
set /a N=0
:wait
if not exist "%TO%\Blinkline.exe" goto gone
ren "%TO%" Blinkline.old 2>nul && goto gone
set /a N+=1
if %N% geq 15 (echo Blinkline is still open. Close it with the icon near the clock, then run this again.& (if not defined QUIET pause)& exit /b 1)
"%SYS%\ping.exe" -n 2 127.0.0.1 >nul
goto wait
:gone
if exist "%TO%.old\Blinkline.exe" rmdir /s /q "%TO%.old"
del /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Blinkline.lnk" 2>nul
"%SYS%\reg.exe" delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Blinkline /f >nul 2>nul
"%SYS%\reg.exe" delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Blinkline" /f >nul 2>nul
if /i "%ALL%"=="yes" for %%d in ("%APPDATA%\Blinkline" "%LOCALAPPDATA%\Blinkline") do if exist "%%~d\" rmdir /s /q "%%~d"
echo Blinkline is removed.
if /i not "%ALL%"=="yes" echo Your own files are still in "%APPDATA%\Blinkline" and "%LOCALAPPDATA%\Blinkline"
if not defined QUIET pause
exit /b 0
