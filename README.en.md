# IM-Launcher (Smart Multi-Monitor Launcher for QQ / WeChat)

**[中文](./README.md) | [English](./README.en.md)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows)
![Language](https://img.shields.io/badge/Language-C%23%20Win32-239120)
![License](https://img.shields.io/badge/License-MIT-green)
![Release](https://img.shields.io/github/v/release/chinesechenyu/IM-Launcher)

A zero-daemon Windows utility (v1.5.1) for **multi-monitor setups (landscape + portrait)** that brings existing QQ / WeChat (and other desktop app) windows cleanly to the right screen without spawning duplicate login windows or freezing during cross-screen moves.

---

## UI Preview

![IM-Launcher Main UI](./docs/screenshots/ui-main.png)

## Highlights

- **No duplicate login prompts**: Locates and activates the real main window while ignoring tray/helper windows.
- **Three multi-monitor modes**:
  - **Mode A (Follow cursor)**: Always opens/moves the window to the display containing your cursor.
  - **Mode B (Cold-start follow, hot-wake in place)**: Launches on the cursor's screen, activates running windows in place.
  - **Mode C (Pin to portrait)**: Keeps the window anchored on your portrait display.
- **Drag-and-drop shortcut generator**: Drop any desktop `.lnk` shortcut into the UI (or straight onto the `.exe`) to generate smart shortcuts with original icons and launch arguments preserved.
- **Atomic placement & watchdog**: Uses `SetWindowPlacement` with verification and timeout protection (10–20 ms per move). Zero injection, zero idle RAM/CPU.

## Quick Start & Build

Download `QQ微信智能启动器.exe` from **[Releases](https://github.com/chinesechenyu/IM-Launcher/releases)**, or compile from source by running `build.bat` (uses the built-in Windows .NET compiler).

## License

[MIT License](./LICENSE)
