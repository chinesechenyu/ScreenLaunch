# ScreenLaunch (Universal Multi-Monitor App Launcher for Windows)

> [!IMPORTANT]
> **⌨️ Global Keyboard Hotkey Binding (v1.6.0 New · Off by Default)**
> No macro deck required! Bind **`Menu / AppsKey`**, `F1–F24`, `Pause`, or any non-alphanumeric single key, plus any `Ctrl / Alt / Shift / Win / Menu + key` combo. **Off by default (0 MB RAM / 0% CPU)** with an instant kill switch; existing macro/CLI usage stays 100% unchanged.
> Settings: Click **全局快捷键** in the bottom bar of `QQ微信智能启动器.exe --settings` · CLI: `--hotkey-daemon` / `--hotkey-stop`


**[中文](./README.md) | [English](./README.en.md)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?logo=windows)
![Language](https://img.shields.io/badge/Language-C%23%20Win32-239120)
![License](https://img.shields.io/badge/License-MIT-green)
![Release](https://img.shields.io/github/v/release/chinesechenyu/ScreenLaunch)

A **zero-daemon, portable multi-monitor smart launcher** for **any standard Windows desktop app (.exe / .lnk)**.

> **What it does in 15 seconds:**
> Drop any desktop .lnk shortcut into ScreenLaunch to create a **smart shortcut**: double-click it and the app opens or moves to **whichever monitor your cursor is on** — or generate separate **Primary / Secondary screen** shortcuts. Built with extra tuning for apps prone to duplicate login windows (like **QQ**, **WeChat**) and tray-based players (like **NetEase Cloud Music**).

---

## UI Preview

![ScreenLaunch Main UI](./docs/screenshots/ui-main.png)

## Step-by-Step Guide

### Step 1: Choose Multi-Monitor Mode & Move Engine

![Step 1: Choose mode](./docs/screenshots/step1-modes.png)

- **Mode A (Follow Cursor)**: Locks the cursor's monitor at click time and opens/moves the window there. Keeps original size and position if already on that screen.
- **Mode B (Cold-Start Follow, Hot-Wake in Place)**: Opens on the cursor's screen when not running; brings already-running windows to the front in place.
- **Mode C (Pin to Portrait)**: Always moves back to your portrait monitor.
- **Move Engine**: Defaults to atomic SetWindowPlacement with verification & watchdog timeout (10–20 ms), with fallbacks for native Win+Shift+Arrow or wake-only.

### Step 2: Drag & Drop Any .lnk / .exe Shortcut

![Step 2: Dropzone](./docs/screenshots/step2-dropzone.png)

- **Generate per-screen shortcuts** *(optional)*: Automatically creates separate Primary and Secondary screen shortcuts without removing your original shortcut.
- **Batch drag & drop**: Drop one or many shortcuts (browsers, editors, music players, QQ, WeChat) to preserve target paths, launch arguments, and original icons.

---

## Pain Points Solved

| Multi-Monitor Pain Point | How ScreenLaunch Solves It |
| --- | --- |
| Apps keep reopening on the "wrong" monitor | **Mode A (Follow Cursor)**: locks the cursor's display on click and moves/opens there |
| Running apps shouldn't jump around unexpectedly | **Mode B (Cold-start follow, hot-wake in place)**: launches on cursor's screen, activates running windows in place |
| Certain apps belong on a portrait / secondary screen | **Mode C (Pin to Portrait)** or generate separate per-screen shortcuts |
| Chat apps spawn duplicate login prompts or freeze during moves | **Two-stage window filtering + atomic SetWindowPlacement** with verification & watchdog timeout |
| Background window managers consume memory or conflict | **Zero daemon**: 0 processes, 0 MB RAM, 0% CPU when idle |

## Compatibility Overview

| App Category | Support Level | Details |
| --- | :---: | --- |
| **QQ (NT) / WeChat (4.x)** | **Best (Tuned)** | Filters out tray/Qt helper windows; uses default hotkeys (Ctrl+Alt+Z / Ctrl+Alt+W) when hidden in tray |
| **Standard single-instance .exe apps**<br>(browsers, editors, music players, Obsidian, Telegram, etc.) | **Great (Universal)** | Preserves target path, launch arguments, and original icon; full Mode A/B/C and per-screen shortcut generation |
| **.url web shortcuts / UWP apps / folders** | **Not supported** | Blocked by built-in validation |
| **Launcher-wrapper apps** (process name ≠ main window process) | **Limited** | May fall back to normal launch |
| **Elevated (Admin) windows** | **Limited** | Windows UIPI blocks SetWindowPlacement from non-admin processes (error 5) |

## Download & Build

Download from **[Releases](https://github.com/chinesechenyu/ScreenLaunch/releases)** *(note: the v1.5.1 executable retains its legacy filename QQ微信智能启动器.exe, while supporting any standard desktop app)*. Run uild.bat to compile from source with the built-in Windows .NET compiler.

## License

[MIT License](./LICENSE)

---

## ⌨️ Optional Global Hotkey Binding (New · Off by Default)

For users **without a macro deck or hardware console**, this release adds an **optional global hotkey binding** feature:

- **Off by default · Zero background footprint**: When disabled, **no resident process runs and no system hook is installed (0 MB RAM / 0% CPU)**. Existing macro/CLI usage remains **100% unchanged**.
- **Instant kill switch**: Uncheck and click **Save & Apply** in settings (or run `--hotkey-stop`) to immediately stop the listener and remove any auto-start entry.
- **Ultra-lightweight & event-driven**: Uses a native Win32 `WH_KEYBOARD_LL` hook with a blocking message loop (**0.0% idle CPU**, minimal memory).
- **Flexible key rules**:
  - **Single key**: Allows every key **except** bare letters (`A–Z`) and digits (`0–9`) — e.g. **Menu (`AppsKey`)**, `F1–F24`, `Pause`, `ScrollLock`, `Insert/Delete/Home/End/PageUp/PageDown`, arrows, punctuation, etc.
  - **Key combos**: With any modifier (`Ctrl` / `Alt` / `Shift` / `Win` / `Menu`), **all keys including letters and digits are allowed** (e.g. `Menu + Q`, `Ctrl + Alt + 1`).
- **Smart `Menu (AppsKey)` handling**: Works both as a standalone trigger (fires on release without popping up the context menu) and as a custom modifier prefix.
- **Optional auto-start**: Only active while hotkey listening is enabled; automatically cleaned up when disabled.

> **CLI flags**: `--hotkey-daemon` (start lightweight listener) / `--hotkey-stop` (stop listener & remove auto-start).

> **Settings entry**: Click **全局快捷键 (Global Hotkey)** in the bottom bar of `QQ微信智能启动器.exe --settings`.

> **Latest version**: `v1.6.0`
