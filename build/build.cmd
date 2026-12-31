@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
  echo.
  echo Build failed. See errors above.
  exit /b 1
)
echo.
echo Build OK.
exit /b 0