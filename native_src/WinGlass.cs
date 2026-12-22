using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace AGYPulse
{
    public class HotkeyPreset
    {
        public string Id;
        public uint Modifiers;
        public uint Vk;
        public string Label;
        public string ShortLabel;
    }

    public class DiskStat
    {
        public string Drive;
        public double UsedGb;
        public double FreeGb;
        public double TotalGb;
        public double Percent;
    }

    public class SystemSnapshot
    {
        public double CpuPercent;
        public int MemPercent;
        public double MemUsedGb;
        public double MemTotalGb;
        public bool BatteryPresent;
        public int BatteryPercent;
        public bool Charging;
        public List<DiskStat> Disks = new List<DiskStat>();
        public long UptimeSec;
        public bool Online;
        public bool AgyRunning;
        public int AgyProcCount;
    }

    public static class WinGlass
    {
        public const int WM_HOTKEY = 0x0312;
        public const int HOTKEY_ID = 0x4147;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_APPWINDOW = 0x00040000;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int SW_SHOW = 5;

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        private const uint DWMWCP_ROUND = 2;
        private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;
        private const uint DWMSBT_NONE = 1;

        private const int WCA_ACCENT_POLICY = 19;
        private const int ACCENT_DISABLED = 0;
        private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

        private const string AUTOSTART_REG_PATH = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AUTOSTART_VAL_NAME = "AGYPulseWidget";

        public static readonly List<HotkeyPreset> Presets = new List<HotkeyPreset>
        {
            new HotkeyPreset { Id = "win+j", Modifiers = MOD_WIN | MOD_NOREPEAT, Vk = (uint)'J', Label = "Win + J", ShortLabel = "Win+J" },
            new HotkeyPreset { Id = "win+shift+g", Modifiers = MOD_WIN | MOD_SHIFT | MOD_NOREPEAT, Vk = (uint)'G', Label = "Win + Shift + G", ShortLabel = "Win+⇧G" },
            new HotkeyPreset { Id = "win+grave", Modifiers = MOD_WIN | MOD_NOREPEAT, Vk = 0xC0, Label = "Win + ~", ShortLabel = "Win+~" },
            new HotkeyPreset { Id = "win+alt+a", Modifiers = MOD_WIN | MOD_ALT | MOD_NOREPEAT, Vk = (uint)'A', Label = "Win + Alt + A", ShortLabel = "Win+Alt+A" },
            new HotkeyPreset { Id = "ctrl+alt+a", Modifiers = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, Vk = (uint)'A', Label = "Ctrl + Alt + A", ShortLabel = "Ctrl+Alt+A" }
        };

        public static HotkeyPreset FindPreset(string id)
        {
            foreach (var p in Presets)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return Presets[0];
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int Left, Right, Top, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWCOMPOSITIONATTRIBDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public ulong ToUInt64() { return ((ulong)High << 32) | Low; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hWnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int dwAttribute, ref uint pvAttribute, int cbAttribute);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpStatus);

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static void TrimMemory()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                    System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                EmptyWorkingSet(GetCurrentProcess());
            }
            catch { }
        }

        [DllImport("wininet.dll")]
        private static extern bool InternetGetConnectedState(out int lpdwFlags, int dwReserved);

        private static void DwmSet(IntPtr hwnd, int attr, uint val)
        {
            try { DwmSetWindowAttribute(hwnd, attr, ref val, Marshal.SizeOf(typeof(uint))); }
            catch { }
        }

        public static void ApplyGlass(Window window, bool blurEnabled)
        {
            try
            {
                var helper = new WindowInteropHelper(window);
                IntPtr hwnd = helper.Handle;
                if (hwnd == IntPtr.Zero) return;

                var src = HwndSource.FromHwnd(hwnd);
                if (src != null && src.CompositionTarget != null)
                {
                    src.CompositionTarget.BackgroundColor = Color.FromArgb(0, 0, 0, 0);
                }

                // Hide from Alt-Tab & Taskbar cleanly
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                int desired = (ex | WS_EX_TOOLWINDOW) & (~WS_EX_APPWINDOW);
                if (desired != ex) SetWindowLong(hwnd, GWL_EXSTYLE, desired);

                // Sheet of glass across full window
                var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);

                // Win11 Dark Mode + Native Rounded Corners + Remove Harsh Gray Border
                DwmSet(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
                DwmSet(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);
                DwmSet(hwnd, DWMWA_BORDER_COLOR, DWMWA_COLOR_NONE);
                DwmSet(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_NONE);

                // Real-time Win11 Acrylic blur that stays frosted even when unfocused
                var accent = new ACCENT_POLICY
                {
                    AccentState = blurEnabled ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_DISABLED,
                    AccentFlags = blurEnabled ? 2 : 0,
                    GradientColor = blurEnabled ? 0x02120A07u : 0u,
                    AnimationId = 0
                };
                int sz = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(sz);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    var data = new WINDOWCOMPOSITIONATTRIBDATA
                    {
                        Attribute = WCA_ACCENT_POLICY,
                        Data = ptr,
                        SizeOfData = sz
                    };
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }

                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            catch { }
        }

        public static void ApplyLayerMode(Window window, string mode)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                if (mode == "top" || mode == "overlay")
                {
                    window.Topmost = true;
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                else
                {
                    window.Topmost = false;
                    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }
            catch { }
        }

        public static void BringOverlayFront(Window window)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                window.Topmost = true;
                window.WindowState = WindowState.Normal;
                if (!window.IsVisible) window.Show();

                IntPtr fg = GetForegroundWindow();
                uint curTid = GetCurrentThreadId();
                uint fgPid;
                uint fgTid = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
                bool attached = false;
                if (fgTid != 0 && fgTid != curTid)
                    attached = AttachThreadInput(fgTid, curTid, true);
                try
                {
                    ShowWindow(hwnd, SW_SHOW);
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetForegroundWindow(hwnd);
                    window.Activate();
                }
                finally
                {
                    if (attached) AttachThreadInput(fgTid, curTid, false);
                }
            }
            catch { }
        }

        public static void SendToDesktopBottom(Window window)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                window.Topmost = false;
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch { }
        }

        public static bool IsForegroundOwnedByCurrentProcess()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                return pid == (uint)Process.GetCurrentProcess().Id;
            }
            catch { return false; }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(AUTOSTART_REG_PATH, false))
                {
                    if (key == null) return false;
                    var val = key.GetValue(AUTOSTART_VAL_NAME) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch { return false; }
        }

        public static bool SetAutoStart(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(AUTOSTART_REG_PATH, true))
                {
                    if (key == null) return false;
                    if (enabled)
                    {
                        string exe = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(AUTOSTART_VAL_NAME, "\"" + exe + "\"", RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(AUTOSTART_VAL_NAME) != null)
                            key.DeleteValue(AUTOSTART_VAL_NAME, false);
                    }
                    return true;
                }
            }
            catch { return false; }
        }

        // Ultra-lightweight native System Monitor
        private static ulong _prevIdle, _prevKernel, _prevUser;
        private static bool _cpuPrimed;

        public static SystemSnapshot CollectSystem()
        {
            var snap = new SystemSnapshot();

            // CPU %
            FILETIME ftIdle, ftKernel, ftUser;
            if (GetSystemTimes(out ftIdle, out ftKernel, out ftUser))
            {
                ulong idle = ftIdle.ToUInt64();
                ulong kernel = ftKernel.ToUInt64();
                ulong user = ftUser.ToUInt64();
                if (_cpuPrimed)
                {
                    ulong dIdle = idle - _prevIdle;
                    ulong dTotal = (kernel - _prevKernel) + (user - _prevUser);
                    if (dTotal > 0)
                    {
                        double pct = (1.0 - ((double)dIdle / dTotal)) * 100.0;
                        snap.CpuPercent = Math.Round(Math.Max(0.0, Math.Min(100.0, pct)), 1);
                    }
                }
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
                _cpuPrimed = true;
            }

            // Memory
            var mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref mem))
            {
                snap.MemPercent = (int)mem.dwMemoryLoad;
                snap.MemTotalGb = Math.Round(mem.ullTotalPhys / 1073741824.0, 1);
                snap.MemUsedGb = Math.Round((mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0, 1);
            }

            // Battery
            SYSTEM_POWER_STATUS pwr;
            if (GetSystemPowerStatus(out pwr))
            {
                bool hasBat = (pwr.BatteryFlag & 128) == 0 && pwr.BatteryLifePercent <= 100;
                snap.BatteryPresent = hasBat;
                snap.BatteryPercent = hasBat ? (int)pwr.BatteryLifePercent : 100;
                snap.Charging = pwr.ACLineStatus == 1;
            }

            // Dynamically detect up to 2 fixed local drives (works on single-C: and multi-drive PCs)
            try
            {
                foreach (var di in DriveInfo.GetDrives())
                {
                    if (snap.Disks.Count >= 2) break;
                    try
                    {
                        if (di.DriveType == DriveType.Fixed && di.IsReady && di.TotalSize > 0)
                        {
                            double tot = di.TotalSize / 1073741824.0;
                            double free = di.AvailableFreeSpace / 1073741824.0;
                            double used = tot - free;
                            string drvLabel = di.Name.TrimEnd('\\');
                            snap.Disks.Add(new DiskStat
                            {
                                Drive = drvLabel,
                                TotalGb = Math.Round(tot, 1),
                                FreeGb = Math.Round(free, 1),
                                UsedGb = Math.Round(used, 1),
                                Percent = Math.Round((used / tot) * 100.0, 1)
                            });
                        }
                    }
                    catch { }
                }
            }
            catch { }

            // Uptime & Internet
            snap.UptimeSec = (long)(GetTickCount64() / 1000UL);
            int netFlags;
            snap.Online = InternetGetConnectedState(out netFlags, 0);

            // Antigravity Process Status
            try
            {
                var procs = Process.GetProcessesByName("Antigravity");
                snap.AgyProcCount = procs.Length;
                snap.AgyRunning = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
            }
            catch { }

            return snap;
        }
    }
}
