@echo off
chcp 65001 >nul
setlocal

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "SRC=%~dp0源码\QQ微信智能启动器.cs" "%~dp0src\HotkeySupport.cs"
set "OUT=%~dp0QQ微信智能启动器.exe"

if not exist "%CSC%" (
    echo [错误] 未找到系统自带编译器: %CSC%
    pause
    exit /b 1
)

set "ICON=%~dp0源码\图标.ico"

echo 正在编译 QQ微信智能启动器.exe ...
if exist "%ICON%" (
    "%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /win32icon:"%ICON%" /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"%OUT%" "%SRC%" "%~dp0src\HotkeySupport.cs"
) else (
    "%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"%OUT%" "%SRC%" "%~dp0src\HotkeySupport.cs"
)

if %ERRORLEVEL% neq 0 (
    echo [失败] 编译出错，请检查上方错误信息。
    pause
    exit /b 1
)

echo [成功] 已生成: %OUT%
for %%I in ("%OUT%") do echo 文件大小: %%~zI 字节
pause
