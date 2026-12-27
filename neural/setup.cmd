@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "PYTHONUTF8=1"
set "PYTHONNOUSERSITE=1"
set "TORCHINDEX=cu124"
if /I "%~1"=="cpu" set "TORCHINDEX=cpu"
if not "%~1"=="" if /I not "%~1"=="cpu" if /I not "%~1"=="cuda" exit /b 2
where git >nul 2>&1 || (echo Install Git for Windows first. & exit /b 1)
if not exist .venv\Scripts\python.exe (
  py -3.11 -m venv .venv || exit /b 1
)
set "PY=.venv\Scripts\python.exe"
"%PY%" -c "import sys; assert sys.version_info[:2]==(3,11) and sys.maxsize>2**32" || exit /b 1
if not exist local mkdir local
if not exist local exit /b 1
set "GSV=local\GPT-SoVITS"
set "REV=6d51ffceafbf240145619af4c92408a6e54b7924"
if not exist "%GSV%\.git" (
  if exist "%GSV%" (echo Check existing GPT-SoVITS directory. & exit /b 1)
  git init -q "%GSV%" || exit /b 1
)
git -C "%GSV%" cat-file -e "%REV%" 2>nul || git -C "%GSV%" fetch --depth 1 https://github.com/RVC-Boss/GPT-SoVITS.git %REV% || exit /b 1
git -C "%GSV%" checkout --detach %REV% || exit /b 1
"%PY%" -m pip install --index-url https://download.pytorch.org/whl/%TORCHINDEX% torch==2.6.0+%TORCHINDEX% torchaudio==2.6.0+%TORCHINDEX% || exit /b 1
"%PY%" -m pip install -r requirements.txt || exit /b 1
"%PY%" -m pip check || exit /b 1
"%PY%" engine\voice.py download || exit /b 1
call build.cmd
exit /b %errorlevel%
