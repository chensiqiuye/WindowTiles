@echo off
setlocal
pushd "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /codepage:65001 /platform:x64 /main:Checks /lib:"%FX%\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,Microsoft.CSharp.dll,System.Management.dll /out:bin\Checks.exe src\*.cs tests\Checks.cs
if errorlevel 1 exit /b 1
bin\Checks.exe
set "status=%errorlevel%"
popd
exit /b %status%
