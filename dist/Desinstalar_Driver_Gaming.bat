@echo off
chcp 65001 >nul
net session >nul 2>&1
if %errorLevel% NEQ 0 (
    echo Solicitando permisos de Administrador...
    powershell -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

echo ========================================================
echo   Desinstalando Driver Interception (Modo Gaming)
echo ========================================================
echo.
"%~dp0Interception_Driver\install-interception.exe" /uninstall
echo.
echo ========================================================
echo   Listo. REINICIA WINDOWS para completar la desinstalacion.
echo ========================================================
echo.
pause
