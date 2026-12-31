// ============================================================================
// QQ微信智能启动器 (QQWeixinSmartLauncher)
// 版本: v1.5.0
// 更新日期: 2026-12-20
// 说明:
//   - 零后台常驻（平时 0 内存 / 0 CPU），内置硬超时看门狗确保绝不残留僵尸进程。
//   - v1.5.0 架构重构（综合四家审查共识 + 实机 Weixin 4.x / NTQQ 窗口抓包）：
//     1. 彻底移除 ShowWindowAsync / SWP_ASYNCWINDOWPOS / AttachThreadInput / 固定 Sleep(60)
//        五连击竞态，改用 SetWindowPlacement 单次原子搬家 + WaitFor 状态校验 +
//        SendMessageTimeout(WM_NULL) 响应检测 + 持锁串行化退出。
//     2. 尺寸取自 WINDOWPLACEMENT.rcNormalPosition，移除 0.96 与 700 魔法数，
//        目标屏放得下时保持原宽高一像素不改，绝不污染窗口还原尺寸。
//     3. 严苛两段式选窗：屏蔽 Qt 托盘消息窗/阴影/辅助窗，优先匹配可见主窗；
//        主窗藏于托盘时优先走原生全局热键（QQ: Ctrl+Alt+Z / 微信: Ctrl+Alt+W），
//        绝不外部暴力 SW_SHOW 随机隐藏窗，也绝不重跑 exe 弹新登录框。
//     4. 支持 MoveMethod=Placement（默认原子放置）| Hotkey（系统原生 Win+Shift+方向键）| Off。
// 编译: 使用 Windows 自带 .NET Framework 4.x 编译器 csc.exe（C# 5 语法）编译为单文件 WinExe。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QQWeixinSmartLauncher
{
    internal enum LaunchMode
    {
        /// <summary>模式 A：完全跟手（双击时鼠标在哪个屏，窗口就唤醒/打开到哪个屏；已在目标屏则不动）</summary>
        CursorFollow = 0,
        /// <summary>模式 B：冷启动跟手，热唤醒不搬家（未启动时在哪点开在哪；已打开的窗口只在原地唤醒置顶）</summary>
        ColdCursorHotStay = 1,
        /// <summary>模式 C：固定竖屏（无论在哪点击，保守归位到竖屏；已在竖屏则不动）</summary>
        FixedPortrait = 2
    }

    internal enum MoveMethodType
    {
        /// <summary>默认：SetWindowPlacement 单次原子放置 + 完成校验</summary>
        Placement = 0,
        /// <summary>备用：Windows 系统原生跨屏快捷键 Win + Shift + ←/→</summary>
        Hotkey = 1,
        /// <summary>仅唤醒不移动（极端兼容兜底）</summary>
        Off = 2
    }

    internal class AppConfig
    {
        public LaunchMode Mode = LaunchMode.ColdCursorHotStay;
        public MoveMethodType MoveMethod = MoveMethodType.Placement;
        public bool GeneratePerScreen = false;
        public bool EnableTrayHotkeyWake = true;
        public bool EnableLog = false;
        public int TimeoutMs = 8000;

        public static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "配置.ini"); }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (!File.Exists(ConfigPath)) return cfg;
                string[] lines = File.ReadAllLines(ConfigPath, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();

                    if (string.Equals(k, "Mode", StringComparison.OrdinalIgnoreCase))
                        cfg.Mode = ParseMode(v, cfg.Mode);
                    else if (string.Equals(k, "MoveMethod", StringComparison.OrdinalIgnoreCase))
                        cfg.MoveMethod = ParseMoveMethod(v, cfg.MoveMethod);
                    else if (string.Equals(k, "GeneratePerScreen", StringComparison.OrdinalIgnoreCase))
                    {
                        bool gs;
                        if (bool.TryParse(v, out gs)) cfg.GeneratePerScreen = gs;
                    }
                    else if (string.Equals(k, "EnableTrayHotkeyWake", StringComparison.OrdinalIgnoreCase))
                    {
                        bool th;
                        if (bool.TryParse(v, out th)) cfg.EnableTrayHotkeyWake = th;
                    }
                    else if (string.Equals(k, "EnableLog", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(v, out b)) cfg.EnableLog = b;
                    }
                    else if (string.Equals(k, "TimeoutMs", StringComparison.OrdinalIgnoreCase))
                    {
                        int t;
                        if (int.TryParse(v, out t) && t >= 1000 && t <= 30000) cfg.TimeoutMs = t;
                    }
                }
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# QQ微信智能启动器配置文件（由图形界面自动维护）");
            sb.AppendLine("# Mode: CursorFollow（模式A-完全跟手） | ColdCursorHotStay（模式B-冷启动跟手/热唤醒不搬家） | FixedPortrait（模式C-固定竖屏）");
            sb.AppendLine("# MoveMethod: Placement（推荐-原子放置） | Hotkey（系统原生 Win+Shift+方向键） | Off（仅唤醒不移动）");
            sb.AppendLine("Mode=" + Mode.ToString());
            sb.AppendLine("MoveMethod=" + MoveMethod.ToString());
            sb.AppendLine("GeneratePerScreen=" + (GeneratePerScreen ? "true" : "false"));
            sb.AppendLine("EnableTrayHotkeyWake=" + (EnableTrayHotkeyWake ? "true" : "false"));
            sb.AppendLine("EnableLog=" + (EnableLog ? "true" : "false"));
            sb.AppendLine("TimeoutMs=" + TimeoutMs.ToString());

            string tempPath = ConfigPath + ".tmp";
            File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(ConfigPath))
            {
                try { File.Replace(tempPath, ConfigPath, null); }
                catch
                {
                    File.Copy(tempPath, ConfigPath, true);
                    File.Delete(tempPath);
                }
            }
            else
            {
                File.Move(tempPath, ConfigPath);
            }
        }

        public static LaunchMode ParseMode(string text, LaunchMode fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string s = text.Trim().ToLowerInvariant();
            if (s == "cursor" || s == "cursorfollow" || s == "a") return LaunchMode.CursorFollow;
            if (s == "stay" || s == "coldcursorhotstay" || s == "b") return LaunchMode.ColdCursorHotStay;
            if (s == "portrait" || s == "fixedportrait" || s == "c") return LaunchMode.FixedPortrait;
            return fallback;
        }

        public static MoveMethodType ParseMoveMethod(string text, MoveMethodType fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string s = text.Trim().ToLowerInvariant();
            if (s == "placement") return MoveMethodType.Placement;
            if (s == "hotkey") return MoveMethodType.Hotkey;
            if (s == "off") return MoveMethodType.Off;
            return fallback;
        }
    }

    internal class ShortcutConvertResult
    {
        public bool Success;
        public string SourceName;
        public string OutputShortcutPath;
        public string TargetExePath;
        public string Message;
    }

    internal static class Program
    {
        public const string AppName = "QQ微信智能启动器";
        public const string AppVersion = "1.5.1";

        private const int PollIntervalMs = 100;
        private const int MinWindowWidth = 260;
        private const int MinWindowHeight = 200;

        private static bool _enableLog = false;
        private static string _logFilePath = null;

        [STAThread]
        private static int Main(string[] args)
        {
            // 1. 启用 Per-Monitor V2 DPI 感知
            EnableDpiAwareness();

            // 2. 第一毫秒抓取点击瞬间鼠标所在屏幕
            IntPtr clickMonitorHandle = GetCursorMonitorHandle();

            // 3. 加载配置文件
            AppConfig config = AppConfig.Load();

            // 4. 解析参数
            List<string> positionalPaths = new List<string>();
            string explicitTarget = null;
            string passthroughArgs = null;
            string explicitScreen = null;
            bool forceSettingsUi = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "--ui", StringComparison.OrdinalIgnoreCase))
                {
                    forceSettingsUi = true;
                }
                else if (string.Equals(arg, "--hotkey-daemon", StringComparison.OrdinalIgnoreCase))
                {
                    return HotkeyService.RunDaemon();
                }
                else if (string.Equals(arg, "--hotkey-stop", StringComparison.OrdinalIgnoreCase))
                {
                    HotkeyService.StopDaemon();
                    HotkeyService.SetAutoStart(false);
                    return 0;
                }
                else if (string.Equals(arg, "--log", StringComparison.OrdinalIgnoreCase))
                {
                    config.EnableLog = true;
                }
                else if (string.Equals(arg, "--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    config.Mode = AppConfig.ParseMode(args[++i], config.Mode);
                }
                else if (string.Equals(arg, "--move", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    config.MoveMethod = AppConfig.ParseMoveMethod(args[++i], config.MoveMethod);
                }
                else if (string.Equals(arg, "--screen", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    explicitScreen = args[++i];
                }
                else if (string.Equals(arg, "--timeout", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int parsed;
                    if (int.TryParse(args[++i], out parsed) && parsed >= 1000 && parsed <= 30000)
                        config.TimeoutMs = parsed;
                }
                else if (string.Equals(arg, "--target", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    explicitTarget = args[++i];
                }
                else if (string.Equals(arg, "--args", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    passthroughArgs = args[++i];
                }
                else if (!arg.StartsWith("--"))
                {
                    positionalPaths.Add(arg.Trim().Trim('"'));
                }
            }

            // 5. 若直接把 .lnk 拖到本程序 .exe 图标上：批量自动转换
            if (!forceSettingsUi && string.IsNullOrEmpty(explicitTarget) && positionalPaths.Count > 0)
            {
                bool anyLnk = false;
                foreach (string p in positionalPaths)
                {
                    if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        anyLnk = true;
                        break;
                    }
                }

                if (anyLnk)
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    string summary = ConvertFilesBatch(positionalPaths.ToArray(), config.GeneratePerScreen);
                    MessageBox.Show(summary, AppName + " v" + AppVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
            }

            string targetPath = !string.IsNullOrEmpty(explicitTarget)
                ? explicitTarget.Trim().Trim('"')
                : (positionalPaths.Count > 0 ? positionalPaths[0] : null);

            // 6. 无目标路径时：打开设置界面（带单实例互斥防呆）
            if (forceSettingsUi || string.IsNullOrWhiteSpace(targetPath))
            {
                bool uiCreated;
                using (Mutex uiMutex = new Mutex(true, "Local\\QQWeixinSmartLauncher_SettingsUI", out uiCreated))
                {
                    if (!uiCreated)
                    {
                        WakeExistingSettingsWindow();
                        return 0;
                    }

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new SettingsForm(config));
                }
                return 0;
            }

            _enableLog = config.EnableLog;
            if (_enableLog)
            {
                _logFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "调试日志.txt");
            }

            // 7. 目标路径校验
            if (Directory.Exists(targetPath) || !File.Exists(targetPath))
            {
                Log("目标路径不存在或无效: " + targetPath);
                MessageBox.Show(
                    "找不到目标程序：\n" + targetPath + "\n\n" +
                    "请双击打开「QQ微信智能启动器.exe」，把最新的软件快捷方式拖进窗口重新生成即可。",
                    AppName + " - 路径失效",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                return 2;
            }

            // 8. 启动硬超时看门狗（死守零后台常驻底线，即使某次 Win32 调用异常阻塞也会强制退出）
            int watchdogMs = Math.Max(6000, config.TimeoutMs + 3000);
            StartWatchdog(watchdogMs);

            string processName = Path.GetFileNameWithoutExtension(targetPath);
            Log(string.Format("启动请求 v{0}: Target=[{1}] Process=[{2}] Mode={3} MoveMethod={4} Screen=[{5}] ClickMon=0x{6:X}",
                AppVersion, targetPath, processName, config.Mode, config.MoveMethod,
                explicitScreen ?? "", clickMonitorHandle.ToInt64()));

            // 9. 进程级互斥锁（覆盖完整搬移 + 响应校验周期，杜绝连续点击叠加轰炸）
            string mutexName = "Local\\QQWeixinSmartLauncher_" + processName.ToLowerInvariant();
            bool createdNew;
            using (Mutex mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    Log("上一轮启动/搬移任务尚未完成，本次重复点击安全忽略，避免叠加轰炸。");
                    return 0;
                }

                try
                {
                    RunSmartLaunch(targetPath, passthroughArgs, explicitScreen, processName, config, clickMonitorHandle);
                }
                catch (Exception ex)
                {
                    Log("运行异常: " + ex.ToString());
                }
            }

            return 0;
        }

        private static void StartWatchdog(int watchdogMs)
        {
            Thread wd = new Thread(delegate()
            {
                Thread.Sleep(watchdogMs);
                Log(string.Format("看门狗超时 ({0}ms)，强制退出以保证零后台常驻。", watchdogMs));
                Environment.Exit(0);
            });
            wd.IsBackground = true;
            wd.Start();
        }

        private static void WakeExistingSettingsWindow()
        {
            string expectedTitle = AppName + " v" + AppVersion;
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                if (string.Equals(GetWindowTitle(hWnd), expectedTitle, StringComparison.Ordinal))
                {
                    if (NativeMethods.IsIconic(hWnd)) NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(hWnd);
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        }

        // ====================================================================
        // 核心功能：拖拽/选择 .lnk 或 .exe 自动解析与防呆转换
        // ====================================================================
        public static string ConvertFilesBatch(string[] filePaths, bool perScreen)
        {
            List<string> okList = new List<string>();
            List<string> failList = new List<string>();

            foreach (string rawPath in filePaths)
            {
                List<ShortcutConvertResult> results = ConvertFileToSmartShortcuts(rawPath, perScreen);
                foreach (ShortcutConvertResult res in results)
                {
                    if (res.Success)
                    {
                        okList.Add(string.Format("• {0}  →  已生成桌面快捷方式「{1}」",
                            res.SourceName, Path.GetFileNameWithoutExtension(res.OutputShortcutPath)));
                    }
                    else
                    {
                        failList.Add(string.Format("• {0}：{1}", res.SourceName, res.Message));
                    }
                }
            }

            StringBuilder sb = new StringBuilder();
            if (okList.Count > 0)
            {
                sb.AppendLine("以下智能快捷方式已生成在桌面（保留原图标，不破坏原快捷方式）：");
                foreach (string s in okList) sb.AppendLine(s);
            }
            if (failList.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("以下项目已跳过：");
                foreach (string s in failList) sb.AppendLine(s);
            }
            if (sb.Length == 0)
            {
                sb.AppendLine("未检测到可转换的快捷方式或程序文件。");
            }
            return sb.ToString().Trim();
        }

        public static List<ShortcutConvertResult> ConvertFileToSmartShortcuts(string inputPath, bool perScreen)
        {
            List<ShortcutConvertResult> list = new List<ShortcutConvertResult>();
            if (!perScreen)
            {
                list.Add(ConvertSingleFileToSmartShortcut(inputPath, null, null));
                return list;
            }

            Screen[] screens = Screen.AllScreens;
            if (screens == null || screens.Length <= 1)
            {
                list.Add(ConvertSingleFileToSmartShortcut(inputPath, null, null));
                return list;
            }

            List<Screen> ordered = new List<Screen>();
            foreach (Screen s in screens) if (s.Primary) ordered.Add(s);
            foreach (Screen s in screens) if (!s.Primary) ordered.Add(s);

            int secondaryIndex = 0;
            foreach (Screen s in ordered)
            {
                string label;
                string screenArg;
                if (s.Primary)
                {
                    label = "主屏幕";
                    screenArg = "primary";
                }
                else
                {
                    secondaryIndex++;
                    label = ordered.Count == 2 ? "副屏幕" : ("副屏幕" + secondaryIndex);
                    screenArg = ordered.Count == 2 ? "secondary" : ("secondary" + secondaryIndex);
                }

                ShortcutConvertResult r = ConvertSingleFileToSmartShortcut(inputPath, label, screenArg);
                list.Add(r);
                if (!r.Success) break;
            }
            return list;
        }

        public static ShortcutConvertResult ConvertSingleFileToSmartShortcut(string inputPath)
        {
            return ConvertSingleFileToSmartShortcut(inputPath, null, null);
        }

        public static ShortcutConvertResult ConvertSingleFileToSmartShortcut(string inputPath, string screenSuffix, string screenArg)
        {
            ShortcutConvertResult result = new ShortcutConvertResult
            {
                Success = false,
                SourceName = Path.GetFileName((inputPath ?? "").TrimEnd('\\', '/'))
            };
            if (string.IsNullOrEmpty(result.SourceName)) result.SourceName = inputPath ?? "(空路径)";

            if (string.IsNullOrWhiteSpace(inputPath))
            {
                result.Message = "路径为空";
                return result;
            }

            if (Directory.Exists(inputPath))
            {
                result.Message = "不支持文件夹，请拖入软件的快捷方式 (.lnk) 或程序 (.exe)";
                return result;
            }

            if (!File.Exists(inputPath))
            {
                result.Message = "文件不存在或已被移动";
                return result;
            }

            string launcherExe = GetSelfExecutablePath();
            string ext = Path.GetExtension(inputPath).ToLowerInvariant();
            string resolvedExe = null;
            string originalArgs = null;
            string iconLocation = null;
            string displayName = Path.GetFileNameWithoutExtension(inputPath);

            try
            {
                if (ext == ".url")
                {
                    result.Message = "这是网页快捷方式 (.url)，仅支持本地软件快捷方式 (.lnk) 或程序 (.exe)";
                    return result;
                }

                if (ext == ".lnk")
                {
                    object shell = null;
                    object sc = null;
                    try
                    {
                        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                        shell = Activator.CreateInstance(shellType);
                        sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { inputPath });
                        Type scType = sc.GetType();

                        string scTarget = (scType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                        string scArgs = (scType.InvokeMember("Arguments", BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                        string scIcon = (scType.InvokeMember("IconLocation", BindingFlags.GetProperty, null, sc, null) as string) ?? "";

                        if (string.IsNullOrWhiteSpace(scTarget))
                        {
                            result.Message = "无法解析目标路径（可能是微软商店 UWP 应用或系统特殊快捷方式）";
                            return result;
                        }

                        if (string.Equals(Path.GetFullPath(scTarget), launcherExe, StringComparison.OrdinalIgnoreCase))
                        {
                            result.Message = "它已经是智能快捷方式了，无需重复转换";
                            return result;
                        }

                        if (!File.Exists(scTarget) || !scTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            result.Message = "快捷方式指向的目标不是有效的 .exe 程序：" + scTarget;
                            return result;
                        }

                        resolvedExe = scTarget;
                        originalArgs = string.IsNullOrWhiteSpace(scArgs) ? null : scArgs.Trim();
                        iconLocation = (!string.IsNullOrWhiteSpace(scIcon) && !scIcon.StartsWith(","))
                            ? scIcon
                            : (resolvedExe + ",0");
                    }
                    finally
                    {
                        ReleaseComQuietly(sc);
                        ReleaseComQuietly(shell);
                    }
                }
                else if (ext == ".exe")
                {
                    if (string.Equals(Path.GetFullPath(inputPath), launcherExe, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Message = "不能为启动器自身创建快捷方式";
                        return result;
                    }
                    resolvedExe = inputPath;
                    iconLocation = resolvedExe + ",0";
                }
                else
                {
                    result.Message = "仅支持快捷方式 (.lnk) 或可执行程序 (.exe)";
                    return result;
                }

                displayName = displayName
                    .Replace(" - 副本", "")
                    .Replace("（智能启动）", "")
                    .Replace("（竖屏智能启动）", "")
                    .Replace("（主屏幕）", "")
                    .Replace("（副屏幕）", "")
                    .Trim();

                foreach (char bad in Path.GetInvalidFileNameChars())
                    displayName = displayName.Replace(bad.ToString(), "");

                if (string.IsNullOrEmpty(displayName))
                    displayName = Path.GetFileNameWithoutExtension(resolvedExe);

                string newLnkName = string.IsNullOrEmpty(screenSuffix)
                    ? (displayName + "（智能启动）")
                    : (displayName + "（" + screenSuffix + "）");
                string outPath = CreateDesktopShortcut(resolvedExe, originalArgs, screenArg, newLnkName, iconLocation);

                result.Success = true;
                result.TargetExePath = resolvedExe;
                result.OutputShortcutPath = outPath;
                result.Message = "转换成功";
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "解析失败：" + ex.Message;
                return result;
            }
        }

        public static string CreateDesktopShortcut(string targetExePath, string originalArgs, string screenArg, string shortcutDisplayName, string iconLocation)
        {
            string launcherExe = GetSelfExecutablePath();
            string launcherDir = Path.GetDirectoryName(launcherExe) ?? "";
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkName = shortcutDisplayName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                ? shortcutDisplayName
                : shortcutDisplayName + ".lnk";
            string lnkPath = Path.Combine(desktopDir, lnkName);

            string launchArgs = "\"" + targetExePath + "\"";
            if (!string.IsNullOrWhiteSpace(screenArg))
                launchArgs += " --screen " + screenArg;
            if (!string.IsNullOrWhiteSpace(originalArgs))
            {
                string escaped = originalArgs.Replace("\"", "\\\"");
                launchArgs += " --args \"" + escaped + "\"";
            }

            object shell = null;
            object sc = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(shellType);
                sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = sc.GetType();

                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { launcherExe });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { launchArgs });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { launcherDir });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { string.IsNullOrWhiteSpace(iconLocation) ? (targetExePath + ",0") : iconLocation });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "零常驻智能唤醒与屏幕定位 - " + Path.GetFileName(targetExePath) });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            finally
            {
                ReleaseComQuietly(sc);
                ReleaseComQuietly(shell);
            }

            return lnkPath;
        }

        private static string GetSelfExecutablePath()
        {
            string loc = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrWhiteSpace(loc) && File.Exists(loc)) return Path.GetFullPath(loc);
            return Path.GetFullPath(Application.ExecutablePath);
        }

        private static void ReleaseComQuietly(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj))
            {
                try { Marshal.FinalReleaseComObject(comObj); } catch { }
            }
        }

        // ====================================================================
        // 核心调度：严苛两段式选窗 + 串行原子搬家状态机
        // ====================================================================
        private static void RunSmartLaunch(string targetPath, string passthroughArgs, string explicitScreen, string processName, AppConfig config, IntPtr clickMonitorHandle)
        {
            IntPtr preferredMonHandle = clickMonitorHandle;
            string preferredLabel = "点击所在屏幕";
            if (!string.IsNullOrWhiteSpace(explicitScreen))
            {
                IntPtr resolvedMon = ResolveExplicitScreenHandle(explicitScreen, out preferredLabel);
                if (resolvedMon != IntPtr.Zero) preferredMonHandle = resolvedMon;
            }

            Process[] existingProcs = Process.GetProcessesByName(processName);
            try
            {
                if (existingProcs != null && existingProcs.Length > 0)
                {
                    Log(string.Format("检测到已有 {0} 个 {1} 进程，进入热唤醒两段式选窗。", existingProcs.Length, processName));

                    // 第一段：严格只找可见窗口（含最小化到任务栏），彻底杜绝选中 QQ/微信的隐藏辅助窗
                    WindowCandidate best = FindBestWindowForProcess(existingProcs, processName, requireVisible: true, strictHiddenOnly: false);

                    // 第二段：找不到可见主窗（主窗已收进系统托盘）
                    if (best == null || best.Hwnd == IntPtr.Zero)
                    {
                        Log("未找到可见主窗（可能已收进系统托盘）。");

                        // 优先通过软件自带原生全局快捷键唤出（走官方恢复流程，不白屏、不弹新登录框）
                        if (config.EnableTrayHotkeyWake && TrySendNativeTrayWakeHotkey(processName))
                        {
                            Stopwatch wakeSw = Stopwatch.StartNew();
                            while (wakeSw.ElapsedMilliseconds < 2000)
                            {
                                Thread.Sleep(100);
                                DisposeProcesses(existingProcs);
                                existingProcs = Process.GetProcessesByName(processName);
                                best = FindBestWindowForProcess(existingProcs, processName, requireVisible: true, strictHiddenOnly: false);
                                if (best != null && best.Hwnd != IntPtr.Zero)
                                {
                                    Log(string.Format("原生托盘热键唤出成功（耗时 {0}ms）: HWND=0x{1:X}", wakeSw.ElapsedMilliseconds, best.Hwnd.ToInt64()));
                                    break;
                                }
                            }
                        }

                        // 对非 QQ/微信 的普通单实例软件（如网易云音乐）：藏进托盘时再次拉起 exe 会走官方单实例 IPC 安全唤出，不弹多开登录框
                        if ((best == null || best.Hwnd == IntPtr.Zero) && !IsMultiLoginApp(processName))
                        {
                            Log("非多开登录类软件藏于托盘，尝试通过原生单实例启动安全唤出: " + targetPath);
                            ProcessStartInfo wakePsi = new ProcessStartInfo
                            {
                                FileName = targetPath,
                                Arguments = passthroughArgs ?? "",
                                WorkingDirectory = Path.GetDirectoryName(targetPath) ?? "",
                                UseShellExecute = true
                            };
                            using (Process wpWake = Process.Start(wakePsi)) { }

                            Stopwatch wakeSw2 = Stopwatch.StartNew();
                            while (wakeSw2.ElapsedMilliseconds < 2500)
                            {
                                Thread.Sleep(100);
                                DisposeProcesses(existingProcs);
                                existingProcs = Process.GetProcessesByName(processName);
                                best = FindBestWindowForProcess(existingProcs, processName, requireVisible: true, strictHiddenOnly: false);
                                if (best != null && best.Hwnd != IntPtr.Zero)
                                {
                                    Log(string.Format("原生单实例唤出成功（耗时 {0}ms）: HWND=0x{1:X}", wakeSw2.ElapsedMilliseconds, best.Hwnd.ToInt64()));
                                    break;
                                }
                            }
                        }

                        // 若热键/单实例未唤出，仅允许高置信强白名单大尺寸主窗兜底，绝不乱显小窗/消息窗
                        if (best == null || best.Hwnd == IntPtr.Zero)
                        {
                            best = FindBestWindowForProcess(existingProcs, processName, requireVisible: false, strictHiddenOnly: true);
                        }
                    }

                    if (best != null && best.Hwnd != IntPtr.Zero)
                    {
                        Log(string.Format("最终命中窗口: HWND=0x{0:X} Score={1} Vis={2} Min={3} Cls=[{4}] Title=[{5}] Norm={6}x{7}",
                            best.Hwnd.ToInt64(), best.Score, best.IsVisible, best.IsIconic,
                            best.ClassName, best.Title, best.NormalWidth, best.NormalHeight));

                        if (!EnsureWindowReady(best.Hwnd))
                        {
                            Log("窗口未能进入就绪/响应状态，本次安全放弃操作，避免卡死。");
                            return;
                        }

                        ExecuteMovePolicy(best.Hwnd, config, preferredMonHandle, preferredLabel, isColdStart: false);

                        // 最终单次置顶（仅一次，不叠加 BringWindowToTop / AllowSetForegroundWindow）
                        if (IsResponsive(best.Hwnd, 400))
                        {
                            NativeMethods.SetForegroundWindow(best.Hwnd);
                        }
                        return;
                    }
                }
            }
            finally
            {
                DisposeProcesses(existingProcs);
            }

            // 冷启动
            Log("后台无可用实例，执行冷启动: " + targetPath);
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = targetPath,
                Arguments = passthroughArgs ?? "",
                WorkingDirectory = Path.GetDirectoryName(targetPath) ?? "",
                UseShellExecute = true
            };
            using (Process started = Process.Start(psi)) { }

            Stopwatch sw = Stopwatch.StartNew();
            IntPtr foundHwnd = IntPtr.Zero;

            while (sw.ElapsedMilliseconds < config.TimeoutMs)
            {
                Thread.Sleep(PollIntervalMs);
                Process[] procs = Process.GetProcessesByName(processName);
                try
                {
                    if (procs == null || procs.Length == 0) continue;
                    WindowCandidate candidate = FindBestWindowForProcess(procs, processName, requireVisible: true, strictHiddenOnly: false);
                    if (candidate != null && candidate.Hwnd != IntPtr.Zero)
                    {
                        foundHwnd = candidate.Hwnd;
                        Log(string.Format("冷启动捕获到主窗口（耗时 {0}ms）: HWND=0x{1:X} Cls=[{2}] Title=[{3}]",
                            sw.ElapsedMilliseconds, foundHwnd.ToInt64(), candidate.ClassName, candidate.Title));
                        break;
                    }
                }
                finally
                {
                    DisposeProcesses(procs);
                }
            }

            if (foundHwnd != IntPtr.Zero)
            {
                // 等待首帧响应就绪，而不是盲目 Sleep
                WaitFor(delegate() { return IsResponsive(foundHwnd, 300); }, 1000, 80);
                ExecuteMovePolicy(foundHwnd, config, preferredMonHandle, preferredLabel, isColdStart: true);
                if (IsResponsive(foundHwnd, 400))
                {
                    NativeMethods.SetForegroundWindow(foundHwnd);
                }
            }
            else
            {
                Log("冷启动在超时时间内未捕获到可见主窗口，安全退出。");
            }
        }

        private static void ExecuteMovePolicy(IntPtr hWnd, AppConfig config, IntPtr preferredMonHandle, string preferredLabel, bool isColdStart)
        {
            if (config.MoveMethod == MoveMethodType.Off)
            {
                Log("MoveMethod=Off：仅唤醒置顶，不执行任何移动。");
                return;
            }

            if (config.Mode == LaunchMode.FixedPortrait)
            {
                IntPtr portraitMon = FindPortraitMonitorHandle();
                if (portraitMon != IntPtr.Zero)
                    MoveToTargetMonitorSafe(hWnd, portraitMon, "竖屏", forceMove: false, method: config.MoveMethod);
                else
                    Log("未检测到竖屏显示器，跳过移动。");
                return;
            }

            if (config.Mode == LaunchMode.ColdCursorHotStay && !isColdStart)
            {
                if (!IsWindowIntersectingAnyWorkArea(hWnd))
                {
                    Log("检测到窗口飘离所有可见屏幕（离屏自救），将其拉回" + preferredLabel + "。");
                    MoveToTargetMonitorSafe(hWnd, preferredMonHandle, preferredLabel, forceMove: true, method: config.MoveMethod);
                }
                else
                {
                    Log("模式 B（冷启动跟手/热唤醒不搬家）：窗口原地唤醒置顶，不移动位置。");
                }
                return;
            }

            // 模式 A（全跟手）或模式 B（冷启动）
            MoveToTargetMonitorSafe(hWnd, preferredMonHandle, preferredLabel, forceMove: false, method: config.MoveMethod);
        }

        // ====================================================================
        // 状态就绪校验 & 响应检测（SendMessageTimeout WM_NULL）
        // ====================================================================
        private static bool EnsureWindowReady(IntPtr hWnd)
        {
            if (!NativeMethods.IsWindow(hWnd)) return false;

            if (!NativeMethods.IsWindowVisible(hWnd))
            {
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);
                if (!WaitFor(delegate() { return NativeMethods.IsWindowVisible(hWnd); }, 800, 60))
                {
                    Log("等待窗口变为可见超时。");
                    return false;
                }
            }

            if (NativeMethods.IsIconic(hWnd))
            {
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                if (!WaitFor(delegate() { return !NativeMethods.IsIconic(hWnd); }, 800, 60))
                {
                    Log("等待窗口从最小化还原超时。");
                    return false;
                }
            }

            bool resp = IsResponsive(hWnd, 500);
            if (!resp) Log("窗口在 500ms 内未响应 WM_NULL。");
            return resp;
        }

        private static bool IsResponsive(IntPtr hWnd, uint timeoutMs)
        {
            if (!NativeMethods.IsWindow(hWnd)) return false;
            IntPtr result;
            IntPtr ok = NativeMethods.SendMessageTimeout(
                hWnd,
                NativeMethods.WM_NULL,
                IntPtr.Zero,
                IntPtr.Zero,
                NativeMethods.SMTO_ABORTIFHUNG,
                timeoutMs,
                out result
            );
            return ok != IntPtr.Zero;
        }

        private static bool WaitFor(Func<bool> cond, int timeoutMs, int intervalMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (cond()) return true;
                Thread.Sleep(intervalMs);
            }
            return cond();
        }

        private static bool OnMonitor(IntPtr hWnd, IntPtr mon)
        {
            return NativeMethods.MonitorFromWindow(hWnd, NativeMethods.MONITOR_DEFAULTTONEAREST) == mon;
        }

        // ====================================================================
        // 单次原子搬家（SetWindowPlacement） + 原生跨屏热键（Hotkey）备用引擎
        // ====================================================================
        private static void MoveToTargetMonitorSafe(IntPtr hWnd, IntPtr targetMon, string label, bool forceMove, MoveMethodType method)
        {
            if (!NativeMethods.IsWindow(hWnd) || targetMon == IntPtr.Zero) return;

            if (!IsResponsive(hWnd, 400))
            {
                Log("搬家前检测窗口无响应，跳过本次搬移。");
                return;
            }

            IntPtr curMon = NativeMethods.MonitorFromWindow(hWnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (!forceMove && curMon == targetMon && IsWindowIntersectingAnyWorkArea(hWnd))
            {
                Log("保守模式：窗口已在" + label + "上，完全保持其原有大小和位置。");
                return;
            }

            if (method == MoveMethodType.Hotkey)
            {
                MoveViaNativeHotkey(hWnd, curMon, targetMon, label);
                return;
            }

            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!NativeMethods.GetMonitorInfo(targetMon, ref mi)) return;
            RECT work = mi.rcWork;

            WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
            wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
            if (!NativeMethods.GetWindowPlacement(hWnd, ref wp))
            {
                Log("GetWindowPlacement 失败 err=" + Marshal.GetLastWin32Error());
                return;
            }

            bool wasMax = (wp.showCmd == NativeMethods.SW_SHOWMAXIMIZED) || NativeMethods.IsZoomed(hWnd);

            // 尺寸严格取自 rcNormalPosition，目标屏放得下则一像素不改，绝不使用 0.96 / 700 魔法数
            int w = wp.rcNormalPosition.Width;
            int h = wp.rcNormalPosition.Height;
            if (w <= 0 || h <= 0)
            {
                RECT curRect;
                if (NativeMethods.GetWindowRect(hWnd, out curRect))
                {
                    w = curRect.Width;
                    h = curRect.Height;
                }
            }
            if (w < MinWindowWidth) w = Math.Min(MinWindowWidth, work.Width);
            if (h < MinWindowHeight) h = Math.Min(MinWindowHeight, work.Height);
            if (w > work.Width) w = work.Width;
            if (h > work.Height) h = work.Height;

            int x = work.Left + (work.Width - w) / 2;
            int y = work.Top + (work.Height - h) / 2;

            WINDOWPLACEMENT np = wp;
            np.flags = 0;
            np.rcNormalPosition = new RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
            np.ptMaxPosition = new POINT { X = work.Left, Y = work.Top };
            np.showCmd = wasMax ? NativeMethods.SW_SHOWMAXIMIZED : NativeMethods.SW_SHOWNORMAL;

            Log(string.Format("原子搬家前: curMon=0x{0:X} -> targetMon=0x{1:X} ({2}) max={3} origNorm={4}x{5} newNorm=({6},{7}) {8}x{9}",
                curMon.ToInt64(), targetMon.ToInt64(), label, wasMax,
                wp.rcNormalPosition.Width, wp.rcNormalPosition.Height, x, y, w, h));

            if (!NativeMethods.SetWindowPlacement(hWnd, ref np))
            {
                int err = Marshal.GetLastWin32Error();
                Log("SetWindowPlacement 失败 err=" + err + (err == 5 ? "（UIPI：目标可能以管理员权限运行）" : ""));
                return;
            }

            bool reached = WaitFor(delegate() { return OnMonitor(hWnd, targetMon); }, 1200, 60);

            // 兜底：若最大化窗口在当前 Windows 版本下单次 Placement 未跨屏，走严格带校验的三步同步兜底
            if (!reached && wasMax)
            {
                Log("最大化窗口单次放置未跨屏，执行带状态校验的同步三步兜底。");
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                if (WaitFor(delegate() { return !NativeMethods.IsZoomed(hWnd); }, 600, 60))
                {
                    np.showCmd = NativeMethods.SW_SHOWNORMAL;
                    NativeMethods.SetWindowPlacement(hWnd, ref np);
                    WaitFor(delegate() { return OnMonitor(hWnd, targetMon); }, 600, 60);
                    NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOWMAXIMIZED);
                    reached = WaitFor(delegate() { return OnMonitor(hWnd, targetMon); }, 600, 60);
                }
            }

            // 关键：等待目标窗口消化完跨屏重绘并恢复响应后，才返回释放互斥锁
            bool stillResp = WaitFor(delegate() { return IsResponsive(hWnd, 300); }, 800, 80);

            Log(string.Format("搬家完成: 到达={0} 目标={1} 实际Mon=0x{2:X} 响应={3}",
                reached, label,
                NativeMethods.MonitorFromWindow(hWnd, NativeMethods.MONITOR_DEFAULTTONEAREST).ToInt64(),
                stillResp));
        }

        private static void MoveViaNativeHotkey(IntPtr hWnd, IntPtr curMon, IntPtr targetMon, string label)
        {
            MONITORINFO miCur = new MONITORINFO(); miCur.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            MONITORINFO miTgt = new MONITORINFO(); miTgt.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!NativeMethods.GetMonitorInfo(curMon, ref miCur) || !NativeMethods.GetMonitorInfo(targetMon, ref miTgt))
                return;

            // 先确保目标是前台窗口，绝不盲发快捷键
            NativeMethods.SetForegroundWindow(hWnd);
            if (!WaitFor(delegate() { return NativeMethods.GetForegroundWindow() == hWnd; }, 500, 50))
            {
                Log("Hotkey 模式：目标窗口未能成为前台窗口，为防止误移其他窗口已安全放弃。");
                return;
            }

            ushort primaryArrow = (miTgt.rcMonitor.Left >= miCur.rcMonitor.Left) ? NativeMethods.VK_RIGHT : NativeMethods.VK_LEFT;
            ushort fallbackArrow = (primaryArrow == NativeMethods.VK_RIGHT) ? NativeMethods.VK_LEFT : NativeMethods.VK_RIGHT;
            int maxSteps = Math.Max(1, Screen.AllScreens.Length - 1);

            bool reached = false;
            for (int step = 0; step < maxSteps && !reached; step++)
            {
                SendKeyCombo(new ushort[] { NativeMethods.VK_LWIN, NativeMethods.VK_LSHIFT, primaryArrow });
                reached = WaitFor(delegate() { return OnMonitor(hWnd, targetMon); }, 700, 60);
            }
            for (int step = 0; step < maxSteps && !reached; step++)
            {
                SendKeyCombo(new ushort[] { NativeMethods.VK_LWIN, NativeMethods.VK_LSHIFT, fallbackArrow });
                reached = WaitFor(delegate() { return OnMonitor(hWnd, targetMon); }, 700, 60);
            }

            bool stillResp = WaitFor(delegate() { return IsResponsive(hWnd, 300); }, 800, 80);
            Log(string.Format("原生热键跨屏完成: 到达={0} 目标={1} 响应={2}", reached, label, stillResp));
        }

        private static bool TrySendNativeTrayWakeHotkey(string processName)
        {
            string p = (processName ?? "").Trim().ToLowerInvariant();
            if (p == "qq")
            {
                Log("尝试发送 QQ 默认托盘唤出热键 Ctrl+Alt+Z...");
                SendKeyCombo(new ushort[] { NativeMethods.VK_CONTROL, NativeMethods.VK_MENU, (ushort)'Z' });
                return true;
            }
            if (p == "weixin" || p == "wechat")
            {
                Log("尝试发送 微信 默认托盘唤出热键 Ctrl+Alt+W...");
                SendKeyCombo(new ushort[] { NativeMethods.VK_CONTROL, NativeMethods.VK_MENU, (ushort)'W' });
                return true;
            }
            return false;
        }

        private static void SendKeyCombo(ushort[] keys)
        {
            if (keys == null || keys.Length == 0) return;
            INPUT[] inputs = new INPUT[keys.Length * 2];
            int idx = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                inputs[idx++] = MakeKeyInput(keys[i], keyUp: false);
            }
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                inputs[idx++] = MakeKeyInput(keys[i], keyUp: true);
            }
            NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT MakeKeyInput(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = NativeMethods.INPUT_KEYBOARD;
            inp.u.ki.wVk = vk;
            inp.u.ki.dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0u;
            if (vk == NativeMethods.VK_LEFT || vk == NativeMethods.VK_RIGHT || vk == NativeMethods.VK_LWIN)
            {
                inp.u.ki.dwFlags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
            }
            return inp;
        }

        private static void DisposeProcesses(Process[] procs)
        {
            if (procs == null) return;
            foreach (Process p in procs)
            {
                try { if (p != null) p.Dispose(); } catch { }
            }
        }

        // ====================================================================
        // 窗口查找、严格过滤与打分（结合 Weixin 4.x 与 NTQQ 实机窗口结构）
        // ====================================================================
        private class WindowCandidate
        {
            public IntPtr Hwnd;
            public uint Pid;
            public string ClassName;
            public string Title;
            public bool IsVisible;
            public bool IsIconic;
            public int NormalWidth;
            public int NormalHeight;
            public int ZOrder;
            public int Score;
        }

        private static WindowCandidate FindBestWindowForProcess(Process[] procs, string processName, bool requireVisible, bool strictHiddenOnly)
        {
            HashSet<uint> pidSet = new HashSet<uint>();
            HashSet<IntPtr> mainHandles = new HashSet<IntPtr>();

            foreach (Process p in procs)
            {
                try
                {
                    pidSet.Add((uint)p.Id);
                    if (p.MainWindowHandle != IntPtr.Zero) mainHandles.Add(p.MainWindowHandle);
                }
                catch { }
            }

            List<WindowCandidate> candidates = new List<WindowCandidate>();
            int zIndex = 0;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                zIndex++;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (!pidSet.Contains(pid)) return true;

                if (NativeMethods.GetWindow(hWnd, NativeMethods.GW_OWNER) != IntPtr.Zero) return true;

                long exStyle = NativeMethods.GetWindowLongPtrSafe(hWnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

                bool isVis = NativeMethods.IsWindowVisible(hWnd);
                if (requireVisible && !isVis) return true;

                string cls = GetWindowClassName(hWnd);
                if (IsIgnoredClass(cls)) return true;

                string title = GetWindowTitle(hWnd);
                bool isIconic = NativeMethods.IsIconic(hWnd);

                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                int normW = 0, normH = 0;
                if (NativeMethods.GetWindowPlacement(hWnd, ref wp))
                {
                    normW = wp.rcNormalPosition.Width;
                    normH = wp.rcNormalPosition.Height;
                }
                if (normW <= 0 || normH <= 0)
                {
                    RECT rect;
                    if (NativeMethods.GetWindowRect(hWnd, out rect))
                    {
                        normW = rect.Width;
                        normH = rect.Height;
                    }
                }

                if (normW < MinWindowWidth || normH < MinWindowHeight) return true;

                // 严格隐藏兜底模式：必须是大尺寸主窗 + 强白名单类名/主窗标题，绝不选中 304x344 等隐藏小窗
                if (strictHiddenOnly)
                {
                    if (normW < 500 || normH < 400) return true;
                    if (!IsStrongMainWindow(cls, title, mainHandles.Contains(hWnd))) return true;
                }

                int score = ScoreWindow(cls, title, isVis, mainHandles.Contains(hWnd), normW, normH, zIndex, processName);

                candidates.Add(new WindowCandidate
                {
                    Hwnd = hWnd,
                    Pid = pid,
                    ClassName = cls,
                    Title = title,
                    IsVisible = isVis,
                    IsIconic = isIconic,
                    NormalWidth = normW,
                    NormalHeight = normH,
                    ZOrder = zIndex,
                    Score = score
                });

                return true;
            }, IntPtr.Zero);

            if (candidates.Count == 0) return null;

            candidates.Sort(delegate(WindowCandidate a, WindowCandidate b) { return b.Score.CompareTo(a.Score); });

            if (_enableLog)
            {
                foreach (WindowCandidate c in candidates)
                {
                    Log(string.Format("  候选 HWND=0x{0:X} Pid={1} Vis={2} Min={3} Cls=[{4}] Title=[{5}] Norm={6}x{7} Z={8} Score={9}",
                        c.Hwnd.ToInt64(), c.Pid, c.IsVisible, c.IsIconic, c.ClassName, c.Title,
                        c.NormalWidth, c.NormalHeight, c.ZOrder, c.Score));
                }
            }

            return candidates[0];
        }

        private static bool IsIgnoredClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return true;
            if (cls == "IME"
                || cls == "MSCTFIME UI"
                || cls == "Chrome_WidgetWin_0"
                || cls == "Chrome_SystemMessageWindow"
                || cls == "OleMainThreadWndClass"
                || cls == "Ghost"
                || cls.StartsWith("Tooltips_class")
                || cls.Contains("MessageWindow")
                || cls.Contains("TrayIcon")
                || cls.StartsWith("DisplayICC"))
            {
                return true;
            }

            // 屏蔽 Qt 辅助弹窗/阴影/位图/提示/菜单
            if (cls.StartsWith("Qt", StringComparison.Ordinal) &&
                (cls.Contains("Popup") || cls.Contains("DropShadow") || cls.Contains("ToolTip")
                 || cls.Contains("Tooltip") || cls.Contains("SaveBits") || cls.Contains("Tool")
                 || cls.Contains("Menu") || cls.Contains("IME")))
            {
                return true;
            }

            return false;
        }

        private static bool IsMultiLoginApp(string processName)
        {
            string p = (processName ?? "").Trim().ToLowerInvariant();
            return p == "qq" || p == "weixin" || p == "wechat";
        }

        private static bool IsStrongMainWindow(string cls, string title, bool isMainHandle)
        {
            if (isMainHandle) return true;
            if (cls == "Chrome_WidgetWin_1" && string.Equals(title, "QQ", StringComparison.OrdinalIgnoreCase)) return true;
            if (cls == "WeChatMainWndForPC" || cls == "mmui::MainWindow" || cls == "OrpheusBrowserHost") return true;
            if (cls.StartsWith("Qt", StringComparison.Ordinal) && cls.Contains("QWindow")
                && (string.Equals(title, "微信", StringComparison.Ordinal) || string.Equals(title, "WeChat", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        private static int ScoreWindow(
            string cls, string title, bool isVisible,
            bool isMainHandle, int width, int height, int zOrder, string processName)
        {
            int score = 0;
            if (isVisible) score += 2000;
            if (isMainHandle) score += 800;

            if (!string.IsNullOrEmpty(title))
            {
                score += 80;
                if (string.Equals(title, "QQ", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(title, "微信", StringComparison.Ordinal)
                    || string.Equals(title, "WeChat", StringComparison.OrdinalIgnoreCase))
                {
                    score += 350;
                }
                else if (string.Equals(title, processName, StringComparison.OrdinalIgnoreCase))
                {
                    // 例如 Weixin 4.x 隐藏小窗标题为 "Weixin"，分数明显低于真正主窗 "微信"
                    score += 100;
                }
            }

            if (cls == "Chrome_WidgetWin_1" || cls == "WeChatMainWndForPC" || cls == "mmui::MainWindow" || cls == "OrpheusBrowserHost")
                score += 300;
            else if (cls.StartsWith("Qt", StringComparison.Ordinal) && cls.Contains("QWindow"))
                score += 40;

            score += Math.Max(0, 150 - zOrder);

            // 去掉原先 120 的低封顶，让大尺寸主窗能清晰压过中小辅助窗
            long area = (long)width * height;
            score += (int)Math.Min(600, area / 4000);
            return score;
        }

        private static bool IsWindowIntersectingAnyWorkArea(IntPtr hWnd)
        {
            RECT wr;
            if (!NativeMethods.GetWindowRect(hWnd, out wr)) return true;

            bool visibleOnSomeMonitor = false;
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr hMon, IntPtr hdc, ref RECT lprc, IntPtr data)
                {
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (NativeMethods.GetMonitorInfo(hMon, ref mi))
                    {
                        int ix1 = Math.Max(wr.Left, mi.rcWork.Left);
                        int iy1 = Math.Max(wr.Top, mi.rcWork.Top);
                        int ix2 = Math.Min(wr.Right, mi.rcWork.Right);
                        int iy2 = Math.Min(wr.Bottom, mi.rcWork.Bottom);
                        if ((ix2 - ix1) >= 80 && (iy2 - iy1) >= 60)
                        {
                            visibleOnSomeMonitor = true;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);

            return visibleOnSomeMonitor;
        }

        private static IntPtr ResolveExplicitScreenHandle(string explicitScreen, out string label)
        {
            label = "目标屏幕";
            if (string.IsNullOrWhiteSpace(explicitScreen)) return IntPtr.Zero;
            string key = explicitScreen.Trim().ToLowerInvariant();

            Screen[] screens = Screen.AllScreens;
            if (screens == null || screens.Length == 0) return IntPtr.Zero;

            Screen chosen = null;
            if (key == "primary")
            {
                foreach (Screen s in screens) { if (s.Primary) { chosen = s; break; } }
                label = "主屏幕";
            }
            else if (key.StartsWith("secondary"))
            {
                int targetIndex = 1;
                string numPart = key.Substring("secondary".Length);
                int parsed;
                if (!string.IsNullOrEmpty(numPart) && int.TryParse(numPart, out parsed) && parsed >= 1)
                    targetIndex = parsed;

                int idx = 0;
                foreach (Screen s in screens)
                {
                    if (!s.Primary)
                    {
                        idx++;
                        if (idx == targetIndex) { chosen = s; break; }
                    }
                }
                label = targetIndex == 1 ? "副屏幕" : ("副屏幕" + targetIndex);
            }

            if (chosen == null) return IntPtr.Zero;
            POINT center = new POINT
            {
                X = chosen.Bounds.Left + chosen.Bounds.Width / 2,
                Y = chosen.Bounds.Top + chosen.Bounds.Height / 2
            };
            return NativeMethods.MonitorFromPoint(center, NativeMethods.MONITOR_DEFAULTTONEAREST);
        }

        private static IntPtr GetCursorMonitorHandle()
        {
            POINT pt;
            if (NativeMethods.GetCursorPos(out pt))
                return NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
            return IntPtr.Zero;
        }

        private static IntPtr FindPortraitMonitorHandle()
        {
            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr hMon, IntPtr hdc, ref RECT lprc, IntPtr data)
                {
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (NativeMethods.GetMonitorInfo(hMon, ref mi) && mi.rcMonitor.Height > mi.rcMonitor.Width)
                    {
                        found = hMon;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            return found;
        }

        private static void EnableDpiAwareness()
        {
            try { NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }
        }

        private static string GetWindowClassName(IntPtr hWnd)
        {
            StringBuilder sb = new StringBuilder(256);
            NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetWindowTitle(IntPtr hWnd)
        {
            StringBuilder sb = new StringBuilder(256);
            NativeMethods.GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static void Log(string msg)
        {
            if (!_enableLog || string.IsNullOrEmpty(_logFilePath)) return;
            try
            {
                File.AppendAllText(
                    _logFilePath,
                    string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] {1}{2}", DateTime.Now, msg, Environment.NewLine),
                    Encoding.UTF8
                );
            }
            catch { }
        }
    }

    // ========================================================================
    // 纯鼠标中文图形界面（全流式高 DPI 自适应 + 自由缩放）
    // ========================================================================
    internal class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private RadioButton _rbModeA;
        private RadioButton _rbModeB;
        private RadioButton _rbModeC;
        private ComboBox _cmbMoveMethod;
        private Panel _dropZone;
        private CheckBox _chkPerScreen;
        private CheckBox _chkLog;
        private Label _lblStatus;
        private bool _isDraggingOver = false;
        private bool _isInitializing = true;
        private float _dpiScale = 1.0f;

        public SettingsForm(AppConfig config)
        {
            _config = config;
            _dpiScale = DetectDpiScale();
            InitializeUi();
            LoadInitialValues();
            _isInitializing = false;
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private static float DetectDpiScale()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    if (g.DpiX > 0) return g.DpiX / 96.0f;
                }
            }
            catch { }
            return 1.0f;
        }

        private void InitializeUi()
        {
            Text = Program.AppName + " v" + Program.AppVersion;
            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch { }
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(246, 248, 251);
            ClientSize = new Size(S(700), S(620));
            MinimumSize = new Size(S(580), S(540));
            AllowDrop = true;
            DragEnter += OnWindowDragEnter;
            DragLeave += OnWindowDragLeave;
            DragDrop += OnWindowDragDrop;

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(S(18), S(14), S(18), S(12)),
                BackColor = Color.Transparent
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lblHeader = new Label
            {
                Text = "零后台常驻（关闭本窗口即 0 内存 / 0 CPU）。纯鼠标操作：选好模式，再把快捷方式拖进下方区域即可。",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, S(10)),
                ForeColor = Color.FromArgb(65, 75, 90)
            };
            root.Controls.Add(lblHeader, 0, 0);

            GroupBox grpMode = new GroupBox
            {
                Text = " 第一步：选择点击快捷方式时的窗口模式（点击即自动保存） ",
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(14), S(10), S(14), S(12)),
                Margin = new Padding(0, 0, 0, S(12)),
                BackColor = Color.White
            };

            TableLayoutPanel modeLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 7,
                BackColor = Color.Transparent
            };
            modeLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 7; i++)
                modeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Font boldFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            Color descColor = Color.FromArgb(100, 110, 125);

            _rbModeA = new RadioButton
            {
                Text = "模式 A：完全跟手（在哪点，窗口就去哪个屏）",
                AutoSize = true,
                Font = boldFont,
                Margin = new Padding(0, S(2), 0, S(2))
            };
            Label lblDescA = new Label
            {
                Text = "双击时鼠标在哪个屏，窗口就唤醒/打开到哪个屏；窗口已在该屏时不动大小和位置。",
                AutoSize = true,
                ForeColor = descColor,
                Margin = new Padding(S(24), 0, 0, S(8))
            };

            _rbModeB = new RadioButton
            {
                Text = "模式 B：冷启动跟手，热唤醒不搬家（最克制）",
                AutoSize = true,
                Font = boldFont,
                Margin = new Padding(0, S(2), 0, S(2))
            };
            Label lblDescB = new Label
            {
                Text = "软件未启动时在哪点就开在哪；已打开的窗口只在原地唤醒置顶，不来回搬家。",
                AutoSize = true,
                ForeColor = descColor,
                Margin = new Padding(S(24), 0, 0, S(8))
            };

            _rbModeC = new RadioButton
            {
                Text = "模式 C：固定竖屏模式",
                AutoSize = true,
                Font = boldFont,
                Margin = new Padding(0, S(2), 0, S(2))
            };
            Label lblDescC = new Label
            {
                Text = "无论在横屏还是竖屏点击，总是保守归位到竖屏（已在竖屏时保持不动）。",
                AutoSize = true,
                ForeColor = descColor,
                Margin = new Padding(S(24), 0, 0, S(8))
            };

            // 搬移方式切换行
            FlowLayoutPanel methodRow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0, S(4), 0, 0),
                BackColor = Color.Transparent
            };
            Label lblMethod = new Label
            {
                Text = "跨屏搬移引擎：",
                AutoSize = true,
                Margin = new Padding(0, S(5), S(6), 0),
                ForeColor = Color.FromArgb(40, 55, 75)
            };
            _cmbMoveMethod = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = S(290)
            };
            _cmbMoveMethod.Items.Add("原子放置（默认推荐，保持原尺寸不闪）");
            _cmbMoveMethod.Items.Add("系统原生快捷键（Win+Shift+方向键）");
            _cmbMoveMethod.Items.Add("关闭移动（仅唤醒，极端兼容兜底）");
            _cmbMoveMethod.SelectedIndexChanged += OnMoveMethodChanged;
            methodRow.Controls.Add(lblMethod);
            methodRow.Controls.Add(_cmbMoveMethod);

            _rbModeA.CheckedChanged += OnModeChanged;
            _rbModeB.CheckedChanged += OnModeChanged;
            _rbModeC.CheckedChanged += OnModeChanged;

            modeLayout.Controls.Add(_rbModeA, 0, 0);
            modeLayout.Controls.Add(lblDescA, 0, 1);
            modeLayout.Controls.Add(_rbModeB, 0, 2);
            modeLayout.Controls.Add(lblDescB, 0, 3);
            modeLayout.Controls.Add(_rbModeC, 0, 4);
            modeLayout.Controls.Add(lblDescC, 0, 5);
            modeLayout.Controls.Add(methodRow, 0, 6);
            grpMode.Controls.Add(modeLayout);
            root.Controls.Add(grpMode, 0, 1);

            GroupBox grpConvert = new GroupBox
            {
                Text = " 第二步：生成好用的智能快捷方式（支持 QQ、微信及任意软件） ",
                Dock = DockStyle.Fill,
                Padding = new Padding(S(14), S(10), S(14), S(12)),
                Margin = new Padding(0, 0, 0, S(12)),
                BackColor = Color.White
            };

            TableLayoutPanel convertLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            convertLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            convertLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            convertLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _chkPerScreen = new CheckBox
            {
                Text = "为每个屏幕分别生成快捷方式（自动标注「主屏幕 / 副屏幕」）",
                AutoSize = true,
                Margin = new Padding(0, 0, 0, S(8)),
                ForeColor = Color.FromArgb(40, 55, 75)
            };
            _chkPerScreen.CheckedChanged += delegate
            {
                if (_isInitializing) return;
                _config.GeneratePerScreen = _chkPerScreen.Checked;
                SaveCurrentConfig(_chkPerScreen.Checked
                    ? "已开启：一次为每个屏幕生成快捷方式（自动标注主屏幕 / 副屏幕）"
                    : "已关闭：默认只生成一个「（智能启动）」快捷方式");
            };
            convertLayout.Controls.Add(_chkPerScreen, 0, 0);

            _dropZone = new Panel
            {
                Dock = DockStyle.Fill,
                MinimumSize = new Size(S(200), S(120)),
                BackColor = Color.FromArgb(245, 250, 255),
                AllowDrop = true,
                Cursor = Cursors.Hand,
                Padding = new Padding(S(14))
            };
            _dropZone.Paint += OnDropZonePaint;
            _dropZone.Resize += delegate { _dropZone.Invalidate(); };
            _dropZone.DragEnter += OnWindowDragEnter;
            _dropZone.DragLeave += OnWindowDragLeave;
            _dropZone.DragDrop += OnWindowDragDrop;
            _dropZone.Click += OnPickShortcutsClick;

            TableLayoutPanel dropLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Color.Transparent
            };
            dropLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            dropLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            dropLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            dropLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            dropLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            dropLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            Label lblDropTitle = new Label
            {
                Text = "把桌面上现有的快捷方式（.lnk）或程序（.exe）拖到这里",
                AutoSize = true,
                Anchor = AnchorStyles.None,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 102, 190),
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, S(6))
            };
            lblDropTitle.Click += OnPickShortcutsClick;

            Label lblDropSub = new Label
            {
                Text = "自动读取真实路径、启动参数与原图标，在桌面生成新快捷方式（支持多选批量拖入）",
                AutoSize = true,
                Anchor = AnchorStyles.None,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(95, 110, 125),
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, S(12))
            };
            lblDropSub.Click += OnPickShortcutsClick;

            Button btnPick = new Button
            {
                Text = "或者点这里选择快捷方式 / 程序（支持多选）",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.None,
                Padding = new Padding(S(18), S(8), S(18), S(8)),
                BackColor = Color.FromArgb(0, 120, 212),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnPick.FlatAppearance.BorderSize = 0;
            btnPick.Click += OnPickShortcutsClick;

            dropLayout.Controls.Add(lblDropTitle, 0, 1);
            dropLayout.Controls.Add(lblDropSub, 0, 2);
            dropLayout.Controls.Add(btnPick, 0, 3);
            _dropZone.Controls.Add(dropLayout);
            convertLayout.Controls.Add(_dropZone, 0, 1);
            grpConvert.Controls.Add(convertLayout);
            root.Controls.Add(grpConvert, 0, 2);

            TableLayoutPanel bottomBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, S(8)),
                BackColor = Color.Transparent
            };
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _chkLog = new CheckBox
            {
                Text = "开启排错日志（默认关闭，0 磁盘写入）",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, S(4), S(10), 0)
            };
            _chkLog.CheckedChanged += delegate
            {
                if (_isInitializing) return;
                SaveCurrentConfig("排错日志设置已保存");
            };

            Button btnOpenDir = new Button
            {
                Text = "打开工具目录",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(12), S(5), S(12), S(5)),
                Margin = new Padding(0, 0, S(8), 0),
                Anchor = AnchorStyles.Right
            };
            btnOpenDir.Click += delegate
            {
                try { Process.Start("explorer.exe", AppDomain.CurrentDomain.BaseDirectory); } catch { }
            };

            Button btnClose = new Button
            {
                Text = "完成并退出",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(14), S(5), S(14), S(5)),
                Anchor = AnchorStyles.Right
            };
            btnClose.Click += delegate { Close(); };

            Button btnHotkey = new Button
            {
                Text = "全局快捷键",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(12), S(5), S(12), S(5)),
                Margin = new Padding(0, 0, S(8), 0),
                Anchor = AnchorStyles.Right
            };
            btnHotkey.Click += delegate
            {
                using (var dlg = new HotkeySettingsForm())
                    dlg.ShowDialog(this);
            };

            bottomBar.Controls.Add(_chkLog, 0, 0);
            bottomBar.Controls.Add(btnHotkey, 1, 0);
            bottomBar.Controls.Add(btnOpenDir, 2, 0);
            bottomBar.Controls.Add(btnClose, 3, 0);
            root.Controls.Add(bottomBar, 0, 3);

            _lblStatus = new Label
            {
                Text = "就绪（关闭本窗口后即完全退出，后台 0 内存占用）",
                AutoSize = true,
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(0, 128, 80),
                Margin = new Padding(0, S(2), 0, 0)
            };
            root.Controls.Add(_lblStatus, 0, 4);

            Controls.Add(root);

            Resize += delegate
            {
                int maxW = Math.Max(S(260), grpMode.ClientSize.Width - S(60));
                lblHeader.MaximumSize = new Size(Math.Max(S(300), root.ClientSize.Width - S(36)), 0);
                lblDescA.MaximumSize = new Size(maxW, 0);
                lblDescB.MaximumSize = new Size(maxW, 0);
                lblDescC.MaximumSize = new Size(maxW, 0);
                int dropMaxW = Math.Max(S(240), _dropZone.ClientSize.Width - S(40));
                lblDropTitle.MaximumSize = new Size(dropMaxW, 0);
                lblDropSub.MaximumSize = new Size(dropMaxW, 0);
                _lblStatus.MaximumSize = new Size(Math.Max(S(300), root.ClientSize.Width - S(36)), 0);
            };
        }

        private void OnDropZonePaint(object sender, PaintEventArgs e)
        {
            Color borderColor = _isDraggingOver ? Color.FromArgb(0, 120, 212) : Color.FromArgb(145, 185, 225);
            using (Pen pen = new Pen(borderColor, _isDraggingOver ? 2.5f : 1.5f))
            {
                pen.DashStyle = DashStyle.Dash;
                Rectangle rect = new Rectangle(2, 2, _dropZone.Width - 5, _dropZone.Height - 5);
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        private void OnWindowDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                _isDraggingOver = true;
                _dropZone.BackColor = Color.FromArgb(228, 242, 255);
                _dropZone.Invalidate();
            }
        }

        private void OnWindowDragLeave(object sender, EventArgs e)
        {
            _isDraggingOver = false;
            _dropZone.BackColor = Color.FromArgb(245, 250, 255);
            _dropZone.Invalidate();
        }

        private void OnWindowDragDrop(object sender, DragEventArgs e)
        {
            _isDraggingOver = false;
            _dropZone.BackColor = Color.FromArgb(245, 250, 255);
            _dropZone.Invalidate();

            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            ProcessInputFiles(files);
        }

        private void OnPickShortcutsClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择桌面上的快捷方式 (.lnk) 或程序 (.exe)（可按 Ctrl 多选）";
                ofd.Filter = "快捷方式与程序 (*.lnk;*.exe)|*.lnk;*.exe|快捷方式 (*.lnk)|*.lnk|程序 (*.exe)|*.exe";
                ofd.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                ofd.Multiselect = true;
                ofd.DereferenceLinks = false;
                if (ofd.ShowDialog(this) == DialogResult.OK && ofd.FileNames.Length > 0)
                {
                    ProcessInputFiles(ofd.FileNames);
                }
            }
        }

        private void ProcessInputFiles(string[] files)
        {
            string summary = Program.ConvertFilesBatch(files, _chkPerScreen != null && _chkPerScreen.Checked);
            _lblStatus.ForeColor = Color.FromArgb(0, 128, 80);
            _lblStatus.Text = "处理完成，请查看弹窗结果！";
            MessageBox.Show(this, summary, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void LoadInitialValues()
        {
            _rbModeA.Checked = (_config.Mode == LaunchMode.CursorFollow);
            _rbModeB.Checked = (_config.Mode == LaunchMode.ColdCursorHotStay);
            _rbModeC.Checked = (_config.Mode == LaunchMode.FixedPortrait);
            _cmbMoveMethod.SelectedIndex = (int)_config.MoveMethod;
            _chkPerScreen.Checked = _config.GeneratePerScreen;
            _chkLog.Checked = _config.EnableLog;
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            if (_isInitializing) return;
            RadioButton rb = sender as RadioButton;
            if (rb == null || !rb.Checked) return;

            if (_rbModeA.Checked) _config.Mode = LaunchMode.CursorFollow;
            else if (_rbModeB.Checked) _config.Mode = LaunchMode.ColdCursorHotStay;
            else if (_rbModeC.Checked) _config.Mode = LaunchMode.FixedPortrait;

            SaveCurrentConfig("已切换并保存：" + rb.Text);
        }

        private void OnMoveMethodChanged(object sender, EventArgs e)
        {
            if (_isInitializing) return;
            if (_cmbMoveMethod.SelectedIndex >= 0 && _cmbMoveMethod.SelectedIndex <= 2)
            {
                _config.MoveMethod = (MoveMethodType)_cmbMoveMethod.SelectedIndex;
                SaveCurrentConfig("已切换搬移引擎：" + _cmbMoveMethod.SelectedItem.ToString());
            }
        }

        private void SaveCurrentConfig(string statusText)
        {
            try
            {
                _config.GeneratePerScreen = _chkPerScreen != null ? _chkPerScreen.Checked : _config.GeneratePerScreen;
                _config.EnableLog = _chkLog.Checked;
                _config.Save();
                if (_lblStatus != null)
                {
                    _lblStatus.ForeColor = Color.FromArgb(0, 128, 80);
                    _lblStatus.Text = statusText;
                }
            }
            catch (Exception ex)
            {
                if (_lblStatus != null)
                {
                    _lblStatus.ForeColor = Color.Firebrick;
                    _lblStatus.Text = "保存配置失败：" + ex.Message;
                }
            }
        }
    }

    // ========================================================================
    // Win32 API 声明（兼容 x86 / x64 AnyCPU）
    // ========================================================================
    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    internal static class NativeMethods
    {
        public const uint GW_OWNER = 4;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOWMAXIMIZED = 3;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        public const uint WM_NULL = 0x0000;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const uint MONITOR_DEFAULTTONEAREST = 2;

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const ushort VK_CONTROL = 0x11;
        public const ushort VK_MENU = 0x12;
        public const ushort VK_LEFT = 0x25;
        public const ushort VK_RIGHT = 0x27;
        public const ushort VK_LWIN = 0x5B;
        public const ushort VK_LSHIFT = 0xA0;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate bool MonitorEnumDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        public static IntPtr GetWindowLongPtrSafe(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
    }
}
