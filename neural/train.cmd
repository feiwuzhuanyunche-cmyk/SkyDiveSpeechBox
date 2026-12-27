@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "PYTHONUTF8=1"
set "PYTHONNOUSERSITE=1"
if not exist .venv\Scripts\python.exe (echo Run setup.cmd first. & exit /b 1)
.venv\Scripts\python.exe -X utf8 -u engine\finetune.py %*
exit /b %errorlevel%
