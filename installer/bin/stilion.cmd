@echo off
rem Starts Stilion from cmd.exe or PowerShell with the arguments as typed, and doesn't wait for it.
rem "stilion --version" alone is waited for, so what it prints comes before the prompt does.
rem cmd.exe reads batch files reliably only with CRLF line endings; .gitattributes keeps them.
setlocal EnableExtensions DisableDelayedExpansion
call :locate
if not exist "%STILION_EXE%" (
    >&2 echo stilion: "%STILION_EXE%" is missing. Reinstall Stilion.
    exit /b 1
)

rem Compared through delayed expansion, which quotes and spaces in the argument can't break.
set STILION_FIRST=%1
setlocal EnableDelayedExpansion
if "!STILION_FIRST!" == "--version" goto version
endlocal
set STILION_FIRST=

rem Nothing goes after %*: a quote left open would take it into the last argument.
start "" "%STILION_EXE%" %*
exit /b %ERRORLEVEL%

:version
endlocal
"%STILION_EXE%" %*
exit /b %ERRORLEVEL%

rem In a subroutine, because %~dp0 is the current folder when the command was typed in quotes.
:locate
set "STILION_EXE=%~dp0..\stilion.exe"
exit /b 0
