@echo off
rem Builds Offheft.exe with the C# compiler that ships with Windows. Nothing to install.
rem   build.cmd [output.exe] [class with Main] [extra source files]
setlocal
cd /d "%~dp0"
set OUT=Offheft.exe
if not "%~1"=="" set OUT=%~1
set START=%~2
if "%START%"=="" set START=Program
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%NET%\csc.exe" /nologo /codepage:65001 /unsafe /optimize+ /platform:x64 /target:winexe /main:%START% /out:%OUT% /win32icon:ui\offheft.ico /win32manifest:ui\app.manifest ^
  /lib:"%NET%","%NET%\WPF" /r:System.Web.Extensions.dll,System.Xaml.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll ^
  /resource:ui\window.xaml,window.xaml /resource:src\rules.txt,rules.txt src\*.cs %~3
