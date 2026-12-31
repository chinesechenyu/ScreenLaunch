# ScreenLaunch (Universal Multi-Monitor App Launcher for Windows)

**[中文](./README.md) | [English](./README.en.md)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows)
![Language](https://img.shields.io/badge/Language-C%23%20Win32-239120)
![License](https://img.shields.io/badge/License-MIT-green)
![Release](https://img.shields.io/github/v/release/chinesechenyu/ScreenLaunch)

A **zero-daemon, portable multi-monitor smart launcher** for **any standard Windows desktop app (.exe / .lnk)**.

> **What it does in 15 seconds:**
> Drop any desktop .lnk shortcut into ScreenLaunch to create a **smart shortcut**: double-click it and the app opens or moves to **whichever monitor your cursor is on** — or generate separate **Primary / Secondary screen** shortcuts. Built with extra tuning for apps prone to duplicate login windows (like **QQ**, **WeChat**) and tray-based players (like **NetEase Cloud Music**).

---

## UI Preview (Real Screenshot with Callouts)

![ScreenLaunch Main UI](./docs/screenshots/ui-main.png)

## Pain Points Solved

| Multi-Monitor Pain Point | How ScreenLaunch Solves It |
| --- | --- |
| Apps keep reopening on the "wrong" monitor | **Mode A (Follow Cursor)**: locks the cursor's display on click and moves/opens there |
| Running apps shouldn't jump around unexpectedly | **Mode B (Cold-start follow, hot-wake in place)**: launches on cursor's screen, activates running windows in place |
| Certain apps belong on a portrait / secondary screen | **Mode C (Pin to Portrait)** or generate separate per-screen shortcuts |
| Chat apps spawn duplicate login prompts or freeze during moves | **Two-stage window filtering + atomic SetWindowPlacement** with verification & watchdog timeout (10–20 ms) |
| Background window managers consume memory or conflict | **Zero daemon**: 0 processes, 0 MB RAM, 0% CPU when idle |

## Compatibility Overview

ScreenLaunch is **not limited to QQ / WeChat**. It works via standard Win32 APIs:

| App Category | Support Level | Details |
| --- | :---: | --- |
| **QQ (NT) / WeChat (4.x)** | **Best (Tuned)** | Filters out tray/Qt helper windows; uses default hotkeys (Ctrl+Alt+Z / Ctrl+Alt+W) when hidden in tray |
| **Standard single-instance .exe apps**<br>(browsers, editors, music players, Obsidian, Telegram, etc.) | **Great (Universal)** | Preserves target path, launch arguments, and original icon; full Mode A/B/C and per-screen shortcut generation |
| **.url web shortcuts / UWP apps / folders** | **Not supported** | Blocked by built-in validation |
| **Launcher-wrapper apps** (process name ≠ main window process) | **Limited** | May fall back to normal launch |
| **Elevated (Admin) windows** | **Limited** | Windows UIPI blocks SetWindowPlacement from non-admin processes (error 5) |

## Quick Start

1. Download the prebuilt package from **[Releases](https://github.com/chinesechenyu/ScreenLaunch/releases)**. *(Note: the v1.5.1 executable inside the zip retains its legacy Chinese filename QQ微信智能启动器.exe, while supporting any standard desktop app.)*
2. Pick a multi-monitor mode (A / B / C), optionally check per-screen shortcut generation, and drag-and-drop any .lnk shortcuts into the window.

## Build from Source

Run uild.bat (uses the built-in Windows .NET csc.exe, no Visual Studio required).

## License

[MIT License](./LICENSE)