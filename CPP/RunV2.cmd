@echo off
setlocal
set "PATH=%USERPROFILE%\Downloads\opencv\build\x64\vc16\bin;%PATH%"
"%~dp0build\Release\yolop_arge.exe"
if errorlevel 1 pause
