@echo off
rem Rebuilds "Snippet Tool.exe" with the C# compiler built into Windows (.NET Framework 4.x).
rem No Visual Studio or SDK needed.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:"..\Snippet Tool.exe" /win32icon:icon.ico ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll ^
  /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll ^
  /resource:Fonts\Geist-Regular.ttf,Geist-Regular.ttf ^
  /resource:Fonts\Geist-Medium.ttf,Geist-Medium.ttf ^
  /resource:Fonts\Geist-SemiBold.ttf,Geist-SemiBold.ttf ^
  /resource:Fonts\GeistMono-Regular.ttf,GeistMono-Regular.ttf ^
  *.cs
if errorlevel 1 ( echo. & echo Build failed. & pause & exit /b 1 )
echo Built "Snippet Tool.exe"
pause
