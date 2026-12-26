@echo off
cd /d "%~dp0"
python -B -u TamTest.py --open All
set "rc=%errorlevel%"
pause
exit /b %rc%
