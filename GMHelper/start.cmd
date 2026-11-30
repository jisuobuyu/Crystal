@echo off
setlocal EnableDelayedExpansion
chcp 65001 >nul
cd /d "%~dp0src"

set "PY=python"
where python >nul 2>nul
if not errorlevel 1 goto ready
set "PY=%LOCALAPPDATA%\Programs\Python\Python312\python.exe"
if exist "%PY%" goto ready
echo 找不到 Python，请先安装 Python 3.10+ 或加入 PATH。
pause
exit /b 1

:ready
if not "%~1"=="" (
  "%PY%" crystal_server.py %*
  exit /b %ERRORLEVEL%
)

echo ============================================
echo   Crystal GM 助手
echo ============================================
echo 1. 直连服务端管理接口（需 StartGMService=true）
echo 2. 代理模式（把客户端端口改成 7500）
echo 3. 两者都开（直连优先）
echo 4. 查看帮助
set /p MODE=请选择 [1-4]: 
if "%MODE%"=="4" goto usage
if "%MODE%"=="2" goto proxy
if "%MODE%"=="1" goto socket
goto both

:usage
"%PY%" crystal_server.py --help
goto end

:socket
set /p GMKEY=GMServiceKey: 
if "%GMKEY%"=="" goto end
set /p GMPORT=管理接口端口（回车默认 6850）: 
if "%GMPORT%"=="" set "GMPORT=6850"
"%PY%" crystal_server.py --gm-key "%GMKEY%" --gm-port %GMPORT% --no-proxy
goto end

:proxy
set /p GMPW=GM 口令（可留空）: 
if "%GMPW%"=="" goto proxyplain
"%PY%" crystal_server.py --password "%GMPW%"
goto end

:proxyplain
"%PY%" crystal_server.py
goto end

:both
set /p GMKEY=GMServiceKey（留空跳过）: 
set /p GMPW=GM 口令（留空跳过）: 
set "ARGS="
if not "%GMKEY%"=="" set "ARGS=%ARGS% --gm-key %GMKEY%"
if not "%GMPW%"=="" set "ARGS=%ARGS% --password %GMPW%"
"%PY%" crystal_server.py%ARGS%
goto end

:end
echo.
echo 助手已退出。
pause
