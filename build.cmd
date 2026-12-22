@echo off
rem Builds PontSon.exe with the C# compiler that is already inside Windows. Nothing to install.
setlocal
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%~dp0build" mkdir "%~dp0build"
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:"%~dp0build\PontSon.exe" /win32manifest:"%~dp0src\app.manifest" /win32icon:"%~dp0src\PontSon.ico" /r:"%NET%\WPF\System.Speech.dll" "%~dp0src\*.cs"
exit /b %ERRORLEVEL%
