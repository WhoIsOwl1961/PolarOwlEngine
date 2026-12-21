@echo off
rem NightOwl Engine: build a game project (dotnet build), errors go to build-errors.txt next to the .csproj.
rem Usage: Tools\owl-build.cmd Sandbox   or   Tools\owl-build.cmd C:\Games\MyGame -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Engine\Build\owl-build.ps1" %*
exit /b %ERRORLEVEL%
