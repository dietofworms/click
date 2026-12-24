@echo off
rem Builds and runs the tests. They use a simulated mouse and never touch a real one.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /noconfig /target:exe /main:Click.Tests /resource:Click.ico,Click.ico /out:Tests.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs tests\*.cs
if not errorlevel 1 Tests.exe
pause
