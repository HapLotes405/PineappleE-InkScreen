@echo off
setlocal DisableDelayedExpansion
chcp 65001 >nul
if not "%~1"=="" goto withargs
set "model="
set /p "model=请输入要环拍的.blend模型路径："
if not defined model goto end
set "model=%model:"=%"
python -X utf8 -u "%~dp0capture.py" "%model%"
goto end
:withargs
python -X utf8 -u "%~dp0capture.py" %*
:end
pause
