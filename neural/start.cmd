@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist .venv\Scripts\python.exe (echo Run setup.cmd first. & exit /b 1)
if not exist bin\SkyDiveNeural.exe (echo Run build.cmd first. & exit /b 1)
if not exist local\active.txt (echo Prepare a voice profile first. See README.md. & exit /b 1)
start "" "bin\SkyDiveNeural.exe" %*
