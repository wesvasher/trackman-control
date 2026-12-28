@echo off
rem Builds with the C# compiler included in Windows (C# 5), running the tests first.
rem Usage: build.cmd [output folder]   (default: bin)
setlocal
cd /d "%~dp0"
set OUT=%~1
if "%OUT%"=="" set OUT=bin
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/lib:"%FW%\WPF" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
set WPF=/r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll
set RES=/resource:src\MainWindow.xaml,MainWindow.xaml /resource:src\ButtonCard.xaml,ButtonCard.xaml
set EXE=%OUT%\TrackmanControl.exe
if not exist "%OUT%" mkdir "%OUT%"

"%FW%\csc.exe" /nologo /warn:4 /target:exe /out:"%OUT%\Tests.exe" %REFS% src\Config.cs src\Engine.cs tests\EngineTests.cs || exit /b 1
"%OUT%\Tests.exe" || exit /b 1

"%FW%\csc.exe" /nologo /warn:4 /optimize+ /target:winexe /out:"%EXE%.new" /win32manifest:src\app.manifest %REFS% %WPF% %RES% src\*.cs || exit /b 1

rem A running program can be renamed but not overwritten, so move the old one aside.
del "%EXE%.old" 2>nul
if exist "%EXE%" move /y "%EXE%" "%EXE%.old" >nul || exit /b 1
move /y "%EXE%.new" "%EXE%" >nul || exit /b 1
del "%EXE%.old" 2>nul
if exist "%EXE%.old" echo Trackman Control is running: exit it from its tray icon and start it again to get this version.
echo Built %EXE%
exit /b 0
