@echo off
rem Starts the newest published Lifestone MCP server (cache\mcp\current.txt, written by tools\mcp-publish.ps1) with these arguments.
rem A model client's config names this file once; each new publish is started the next time the client starts the server.
rem docs/instructions.md section 7, "Starting and rebuilding the server".
setlocal
set "CURRENT=%~dp0..\cache\mcp\current.txt"
if not exist "%CURRENT%" (
  echo lifestone-mcp: no published build: run pwsh -File tools\mcp-publish.ps1 1>&2
  exit /b 2
)
set /p DLL=<"%CURRENT%"
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
set DOTNET_GENERATE_ASPNET_CERTIFICATE=false
rem The per-user .NET first, as the build uses (CLAUDE.md, "Build and test"); else the dotnet on PATH.
set "DOTNET=dotnet"
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set "DOTNET=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe"
"%DOTNET%" "%DLL%" %*
