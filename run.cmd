@echo off
rem Starts Slide, building the app the first time. "run.cmd rebuild" builds it again first.
setlocal
set "root=%~dp0"
set "exe=%root%artifacts\win-x64\slide.exe"
if not exist "%root%artifacts\engine\blood-browser.exe" (
  echo The engine is not built yet. Run this first, it takes 20 to 30 minutes:
  echo     pwsh scripts\build-engine.ps1
  pause
  exit /b 1
)
if /i "%~1"=="rebuild" goto build
if exist "%exe%" goto start
:build
pwsh -NoProfile -ExecutionPolicy Bypass -File "%root%scripts\publish.ps1"
if errorlevel 1 (
  pause
  exit /b 1
)
:start
start "" "%exe%"
