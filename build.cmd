@echo off
setlocal
cd /d "%~dp0"
if not defined AB_SDK set "AB_SDK=%ProgramFiles(x86)%\MSI Afterburner\SDK\Include"
if not defined RTSS_SDK set "RTSS_SDK=%ProgramFiles(x86)%\RivaTuner Statistics Server\SDK\Include"
if not exist out mkdir out
set "FLAGS=/nologo /std:c++17 /EHsc /W4 /O2 /MT /I"%AB_SDK%" /I"%RTSS_SDK%""
set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
rc /nologo /fo out\BaseFPS.res src\BaseFPS.rc || exit /b 1
cl %FLAGS% /LD src\BaseFPS.cpp out\BaseFPS.res /Fo:out\BaseFPS.obj /link /OUT:out\BaseFPS.dll /IMPLIB:out\BaseFPS.lib /DYNAMICBASE /NXCOMPAT || exit /b 1
cl %FLAGS% tests\PluginTests.cpp /Fo:out\PluginTests.obj /Fe:out\PluginTests.exe /link /IMPLIB:out\PluginTests.lib || exit /b 1
out\PluginTests.exe || exit /b 1
cl %FLAGS% tests\MarkerTests.cpp /Fo:out\MarkerTests.obj /Fe:out\MarkerTests.exe || exit /b 1
out\MarkerTests.exe || exit /b 1
cl %FLAGS% tests\ClockTests.cpp /Fo:out\ClockTests.obj /Fe:out\ClockTests.exe /link /IMPLIB:out\ClockTests.lib || exit /b 1
out\ClockTests.exe || exit /b 1
cl %FLAGS% tests\LiveTests.cpp /Fo:out\LiveTests.obj /Fe:out\LiveTests.exe /link /IMPLIB:out\LiveTests.lib || exit /b 1
cl %FLAGS% /wd4191 tests\LoadTests.cpp /Fo:out\LoadTests.obj /Fe:out\LoadTests.exe || exit /b 1
out\LoadTests.exe || exit /b 1
set "CSFLAGS=/nologo /platform:x86 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:out\BaseFPS.dll,BaseFPS.dll"
"%CSC%" %CSFLAGS% /target:winexe /win32manifest:src\Setup.manifest /out:out\BaseFPS-Setup.exe src\*.cs || exit /b 1
"%CSC%" %CSFLAGS% /target:exe /main:BaseFps.Tests /out:out\LayoutTests.exe src\*.cs tests\LayoutTests.cs || exit /b 1
out\LayoutTests.exe || exit /b 1
