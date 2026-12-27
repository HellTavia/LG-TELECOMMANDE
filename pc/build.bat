@echo off
rem Compile la version PC avec le compilateur C# fourni avec Windows 10 et 11. Rien a installer.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4 introuvable.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:TelecommandeLG.exe /win32icon:telecommande.ico /win32manifest:app.manifest /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll src\*.cs
if errorlevel 1 (
  echo La compilation a echoue.
) else (
  echo TelecommandeLG.exe est pret.
)
pause
