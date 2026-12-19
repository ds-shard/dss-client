@echo off
rem Runs the client for an AI agent: no window (godot --headless), notatree's agent surface on, logged in with the account in the repo-root .env.
rem args: --window | --no-autologin | --cmdfile=PATH | --logfile=PATH | --statefile=PATH | --worldfile=PATH | --poi-dir=PATH | <client flags>
rem SPDX-License-Identifier: AGPL-3.0-or-later
setlocal EnableDelayedExpansion
call "%~dp0..\_shared\common.bat" || exit /b 1

set "ENGINE=--headless"
set "AUTOLOGIN=1"
set "ARGS=--agent --host %UO_SHARD_HOST% --port %UO_SHARD_PORT%"
:args
if "%~1"=="" goto run
if "%~1"=="--window" (set "ENGINE=") else if "%~1"=="--no-autologin" (set "AUTOLOGIN=0") else (set "ARGS=!ARGS! %1")
shift
goto args

:run
if "%AUTOLOGIN%"=="0" (
    echo [agent] --no-autologin: the login screen waits for you.
) else if exist "%UO_ROOT%\.env" (
    for /f "usebackq tokens=1,* delims==" %%a in ("%UO_ROOT%\.env") do (
        if /i "%%a"=="UO_USER" (set "ARGS=!ARGS! --account %%b --autologin" & set "UO_SHARD_OWNER=%%b")
        if /i "%%a"=="UO_PASS" set "UO_SHARD_OWNER_PASSWORD=%%b"
    )
) else (
    echo [agent] No .env at the repo root: starting without an account.
)
"%GODOT_CONSOLE%" %ENGINE% --path "%UO_GODOT_PROJECT%" -- %ARGS%
