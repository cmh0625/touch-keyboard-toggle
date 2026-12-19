@echo off
rem Build TouchKeyboardToggle.exe with the in-box .NET Framework compiler.
rem /codepage:65001 keeps the Chinese strings intact (sources are UTF-8).
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 ^
  /out:TouchKeyboardToggle.exe ^
  /win32icon:app.ico ^
  /win32manifest:app.manifest ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  TouchKeyboardToggle.cs AssemblyInfo.cs

if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK: TouchKeyboardToggle.exe
endlocal
