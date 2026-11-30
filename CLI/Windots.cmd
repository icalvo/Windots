@echo off
pushd "%~dp0.."
dotnet run Setup.cs -- %*
set "exitCode=%ERRORLEVEL%"
popd
exit /b %exitCode%
