# IM-Launcher（QQ / 微信多屏智能启动器）

**[中文](./README.md) | [English](./README.en.md)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows)
![Language](https://img.shields.io/badge/Language-C%23%20Win32-239120)
![License](https://img.shields.io/badge/License-MIT-green)
![Release](https://img.shields.io/github/v/release/chinesechenyu/IM-Launcher)

一款面向 **Windows 多屏（横屏 + 竖屏）环境**的零后台智能启动器（v1.5.1）。解决点击 QQ / 微信图标重复弹出登录框、窗口跨屏漂移或卡死等日常痛点。

---

## 界面预览

![QQ微信智能启动器主界面](./docs/screenshots/ui-main.png)

## 核心亮点

- **避免重复弹登录框**：优先精准唤醒后台已登录的 QQ（NT 版）/ 微信主窗口，屏蔽托盘与 Qt 辅助小窗。
- **三种多屏窗口模式**：
  - **模式 A（完全跟手）**：鼠标在哪个屏，窗口就唤醒/打开到哪个屏；已在该屏则保持原大小和位置不动。
  - **模式 B（冷启动跟手，热唤醒不搬家）**：未启动时跟手打开，已运行窗口仅原地置顶。
  - **模式 C（固定竖屏）**：总是保守归位到竖屏。
- **纯鼠标拖拽生成**：将桌面上的 `.lnk` 快捷方式（QQ、微信、网易云音乐等）直接拖入界面或 `.exe` 图标上，即可自动生成智能快捷方式，并支持一次为主屏/副屏各生成一份。
- **单次原子放置 + 防死锁**：采用 `SetWindowPlacement` 原子放置 + 完成校验 + 看门狗超时检测，单次跨屏仅 10～20 ms，零注入、零后台常驻。

## 快速使用

1. 前往 **[Releases](https://github.com/chinesechenyu/IM-Launcher/releases)** 下载 `QQ微信智能启动器.exe`。
2. 双击打开界面，选定模式，将桌面现有 `.lnk` 快捷方式拖入即可使用。
3. 详细说明（含 PowerToys FancyZones 共存排除建议）见 [docs/GUIDE.zh-CN.md](./docs/GUIDE.zh-CN.md)。

## 从源码编译

直接运行仓库根目录的 `build.bat`（使用 Windows 自带 .NET 编译器，无需 Visual Studio）。

## License

[MIT License](./LICENSE)
