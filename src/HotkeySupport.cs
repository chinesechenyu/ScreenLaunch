// HotkeySupport.cs -- 通用超轻量全局热键监听 & DPI 自适应可缩放绑定设置组件
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QQWeixinSmartLauncher
{
    internal sealed class HotkeyConfig
    {
        public const int ModCtrl = 1;
        public const int ModAlt = 2;
        public const int ModShift = 4;
        public const int ModWin = 8;
        public const int ModApps = 16;

        public bool Enabled = false;
        public int VkCode = 0;
        public int Modifiers = 0;
        public bool AutoStart = false;

        public static string ConfigPath
        {
            get
            {
                string dir = Path.GetDirectoryName(typeof(HotkeyConfig).Assembly.Location);
                if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "hotkey_config.json");
            }
        }

        public static HotkeyConfig Load()
        {
            var cfg = new HotkeyConfig();
            try
            {
                string path = ConfigPath;
                if (!File.Exists(path)) return cfg;
                string json = File.ReadAllText(path, Encoding.UTF8);
                cfg.Enabled = ReadBool(json, "hotkey_enabled", false);
                cfg.VkCode = ReadInt(json, "hotkey_vk", 0);
                cfg.Modifiers = ReadInt(json, "hotkey_mods", 0);
                cfg.AutoStart = ReadBool(json, "hotkey_autostart", false);
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            string path = ConfigPath;
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"hotkey_enabled\": " + (Enabled ? "true" : "false") + ",");
            sb.AppendLine("  \"hotkey_vk\": " + VkCode + ",");
            sb.AppendLine("  \"hotkey_mods\": " + Modifiers + ",");
            sb.AppendLine("  \"hotkey_autostart\": " + (AutoStart ? "true" : "false"));
            sb.AppendLine("}");
            string tmp = path + ".tmp." + Process.GetCurrentProcess().Id;
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch
            {
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private static bool ReadBool(string json, string key, bool def)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase) : def;
        }

        private static int ReadInt(string json, string key, int def)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            int v;
            return (m.Success && int.TryParse(m.Groups[1].Value, out v)) ? v : def;
        }
    }

    internal static class HotkeyService
    {
        public const string RunValueName = "ScreenLaunchHotkey";
        public const int VK_APPS = 0x5D;
        private const string MutexName = @"Local\ScreenLaunch_HotkeyDaemon_Mutex";
        private const string StopEventName = @"Local\ScreenLaunch_HotkeyDaemon_Stop";

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
        private const int VK_MENU = 0x12, VK_LMENU = 0xA4, VK_RMENU = 0xA5;
        private const int VK_SHIFT = 0x10, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1;
        private const int VK_LWIN = 0x5B, VK_RWIN = 0x5C;
        private const uint WM_QUIT = 0x0012;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public Point pt; }

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
        [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] private static extern uint GetTickCount();

        public static bool IsPureModifier(int vk)
        {
            return vk == VK_CONTROL || vk == VK_LCONTROL || vk == VK_RCONTROL
                || vk == VK_MENU || vk == VK_LMENU || vk == VK_RMENU
                || vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT
                || vk == VK_LWIN || vk == VK_RWIN;
        }

        public static bool IsAllowedHotkey(int vk, int mods, out string reason)
        {
            reason = "";
            if (vk <= 0) { reason = "请先按下一个有效按键。"; return false; }
            if (IsPureModifier(vk)) { reason = "不能只绑定修饰键（Ctrl/Alt/Shift/Win），请搭配其他按键或单绑菜单键（Menu）。"; return false; }
            if (mods == 0 && ((vk >= 0x41 && vk <= 0x5A) || (vk >= 0x30 && vk <= 0x39)))
            {
                reason = "为避免影响正常打字，单键不允许绑定纯字母（A-Z）或纯数字（0-9）。请改用菜单键、F1-F24 等功能键，或搭配 Ctrl/Alt/Shift/Win/Menu 组合键。";
                return false;
            }
            return true;
        }

        public static string FormatHotkey(int vk, int mods)
        {
            if (vk <= 0) return "未绑定";
            var parts = new List<string>();
            if ((mods & HotkeyConfig.ModCtrl) != 0) parts.Add("Ctrl");
            if ((mods & HotkeyConfig.ModAlt) != 0) parts.Add("Alt");
            if ((mods & HotkeyConfig.ModShift) != 0) parts.Add("Shift");
            if ((mods & HotkeyConfig.ModWin) != 0) parts.Add("Win");
            if ((mods & HotkeyConfig.ModApps) != 0) parts.Add("Menu");
            parts.Add(FormatVkName(vk));
            return string.Join(" + ", parts.ToArray());
        }

        public static string FormatVkName(int vk)
        {
            if (vk == VK_APPS) return "Menu (菜单键)";
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if ((vk >= 0x41 && vk <= 0x5A) || (vk >= 0x30 && vk <= 0x39)) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);
            switch (vk)
            {
                case 0x13: return "Pause"; case 0x14: return "CapsLock"; case 0x20: return "Space";
                case 0x21: return "PageUp"; case 0x22: return "PageDown"; case 0x23: return "End"; case 0x24: return "Home";
                case 0x25: return "Left"; case 0x26: return "Up"; case 0x27: return "Right"; case 0x28: return "Down";
                case 0x2C: return "PrintScreen"; case 0x2D: return "Insert"; case 0x2E: return "Delete";
                case 0x6A: return "Num*"; case 0x6B: return "Num+"; case 0x6D: return "Num-"; case 0x6E: return "Num."; case 0x6F: return "Num/";
                case 0x90: return "NumLock"; case 0x91: return "ScrollLock";
                case 0x09: return "Tab"; case 0x08: return "Backspace"; case 0x0D: return "Enter"; case 0x1B: return "Esc";
                case 0xBA: return ";"; case 0xBB: return "="; case 0xBC: return ","; case 0xBD: return "-";
                case 0xBE: return "."; case 0xBF: return "/"; case 0xC0: return "`"; case 0xDB: return "[";
                case 0xDC: return "\\"; case 0xDD: return "]"; case 0xDE: return "'";
                default: return ((Keys)vk).ToString();
            }
        }

        public static string GetTargetExePath()
        {
            string dir = Path.GetDirectoryName(typeof(HotkeyService).Assembly.Location);
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
            string preferred = typeof(HotkeyService).Assembly.Location;
            return File.Exists(preferred) ? preferred : typeof(HotkeyService).Assembly.Location;
        }

        public static bool IsDaemonRunning()
        {
            bool created;
            try { using (var m = new Mutex(false, MutexName, out created)) return !created; }
            catch { return false; }
        }

        public static void StopDaemon()
        {
            try { EventWaitHandle ev; if (EventWaitHandle.TryOpenExisting(StopEventName, out ev)) using (ev) { ev.Set(); } } catch { }
            for (int i = 0; i < 20; i++) { if (!IsDaemonRunning()) return; Thread.Sleep(50); }
        }

        public static void StartDaemonIfEnabled(HotkeyConfig cfg)
        {
            StopDaemon();
            SetAutoStart(cfg.Enabled && cfg.AutoStart && cfg.VkCode > 0);
            string reason;
            if (!cfg.Enabled || !IsAllowedHotkey(cfg.VkCode, cfg.Modifiers, out reason)) return;
            string exe = GetTargetExePath();
            var psi = new ProcessStartInfo(exe, "--hotkey-daemon") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) };
            Process.Start(psi);
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable) key.SetValue(RunValueName, "\"" + GetTargetExePath() + "\" --hotkey-daemon");
                    else if (key.GetValue(RunValueName) != null) key.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }

        private static IntPtr _hook = IntPtr.Zero;
        private static LowLevelKeyboardProc _procDelegate;
        private static HotkeyConfig _activeCfg;
        private static bool _appsDown, _appsUsedAsMod;
        private static uint _lastFireTick;

        public static int RunDaemon()
        {
            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created) return 0;
                _activeCfg = HotkeyConfig.Load();
                string reason;
                if (!_activeCfg.Enabled || !IsAllowedHotkey(_activeCfg.VkCode, _activeCfg.Modifiers, out reason)) return 0;
                bool stopCreated;
                using (var stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, StopEventName, out stopCreated))
                {
                    uint mainThreadId = GetCurrentThreadId();
                    var watcher = new Thread(delegate () { stopEvent.WaitOne(); PostThreadMessage(mainThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero); }) { IsBackground = true };
                    watcher.Start();
                    _procDelegate = HookCallback;
                    using (var curProc = Process.GetCurrentProcess())
                    using (var curMod = curProc.MainModule)
                        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _procDelegate, GetModuleHandle(curMod.ModuleName), 0);
                    if (_hook == IntPtr.Zero) return 1;
                    try { MSG msg; while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessage(ref msg); } }
                    finally { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
                }
            }
            return 0;
        }

        private static int CurrentSystemMods()
        {
            int m = 0;
            if ((GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0) m |= HotkeyConfig.ModCtrl;
            if ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0) m |= HotkeyConfig.ModAlt;
            if ((GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0) m |= HotkeyConfig.ModShift;
            if (((GetAsyncKeyState(VK_LWIN) & 0x8000) != 0) || ((GetAsyncKeyState(VK_RWIN) & 0x8000) != 0)) m |= HotkeyConfig.ModWin;
            if (_appsDown) m |= HotkeyConfig.ModApps;
            return m;
        }

        private static void FireActionAsync()
        {
            uint now = GetTickCount();
            if (unchecked(now - _lastFireTick) < 250u) return;
            _lastFireTick = now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string exe = GetTargetExePath();
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) });
                }
                catch { }
            });
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _activeCfg != null)
            {
                int msg = wParam.ToInt32();
                bool isDown = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                bool isUp = (msg == WM_KEYUP || msg == WM_SYSKEYUP);
                KBDLLHOOKSTRUCT kb = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                int vk = (int)kb.vkCode;
                if ((kb.flags & 0x10) == 0)
                {
                    if (vk == VK_APPS)
                    {
                        if (isDown)
                        {
                            if (!_appsDown) { _appsDown = true; _appsUsedAsMod = false; }
                            if ((_activeCfg.Modifiers == 0 && _activeCfg.VkCode == VK_APPS) || ((_activeCfg.Modifiers & HotkeyConfig.ModApps) != 0)) return new IntPtr(1);
                        }
                        else if (isUp)
                        {
                            bool wasUsed = _appsUsedAsMod; _appsDown = false; _appsUsedAsMod = false;
                            if (_activeCfg.Modifiers == 0 && _activeCfg.VkCode == VK_APPS) { if (!wasUsed) FireActionAsync(); return new IntPtr(1); }
                            if ((_activeCfg.Modifiers & HotkeyConfig.ModApps) != 0 && wasUsed) return new IntPtr(1);
                        }
                    }
                    else if (isDown)
                    {
                        if (_appsDown) _appsUsedAsMod = true;
                        if (vk == _activeCfg.VkCode && CurrentSystemMods() == _activeCfg.Modifiers) { FireActionAsync(); return new IntPtr(1); }
                    }
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }
    }

    internal sealed class HotkeySettingsForm : Form
    {
        private readonly HotkeyConfig _cfg;
        private int _pendingVk, _pendingMods;
        private bool _recording, _recAppsDown;

        private readonly CheckBox _chkEnabled, _chkAutoStart;
        private readonly TextBox _txtKey;
        private readonly Button _btnRecord, _btnClear;
        private readonly Label _lblHint, _lblStatus;
        private float _scale = 1f;

        private int S(int px) { return (int)Math.Round(px * _scale); }

        public HotkeySettingsForm()
        {
            _cfg = HotkeyConfig.Load();
            _pendingVk = _cfg.VkCode;
            _pendingMods = _cfg.Modifiers;

            using (var g = CreateGraphics()) _scale = Math.Max(1f, g.DpiX / 96f);

            Text = "ScreenLaunch 全局快捷键设置";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 10f);
            KeyPreview = true;
            BackColor = Color.FromArgb(248, 250, 252);
            MinimumSize = new Size(S(560), S(350));
            ClientSize = new Size(S(640), S(380));

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(S(24), S(20), S(24), S(18)),
                ColumnCount = 1,
                RowCount = 7,
                BackColor = Color.Transparent
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblTitle = new Label
            {
                Text = "全局快捷键绑定（可选 · 默认关闭）",
                Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, S(12))
            };

            _chkEnabled = new CheckBox
            {
                Text = "启用后台快捷键监听（关闭后零内存 / CPU 占用，宏调用不受影响）",
                Checked = _cfg.Enabled,
                AutoSize = true,
                ForeColor = Color.FromArgb(30, 41, 59),
                Margin = new Padding(0, 0, 0, S(14))
            };

            var keyRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, S(8))
            };
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var lblKey = new Label
            {
                Text = "触发按键：",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Color.FromArgb(51, 65, 85),
                Margin = new Padding(0, 0, S(8), 0)
            };

            _txtKey = new TextBox
            {
                ReadOnly = true,
                Dock = DockStyle.Fill,
                Text = HotkeyService.FormatHotkey(_pendingVk, _pendingMods),
                BackColor = Color.White,
                TextAlign = HorizontalAlignment.Center,
                Margin = new Padding(0, S(3), S(10), S(3))
            };

            _btnRecord = new Button
            {
                Text = "点击录制",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(14), S(5), S(14), S(5)),
                Margin = new Padding(0, 0, S(8), 0)
            };
            _btnRecord.Click += delegate { ToggleRecord(); };

            _btnClear = new Button
            {
                Text = "清除",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(14), S(5), S(14), S(5)),
                Margin = new Padding(0)
            };
            _btnClear.Click += delegate
            {
                _recording = false; _recAppsDown = false; _btnRecord.Text = "点击录制";
                _pendingVk = 0; _pendingMods = 0; _txtKey.Text = "未绑定";
                _lblHint.ForeColor = Color.FromArgb(100, 116, 139);
                _lblHint.Text = "单键允许除纯字母 / 数字外所有按键（如 Menu、F9、Pause）；组合键（含 Ctrl / Alt / Shift / Win / Menu）不限。";
            };

            keyRow.Controls.Add(lblKey, 0, 0);
            keyRow.Controls.Add(_txtKey, 1, 0);
            keyRow.Controls.Add(_btnRecord, 2, 0);
            keyRow.Controls.Add(_btnClear, 3, 0);

            _lblHint = new Label
            {
                Text = "单键允许除纯字母 / 数字外所有按键（如 Menu、F9、Pause）；组合键（含 Ctrl / Alt / Shift / Win / Menu）不限。",
                Dock = DockStyle.Fill,
                AutoSize = true,
                ForeColor = Color.FromArgb(100, 116, 139),
                Font = new Font("Microsoft YaHei UI", 9f),
                Margin = new Padding(0, S(4), 0, S(12))
            };

            _chkAutoStart = new CheckBox
            {
                Text = "开机自动启动快捷键监听（仅在启用快捷键时生效）",
                Checked = _cfg.AutoStart,
                AutoSize = true,
                ForeColor = Color.FromArgb(51, 65, 85),
                Margin = new Padding(0, 0, 0, S(10))
            };

            _lblStatus = new Label
            {
                Text = "",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.5f),
                Margin = new Padding(0, 0, 0, S(14))
            };

            var btnRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Margin = new Padding(0)
            };

            var btnClose = new Button
            {
                Text = "关闭",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(20), S(7), S(20), S(7)),
                Margin = new Padding(0)
            };
            btnClose.Click += delegate { Close(); };

            var btnSave = new Button
            {
                Text = "保存并应用",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(22), S(7), S(22), S(7)),
                Margin = new Padding(S(10), 0, 0, 0),
                BackColor = Color.FromArgb(0, 120, 212),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += delegate { SaveAndApply(); };

            btnRow.Controls.Add(btnClose);
            btnRow.Controls.Add(btnSave);

            root.Controls.Add(lblTitle, 0, 0);
            root.Controls.Add(_chkEnabled, 0, 1);
            root.Controls.Add(keyRow, 0, 2);
            root.Controls.Add(_lblHint, 0, 3);
            root.Controls.Add(_chkAutoStart, 0, 4);
            root.Controls.Add(_lblStatus, 0, 5);
            root.Controls.Add(btnRow, 0, 6);
            Controls.Add(root);

            RefreshStatus();
        }

        private void RefreshStatus()
        {
            bool running = HotkeyService.IsDaemonRunning();
            _lblStatus.ForeColor = running ? Color.FromArgb(22, 163, 74) : Color.FromArgb(100, 116, 139);
            _lblStatus.Text = running ? "当前状态：后台监听运行中（按 Esc 可取消录制）" : "当前状态：监听已关闭（0 内存 / 0 CPU 占用）";
        }

        private void ToggleRecord()
        {
            _recording = !_recording; _recAppsDown = false;
            _btnRecord.Text = _recording ? "按任意键..." : "点击录制";
            if (_recording)
            {
                _txtKey.Text = "等待按键 (Esc 取消)";
                _lblHint.ForeColor = Color.FromArgb(0, 120, 212);
                _lblHint.Text = "请按下要绑定的单键或组合键（例如 Menu、Menu+L、F10、Ctrl+Alt+L）...";
                Focus();
            }
            else _txtKey.Text = HotkeyService.FormatHotkey(_pendingVk, _pendingMods);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_recording) return base.ProcessCmdKey(ref msg, keyData);
            if (msg.Msg == 0x0100 || msg.Msg == 0x0104)
            {
                int vk = (int)(msg.WParam.ToInt64() & 0xFFFF);
                if (vk == 0x1B)
                {
                    _recording = false; _recAppsDown = false; _btnRecord.Text = "点击录制";
                    _txtKey.Text = HotkeyService.FormatHotkey(_pendingVk, _pendingMods);
                    _lblHint.ForeColor = Color.FromArgb(100, 116, 139);
                    _lblHint.Text = "已取消录制。";
                    return true;
                }
                if (vk == HotkeyService.VK_APPS)
                {
                    _recAppsDown = true; _pendingVk = vk; _pendingMods = 0;
                    _txtKey.Text = "Menu (菜单键) - 松开单绑或再按其他键组合";
                    return true;
                }
                if (HotkeyService.IsPureModifier(vk)) return true;
                int mods = 0;
                if ((Control.ModifierKeys & Keys.Control) != 0) mods |= HotkeyConfig.ModCtrl;
                if ((Control.ModifierKeys & Keys.Alt) != 0) mods |= HotkeyConfig.ModAlt;
                if ((Control.ModifierKeys & Keys.Shift) != 0) mods |= HotkeyConfig.ModShift;
                if (_recAppsDown) mods |= HotkeyConfig.ModApps;
                string reason;
                if (!HotkeyService.IsAllowedHotkey(vk, mods, out reason))
                {
                    _lblHint.ForeColor = Color.FromArgb(220, 38, 38); _lblHint.Text = reason; return true;
                }
                _pendingVk = vk; _pendingMods = mods; _recording = false; _recAppsDown = false;
                _btnRecord.Text = "点击录制";
                _txtKey.Text = HotkeyService.FormatHotkey(_pendingVk, _pendingMods);
                _lblHint.ForeColor = Color.FromArgb(22, 163, 74);
                _lblHint.Text = "按键有效！点击“保存并应用”即可生效。";
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (_recording && _recAppsDown && (int)e.KeyCode == HotkeyService.VK_APPS)
            {
                _pendingVk = HotkeyService.VK_APPS; _pendingMods = 0; _recording = false; _recAppsDown = false;
                _btnRecord.Text = "点击录制";
                _txtKey.Text = HotkeyService.FormatHotkey(_pendingVk, _pendingMods);
                _lblHint.ForeColor = Color.FromArgb(22, 163, 74);
                _lblHint.Text = "已录制 Menu (菜单键)！点击“保存并应用”即可生效。";
                e.Handled = true; return;
            }
            base.OnKeyUp(e);
        }

        private void SaveAndApply()
        {
            string reason;
            if (_chkEnabled.Checked && !HotkeyService.IsAllowedHotkey(_pendingVk, _pendingMods, out reason))
            { MessageBox.Show(reason, "按键无效", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            _cfg.Enabled = _chkEnabled.Checked; _cfg.VkCode = _pendingVk; _cfg.Modifiers = _pendingMods; _cfg.AutoStart = _chkAutoStart.Checked;
            _cfg.Save();
            HotkeyService.StartDaemonIfEnabled(_cfg);
            Thread.Sleep(150);
            RefreshStatus();
            MessageBox.Show(_cfg.Enabled ? ("已启用并启动后台监听：\n" + HotkeyService.FormatHotkey(_cfg.VkCode, _cfg.Modifiers)) : "已彻底关闭后台快捷键监听（零内存/CPU 占用）。", "已保存", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
