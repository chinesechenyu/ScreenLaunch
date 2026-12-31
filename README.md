# ScreenLaunch（Windows 多屏应用智能启动器）

**[中文](./README.md) | [English](./README.en.md)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows)
![Language](https://img.shields.io/badge/Language-C%23%20Win32-239120)
![License](https://img.shields.io/badge/License-MIT-green)
![Release](https://img.shields.io/github/v/release/chinesechenyu/ScreenLaunch)

一款面向 **Windows 多屏（横屏 + 竖屏 / 双屏 / 多屏）环境**的**通用桌面应用智能启动器**（零后台常驻、免安装）。

> **15 秒看懂它能干什么：**
> 把桌面上**任意常规 .exe 软件的快捷方式（.lnk）**拖进来，就能生成「智能快捷方式」——双击时**鼠标在哪个屏幕，软件就打开/搬移到哪个屏幕**，或者**为主屏/副屏分别生成独立快捷方式**；同时对容易重复弹登录框的 **QQ、微信** 及 **网易云音乐** 做了托盘唤醒与窗口识别专项优化。

---

## 界面预览（实机截图 + 重点标注）

![ScreenLaunch 主界面](./docs/screenshots/ui-main.png)

## 解决什么痛点？

| 多屏日常痛点 | ScreenLaunch 解法 |
| --- | --- |
| 打开浏览器、播放器、编辑器、聊天软件总在“上一次关闭的屏幕”弹出 | **模式 A（完全跟手）**：双击瞬间锁定鼠标所在屏幕，自动打开/搬移过去 |
| 不希望已经打开的窗口来回乱飞 | **模式 B（冷启动跟手，热唤醒不搬家）**：未启动时跟手打开，运行中仅原地置顶 |
| 某些软件想永远固定在竖屏/副屏 | **模式 C（固定竖屏）**：总是保守归位到竖屏，或勾选「为主/副屏分别生成」 |
| 双击 QQ / 微信图标容易弹出重复登录框、或跨屏卡死 | **两段式严苛选窗 + 单次原子放置**（SetWindowPlacement）+ 完成校验与看门狗超时检测，单次跨屏 10～20 ms |
| 常驻窗口管理工具占内存、怕冲突 | **零后台常驻**：平时 0 进程 / 0 MB 内存 / 0% CPU，执行完立即退出 |

## 通用性与兼容性说明

本工具**不是只能给 QQ / 微信用**，其底层基于通用 Win32 窗口管理机制，适用范围如下：

| 软件类型 | 兼容程度 | 说明 |
| --- | :---: | --- |
| **QQ（NT 版）/ 微信（Weixin 4.x）** | **最佳（专项优化）** | 专门过滤托盘/Qt 辅助小窗；主窗缩进托盘时默认发送原生热键（Ctrl+Alt+Z / Ctrl+Alt+W）唤出，不弹重复登录框 |
| **任意常规单实例 .exe 桌面软件**<br>（如浏览器、网易云音乐、Notion、Obsidian、Telegram、编辑器等） | **很好（通用可用）** | 拖拽 .lnk 自动保留原路径、原启动参数与原图标；支持跟手启动、主/副屏分别生成、原子跨屏搬移（对网易云 OrpheusBrowserHost 有额外加分识别） |
| **.url 网页快捷方式 / UWP 应用 / 文件夹** | **不支持** | 会被防误拖机制直接拦截并提示 |
| **套壳启动器（启动 .exe 与主窗进程不同名）** | **有限制** | 可能找不到后台已有主窗，退化为普通启动 |
| **以管理员权限运行的软件** | **有限制** | 受 Windows UIPI 隔离限制，普通权限调用 SetWindowPlacement 会返回错误码 5（无法跨屏移动） |

## 快速使用

1. 前往 **[Releases](https://github.com/chinesechenyu/ScreenLaunch/releases)** 下载编译好的程序包（说明：当前 v1.5.1 压缩包内的可执行文件沿用历史文件名 QQ微信智能启动器.exe，**实际支持任意常规桌面软件**）。
2. 双击打开界面：
   - ① 选定多屏模式（A / B / C）与跨屏引擎（默认原子放置，可选系统原生 Win+Shift+方向键 或关闭移动）；
   - ② （可选）勾选「为每个屏幕分别生成快捷方式」；
   - ③ 把桌面现有 .lnk 快捷方式拖入虚线框（支持一次拖多个）。
3. 进阶技巧（如与 PowerToys FancyZones 共存的排除配置）见 [docs/GUIDE.zh-CN.md](./docs/GUIDE.zh-CN.md)。

## 从源码编译

直接运行仓库根目录的 uild.bat（使用 Windows 自带 .NET csc.exe，无需安装 Visual Studio）。

## License

[MIT License](./LICENSE)（完全开源，无任何限制）