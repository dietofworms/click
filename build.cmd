@echo off
rem Builds Click.exe from the files in src with the C# compiler that is part of Windows.
rem Nothing is downloaded and nothing is installed.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows' C# compiler was not found. Click needs .NET Framework 4.8, which Windows 10 and 11 include.
  pause
  exit /b 1
)
"%CSC%" /nologo /noconfig /optimize+ /target:winexe /win32manifest:app.manifest /win32icon:Click.ico /resource:Click.ico,Click.ico /out:Click.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs
if errorlevel 1 (
  echo.
  echo The build failed. If Click is open, close it and try again.
  pause
  exit /b 1
)
echo Built Click.exe. You can start it now.
pause
