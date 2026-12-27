@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework x64 compiler missing. & exit /b 1)
if not exist bin mkdir bin
set "FLAGS=/nologo /platform:x64 /codepage:65001 /optimize+ /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:rule.txt,rule.txt"
"%CSC%" %FLAGS% /target:winexe /out:bin\SkyDiveNeural.exe src\Tray.cs || exit /b 1
echo Built bin\SkyDiveNeural.exe
if /I not "%~1"=="test" exit /b 0
"%CSC%" %FLAGS% /main:VerifyStream /target:exe /out:bin\Check.exe src\Tray.cs tests\Verify.cs || exit /b 1
bin\Check.exe
exit /b %errorlevel%
