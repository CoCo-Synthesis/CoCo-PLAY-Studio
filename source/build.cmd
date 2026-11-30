@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /optimize+ /target:winexe /platform:anycpu /r:System.Numerics.dll /out:"..\CoCoPlayStudio.exe" Audio.cs Score.cs Preview.cs Controls.cs Studio.cs
if errorlevel 1 pause

