@echo off
rem Uploads this Snippet Tool folder to https://github.com/dtron7th/Screen-Shot-Tool (branch main).
rem Pushing a new "Snippet Tool.exe" + version.txt is what makes the app offer an update to everyone.
cd /d "%~dp0"
title Upload Snippet Tool to GitHub
set REPO=https://github.com/dtron7th/Screen-Shot-Tool.git

rem Use git if it's installed; otherwise the copy that comes with GitHub Desktop
where git >nul 2>&1
if errorlevel 1 (
  for /d %%D in ("%LOCALAPPDATA%\GitHubDesktop\app-*") do if exist "%%D\resources\app\git\cmd\git.exe" set "PATH=%%D\resources\app\git\cmd;%PATH%"
)
where git >nul 2>&1
if errorlevel 1 (
  echo Git was not found. Install GitHub Desktop or Git for Windows and run this again.
  pause
  exit /b 1
)
set GIT_TERMINAL_PROMPT=0

if not exist ".git" (
  echo Setting up the folder for GitHub...
  git init
  git remote add origin %REPO%
  git pull origin main
  git branch -M main
)

git config user.name >nul 2>&1 || git config user.name "dtron7th"
git config user.email >nul 2>&1 || git config user.email "dtron7th@users.noreply.github.com"

set /p VER=<version.txt
echo.
echo Uploading Snippet Tool %VER% ...
git add -A
git commit -m "Snippet Tool %VER%" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>" -m "Claude-Session: https://claude.ai/code/session_016DFwEmdbzCMJt7K24xWJ7m"
git pull --no-edit origin main
git push -u origin main
if errorlevel 1 (
  echo.
  echo Saved and ready to upload. To finish, open GitHub Desktop, choose this
  echo repository ^(Screen-Shot-Tool^) and press "Push origin".
  pause
  exit /b 0
)
echo.
echo Done - Snippet Tool %VER% is on GitHub.
pause
