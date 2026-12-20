@echo off
rem Builds the tool when its sources changed, then runs it. Needs the .NET SDK, 8 or newer, or else a woora.exe built ahead of time
rem in .build\bin (from the releases; the ComfyUI nodes fetch it themselves).
setlocal
set "name=woora"
set "project=cli\woora.csproj"
if "%~1"=="test" set "name=test"
if "%~1"=="test" set "project=tests\tests.csproj"
where dotnet >nul 2>nul
if errorlevel 1 goto nosdk
dotnet build "%~dp0%project%" -c Release -v quiet -nologo 1>&2
if errorlevel 1 exit /b 1
dotnet "%~dp0.build\sdk\%name%.dll" %*
exit /b %errorlevel%

:nosdk
if not "%name%"=="woora" goto nocompiler
if not exist "%~dp0.build\bin\woora.exe" goto nocompiler
"%~dp0.build\bin\woora.exe" %*
exit /b %errorlevel%
:nocompiler
echo {"error": "no C# compiler found: install the .NET SDK 8 or newer, https://dotnet.microsoft.com/download. Or put the woora.exe of a release, https://github.com/zaffre001/woora/releases, in .build\bin"}
exit /b 1
