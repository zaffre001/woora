@echo off
rem Builds the tool when its sources changed, then runs it. Needs the .NET SDK, 8 or newer.
setlocal
set "name=woora"
set "project=cli\woora.csproj"
if "%~1"=="test" set "name=test"
if "%~1"=="test" set "project=tests\tests.csproj"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo {"error": "no C# compiler found: install the .NET SDK 8 or newer, https://dotnet.microsoft.com/download"}
  exit /b 1
)
dotnet build "%~dp0%project%" -c Release -v quiet -nologo 1>&2
if errorlevel 1 exit /b 1
dotnet "%~dp0.build\sdk\%name%.dll" %*
exit /b %errorlevel%
