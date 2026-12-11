@echo off
chcp 65001 >nul
net session >nul 2>&1
if %errorLevel% NEQ 0 (
    echo Solicitando permisos de Administrador...
    powershell -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

echo ========================================================
echo   Instalando Driver Interception (Modo Gaming Offline)
echo ========================================================
echo.
"%~dp0Interception_Driver\install-interception.exe" /install
echo.
echo ========================================================
echo   IMPORTANTE: REINICIA WINDOWS para activar el driver.
echo   Luego abri HandshakeStabilizer.exe y elegi el modo:
echo   "Gaming (Driver Interception)"
echo   AVISO: Usar solo en juegos offline / un jugador.
echo ========================================================
echo.
pause
