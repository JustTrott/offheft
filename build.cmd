@echo off
rem Builds Offheft.exe with the C# compiler that ships with Windows. Nothing to install.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /unsafe /optimize+ /platform:x64 /target:winexe /out:Offheft.exe /win32icon:ui\offheft.ico ^
  /r:System.Web.Extensions.dll /resource:ui\index.html,index.html /resource:ui\icon.png,icon.png /resource:src\rules.txt,rules.txt src\*.cs
