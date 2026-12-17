@echo off
chcp 65001 >nul
rem ============================================================
rem  双击启动「文字朗读 · 配音工具」
rem  需要 Python 3.10+ 与 ffmpeg（可用 runtime 文件夹自带，也可用系统 PATH）
rem  启动后浏览器自动打开 http://127.0.0.1:8765/ （被占用会自动换下一个端口）
rem ============================================================
set "PYW=%~dp0runtime\python\pythonw.exe"
if not exist "%PYW%" set "PYW="
if not defined PYW for /f "delims=" %%i in ('where pythonw 2^>nul') do if not defined PYW set "PYW=%%i"
if not defined PYW set "PYW=pythonw"
if exist "%~dp0start_dubbing.py" (
  start "" "%PYW%" "%~dp0start_dubbing.py"
) else (
  start "" "%PYW%" "%~dp0tts_server.py"
)
exit
