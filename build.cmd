@echo off
setlocal
pushd "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" (
    echo Requires 64-bit Windows with .NET Framework 4.8
    exit /b 1
)
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /utf8output /codepage:65001 /target:winexe /platform:x64 /optimize+ ^
 /lib:"%FX%\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,Microsoft.CSharp.dll,System.Management.dll ^
 /win32icon:assets\Tiles.ico /resource:assets\mark.png,Tiles.png /resource:src\Main.xaml,Main.xaml ^
 /out:bin\WindowTiles.exe src\*.cs
set "status=%errorlevel%"
popd
exit /b %status%