@echo off
setlocal
cd /d "%~dp0.." || exit /b 1
call build.cmd test || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%FX%\csc.exe" /nologo /define:RELEASECHECK /platform:x64 /codepage:65001 /win32icon:bin\voice.ico /resource:src\rule.txt,rule.txt /resource:bin\SkyDiveSpeechBox.exe,app.exe /main:ReleaseCheck /out:bin\ReleaseCheck.exe /r:"%FX%\WPF\System.Speech.dll" src\SkyDiveSpeechBox.cs src\Setup.cs tests\Release.cs
if errorlevel 1 exit /b 1
bin\ReleaseCheck.exe
exit /b %errorlevel%
