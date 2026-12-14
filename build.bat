@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo No se encontro dotnet. Instala el SDK de .NET 8 con:
    echo    winget install Microsoft.DotNet.SDK.8
    echo Luego cierra y abre esta ventana y vuelve a ejecutar build.bat
    pause
    exit /b 1
)

echo Compilando XboxBatteryTray...
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o "%~dp0dist"
if errorlevel 1 (
    echo.
    echo La compilacion ha fallado. Revisa los mensajes de arriba.
    pause
    exit /b 1
)

echo.
echo Listo: %~dp0dist\XboxBatteryTray.exe
echo Haz doble clic en ese archivo y elige instalar. Desde entonces se iniciara sola con Windows.
pause
