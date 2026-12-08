@echo off
rem Builds ChristmasTree.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
rem No Visual Studio or extra downloads needed.
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Could not find csc.exe from the .NET Framework 4.x.
    exit /b 1
)

pushd "%~dp0src"
"%CSC%" /nologo /target:winexe /optimize+ /out:..\ChristmasTree.exe /win32icon:tree.ico /resource:tree.ico,tree.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll Program.cs Renderer.cs RealTree.cs Diag.cs
set "ERR=%ERRORLEVEL%"
popd

if "%ERR%"=="0" (echo Built ChristmasTree.exe) else (echo Build failed.)
exit /b %ERR%
