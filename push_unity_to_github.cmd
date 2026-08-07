@echo off
setlocal
set "ROOT=%~dp0"
set "GIT=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\git\cmd\git.exe"

if not exist "%GIT%" (
  where git >nul 2>nul
  if errorlevel 1 (
    echo Git was not found. Install Git for Windows, then run this file again.
    pause
    exit /b 1
  )
  set "GIT=git"
)

"%GIT%" -C "%ROOT%" push -u origin main
if errorlevel 1 (
  echo.
  echo Push failed. Check GitHub authentication and network connectivity.
  pause
  exit /b 1
)

echo Push succeeded.
pause
