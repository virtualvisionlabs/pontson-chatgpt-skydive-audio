@echo off
rem Builds and runs the tests. Optional argument: unit, sound, kill, change, shutdown or blind.
setlocal
call "%~dp0..\build.cmd" || exit /b 1
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%NET%\csc.exe" /nologo /platform:x64 /optimize+ /main:PontSon.Tests /out:"%~dp0..\build\Tests.exe" /win32manifest:"%~dp0..\src\app.manifest" /r:"%NET%\WPF\System.Speech.dll" /r:"%NET%\System.Numerics.dll" "%~dp0..\src\*.cs" "%~dp0*.cs" || exit /b 1
"%~dp0..\build\Tests.exe" %*
