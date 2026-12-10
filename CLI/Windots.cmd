@echo off
setlocal EnableExtensions

rem %~dp0 is the path used to invoke this script. When CLI is reached via a
rem directory symlink (e.g. %USERPROFILE%\CLI -> Windots\CLI), that is the
rem symlink path, so ".." would be the wrong parent. Prefer ..\Setup.cs when
rem it exists; otherwise resolve the symlink to the real repo root.
set "repoRoot=%~dp0.."
if not exist "%repoRoot%\Setup.cs" (
    for /f "usebackq delims=" %%I in (`powershell -NoProfile -Command "$d = Get-Item -LiteralPath '%~dp0'; if (-not $d.LinkType) { exit 1 }; $t = $d.Target[0]; if (-not [IO.Path]::IsPathRooted($t)) { $t = [IO.Path]::GetFullPath([IO.Path]::Combine($d.Parent.FullName, $t)) }; Split-Path $t -Parent"`) do set "repoRoot=%%I"
)

if not exist "%repoRoot%\Setup.cs" (
    echo Windots: could not locate Setup.cs from "%~dp0". >&2
    exit /b 1
)

pushd "%repoRoot%"
dotnet run --file Setup.cs -- %*
set "exitCode=%ERRORLEVEL%"
popd
exit /b %exitCode%
