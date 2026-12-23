@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" (
  echo Missing .NET Framework x64 compiler.
  exit /b 2
)
if not exist "%FX%\WPF\System.Speech.dll" (
  echo Missing System.Speech.dll.
  exit /b 2
)
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /out:bin\Brand.exe src\Brand.cs
if errorlevel 1 exit /b 1
bin\Brand.exe
if errorlevel 1 exit /b 1
set "opts=/win32icon:bin\voice.ico /nologo /codepage:65001 /platform:x64 /optimize+ /warnaserror+ /resource:src\rule.txt,rule.txt"
"%FX%\csc.exe" %opts% /target:winexe /out:bin\SkyDiveSpeechBox.exe /r:"%FX%\WPF\System.Speech.dll" src\SkyDiveSpeechBox.cs
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ /warnaserror+ /win32icon:bin\voice.ico /resource:bin\SkyDiveSpeechBox.exe,app.exe /out:bin\Setup.exe src\Setup.cs
if errorlevel 1 exit /b 1
echo Built bin\SkyDiveSpeechBox.exe and bin\Setup.exe
if /i not "%~1"=="test" exit /b 0
"%FX%\csc.exe" %opts% /target:exe /main:SkyDiveSpeechBox.Check /out:bin\Check.exe /r:"%FX%\WPF\System.Speech.dll" src\SkyDiveSpeechBox.cs tests\Check.cs
if errorlevel 1 exit /b 1
bin\Check.exe
exit /b %errorlevel%
