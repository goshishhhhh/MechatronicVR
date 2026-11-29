@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

if not exist "%~dp0MechatronicVR.exe" (
    echo [Ошибка] Не найден MechatronicVR.exe рядом со скриптом.
    echo Сначала соберите проект: Unity -^> Ferry -^> Build Windows.
    pause
    exit /b 1
)

set "BHAPTICS="
for %%P in (
    "%ProgramFiles%\bHapticsPlayer\bHapticsPlayer.exe"
    "%ProgramFiles(x86)%\bHapticsPlayer\bHapticsPlayer.exe"
    "%LOCALAPPDATA%\Programs\bHapticsPlayer\bHapticsPlayer.exe"
    "%LOCALAPPDATA%\bHapticsPlayer\bHapticsPlayer.exe"
) do (
    if not defined BHAPTICS if exist "%%~P" set "BHAPTICS=%%~P"
)

echo.
echo === ПАРОМЩИК (MechatronicVR) ===
if defined BHAPTICS (
    echo bHaptics Player: найден
) else (
    echo bHaptics Player: не найден ^(игра запустится без тактильного жилета^)
)
echo.
echo   1 - Обычный запуск ^(ПК / Quest 3^) + bHaptics Player
echo   2 - Режим стенда Futurift ^(-futurift^) + bHaptics Player
echo   3 - Обычный запуск без bHaptics Player
echo   4 - Выход
echo.
choice /c 1234 /n /m "Выбор [1-4]: "

if errorlevel 4 exit /b 0
if errorlevel 3 goto :launch_plain
if errorlevel 2 goto :launch_futurift
if errorlevel 1 goto :launch_haptics

:launch_haptics
call :start_bhaptics
start "" "%~dp0MechatronicVR.exe"
exit /b 0

:launch_futurift
call :start_bhaptics
start "" "%~dp0MechatronicVR.exe" -futurift -screen-fullscreen 0
exit /b 0

:launch_plain
start "" "%~dp0MechatronicVR.exe"
exit /b 0

:start_bhaptics
if not defined BHAPTICS exit /b 0
tasklist /fi "imagename eq bHapticsPlayer.exe" 2>nul | find /i "bHapticsPlayer.exe" >nul
if errorlevel 1 (
    start "" "%BHAPTICS%"
    timeout /t 2 /nobreak >nul
)
exit /b 0
